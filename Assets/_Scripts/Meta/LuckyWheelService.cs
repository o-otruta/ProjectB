using System;
using UnityEngine;
using VContainer;
using ProjectB.Data;

namespace ProjectB.Meta
{
    /// <summary>What one spin of the lucky wheel gave: the sector and the prize, already credited to the save.</summary>
    public readonly struct WheelSpinResult
    {
        public readonly int sector;
        public readonly int coins;
        public readonly int shards;
        public readonly int tickets;

        public WheelSpinResult(int sector, int coins, int shards, int tickets)
        {
            this.sector = sector;
            this.coins = coins;
            this.shards = shards;
            this.tickets = tickets;
        }
    }

    /// <summary>
    /// Plan 22.7c: the lucky wheel. A spin costs one ticket (<see cref="SaveData.wheelTickets"/>; tickets come from playtime
    /// gifts and quests and have no cap). The outcome is picked by the sector chances before the wheel turns, credited and
    /// saved at once — the animation only shows it, and closing the window mid-spin loses nothing. Coins scale with the
    /// best run and have a floor, like every coin reward of 22.7.
    /// </summary>
    public sealed class LuckyWheelService
    {
        private readonly SaveManager saveManager;
        private readonly RetentionConfig config;
        private readonly System.Random random;

        /// <summary>Raised after a spin (the tickets and the currencies changed).</summary>
        public event Action<WheelSpinResult> Spun;

        [Inject]
        public LuckyWheelService(SaveManager saveManager, RetentionConfig config)
            : this(saveManager, config, new System.Random()) { }

        /// <summary>Tests pass a seeded generator.</summary>
        public LuckyWheelService(SaveManager saveManager, RetentionConfig config, System.Random random)
        {
            this.saveManager = saveManager;
            this.config = config != null ? config : RetentionConfig.CreateRuntimeDefault();
            this.random = random ?? new System.Random();
        }

        private SaveData Data => saveManager?.Data;

        public int Tickets => Data != null ? Mathf.Max(0, Data.wheelTickets) : 0;

        public bool CanSpin => Tickets > 0 && TotalChance > 0f;

        public int SectorCount => config.wheelSectors == null ? 0 : config.wheelSectors.Length;

        public WheelSector GetSector(int index) => config.wheelSectors[index];

        public float SpinSeconds => config.wheelSpinSeconds;

        public int SpinTurns => config.wheelSpinTurns;

        /// <summary>Coins of sector <paramref name="index"/> for the current best run.</summary>
        public int CoinsFor(int index) => GetSector(index).Coins(Data != null ? Data.bestRunCoins : 0);

        /// <summary>Chance of sector <paramref name="index"/>, 0..1 (the sector's share of all chances).</summary>
        public float ChanceOf(int index)
        {
            float total = TotalChance;
            return total > 0f ? Mathf.Max(0f, GetSector(index).chancePercent) / total : 0f;
        }

        private float TotalChance
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < SectorCount; i++) total += Mathf.Max(0f, config.wheelSectors[i].chancePercent);
                return total;
            }
        }

        /// <summary>The sector a roll in [0, 1) lands on: sectors take their share of the line in order.</summary>
        public int PickSector(double roll)
        {
            float total = TotalChance;
            if (total <= 0f) return -1;
            double target = Math.Max(0.0, Math.Min(roll, 0.9999999)) * total;
            double sum = 0.0;
            int last = -1;
            for (int i = 0; i < SectorCount; i++)
            {
                float chance = Mathf.Max(0f, config.wheelSectors[i].chancePercent);
                if (chance <= 0f) continue;
                last = i;
                sum += chance;
                if (target < sum) return i;
            }
            return last;
        }

        /// <summary>A random point inside a sector, -1..1 of its half-width, kept to the middle 60 % (no edge stops).</summary>
        public float PickStopOffset() => (float)(random.NextDouble() * 2.0 - 1.0) * 0.6f;

        /// <summary>Spends a ticket, picks the sector and credits its prize; false without a ticket.</summary>
        public bool TrySpin(out WheelSpinResult result)
        {
            result = default;
            SaveData data = Data;
            if (data == null || !CanSpin) return false;

            int sector = PickSector(random.NextDouble());
            if (sector < 0) return false;
            WheelSector prize = GetSector(sector);
            int coins = prize.Coins(data.bestRunCoins);

            data.wheelTickets = Mathf.Max(0, data.wheelTickets) - 1;
            data.wheelSpins++;
            saveManager.AddCoins(coins, saveImmediately: false);
            saveManager.AddBossShards(prize.shards, saveImmediately: false);
            saveManager.AddWheelTickets(prize.tickets, saveImmediately: false);
            saveManager.Save();

            result = new WheelSpinResult(sector, coins, prize.shards, prize.tickets);
            Spun?.Invoke(result);
            return true;
        }
    }
}
