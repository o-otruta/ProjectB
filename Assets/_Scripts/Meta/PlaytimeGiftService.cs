using System;
using System.Globalization;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Data;

namespace ProjectB.Meta
{
    /// <summary>
    /// Plan 22.7b: gifts for time in the game today (<see cref="RetentionConfig.playtimeGifts"/>: 2 / 5 / 10 … 60 minutes).
    /// Every second counts — menu, run, pause, LevelUp — while the player is here (<see cref="AppPresenceService"/>: the tab
    /// is visible and focused). The player claims every gift; the day ends at the player's local midnight, and gifts
    /// reached but not claimed are lost then (author 13.12.2026); a clock set back keeps the day. The seconds live in
    /// memory and reach the save on every save, when a gift opens and when the player leaves — not every frame.
    /// </summary>
    public sealed class PlaytimeGiftService : IInitializable, ITickable, IDisposable
    {
        /// <summary>Gifts beyond this are ignored: one bit each in <see cref="SaveData.giftsClaimedMask"/>.</summary>
        public const int MAX_GIFTS = 31;
        /// <summary>A stalled frame (a frozen tab, a debugger) counts at most this much play.</summary>
        private const float MAX_FRAME_SECONDS = 0.5f;
        /// <summary>How often the local date is checked for midnight.</summary>
        private const float DAY_CHECK_INTERVAL = 5f;
        private const string DAY_FORMAT = "yyyy-MM-dd";

        private readonly SaveManager saveManager;
        private readonly RetentionConfig config;
        private readonly IClock clock;
        private readonly AppPresenceService presence;

        private SaveData loadedData;
        private float secondsToday;
        private DateTime day;
        private bool hasDay;
        private float nextGiftSeconds = float.PositiveInfinity;
        private float dayCheckTimer;
        private bool initialized;

        /// <summary>Raised when a gift opens, is claimed, or the day starts over.</summary>
        public event Action Changed;

        [Inject]
        public PlaytimeGiftService(SaveManager saveManager, RetentionConfig config, IClock clock, AppPresenceService presence = null)
        {
            this.saveManager = saveManager;
            this.config = config != null ? config : RetentionConfig.CreateRuntimeDefault();
            this.clock = clock ?? new SystemClock();
            this.presence = presence;
        }

        private SaveData Data => saveManager?.Data;

        public float SecondsToday
        {
            get
            {
                SyncWithSave();
                return secondsToday;
            }
        }

        public int GiftCount => config.playtimeGifts == null ? 0 : Mathf.Min(config.playtimeGifts.Length, MAX_GIFTS);

        public PlaytimeGiftReward GetGift(int index) => config.playtimeGifts[index];

        public float GiftSeconds(int index) => GetGift(index).minutes * 60f;

        public bool IsReached(int index) => index >= 0 && index < GiftCount && SecondsToday >= GiftSeconds(index);

        public bool IsClaimed(int index) => Data != null && index >= 0 && index < MAX_GIFTS && (Data.giftsClaimedMask & (1 << index)) != 0;

        public bool IsReady(int index) => IsReached(index) && !IsClaimed(index);

        /// <summary>Coins of gift <paramref name="index"/> for the current best run.</summary>
        public int CoinsFor(int index) => GetGift(index).Coins(Data != null ? Data.bestRunCoins : 0);

        /// <summary>Wheel tickets of gift <paramref name="index"/>: none while the wheel is hidden.</summary>
        public int TicketsFor(int index) => config.GiftTickets(GetGift(index));

        /// <summary>Gifts opened and not claimed yet (the hub badge).</summary>
        public int ReadyCount
        {
            get
            {
                int ready = 0;
                for (int i = 0; i < GiftCount; i++)
                {
                    if (IsReady(i)) ready++;
                }
                return ready;
            }
        }

        public bool AllClaimed
        {
            get
            {
                for (int i = 0; i < GiftCount; i++)
                {
                    if (!IsClaimed(i)) return false;
                }
                return GiftCount > 0;
            }
        }

        /// <summary>Seconds of play until the next gift opens; negative when every gift of the day is open.</summary>
        public float SecondsToNextGift
        {
            get
            {
                SyncWithSave();
                return float.IsPositiveInfinity(nextGiftSeconds) ? -1f : nextGiftSeconds - secondsToday;
            }
        }

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            SyncWithSave();
            CheckDay();
            if (saveManager != null) saveManager.Saving += WriteSeconds;
            if (presence != null) presence.PresenceChanged += HandlePresenceChanged;
        }

        public void Dispose()
        {
            if (!initialized) return;
            initialized = false;
            if (saveManager != null) saveManager.Saving -= WriteSeconds;
            if (presence != null) presence.PresenceChanged -= HandlePresenceChanged;
        }

