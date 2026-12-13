using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Ads;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7a: "While you were away" — how long the player was gone, the coins that piled up and the hourly rate.
    /// Opens by itself on the hub when income is waiting (never in a run, over another window or during the menu
    /// onboarding); a run that the player came back to waits for the hub. Claim — or any other way of closing the
    /// window — credits the coins: the pile never burns. The ×2 button for a rewarded ad shows only when ads exist.
    /// </summary>
    public sealed class OfflineIncomePopupUI : MenuPopupUI
    {
        private const float OPEN_CHECK_INTERVAL = 0.25f;

        [Header("Content")]
        [SerializeField] private TMP_Text awayText;
        [SerializeField] private TMP_Text amountText;
        [SerializeField] private TMP_Text rateText;
        [SerializeField] private Button claimButton;
        [SerializeField] private Button claimDoubleButton;

        private OfflineIncomeService income;
        private SaveManager saveManager;
        private MainMenuUI mainMenu;
        private AdManager adManager;
        private InputModeService inputModeService;
        private float nextOpenCheck;
        private bool contentWired;

        protected override InputModeService FocusInputMode => inputModeService;

        [Inject]
        public void Construct(OfflineIncomeService income, SaveManager saveManager, MainMenuUI mainMenu = null,
            AdManager adManager = null, InputModeService inputModeService = null)
        {
            this.income = income;
            this.saveManager = saveManager;
            this.mainMenu = mainMenu;
            this.adManager = adManager;
            this.inputModeService = inputModeService;
        }

        protected override void Awake()
        {
            base.Awake();
            WireContent();
        }

        private void WireContent()
        {
            if (contentWired) return;
            contentWired = true;
            if (claimButton != null) claimButton.onClick.AddListener(OnClaimClicked);
            if (claimDoubleButton != null) claimDoubleButton.onClick.AddListener(OnClaimDoubleClicked);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (!contentWired) return;
            if (claimButton != null) claimButton.onClick.RemoveListener(OnClaimClicked);
            if (claimDoubleButton != null) claimDoubleButton.onClick.RemoveListener(OnClaimDoubleClicked);
        }

        private void Update()
        {
            if (IsOpen || income == null || Time.unscaledTime < nextOpenCheck) return;
            nextOpenCheck = Time.unscaledTime + OPEN_CHECK_INTERVAL;
            if (ShouldOpen()) Show();
        }

        /// <summary>Income is waiting and the player is on the hub with nothing else open.</summary>
        public bool ShouldOpen()
        {
            if (income == null || !income.HasPending) return false;
            if (MenuFtueFlow.IsFlowPending(saveManager)) return false;
            if (mainMenu == null) return true;
            return mainMenu.IsHubVisible && mainMenu.SelectedTab == MainMenuUI.TAB_PLAY && !mainMenu.IsAnyPopupOpen;
        }

        protected override void OnShown()
        {
            WireContent();
            Refresh();
        }

        protected override void OnHiding()
        {
            // Closing credits the pile too: it must never burn.
            if (income != null && income.HasPending)
            {
                income.Claim();
                UiAudio.Play(SfxType.CoinPickup);
            }
        }

        public override Selectable GetFirstSelectable()
        {
            if (claimButton != null && claimButton.gameObject.activeInHierarchy && claimButton.interactable) return claimButton;
            return base.GetFirstSelectable();
        }

        private void Refresh()
        {
            if (income == null) return;

            if (awayText != null)
            {
                awayText.text = income.PendingIsCapped
                    ? Loc.Format("ui.offline.away_max", FormatHours(income.CapHours))
                    : Loc.Format("ui.offline.away", FormatDuration(income.PendingAwaySeconds));
            }
            if (amountText != null) amountText.text = "<sprite name=\"coin\"> +" + income.PendingCoins.ToString(CultureInfo.InvariantCulture);
            if (rateText != null)
            {
                rateText.text = Loc.Format("ui.offline.rate",
                    income.CoinsPerHour.ToString(CultureInfo.InvariantCulture), FormatNumber(income.CapHours));
            }

            bool showDouble = adManager != null && adManager.IsAdsAvailable;
            if (claimDoubleButton != null)
            {
                claimDoubleButton.gameObject.SetActive(showDouble);
                if (showDouble) claimDoubleButton.interactable = adManager.CanShowRewarded();
            }
        }

        private void OnClaimClicked()
        {
            Hide();
        }

        private void OnClaimDoubleClicked()
        {
            if (adManager == null || income == null) return;
            adManager.ShowRewarded(AdPlacement.OfflineIncomeDouble, () =>
            {
                if (income.Claim(multiplier: 2) > 0) UiAudio.Play(SfxType.CoinPickup);
                Hide();
            });
        }

        /// <summary>"1 h 25 min", "2 h", "7 min".</summary>
        public static string FormatDuration(long seconds)
        {
            long minutes = System.Math.Max(0L, seconds) / 60;
            long hours = minutes / 60;
            minutes %= 60;
            if (hours > 0 && minutes > 0) return Loc.Format("ui.offline.hours_minutes", hours, minutes);
            if (hours > 0) return Loc.Format("ui.offline.hours", hours);
            return Loc.Format("ui.offline.minutes", minutes);
        }

        private static string FormatHours(float hours) => Loc.Format("ui.offline.hours", FormatNumber(hours));

        private static string FormatNumber(float value) => ConstellationTreeUI.FormatNumber(value);
    }
}
