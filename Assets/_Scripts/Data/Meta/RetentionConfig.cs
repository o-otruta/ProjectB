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
    /// Plan 22.7: retention without ads — offline income and playtime gifts now, the lucky wheel and quests next.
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
        [Min(0f)] public float offlineRatePercentPerHour = 60f;
        [Tooltip("The hourly rate never drops below this while the player has a best run.")]
        [Min(0)] public int offlineMinCoinsPerHour = 50;
        [Tooltip("Hours the income piles up for without the star; the star adds its hours on top.")]
        [Min(0.1f)] public float offlineBaseCapHours = 2f;
        [Tooltip("Shorter absences earn nothing and open no window.")]
        [Min(0f)] public float offlineMinAwayMinutes = 5f;

        [Header("Playtime gifts (22.7b)")]
        [Tooltip("Gifts for time in the game today, in order of minutes. Everything counts — menu, run, pause — while the tab is visible and focused; the day resets at local midnight.")]
        public PlaytimeGiftReward[] playtimeGifts = DefaultPlaytimeGifts();

        /// <summary>The starting gifts of the brief: 2 / 5 / 10 / 15 / 20 / 30 / 45 / 60 minutes.</summary>
        public static PlaytimeGiftReward[] DefaultPlaytimeGifts() => new[]
        {
            new PlaytimeGiftReward(2f, coinPercentOfBest: 15f, minCoins: 30),
            new PlaytimeGiftReward(5f, tickets: 1),
            new PlaytimeGiftReward(10f, coinPercentOfBest: 25f, minCoins: 50),
            new PlaytimeGiftReward(15f, shards: 1),
            new PlaytimeGiftReward(20f, tickets: 1),
            new PlaytimeGiftReward(30f, coinPercentOfBest: 50f, minCoins: 100),
            new PlaytimeGiftReward(45f, shards: 2, tickets: 1),
            new PlaytimeGiftReward(60f, coinPercentOfBest: 75f, minCoins: 150, shards: 3, tickets: 1),
        };

        /// <summary>Defaults for tests and scenes without the asset.</summary>
        public static RetentionConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<RetentionConfig>();
            config.hideFlags = HideFlags.DontSave;
            return config;
        }
    }
}
