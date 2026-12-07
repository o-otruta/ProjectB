using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Main menu portal hub (Sprint 21.4): lightweight hub widgets over a live/static attract background,
    /// full-screen dimmed overlay sub-pages with top-left Back/Esc, popups without pausing background fight,
    /// and keyboard/gamepad shortcuts (Enter/Space PLAY, Esc back/close, Tab focus cycle, Left/Right/A/D hero switch).
    /// </summary>
    public class MainMenuUI : MonoBehaviour
    {
        public const int TAB_UPGRADES = 0;
        public const int TAB_CONSTELLATIONS = 1;
        public const int TAB_PLAY = 2;
        public const int TAB_ABILITIES = 3;
        public const int TAB_ACHIEVEMENTS = 4;

        [Header("Hub Containers & Backdrop")]
        [SerializeField] private GameObject hubRoot;
        [SerializeField] private GameObject overlayDimBackdrop;
        [SerializeField] private GameObject playScreenPanel;
        [SerializeField] private MenuAttractHost attractHost;

        [Header("Hub Navigation Buttons")]
        [SerializeField] private Button playButton;
        [SerializeField] private Button upgradesButton;
        [SerializeField] private Button constellationButton;
        [SerializeField] private Button abilitiesButton;
        [SerializeField] private Button achievementsButton;
        [SerializeField] private Button dailyBonusButton;
        [SerializeField] private Button settingsButton;

        [Header("Currency & Badges")]
        [SerializeField] private TextMeshProUGUI coinsText;
        [SerializeField] private CurrencyLabel coinsLabel;
        [SerializeField] private CurrencyLabel shardsLabel;
        [SerializeField] private GameObject upgradesCanBuyPill;
        [SerializeField] private BadgeUI constellationShardBadge;
        [SerializeField] private BadgeUI achievementsDotBadge;
        [SerializeField] private GameObject achievementsBadge;
        [SerializeField] private BadgeUI dailyBonusBadge;
        [SerializeField] private GameObject bonusBadge;

        [Header("Overlay Screens & Popups")]
        [SerializeField] private MetaUpgradeUI metaUpgradeUI;
        [SerializeField] private ConstellationTreeUI constellationTreeUI;
        [SerializeField] private AbilitiesScreenUI abilitiesScreenUI;
        [SerializeField] private AchievementScreenUI achievementScreenUI;
        [SerializeField] private DailyBonusScreenUI dailyBonusScreenUI;
        [SerializeField] private SettingsPopupUI settingsPopupUI;

        [Header("Overlay Back Buttons")]
        [SerializeField] private Button upgradesBackButton;
        [SerializeField] private Button constellationBackButton;
        [SerializeField] private Button abilitiesBackButton;
        [SerializeField] private Button achievementsBackButton;

        [Header("FTUE Pointer")]
        [SerializeField] private GameObject ftueUpgradesGlow;
        [SerializeField] private GameObject ftueUpgradesHintRoot;
        [SerializeField] private TMP_Text ftueUpgradesHintText;

        private SaveManager saveManager;
        private DailyBonusManager bonusManager;
        private AchievementManager achievementManager;
        private AudioManager audioManager;
        private MetaUpgradeManager metaUpgradeManager;
        private LocalizationService localization;
        private GameInputService gameInput;
        private InputModeService inputModeService;
        private TalentTreeManager talentTreeManager;
        private HeroSelectionUI heroSelectionUI;

        private Action<InputMode> cachedInputModeHandler;
        private Action cachedSettingsClosedHandler;
        private int selectedTab = TAB_PLAY;
        private FtueSpotlight ftueSpotlight;
        private MenuFtueStep ftueStep;
        private readonly Button[] tabOrderBuffer = new Button[10];

        public int SelectedTab => selectedTab;
        public MenuFtueStep FtueStep => ftueStep;
        public FtueSpotlight FtueSpotlight => ftueSpotlight;
        public Button PlayButton => playButton;
        public Button UpgradesButton => upgradesButton;
        public Button ConstellationButton => constellationButton;
        public Button AbilitiesButton => abilitiesButton;
        public Button AchievementsButton => achievementsButton;
        public Button DailyBonusButton => dailyBonusButton;
        public Button SettingsButton => settingsButton;
        public bool IsHubVisible => hubRoot == null ? selectedTab == TAB_PLAY : hubRoot.activeSelf;

        [Inject]
        public void Construct(
            SaveManager saveManager,
            DailyBonusManager bonusManager,
            AchievementManager achievementManager = null,
            AudioManager audioManager = null,
            MetaUpgradeManager metaUpgradeManager = null,
            LocalizationService localization = null,
            GameInputService gameInput = null,
            InputModeService inputModeService = null,
            TalentTreeManager talentTreeManager = null)
        {
            UnsubscribeInputMode();
            if (this.talentTreeManager != null)
            {
                this.talentTreeManager.OnTreeChanged -= UpdateBadges;
            }

            this.saveManager = saveManager;
            this.bonusManager = bonusManager;
            this.achievementManager = achievementManager;
            this.audioManager = audioManager;
            this.metaUpgradeManager = metaUpgradeManager;
            this.localization = localization;
            this.gameInput = gameInput;
            this.inputModeService = inputModeService;
            this.talentTreeManager = talentTreeManager;

            if (this.saveManager != null)
            {
                this.saveManager.OnDataChanged -= UpdateCoinsDisplay;
                this.saveManager.OnDataChanged += UpdateCoinsDisplay;
                UpdateCoinsDisplay();
            }

            if (this.bonusManager != null)
            {
                this.bonusManager.OnBonusStateChanged -= UpdateBadges;
                this.bonusManager.OnBonusStateChanged += UpdateBadges;
            }

            if (this.achievementManager != null)
            {
                this.achievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
                this.achievementManager.OnAchievementUnlocked += HandleAchievementUnlocked;
            }

            if (this.metaUpgradeManager != null)
            {
                this.metaUpgradeManager.OnUpgradePurchased -= HandleMetaUpgradePurchased;
                this.metaUpgradeManager.OnUpgradePurchased += HandleMetaUpgradePurchased;
            }

            if (this.talentTreeManager != null)
            {
                this.talentTreeManager.OnTreeChanged += UpdateBadges;
            }

            if (this.localization != null)
            {
                this.localization.LanguageChanged -= RefreshFtueGuide;
                this.localization.LanguageChanged += RefreshFtueGuide;
            }

            SubscribeInputMode();
            UpdateBadges();
        }

        private void Awake()
        {
            ResolveHeroSelection();
            if (attractHost == null) attractHost = GetComponentInParent<MenuAttractHost>() ?? FindAnyObjectByType<MenuAttractHost>();

            WireButtons();

            cachedSettingsClosedHandler ??= HandlePopupClosed;
            if (settingsPopupUI != null) settingsPopupUI.OnClosed += cachedSettingsClosedHandler;
            if (dailyBonusScreenUI != null) dailyBonusScreenUI.OnClosed += cachedSettingsClosedHandler;
        }

        private void HandlePopupClosed()
        {
            RefreshFtueGuide();
            FocusCurrentTab();
        }

        private void Start()
        {
            UpdateBadges();
            audioManager?.PlayMusic(MusicType.Menu);

            if (BeginFtueMenuFlow())
            {
                OpenUpgradesTab(playSound: false);
                return;
            }

            OpenPlayTab(playSound: false);
        }

        private void LateUpdate()
        {
            ftueSpotlight?.LateTick();
        }

        private void Update()
        {
            if (gameInput != null && gameInput.WasCancelPressedThisFrame())
            {
                HandleCancelInput();
                return;
            }

            if (IsPopupOpen()) return;

            if (selectedTab == TAB_PLAY)
            {
                HandleHubShortcuts();
            }
        }

        private void OnDestroy()
        {
            UnwireButtons();
            UnsubscribeInputMode();

            if (settingsPopupUI != null && cachedSettingsClosedHandler != null) settingsPopupUI.OnClosed -= cachedSettingsClosedHandler;
            if (dailyBonusScreenUI != null && cachedSettingsClosedHandler != null) dailyBonusScreenUI.OnClosed -= cachedSettingsClosedHandler;
            if (saveManager != null) saveManager.OnDataChanged -= UpdateCoinsDisplay;
            if (bonusManager != null) bonusManager.OnBonusStateChanged -= UpdateBadges;
            if (achievementManager != null) achievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
            if (metaUpgradeManager != null) metaUpgradeManager.OnUpgradePurchased -= HandleMetaUpgradePurchased;
            if (talentTreeManager != null) talentTreeManager.OnTreeChanged -= UpdateBadges;
            if (localization != null) localization.LanguageChanged -= RefreshFtueGuide;
        }

        private void WireButtons()
        {
            if (playButton != null) playButton.onClick.AddListener(StartGame);
            if (upgradesButton != null) upgradesButton.onClick.AddListener(OnUpgradesClicked);
            if (constellationButton != null) constellationButton.onClick.AddListener(OnConstellationClicked);
            if (abilitiesButton != null) abilitiesButton.onClick.AddListener(OnAbilitiesClicked);
            if (achievementsButton != null) achievementsButton.onClick.AddListener(OnAchievementsClicked);
            if (dailyBonusButton != null) dailyBonusButton.onClick.AddListener(OnBonusClicked);
            if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
            if (upgradesBackButton != null) upgradesBackButton.onClick.AddListener(OnPlayClicked);
            if (constellationBackButton != null) constellationBackButton.onClick.AddListener(OnPlayClicked);
            if (abilitiesBackButton != null) abilitiesBackButton.onClick.AddListener(OnPlayClicked);
            if (achievementsBackButton != null) achievementsBackButton.onClick.AddListener(OnPlayClicked);
        }

        private void UnwireButtons()
        {
            if (playButton != null) playButton.onClick.RemoveListener(StartGame);
            if (upgradesButton != null) upgradesButton.onClick.RemoveListener(OnUpgradesClicked);
            if (constellationButton != null) constellationButton.onClick.RemoveListener(OnConstellationClicked);
            if (abilitiesButton != null) abilitiesButton.onClick.RemoveListener(OnAbilitiesClicked);
            if (achievementsButton != null) achievementsButton.onClick.RemoveListener(OnAchievementsClicked);
            if (dailyBonusButton != null) dailyBonusButton.onClick.RemoveListener(OnBonusClicked);
            if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (upgradesBackButton != null) upgradesBackButton.onClick.RemoveListener(OnPlayClicked);
            if (constellationBackButton != null) constellationBackButton.onClick.RemoveListener(OnPlayClicked);
            if (abilitiesBackButton != null) abilitiesBackButton.onClick.RemoveListener(OnPlayClicked);
            if (achievementsBackButton != null) achievementsBackButton.onClick.RemoveListener(OnPlayClicked);
        }

        private bool IsPopupOpen()
        {
            return (settingsPopupUI != null && settingsPopupUI.IsOpen) ||
                   (dailyBonusScreenUI != null && dailyBonusScreenUI.IsOpen);
        }

        private void HandleHubShortcuts()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)
            {
                ResolveHeroSelection();
                heroSelectionUI?.SelectPrevious();
                return;
            }

            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)
            {
                ResolveHeroSelection();
                heroSelectionUI?.SelectNext();
                return;
            }

            if (kb.tabKey.wasPressedThisFrame)
            {
                bool reverse = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                CycleHubFocus(reverse);
                return;
            }

            if (kb.spaceKey.wasPressedThisFrame)
            {
                StartGame();
                return;
            }

            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                GameObject current = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                if (current == null || (playButton != null && current == playButton.gameObject))
                {
                    StartGame();
                }
            }
        }

        private void CycleHubFocus(bool reverse)
        {
            ResolveHeroSelection();
            int count = 0;
            void Add(Button b)
            {
                if (b != null && b.gameObject.activeInHierarchy && b.interactable && count < tabOrderBuffer.Length)
                {
                    tabOrderBuffer[count++] = b;
                }
            }

            Add(playButton);
            Add(upgradesButton);
            Add(constellationButton);
            Add(abilitiesButton);
            Add(achievementsButton);
            Add(dailyBonusButton);
            Add(settingsButton);
            if (heroSelectionUI != null)
            {
                Add(heroSelectionUI.PrevHeroButton);
                Add(heroSelectionUI.NextHeroButton);
            }

            if (count == 0) return;

            GameObject current = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            int idx = -1;
            for (int i = 0; i < count; i++)
            {
                if (tabOrderBuffer[i].gameObject == current)
                {
                    idx = i;
                    break;
                }
            }

            int nextIdx = idx < 0 ? 0 : (reverse ? (idx - 1 + count) % count : (idx + 1) % count);
            EventSystem.current?.SetSelectedGameObject(tabOrderBuffer[nextIdx].gameObject);
        }

        public bool BeginFtueMenuFlow()
        {
            if (!MenuFtueFlow.IsFlowPending(saveManager) || saveManager.HasAnyMetaUpgrade()) return false;

            if (metaUpgradeManager != null)
            {
                int cheapest = metaUpgradeManager.GetCheapestAvailableUpgradeCost();
                if (cheapest > 0) saveManager.GrantFtueStarterCoins(cheapest, saveImmediately: true);
            }

            return MenuFtueFlow.ShouldBuyUpgrade(saveManager, metaUpgradeManager != null && metaUpgradeManager.CanAffordAnyUpgrade());
        }

        public void HandleCancelInput()
        {
            if (settingsPopupUI != null && settingsPopupUI.IsOpen)
            {
                settingsPopupUI.Hide();
                return;
            }

            if (dailyBonusScreenUI != null && dailyBonusScreenUI.IsOpen)
            {
                dailyBonusScreenUI.Hide();
                return;
            }

            if (achievementScreenUI != null && achievementScreenUI.IsRewardPopupOpen)
            {
                achievementScreenUI.HideRewardPopup();
                FocusCurrentTab();
                return;
            }

            if (constellationTreeUI != null && constellationTreeUI.IsOpen && constellationTreeUI.IsDetailOpen)
            {
                constellationTreeUI.CloseDetail();
                return;
            }

            if (selectedTab != TAB_PLAY)
            {
                OpenPlayTab(playSound: true);
            }
        }

        private void HandleAchievementUnlocked(AchievementData _) => UpdateBadges();
        private void HandleMetaUpgradePurchased(string _) => UpdateBadges();

        private void UpdateCoinsDisplay()
        {
            if (saveManager == null || saveManager.Data == null) return;

            if (coinsLabel != null) coinsLabel.SetValue(saveManager.Data.coins, animate: true);
            else if (coinsText != null) coinsText.text = saveManager.Data.coins.ToString();

            if (shardsLabel != null) shardsLabel.SetValue(saveManager.Data.bossShards, animate: true);

            UpdateBadges();
        }

        private void UpdateBadges()
        {
            int newAchievements = achievementManager != null ? achievementManager.unlockedThisRun.Count : 0;
            int affordableStars = talentTreeManager != null ? talentTreeManager.GetAffordableWithShardsCount() : 0;
            bool bonusAvailable = bonusManager != null && bonusManager.IsRewardAvailable();
            bool canBuyUpgrade = metaUpgradeManager != null && metaUpgradeManager.CanAffordAnyUpgrade();

            RefreshFtueGuide();

            if (upgradesCanBuyPill != null) upgradesCanBuyPill.SetActive(canBuyUpgrade);
            if (constellationShardBadge != null) constellationShardBadge.SetCount(affordableStars);
            if (achievementsDotBadge != null) achievementsDotBadge.SetDot(newAchievements > 0);
            if (achievementsBadge != null) achievementsBadge.SetActive(newAchievements > 0);
            if (dailyBonusBadge != null) dailyBonusBadge.SetDot(bonusAvailable);
            if (dailyBonusBadge == null && bonusBadge != null) bonusBadge.SetActive(bonusAvailable);
        }

        /// <summary>Re-evaluates onboarding step and moves highlight + bubble onto a visible target.</summary>
        public void RefreshFtueGuide()
        {
            ftueSpotlight ??= new FtueSpotlight(ftueUpgradesGlow, ftueUpgradesHintRoot, ftueUpgradesHintText);
            if (IsPopupOpen())
            {
                ftueSpotlight.Hide();
                return;
            }

            bool canAfford = metaUpgradeManager != null && metaUpgradeManager.CanAffordAnyUpgrade();
            ftueStep = MenuFtueFlow.Evaluate(saveManager, selectedTab, canAfford);

            switch (ftueStep)
            {
                case MenuFtueStep.OpenUpgrades:
                    ShowFtueOnTarget(upgradesButton != null ? upgradesButton.transform as RectTransform : null,
                        FtueText(LocalizationService.KEY_FTUE_UPGRADES_HINT, "Upgrade your hero!"));
                    break;
                case MenuFtueStep.BuyUpgrade:
                    Button buy = metaUpgradeUI != null ? metaUpgradeUI.GetCheapestAffordableBuyButton() : null;
                    ShowFtueOnTarget(buy != null ? buy.transform as RectTransform : null,
                        FtueText(LocalizationService.KEY_FTUE_UPGRADE_BUY_HINT, "Buy your first upgrade"));
                    break;
                case MenuFtueStep.OpenConstellations:
                    ShowFtueOnTarget(constellationButton != null ? constellationButton.transform as RectTransform : null,
                        FtueText(LocalizationService.KEY_FTUE_CONSTELLATIONS_HINT, "Spend Boss Shards on Constellation stars"));
                    break;
                case MenuFtueStep.OpenPlayTab:
                    Button back = GetActiveOverlayBackButton();
                    ShowFtueOnTarget(back != null ? back.transform as RectTransform : null,
                        FtueText("ui.ftue.menu.return_hub", FtueText(LocalizationService.KEY_FTUE_PLAY_TAB_HINT, "Return to menu")));
                    break;
                case MenuFtueStep.PressStart:
                    ResolveHeroSelection();
                    Button start = playButton != null ? playButton : heroSelectionUI?.StartRunButton;
                    ftueSpotlight.Show(start != null ? start.transform as RectTransform : null, null);
                    break;
                default:
                    ftueSpotlight.Hide();
                    break;
            }
        }

        private void ShowFtueOnTarget(RectTransform target, string text)
        {
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                ftueSpotlight.Hide();
                return;
            }
            ftueSpotlight.Show(target, text);
        }

        private Button GetActiveOverlayBackButton()
        {
            return selectedTab switch
            {
                TAB_UPGRADES => upgradesBackButton,
                TAB_CONSTELLATIONS => constellationBackButton,
                TAB_ABILITIES => abilitiesBackButton,
                TAB_ACHIEVEMENTS => achievementsBackButton,
                _ => null
            };
        }

        private string FtueText(string key, string fallback)
        {
            return localization != null ? localization.Get(key, fallback) : fallback;
        }

        private void CloseAllPanels(bool showOverlayBackdrop)
        {
            if (achievementScreenUI != null) achievementScreenUI.Hide();
            if (abilitiesScreenUI != null) abilitiesScreenUI.Hide();
            if (metaUpgradeUI != null) metaUpgradeUI.Hide();
            if (dailyBonusScreenUI != null && dailyBonusScreenUI.IsOpen) dailyBonusScreenUI.Hide();
            if (settingsPopupUI != null && settingsPopupUI.IsOpen) settingsPopupUI.Hide();
            if (constellationTreeUI != null) constellationTreeUI.Hide();
            if (playScreenPanel != null) playScreenPanel.SetActive(!showOverlayBackdrop);
            if (hubRoot != null) hubRoot.SetActive(!showOverlayBackdrop);
            if (overlayDimBackdrop != null) overlayDimBackdrop.SetActive(showOverlayBackdrop);
        }

        public void StartGame()
        {
            audioManager?.PlaySfx(SfxType.UiConfirm, randomizePitch: false);
            DevLog.Log("[MainMenuUI] Start Game clicked!");
            if (MenuFtueFlow.IsFlowPending(saveManager))
            {
                saveManager.MarkFtueMenuFlowCompleted(saveImmediately: true);
            }
            attractHost?.PrepareForRunTransition();
            SceneManager.LoadScene(BootRouter.GAMEPLAY_SCENE, LoadSceneMode.Single);
        }

        public void OnPlayClicked() => OpenPlayTab(playSound: true);

        private void OpenPlayTab(bool playSound)
        {
            if (playSound) audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseAllPanels(showOverlayBackdrop: false);
            SelectTab(TAB_PLAY);
            FocusCurrentTab();
        }

        public void OnUpgradesClicked() => OpenUpgradesTab(playSound: true);

        private void OpenUpgradesTab(bool playSound)
        {
            if (playSound) audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseAllPanels(showOverlayBackdrop: true);
            SelectTab(TAB_UPGRADES);
            if (metaUpgradeUI != null) metaUpgradeUI.Show();
            else Debug.LogWarning("[MainMenuUI] MetaUpgradeUI reference is missing!");
            RefreshFtueGuide();
            FocusCurrentTab();
        }

        public void OnConstellationClicked() => OpenConstellationTab(playSound: true);

        private void OpenConstellationTab(bool playSound)
        {
            if (playSound) audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            if (MenuFtueFlow.IsConstellationsHintPending(saveManager))
            {
                saveManager.MarkFtueConstellationsHintDismissed(saveImmediately: true);
            }
            CloseAllPanels(showOverlayBackdrop: false);
            if (hubRoot != null) hubRoot.SetActive(false);
            if (playScreenPanel != null) playScreenPanel.SetActive(false);
            SelectTab(TAB_CONSTELLATIONS);
            if (constellationTreeUI != null)
            {
                constellationTreeUI.SetMainMenu(this);
                constellationTreeUI.Show();
            }
            else Debug.LogWarning("[MainMenuUI] ConstellationTreeUI reference is missing!");
            RefreshFtueGuide();
            FocusCurrentTab();
        }

        public void OpenConstellationNode(string nodeId)
        {
            OpenConstellationTab(playSound: false);
            if (constellationTreeUI != null && !string.IsNullOrEmpty(nodeId))
            {
                constellationTreeUI.FocusNode(nodeId, playSound: false);
            }
        }

        public void OnAbilitiesClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseAllPanels(showOverlayBackdrop: true);
            SelectTab(TAB_ABILITIES);
            if (abilitiesScreenUI != null) abilitiesScreenUI.Show();
            else Debug.LogWarning("[MainMenuUI] AbilitiesScreenUI reference is missing!");
            RefreshFtueGuide();
            FocusCurrentTab();
        }

        public void OnAchievementsClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseAllPanels(showOverlayBackdrop: true);
            SelectTab(TAB_ACHIEVEMENTS);
            achievementManager?.ClearRunUnlocks();
            UpdateBadges();
            if (achievementScreenUI != null) achievementScreenUI.Show();
            RefreshFtueGuide();
            FocusCurrentTab();
        }

        public void OpenAchievement(string achievementId)
        {
            OnAchievementsClicked();
            if (achievementScreenUI != null && !string.IsNullOrEmpty(achievementId))
            {
                achievementScreenUI.FocusAchievement(achievementId);
            }
        }

        public void OnBonusClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            if (dailyBonusScreenUI != null) dailyBonusScreenUI.Show();
            else Debug.LogWarning("[MainMenuUI] DailyBonusScreenUI reference is missing!");
            RefreshFtueGuide();
        }

        public void OnSettingsClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            if (settingsPopupUI != null) settingsPopupUI.Show();
            else Debug.LogWarning("[MainMenuUI] SettingsPopupUI reference is missing!");
            RefreshFtueGuide();
        }

        private void SelectTab(int index)
        {
            selectedTab = index;
            RefreshFtueGuide();
        }

        private void SubscribeInputMode()
        {
            if (inputModeService == null) return;
            cachedInputModeHandler ??= HandleInputModeChanged;
            inputModeService.InputModeChanged -= cachedInputModeHandler;
            inputModeService.InputModeChanged += cachedInputModeHandler;
        }

        private void UnsubscribeInputMode()
        {
            if (inputModeService != null && cachedInputModeHandler != null)
            {
                inputModeService.InputModeChanged -= cachedInputModeHandler;
            }
        }

        private void HandleInputModeChanged(InputMode mode)
        {
            if (mode == InputMode.Touch)
            {
                UiFocusHelper.ClearSelection();
            }
            else if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
            {
                FocusCurrentTab();
            }
        }

        public void FocusCurrentTab()
        {
            if (IsPopupOpen()) return;

            Selectable target = null;
            switch (selectedTab)
            {
                case TAB_PLAY:
                    if (inputModeService == null || inputModeService.Mode != InputMode.Gamepad)
                    {
                        UiFocusHelper.ClearSelection();
                        return;
                    }
                    ResolveHeroSelection();
                    target = playButton != null && playButton.gameObject.activeInHierarchy && playButton.interactable
                        ? playButton
                        : (heroSelectionUI != null ? heroSelectionUI.GetFirstSelectable() : null);
                    break;
                case TAB_UPGRADES:
                    target = metaUpgradeUI != null ? metaUpgradeUI.GetFirstSelectable() : upgradesBackButton;
                    break;
                case TAB_CONSTELLATIONS:
                    target = constellationTreeUI != null ? constellationTreeUI.GetFirstSelectable() : constellationBackButton;
                    break;
                case TAB_ABILITIES:
                    target = abilitiesScreenUI != null ? abilitiesScreenUI.GetFirstSelectable() : abilitiesBackButton;
                    break;
                case TAB_ACHIEVEMENTS:
                    target = achievementScreenUI != null ? achievementScreenUI.GetFirstSelectable() : achievementsBackButton;
                    break;
            }

            UiFocusHelper.SetFirstSelected(target, inputModeService);
        }

        private void ResolveHeroSelection()
        {
            if (heroSelectionUI != null) return;
            if (hubRoot != null) heroSelectionUI = hubRoot.GetComponentInChildren<HeroSelectionUI>(true);
            if (heroSelectionUI == null && playScreenPanel != null) heroSelectionUI = playScreenPanel.GetComponentInChildren<HeroSelectionUI>(true);
            if (heroSelectionUI == null) heroSelectionUI = GetComponentInChildren<HeroSelectionUI>(true);
        }
    }
}
