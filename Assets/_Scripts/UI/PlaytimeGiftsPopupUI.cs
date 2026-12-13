using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7b: "Playtime gifts" — eight tiles (2 … 60 minutes in the game today), the time played today and when the
    /// next gift opens. An opened tile is claimed by pressing it; "Claim" (the window's one Primary button) takes every
    /// opened gift at once. Opens from the gift icon of the hub.
    /// </summary>
    public sealed class PlaytimeGiftsPopupUI : MenuPopupUI
    {
        private const float REFRESH_INTERVAL = 0.25f;

        [Header("Content")]
        [SerializeField] private PlaytimeGiftTileUI[] tiles;
        [SerializeField] private TMP_Text todayText;
        [SerializeField] private Button claimButton;

        private readonly StringBuilder rewardBuilder = new StringBuilder(64);
        private PlaytimeGiftService gifts;
        private InputModeService inputModeService;
        private float nextRefresh;
        private int shownTodaySeconds = -1;
        private int shownNextSeconds = int.MinValue;
        private bool contentWired;

        protected override InputModeService FocusInputMode => inputModeService;

        [Inject]
        public void Construct(PlaytimeGiftService gifts, InputModeService inputModeService = null)
        {
            if (this.gifts != null) this.gifts.Changed -= HandleGiftsChanged;
            this.gifts = gifts;
            this.inputModeService = inputModeService;
            if (gifts != null && IsOpen) gifts.Changed += HandleGiftsChanged;
        }

        protected override void Awake()
        {
            base.Awake();
            WireContent();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (gifts != null) gifts.Changed -= HandleGiftsChanged;
            if (!contentWired) return;
            if (claimButton != null) claimButton.onClick.RemoveListener(OnClaimClicked);
            if (tiles == null) return;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] != null) tiles[i].Clicked -= OnTileClicked;
            }
        }

        private void WireContent()
        {
            if (contentWired) return;
            contentWired = true;
            if (claimButton != null) claimButton.onClick.AddListener(OnClaimClicked);
            if (tiles == null) return;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] != null) tiles[i].Clicked += OnTileClicked;
            }
        }

        private void Update()
        {
            if (!IsOpen || gifts == null || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + REFRESH_INTERVAL;
            Refresh();
        }

        protected override void OnShown()
        {
            WireContent();
            if (gifts != null)
            {
                gifts.Changed -= HandleGiftsChanged;
                gifts.Changed += HandleGiftsChanged;
            }
            Bind();
            Refresh();
        }

        protected override void OnHiding()
        {
            if (gifts != null) gifts.Changed -= HandleGiftsChanged;
        }

        public override Selectable GetFirstSelectable()
        {
            if (claimButton != null && claimButton.gameObject.activeInHierarchy && claimButton.interactable) return claimButton;
            return base.GetFirstSelectable();
        }

        /// <summary>Claims the gift of tile <paramref name="index"/> (a press on an opened tile).</summary>
        public bool ClaimTile(int index)
        {
            if (gifts == null || !gifts.Claim(index)) return false;
            UiAudio.Play(SfxType.CoinPickup);
            return true;
        }

        private void OnTileClicked(int index) => ClaimTile(index);

        private void OnClaimClicked()
        {
            if (gifts == null || gifts.ClaimAllReady() == 0) return;
            UiAudio.Play(SfxType.CoinPickup);
            Selectable next = GetFirstSelectable();
            UiFocusHelper.SetFirstSelected(next, FocusInputMode);
        }

        private void HandleGiftsChanged()
        {
            // A new day or a new best run changes the rewards; claims change the states.
            Bind();
            Refresh();
        }

        /// <summary>Writes the minutes and rewards of every tile.</summary>
        private void Bind()
        {
            if (gifts == null || tiles == null) return;
            for (int i = 0; i < tiles.Length; i++)
            {
                PlaytimeGiftTileUI tile = tiles[i];
                if (tile == null) continue;
                bool exists = i < gifts.GiftCount;
                if (tile.gameObject.activeSelf != exists) tile.gameObject.SetActive(exists);
                if (!exists) continue;
                PlaytimeGiftReward gift = gifts.GetGift(i);
                string minutes = Loc.Format("ui.time.minutes", FormatNumber(gift.minutes));
                tile.Bind(i, minutes, BuildRewardLine(gift, gifts.CoinsFor(i)));
            }
            shownTodaySeconds = -1;
        }

        private void Refresh()
        {
            if (gifts == null) return;
            float seconds = gifts.SecondsToday;
            if (tiles != null)
            {
                for (int i = 0; i < tiles.Length && i < gifts.GiftCount; i++)
                {
                    if (tiles[i] == null) continue;
                    float need = gifts.GiftSeconds(i);
                    tiles[i].SetState(need > 0f ? seconds / need : 1f, gifts.IsReady(i), gifts.IsClaimed(i));
                }
            }
            if (claimButton != null) claimButton.interactable = gifts.ReadyCount > 0;
            RefreshToday(seconds);
        }

        private void RefreshToday(float seconds)
        {
            if (todayText == null) return;
            int today = Mathf.FloorToInt(seconds);
            float toNext = gifts.SecondsToNextGift;
            int next = toNext < 0f ? -1 : Mathf.CeilToInt(toNext);
            if (today == shownTodaySeconds && next == shownNextSeconds) return;
            shownTodaySeconds = today;
            shownNextSeconds = next;
            todayText.text = next < 0
                ? Loc.Format("ui.gifts.today_done", FormatClock(today))
                : Loc.Format("ui.gifts.today_next", FormatClock(today), FormatClock(next));
        }

        private string BuildRewardLine(PlaytimeGiftReward gift, int coins)
        {
            rewardBuilder.Clear();
            if (coins > 0) Append("coin", coins);
            if (gift.shards > 0) Append("shard", gift.shards);
            if (gift.tickets > 0) Append("ticket", gift.tickets);
            return rewardBuilder.ToString();
        }

        private void Append(string sprite, int amount)
        {
            if (rewardBuilder.Length > 0) rewardBuilder.Append("  ");
            rewardBuilder.Append("<sprite name=\"").Append(sprite).Append("\">").Append(amount.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>"0:42", "12:05", "1:02:05".</summary>
        public static string FormatClock(int seconds)
        {
            seconds = Mathf.Max(0, seconds);
            int hours = seconds / 3600;
            int minutes = seconds / 60 % 60;
            int secs = seconds % 60;
            return hours > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", hours, minutes, secs)
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", minutes, secs);
        }

        private static string FormatNumber(float value) => ConstellationTreeUI.FormatNumber(value);
    }
}
