using System;
using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Plan 22.7b: one playtime gift — what the player gets after <see cref="minutes"/> in the game today. Coins are a
    /// share of the best run with a floor; shards and tickets are fixed.
    /// </summary>
    [Serializable]
    public struct PlaytimeGiftReward
    {
        [Tooltip("Minutes in the game today that open the gift.")]
        [Min(0.1f)] public float minutes;
        [Tooltip("Coins as a percent of the best run's coins; 0 = no coins.")]
        [Min(0f)] public float coinPercentOfBest;
        [Tooltip("The coins never drop below this (also the amount before the first run).")]
        [Min(0)] public int minCoins;
        [Min(0)] public int shards;
        [Tooltip("Lucky wheel tickets.")]
        [Min(0)] public int tickets;

        public PlaytimeGiftReward(float minutes, float coinPercentOfBest = 0f, int minCoins = 0, int shards = 0, int tickets = 0)
        {
            this.minutes = minutes;
            this.coinPercentOfBest = coinPercentOfBest;
            this.minCoins = minCoins;
            this.shards = shards;
            this.tickets = tickets;
        }

        public bool HasCoins => coinPercentOfBest > 0f || minCoins > 0;

        /// <summary>Coins of the gift for a player whose best run earned <paramref name="bestRunCoins"/>.</summary>
        public int Coins(int bestRunCoins)
        {
            if (!HasCoins) return 0;
            int share = Mathf.RoundToInt(Mathf.Max(0, bestRunCoins) * coinPercentOfBest / 100f);
            return Mathf.Max(minCoins, share);
        }
    }

    /// <summary>
    /// Plan 22.7c: one sector of the lucky wheel — its chance and its prize. All eight sectors are drawn the same size;
    /// the chance is written on each sector, so the player sees the odds without opening anything.
    /// </summary>
    [Serializable]
    public struct WheelSector
    {
        [Tooltip("Chance in percent; chances are relative to the sum of all sectors (100 in the shipped config).")]
        [Min(0f)] public float chancePercent;
        [Tooltip("Coins as a percent of the best run's coins; 0 = no coins.")]
        [Min(0f)] public float coinPercentOfBest;
        [Tooltip("The coins never drop below this (also the amount before the first run).")]
        [Min(0)] public int minCoins;
        [Min(0)] public int shards;
        [Tooltip("Lucky wheel tickets (a ticket sector gives the spin back).")]
        [Min(0)] public int tickets;

        public WheelSector(float chancePercent, float coinPercentOfBest = 0f, int minCoins = 0, int shards = 0, int tickets = 0)
        {
            this.chancePercent = chancePercent;
            this.coinPercentOfBest = coinPercentOfBest;
            this.minCoins = minCoins;
            this.shards = shards;
            this.tickets = tickets;
        }

        public bool HasCoins => coinPercentOfBest > 0f || minCoins > 0;

        /// <summary>Coins of the sector for a player whose best run earned <paramref name="bestRunCoins"/>.</summary>
        public int Coins(int bestRunCoins)
        {
            if (!HasCoins) return 0;
            int share = Mathf.RoundToInt(Mathf.Max(0, bestRunCoins) * coinPercentOfBest / 100f);
            return Mathf.Max(minCoins, share);
        }
    }

    /// <summary>
    /// Plan 22.7: retention without ads — offline income, playtime gifts, the lucky wheel and endless quests.
    /// Every coin reward here scales with the player's best run (<c>SaveData.bestRunCoins</c>) and has a floor, so a new
    /// player with a small best run still gets a useful reward. Starting numbers; tuned by Basic Launch metrics.
    /// Loaded from <c>Resources/RetentionConfig</c> and injected through <c>RootLifetimeScope</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "RetentionConfig", menuName = "ProjectB/Data/RetentionConfig")]
    public sealed class RetentionConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "RetentionConfig";

        [Header("Offline income (22.7a)")]
        [Tooltip("Coins per hour away, as a percent of the best run's coins. The Constellation star adds its percent on top.")]
        [Min(0f)] public float offlineRatePercentPerHour = 10f;
        [Tooltip("The hourly rate never drops below this while the player has a best run.")]
        [Min(0)] public int offlineMinCoinsPerHour = 50;
        [Tooltip("Hours the income piles up for without the star; the star adds its hours on top.")]
        [Min(0.1f)] public float offlineBaseCapHours = 2f;
        [Tooltip("Shorter absences earn nothing and open no window.")]
        [Min(0f)] public float offlineMinAwayMinutes = 30f;

        [Header("Playtime gifts (22.7b)")]
        [Tooltip("Gifts for time in the game today, in order of minutes. Everything counts — menu, run, pause — while the tab is visible and focused; the day resets at local midnight.")]
        public PlaytimeGiftReward[] playtimeGifts = DefaultPlaytimeGifts();

        /// <summary>
        /// The starting gifts of the brief: 2 / 5 / 10 / 15 / 20 / 30 / 45 / 60 minutes. Every gift gives something
        /// besides its ticket, so none is empty while the wheel is hidden (<see cref="luckyWheelEnabled"/>).
        /// </summary>
        public static PlaytimeGiftReward[] DefaultPlaytimeGifts() => new[]
        {
            new PlaytimeGiftReward(2f, coinPercentOfBest: 15f, minCoins: 30),
            new PlaytimeGiftReward(5f, coinPercentOfBest: 20f, minCoins: 40, tickets: 1),
            new PlaytimeGiftReward(10f, coinPercentOfBest: 25f, minCoins: 50),
            new PlaytimeGiftReward(15f, shards: 1),
            new PlaytimeGiftReward(20f, coinPercentOfBest: 35f, minCoins: 70, tickets: 1),
            new PlaytimeGiftReward(30f, coinPercentOfBest: 50f, minCoins: 100),
            new PlaytimeGiftReward(45f, shards: 2, tickets: 1),
            new PlaytimeGiftReward(60f, coinPercentOfBest: 75f, minCoins: 150, shards: 3, tickets: 1),
        };

        [Header("Lucky wheel (22.7c)")]
        [Tooltip("Off: the hub hides the wheel icon and no gift or quest gives tickets (the gifts keep their other rewards). Hidden until the third submission is accepted, author 13.12.2026.")]
        public bool luckyWheelEnabled = true;
        [Tooltip("Sectors clockwise from the top. The outcome is picked by chance before the wheel turns; the wheel then stops inside that sector, away from its edges.")]
        public WheelSector[] wheelSectors = DefaultWheelSectors();
        [Tooltip("Length of a spin in seconds; a press skips to the result.")]
        [Min(0.5f)] public float wheelSpinSeconds = 3f;
        [Tooltip("Full turns of the wheel before it slows down on the result.")]
        [Min(1)] public int wheelSpinTurns = 5;

        /// <summary>
        /// The starting sectors of the brief, clockwise from the top; big prizes are spread around the wheel, not
        /// grouped. Chances: coins 25 / 20 / 8 / 5 %, shards 17 / 10 / 3 %, a ticket back 12 %.
        /// </summary>
        public static WheelSector[] DefaultWheelSectors() => new[]
        {
            new WheelSector(25f, coinPercentOfBest: 25f, minCoins: 50),
            new WheelSector(17f, shards: 1),
            new WheelSector(20f, coinPercentOfBest: 50f, minCoins: 100),
            new WheelSector(12f, tickets: 1),
            new WheelSector(8f, coinPercentOfBest: 100f, minCoins: 200),
            new WheelSector(10f, shards: 2),
            new WheelSector(5f, coinPercentOfBest: 200f, minCoins: 400),
            new WheelSector(3f, shards: 5),
        };

        /// <summary>Quests on the board by default; the quests window is built with this many rows.</summary>
        public const int DefaultActiveQuests = 3;

        [Header("Endless quests (22.7d)")]
        [Tooltip("Quests on the board at once; a claimed one is replaced by a quest of another kind at once.")]
        [Min(1)] public int activeQuests = DefaultActiveQuests;
        [Tooltip("Coins for a completed quest, as a percent of the best run's coins. The \"Coins for Quests\" star adds a share of this percent per level.")]
        [Min(0f)] public float questCoinPercentOfBest = 10f;
        [Tooltip("The quest coins never drop below this (also the amount before the first run).")]
        [Min(0)] public int questMinCoins = 60;
        [Tooltip("Every N-th completed quest also gives a lucky wheel ticket.")]
        [Min(1)] public int questsPerTicket = 3;

        /// <summary>Tickets gift <paramref name="gift"/> gives: none while the wheel is hidden.</summary>
        public int GiftTickets(in PlaytimeGiftReward gift) => luckyWheelEnabled ? gift.tickets : 0;

        /// <summary>Whether every <see cref="questsPerTicket"/>-th quest gives a ticket: not while the wheel is hidden.</summary>
        public bool QuestsGiveTickets => luckyWheelEnabled;

        /// <summary>
        /// Coins of one completed quest for a player whose best run earned <paramref name="bestRunCoins"/>.
        /// <paramref name="bonusPercent"/> (the star) raises the base percent: +50 turns 10 % into 15 %. The floor stays.
        /// </summary>
        public int QuestCoins(int bestRunCoins, float bonusPercent = 0f)
        {
            float percent = questCoinPercentOfBest * (1f + Mathf.Max(0f, bonusPercent) / 100f);
            int share = Mathf.RoundToInt(Mathf.Max(0, bestRunCoins) * percent / 100f);
            return Mathf.Max(questMinCoins, share);
        }

        /// <summary>Defaults for tests and scenes without the asset.</summary>
        public static RetentionConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<RetentionConfig>();
            config.hideFlags = HideFlags.DontSave;
            return config;
        }
    }
}