        public void Tick()
        {
            if (presence != null && !presence.IsPresent) return;
            float dt = Time.unscaledDeltaTime;
            AddPlaytime(dt < MAX_FRAME_SECONDS ? dt : MAX_FRAME_SECONDS);

            dayCheckTimer += dt;
            if (dayCheckTimer >= DAY_CHECK_INTERVAL)
            {
                dayCheckTimer = 0f;
                CheckDay();
            }
        }

        /// <summary>Adds play time; a gift that opens writes the save and raises <see cref="Changed"/>.</summary>
        public void AddPlaytime(float seconds)
        {
            if (seconds <= 0f || Data == null) return;
            SyncWithSave();
            secondsToday += seconds;
            if (secondsToday < nextGiftSeconds) return;

            nextGiftSeconds = FindNextGiftSeconds(secondsToday);
            saveManager.Save();
            Changed?.Invoke();
        }

        /// <summary>
        /// Starts a new day when the local date moved forward: resets the time and the gifts — gifts opened and not
        /// claimed are lost, the player claims every gift. Returns true when the day changed. A date earlier than the
        /// stored one keeps the day.
        /// </summary>
        public bool CheckDay()
        {
            SaveData data = Data;
            if (data == null) return false;
            SyncWithSave();
            DateTime today = clock.LocalNow.Date;
            if (!hasDay)
            {
                SetDay(data, today);
                return false;
            }
            if (today <= day) return false;

            secondsToday = 0f;
            data.giftSecondsToday = 0f;
            data.giftsClaimedMask = 0;
            SetDay(data, today);
            nextGiftSeconds = FindNextGiftSeconds(0f);
            saveManager.Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Claims one opened gift; false when it is not open yet or already claimed.</summary>
        public bool Claim(int index)
        {
            SaveData data = Data;
            if (data == null || !IsReady(index)) return false;
            Credit(data, index);
            saveManager.Save();
            Changed?.Invoke();
            return true;
        }

        /// <summary>Claims every opened gift and returns how many.</summary>
        public int ClaimAllReady()
        {
            SaveData data = Data;
            if (data == null) return 0;
            int claimed = 0;
            for (int i = 0; i < GiftCount; i++)
            {
                if (!IsReady(i)) continue;
                Credit(data, i);
                claimed++;
            }
            if (claimed == 0) return 0;
            saveManager.Save();
            Changed?.Invoke();
            return claimed;
        }

        /// <summary>DEV: adds minutes of play at once.</summary>
        public void DevAddMinutes(float minutes) => AddPlaytime(minutes * 60f);

        /// <summary>DEV: pretends the gifts belong to yesterday, so the next check starts a new day.</summary>
        public bool DevStartNextDay()
        {
            SyncWithSave();
            if (!hasDay) return false;
            day = day.AddDays(-1);
            return CheckDay();
        }

        private void Credit(SaveData data, int index)
        {
            // The first gift of a day counts the day for the "Regular" achievement.
            if (data.giftsClaimedMask == 0) data.giftDays++;
            data.giftsClaimedMask |= 1 << index;
            PlaytimeGiftReward gift = GetGift(index);
            saveManager.AddCoins(gift.Coins(data.bestRunCoins), saveImmediately: false);
            saveManager.AddBossShards(gift.shards, saveImmediately: false);
            saveManager.AddWheelTickets(config.GiftTickets(gift), saveImmediately: false);
        }

        private void SetDay(SaveData data, DateTime today)
        {
            day = today;
            hasDay = true;
            data.giftDay = today.ToString(DAY_FORMAT, CultureInfo.InvariantCulture);
        }

        private float FindNextGiftSeconds(float after)
        {
            float next = float.PositiveInfinity;
            for (int i = 0; i < GiftCount; i++)
            {
                float s = GiftSeconds(i);
                if (s > after && s < next) next = s;
            }
            return next;
        }

        /// <summary>Picks the state up again when the save was replaced (a reload, an isolated test save).</summary>
        private void SyncWithSave()
        {
            SaveData data = Data;
            if (ReferenceEquals(data, loadedData)) return;
            loadedData = data;
            if (data == null) return;
            secondsToday = Mathf.Max(0f, data.giftSecondsToday);
            hasDay = !string.IsNullOrEmpty(data.giftDay) &&
                     DateTime.TryParseExact(data.giftDay, DAY_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
            nextGiftSeconds = FindNextGiftSeconds(secondsToday);
        }

        private void WriteSeconds(SaveData data)
        {
            if (ReferenceEquals(data, loadedData)) data.giftSecondsToday = secondsToday;
        }

        private void HandlePresenceChanged(bool present)
        {
            if (present)
            {
                CheckDay();
                return;
            }
            // Leaving: keep the play time if the page closes now (a save that already ran has written it).
            SaveData data = Data;
            if (data != null && ReferenceEquals(data, loadedData) && Mathf.Abs(data.giftSecondsToday - secondsToday) > 0.01f)
                saveManager.Save();
        }
    }
}
