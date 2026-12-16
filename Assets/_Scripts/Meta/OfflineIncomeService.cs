using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Data;

namespace ProjectB.Meta
{
    /// <summary>
    /// Plan 22.7a: coins earned while the player is away — the reason to come back every day. The hourly rate is a share
    /// of the best run's coins (<see cref="RetentionConfig.offlineRatePercentPerHour"/>, never below
    /// <see cref="RetentionConfig.offlineMinCoinsPerHour"/>); the income piles up for a few hours at most, and the
    /// "Offline Income" star adds hours and rate. The pending income lives in the save until the hub window credits it,
    /// so nothing burns when the game closes before the player claims.
    /// Only a closed game earns (author 16.12.2026): the absence is counted once, when the game starts, from the last
    /// moment it was open (<see cref="SaveData.lastSeenUtc"/>). That moment is stamped on every save and whenever the tab
    /// is hidden or shown — the page may be closing, and time in a hidden or unfocused tab is not an absence.
    /// </summary>
    public sealed class OfflineIncomeService : IInitializable, IDisposable
    {
        private readonly SaveManager saveManager;
        private readonly RetentionConfig config;
        private readonly IClock clock;
        private readonly AppPresenceService presence;
        private readonly TalentTreeManager talents;
        private bool initialized;

        /// <summary>Raised when the pending income changes (an absence counted, or claimed).</summary>
        public event Action PendingChanged;

        [Inject]
        public OfflineIncomeService(SaveManager saveManager, RetentionConfig config, IClock clock,
            AppPresenceService presence = null, TalentTreeManager talents = null)
        {
            this.saveManager = saveManager;
            this.config = config != null ? config : RetentionConfig.CreateRuntimeDefault();
            this.clock = clock ?? new SystemClock();
            this.presence = presence;
            this.talents = talents;
        }

        private SaveData Data => saveManager?.Data;

        public int PendingCoins => Data != null ? Mathf.Max(0, Data.offlinePendingCoins) : 0;
        public bool HasPending => PendingCoins > 0;
        public long PendingAwaySeconds => Data != null ? Math.Max(0L, Data.offlinePendingSeconds) : 0L;

        /// <summary>Hours the income piles up for: the base cap plus the star.</summary>
        public float CapHours => config.offlineBaseCapHours + StarEffect(TalentEffectType.OfflineIncomeHours);

        /// <summary>Coins per hour away; 0 until the player has a best run.</summary>
        public int CoinsPerHour
        {
            get
            {
                int best = Data != null ? Data.bestRunCoins : 0;
                if (best <= 0) return 0;
                float percent = config.offlineRatePercentPerHour * (1f + StarEffect(TalentEffectType.OfflineIncomePercent) / 100f);
                int rate = Mathf.RoundToInt(best * percent / 100f);
                return Mathf.Max(config.offlineMinCoinsPerHour, rate);
            }
        }

        /// <summary>The most coins that can wait for the player.</summary>
        public int CapCoins => Mathf.FloorToInt(CoinsPerHour * CapHours);

        /// <summary>The pending income has hit the cap: the window says "(max)".</summary>
        public bool PendingIsCapped => HasPending && (PendingCoins >= CapCoins || PendingAwaySeconds >= CapHours * 3600f);

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            CountAbsence();
            if (saveManager != null) saveManager.Saving += StampOnSave;
            if (presence != null) presence.PresenceChanged += HandlePresenceChanged;
        }

        public void Dispose()
        {
            if (!initialized) return;
            initialized = false;
            if (saveManager != null) saveManager.Saving -= StampOnSave;
            if (presence != null) presence.PresenceChanged -= HandlePresenceChanged;
        }

        /// <summary>
        /// The tab was hidden or shown: write "the game is open now". Hiding may be the page closing; showing after a long
        /// hidden spell keeps that spell out of the next launch's count if the page then closes without a save.
        /// </summary>
        private void HandlePresenceChanged(bool present) => MarkOpenNow();

        /// <summary>Stamps the game as open at this moment and writes it now.</summary>
        public void MarkOpenNow()
        {
            if (Data == null) return;
            Data.lastSeenUtc = clock.UtcUnixSeconds();
            saveManager.Save();
        }

        /// <summary>
        /// Counts the time since the game was last open and adds the income to the pending pile (up to the cap). Called on
        /// start. Returns the coins added. Absences shorter than the minimum, a clock set back and a player without a best
        /// run earn nothing; the stamp moves to now in every case.
        /// </summary>
        public int CountAbsence()
        {
            SaveData data = Data;
            if (data == null) return 0;

            long now = clock.UtcUnixSeconds();
            long last = data.lastSeenUtc;
            data.lastSeenUtc = now;

            long away = last > 0 ? now - last : 0;
            int added = 0;
            if (away >= config.offlineMinAwayMinutes * 60f)
            {
                int room = Mathf.Max(0, CapCoins - PendingCoins);
                double earned = CoinsPerHour * Math.Min(away / 3600.0, CapHours);
                added = (int)Math.Min(room, Math.Floor(earned));
                if (CoinsPerHour > 0 && (added > 0 || data.offlinePendingCoins > 0))
                {
                    data.offlinePendingCoins = PendingCoins + added;
                    data.offlinePendingSeconds = PendingAwaySeconds + away;
                }
            }

            saveManager.Save();
            if (added > 0) PendingChanged?.Invoke();
            return added;
        }

        /// <summary>Credits the pending income (× <paramref name="multiplier"/> for the rewarded ad) and returns the coins.</summary>
        public int Claim(int multiplier = 1)
        {
            SaveData data = Data;
            int coins = PendingCoins * Mathf.Max(1, multiplier);
            if (data == null || coins <= 0) return 0;
            data.offlinePendingCoins = 0;
            data.offlinePendingSeconds = 0;
            saveManager.AddCoins(coins, saveImmediately: true);
            PendingChanged?.Invoke();
            return coins;
        }

        /// <summary>DEV: pretends the player left <paramref name="hours"/> earlier and counts the absence now.</summary>
        public int DevSimulateAbsence(float hours)
        {
            if (Data == null) return 0;
            Data.lastSeenUtc = clock.UtcUnixSeconds() - (long)(hours * 3600f);
            return CountAbsence();
        }

        private void StampOnSave(SaveData data)
        {
            data.lastSeenUtc = clock.UtcUnixSeconds();
        }

        private float StarEffect(TalentEffectType type) => talents != null ? talents.GetTotalEffect(type) : 0f;
    }
}
