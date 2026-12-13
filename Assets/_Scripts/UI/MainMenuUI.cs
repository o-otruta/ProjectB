using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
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
        // Sprint 21.6: Upgrades merged into the Constellation — one meta screen.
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
        [SerializeField] private Button constellationButton;
        [SerializeField] private Button abilitiesButton;
        [SerializeField] private Button achievementsButton;
        [FormerlySerializedAs("dailyBonusButton")]
        [SerializeField] private Button giftsButton;
        [SerializeField] private Button wheelButton;
        [SerializeField] private Button questsButton;
        [SerializeField] private Button settingsButton;

        [Header("Currency & Badges")]
        [SerializeField] private TextMeshProUGUI coinsText;
        [SerializeField] private CurrencyLabel coinsLabel;
        [SerializeField] private CurrencyLabel shardsLabel;
        [SerializeField] private BadgeUI constellationShardBadge;
        [SerializeField] private BadgeUI achievementsDotBadge;
        [SerializeField] private GameObject achievementsBadge;
        [FormerlySerializedAs("dailyBonusBadge")]
        [SerializeField] private BadgeUI giftsBadge;
        [SerializeField] private BadgeUI wheelBadge;
        [SerializeField] private BadgeUI questsBadge;

        [Header("Overlay Screens & Popups")]
        [SerializeField] private ConstellationTreeUI constellationTreeUI;
        [SerializeField] private AbilitiesScreenUI abilitiesScreenUI;
        [SerializeField] private AchievementScreenUI achievementScreenUI;
        [SerializeField] private SettingsPopupUI settingsPopupUI;

        [Header("Overlay Back Buttons")]
        [SerializeField] private Button constellationBackButton;
        [SerializeField] private Button abilitiesBackButton;
        [SerializeField] private Button achievementsBackButton;

        [Header("FTUE")]
        [Tooltip("The menu safe area: the onboarding dim is built here, above every page and popup.")]
        [SerializeField] private RectTransform ftueHost;

        private SaveManager saveManager;
        private PlaytimeGiftService gifts;
        private QuestService quests;
        private AchievementManager achievementManager;
        private AudioManager audioManager;
        private LocalizationService localization;
        private GameInputService gameInput;
        private InputModeService inputModeService;
        private TalentTreeManager talentTreeManager;
        private HeroSelectionUI heroSelectionUI;
        private MapSelectionUI mapSelectionUI;
        private MapSelectionService mapSelection;

        private Action<InputMode> cachedInputModeHandler;
        private Action cachedSettingsClosedHandler;
        private int selectedTab = TAB_PLAY;
        private FtueSpotlight ftueSpotlight;
        private Action cachedFtueSkippedHandler;
        private MenuFtueStep ftueStep;
        private readonly Button[] tabOrderBuffer = new Button[10];
        // 22.7: hub windows built on MenuPopupUI (offline income, gifts, wheel, quests) — found under the canvas.
        private MenuPopupUI[] menuPopups;
        private MenuPopupUI[] MenuPopups => menuPopups ??= GetComponentsInChildren<MenuPopupUI>(true);

        public int SelectedTab => selectedTab;
        public MenuFtueStep FtueStep => ftueStep;
        public FtueSpotlight FtueSpotlight => ftueSpotlight;
        public Button PlayButton => playButton;
        public Button ConstellationButton => constellationButton;
        public Button AbilitiesButton => abilitiesButton;
        public Button AchievementsButton => achievementsButton;
        public Button GiftsButton => giftsButton;
        public Button WheelButton => wheelButton;
        public Button QuestsButton => questsButton;
        public Button SettingsButton => settingsButton;
        public bool IsHubVisible => hubRoot == null ? selectedTab == TAB_PLAY : hubRoot.activeSelf;
        /// <summary>A modal window (settings, a retention window, an achievement reward) covers the hub.</summary>
        public bool IsAnyPopupOpen => IsPopupOpen() || (achievementScreenUI != null && achievementScreenUI.IsRewardPopupOpen);

        [Inject]
        public void Construct(
            SaveManager saveManager,
            PlaytimeGiftService gifts,
            AchievementManager achievementManager = null,
            AudioManager audioManager = null,
            LocalizationService localization = null,
            GameInputService gameInput = null,
            InputModeService inputModeService = null,
            TalentTreeManager talentTreeManager = null,
            MapSelectionService mapSelection = null,
            QuestService quests = null,
            RetentionConfig retention = null)
        {
            UnsubscribeInputMode();
            if (this.talentTreeManager != null)
            {
                this.talentTreeManager.OnTreeChanged -= UpdateBadges;
            }

            this.saveManager = saveManager;
            if (this.gifts != null) this.gifts.Changed -= UpdateBadges;
            this.gifts = gifts;
            if (this.quests != null) this.quests.Changed -= UpdateBadges;
            this.quests = quests;
            this.achievementManager = achievementManager;
            this.audioManager = audioManager;
            this.localization = localization;
            this.gameInput = gameInput;
            this.inputModeService = inputModeService;
            this.talentTreeManager = talentTreeManager;
            if (this.mapSelection != null) this.mapSelection.SelectionChanged -= HandleMapChanged;
            this.mapSelection = mapSelection;
            if (mapSelection != null) mapSelection.SelectionChanged += HandleMapChanged;

            if (this.saveManager != null)
            {
                this.saveManager.OnDataChanged -= UpdateCoinsDisplay;
                this.saveManager.OnDataChanged += UpdateCoinsDisplay;
                this.saveManager.OnDataChanged -= RefreshPlayAvailability;
                this.saveManager.OnDataChanged += RefreshPlayAvailability;
                UpdateCoinsDisplay();
            }

            if (this.gifts != null)
            {
                this.gifts.Changed -= UpdateBadges;
                this.gifts.Changed += UpdateBadges;
            }

            if (this.quests != null)
            {
                this.quests.Changed -= UpdateBadges;
                this.quests.Changed += UpdateBadges;
            }

            if (this.achievementManager != null)
            {
                this.achievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
                this.achievementManager.OnAchievementUnlocked += HandleAchievementUnlocked;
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

            // The lucky wheel is hidden until the third submission is accepted (author 13.12.2026); the row reflows.
            if (wheelButton != null && retention != null && wheelButton.gameObject.activeSelf != retention.luckyWheelEnabled)
                wheelButton.gameObject.SetActive(retention.luckyWheelEnabled);

            SubscribeInputMode();
            UpdateBadges();
        }

        private void Awake()
        {
            ResolveHeroSelection();
            if (hubRoot != null) mapSelectionUI = hubRoot.GetComponentInChildren<MapSelectionUI>(true);
            if (attractHost == null) attractHost = GetComponentInParent<MenuAttractHost>() ?? FindAnyObjectByType<MenuAttractHost>();

            WireButtons();

            cachedSettingsClosedHandler ??= HandlePopupClosed;
            if (settingsPopupUI != null) settingsPopupUI.OnClosed += cachedSettingsClosedHandler;
            menuPopups = GetComponentsInChildren<MenuPopupUI>(true);
            for (int i = 0; i < menuPopups.Length; i++) menuPopups[i].OnClosed += cachedSettingsClosedHandler;
        }

        private void HandlePopupClosed()
        {
            RefreshFtueGuide();
            FocusCurrentTab();
        }

        private void Start()
        {
            // After the first run the hub opens as usual and its onboarding points at the Constellation button first
            // (author, 10.12.2026: jumping straight into the map did not show where it lives). The starter coins come
            // before the badges, so the Constellation badge already counts the star they buy.
            BeginFtueMenuFlow();
            UpdateBadges();
            audioManager?.PlayMusic(MusicType.Menu);
            OpenPlayTab(playSound: false);
        }

        private void LateUpdate()
        {
            if (ftueSpotlight == null) return;
            EventSystem events = EventSystem.current;
            ftueSpotlight.LateTick(events != null ? events.currentSelectedGameObject : null);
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
            for (int i = 0; menuPopups != null && i < menuPopups.Length; i++)
            {
                if (menuPopups[i] != null && cachedSettingsClosedHandler != null) menuPopups[i].OnClosed -= cachedSettingsClosedHandler;
            }
            if (saveManager != null) saveManager.OnDataChanged -= UpdateCoinsDisplay;
            if (saveManager != null) saveManager.OnDataChanged -= RefreshPlayAvailability;
            if (mapSelection != null) mapSelection.SelectionChanged -= HandleMapChanged;
            if (heroSelectionUI != null) heroSelectionUI.AvailabilityChanged -= RefreshPlayAvailability;
            if (gifts != null) gifts.Changed -= UpdateBadges;
            if (quests != null) quests.Changed -= UpdateBadges;
            if (achievementManager != null) achievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
            if (talentTreeManager != null) talentTreeManager.OnTreeChanged -= UpdateBadges;
            if (localization != null) localization.LanguageChanged -= RefreshFtueGuide;
        }

        private void WireButtons()
        {
            if (playButton != null) playButton.onClick.AddListener(StartGame);
            if (constellationButton != null) constellationButton.onClick.AddListener(OnConstellationClicked);
            if (abilitiesButton != null) abilitiesButton.onClick.AddListener(OnAbilitiesClicked);
            if (achievementsButton != null) achievementsButton.onClick.AddListener(OnAchievementsClicked);
            if (giftsButton != null) giftsButton.onClick.AddListener(OnGiftsClicked);
            if (wheelButton != null) wheelButton.onClick.AddListener(OnWheelClicked);
            if (questsButton != null) questsButton.onClick.AddListener(OnQuestsClicked);
            if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
            if (constellationBackButton != null) constellationBackButton.onClick.AddListener(OnPlayClicked);
            if (abilitiesBackButton != null) abilitiesBackButton.onClick.AddListener(OnPlayClicked);
            if (achievementsBackButton != null) achievementsBackButton.onClick.AddListener(OnPlayClicked);
        }

        private void UnwireButtons()
        {
            if (playButton != null) playButton.onClick.RemoveListener(StartGame);
            if (constellationButton != null) constellationButton.onClick.RemoveListener(OnConstellationClicked);
            if (abilitiesButton != null) abilitiesButton.onClick.RemoveListener(OnAbilitiesClicked);
            if (achievementsButton != null) achievementsButton.onClick.RemoveListener(OnAchievementsClicked);
            if (giftsButton != null) giftsButton.onClick.RemoveListener(OnGiftsClicked);
            if (wheelButton != null) wheelButton.onClick.RemoveListener(OnWheelClicked);
            if (questsButton != null) questsButton.onClick.RemoveListener(OnQuestsClicked);
            if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (constellationBackButton != null) constellationBackButton.onClick.RemoveListener(OnPlayClicked);
            if (abilitiesBackButton != null) abilitiesBackButton.onClick.RemoveListener(OnPlayClicked);
            if (achievementsBackButton != null) achievementsBackButton.onClick.RemoveListener(OnPlayClicked);
        }

        private bool IsPopupOpen()
        {
            return (settingsPopupUI != null && settingsPopupUI.IsOpen) || OpenMenuPopup() != null;
        }

        private MenuPopupUI OpenMenuPopup()
        {
            MenuPopupUI[] popups = MenuPopups;
            for (int i = 0; i < popups.Length; i++)
            {
                if (popups[i] != null && popups[i].IsOpen) return popups[i];
            }
            return null;
        }

        private void HandleHubShortcuts()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            GameObject focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            bool mapFocused = mapSelectionUI != null &&
                (focused == mapSelectionUI.PreviousButton.gameObject || focused == mapSelectionUI.NextButton.gameObject);

            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)
            {
                if (mapFocused) mapSelectionUI.SelectPrevious();
                else heroSelectionUI?.SelectPrevious();
                return;
            }

            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)
            {
                if (mapFocused) mapSelectionUI.SelectNext();
                else heroSelectionUI?.SelectNext();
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
            Add(constellationButton);
            Add(wheelButton);
            Add(giftsButton);
            Add(questsButton);
            Add(abilitiesButton);
            Add(achievementsButton);
            Add(settingsButton);
            if (mapSelectionUI != null)
            {
                Add(mapSelectionUI.PreviousButton);
                Add(mapSelectionUI.NextButton);
            }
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

        /// <summary>
        /// After the first run: tops coins up to the cheapest round star once and returns true when the
        /// onboarding chain (Constellation → buy a star → Play) should start.
        /// </summary>
        public bool BeginFtueMenuFlow()
        {
            if (!MenuFtueFlow.IsFlowPending(saveManager) || saveManager.HasAnyTalent()) return false;

            if (talentTreeManager != null)
            {
                talentTreeManager.GetCheapestLeveled(out int cheapest);
                if (cheapest > 0) saveManager.GrantFtueStarterCoins(cheapest, saveImmediately: true);
            }

            return MenuFtueFlow.ShouldBuyStar(saveManager, CanAffordFtueStar());
        }

        private bool CanAffordFtueStar() => talentTreeManager != null && talentTreeManager.GetCheapestAffordableLeveled() != null;

        public void HandleCancelInput()
        {
            if (settingsPopupUI != null && settingsPopupUI.IsOpen)
            {
                settingsPopupUI.Hide();
                return;
            }

            MenuPopupUI openPopup = OpenMenuPopup();
            if (openPopup != null)
            {
                openPopup.Hide();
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

            if (abilitiesScreenUI != null && abilitiesScreenUI.TryCloseReactionCodex()) return;

            if (selectedTab != TAB_PLAY)
            {
                OpenPlayTab(playSound: true);
            }
        }

        private void HandleAchievementUnlocked(AchievementData _) => UpdateBadges();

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
            int affordableStars = talentTreeManager != null ? talentTreeManager.GetAffordableCount() : 0;
            int readyGifts = gifts != null ? gifts.ReadyCount : 0;
            int tickets = saveManager != null && saveManager.Data != null ? saveManager.Data.wheelTickets : 0;
            int finishedQuests = quests != null ? quests.UnseenCompleted : 0;

            RefreshFtueGuide();

            if (constellationShardBadge != null) constellationShardBadge.SetCount(affordableStars);
            if (achievementsDotBadge != null) achievementsDotBadge.SetDot(newAchievements > 0);
            if (achievementsBadge != null) achievementsBadge.SetActive(newAchievements > 0);
            if (giftsBadge != null) giftsBadge.SetCount(readyGifts);
            if (wheelBadge != null) wheelBadge.SetCount(tickets);
            if (questsBadge != null) questsBadge.SetCount(finishedQuests);
        }

        /// <summary>Re-evaluates onboarding step and moves highlight + bubble onto a visible target.</summary>
        public void RefreshFtueGuide()
        {
            if (IsPopupOpen())
            {
                ftueSpotlight?.Hide();
                return;
            }

            ftueStep = MenuFtueFlow.Evaluate(saveManager, selectedTab, CanAffordFtueStar());
            // Players past the onboarding never build the spotlight.
            if (ftueStep == MenuFtueStep.None && ftueSpotlight == null) return;
            EnsureFtueSpotlight();

            switch (ftueStep)
            {
                case MenuFtueStep.OpenConstellation:
                    ShowFtueOnTarget(constellationButton != null ? constellationButton.transform as RectTransform : null,
                        FtueText(LocalizationService.KEY_FTUE_UPGRADES_HINT, "Upgrade your hero!"));
                    break;
                case MenuFtueStep.BuyStar:
                    Button buy = constellationTreeUI != null ? constellationTreeUI.BuyButton : null;
                    ShowFtueOnTarget(buy != null && constellationTreeUI.IsDetailOpen ? buy.transform as RectTransform : null,
                        FtueText(LocalizationService.KEY_FTUE_UPGRADE_BUY_HINT, "Buy your first star"));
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

        /// <summary>The onboarding spotlight over the whole menu.</summary>
        private void EnsureFtueSpotlight()
        {
            if (ftueSpotlight != null) return;
            RectTransform host = ftueHost != null ? ftueHost : transform as RectTransform;
            cachedFtueSkippedHandler ??= SkipFtueFlow;
            ftueSpotlight = new FtueSpotlight(FtueFocusDim.Create(host, localization, inputModeService), cachedFtueSkippedHandler);
        }

        /// <summary>A click off the highlighted element (or focus moved away) skips the rest of the menu onboarding.</summary>
        private void SkipFtueFlow()
        {
            ftueStep = MenuFtueStep.None;
            if (MenuFtueFlow.IsFlowPending(saveManager))
            {
                saveManager.MarkFtueMenuFlowCompleted(saveImmediately: true);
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
            MenuPopupUI[] popups = MenuPopups;
            for (int i = 0; i < popups.Length; i++)
            {
                if (popups[i] != null && popups[i].IsOpen) popups[i].Hide();
            }
            if (settingsPopupUI != null && settingsPopupUI.IsOpen) settingsPopupUI.Hide();
            if (constellationTreeUI != null) constellationTreeUI.Hide();
            if (playScreenPanel != null) playScreenPanel.SetActive(!showOverlayBackdrop);
            if (hubRoot != null) hubRoot.SetActive(!showOverlayBackdrop);
            if (overlayDimBackdrop != null) overlayDimBackdrop.SetActive(showOverlayBackdrop);
        }

        public void StartGame()
        {
            if (!CanStartRun()) return;
            audioManager?.PlaySfx(SfxType.UiConfirm, randomizePitch: false);
            DevLog.Log("[MainMenuUI] Start Game clicked!");
            if (MenuFtueFlow.IsFlowPending(saveManager))
            {
                saveManager.MarkFtueMenuFlowCompleted(saveImmediately: true);
            }
            attractHost?.PrepareForRunTransition();
            if (RootServices.TryResolve(out RunLaunchContext launch)) launch.SetNormal(mapSelection?.SelectedMap);
            SceneManager.LoadScene(BootRouter.GAMEPLAY_SCENE, LoadSceneMode.Single);
        }

        public void OnPlayClicked() => OpenPlayTab(playSound: true);

        private void OpenPlayTab(bool playSound)
        {
            if (playSound) audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseAllPanels(showOverlayBackdrop: false);
            SelectTab(TAB_PLAY);
            RefreshPlayAvailability();
            FocusCurrentTab();
        }

        public void OnConstellationClicked() => OpenConstellationTab(playSound: true);

        private void OpenConstellationTab(bool playSound)
        {
            if (playSound) audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            CloseAllPanels(showOverlayBackdrop: false);
            if (hubRoot != null) hubRoot.SetActive(false);
            if (playScreenPanel != null) playScreenPanel.SetActive(false);
            SelectTab(TAB_CONSTELLATIONS);
            if (constellationTreeUI != null)
            {
                constellationTreeUI.SetMainMenu(this);
                constellationTreeUI.Show();
                // FTUE: open the detail panel on the cheapest round star so the pointer can land on "Buy".
                if (MenuFtueFlow.ShouldBuyStar(saveManager, CanAffordFtueStar()))
                {
                    TalentNodeData first = talentTreeManager.GetCheapestAffordableLeveled();
                    if (first != null) constellationTreeUI.FocusNode(first.id, playSound: false);
                }
            }
            else Debug.LogWarning("[MainMenuUI] ConstellationTreeUI reference is missing!");
            RefreshFtueGuide();
            FocusCurrentTab();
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

        public void OnGiftsClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            MenuPopupUI giftsPopup = FindMenuPopup<PlaytimeGiftsPopupUI>();
            if (giftsPopup != null) giftsPopup.Show();
            else Debug.LogWarning("[MainMenuUI] PlaytimeGiftsPopupUI is missing under the menu canvas!");
            RefreshFtueGuide();
        }

        public void OnWheelClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            MenuPopupUI wheelPopup = FindMenuPopup<LuckyWheelPopupUI>();
            if (wheelPopup != null) wheelPopup.Show();
            else Debug.LogWarning("[MainMenuUI] LuckyWheelPopupUI is missing under the menu canvas!");
            RefreshFtueGuide();
        }

        public void OnQuestsClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            MenuPopupUI questsPopup = FindMenuPopup<QuestsPopupUI>();
            if (questsPopup != null) questsPopup.Show();
            else Debug.LogWarning("[MainMenuUI] QuestsPopupUI is missing under the menu canvas!");
            RefreshFtueGuide();
        }

        /// <summary>The hub window of type <typeparamref name="T"/> (22.7: gifts, wheel, quests), or null.</summary>
        public T FindMenuPopup<T>() where T : MenuPopupUI
        {
            MenuPopupUI[] popups = MenuPopups;
            for (int i = 0; i < popups.Length; i++)
            {
                if (popups[i] is T popup) return popup;
            }
            return null;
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

            // An onboarding step takes the focus: Enter presses the highlighted element, moving away skips the step.
            Selectable ftueTarget = ftueSpotlight != null && ftueSpotlight.IsVisible ? ftueSpotlight.TargetSelectable : null;
            if (ftueTarget != null && ftueTarget.interactable && ftueTarget.gameObject.activeInHierarchy &&
                inputModeService != null && inputModeService.Mode != InputMode.Touch)
            {
                UiFocusHelper.SetFirstSelected(ftueTarget, inputModeService);
                return;
            }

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
                        : (mapSelectionUI != null && !CanPlayMap() ? mapSelectionUI.NextButton : heroSelectionUI?.GetFirstSelectable());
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
            if (heroSelectionUI == null) return;
            heroSelectionUI.AvailabilityChanged -= RefreshPlayAvailability;
            heroSelectionUI.AvailabilityChanged += RefreshPlayAvailability;
        }

        private bool CanPlayMap() => mapSelectionUI == null || mapSelection == null ||
            mapSelection.GetAvailability(mapSelection.SelectedMap) == MapAvailability.Playable;

        private bool CanStartRun() => CanPlayMap() && (heroSelectionUI == null || heroSelectionUI.CanPlay);

        private void HandleMapChanged(MapData _) => RefreshPlayAvailability();

        private void RefreshPlayAvailability()
        {
            if (playButton == null) return;
            bool canPlay = CanStartRun();
            playButton.interactable = canPlay;
            if (playButton.TryGetComponent(out ThemedButton themed))
                themed.SetStyle(canPlay ? ButtonStyle.Primary : ButtonStyle.Secondary);
        }
    }
}
