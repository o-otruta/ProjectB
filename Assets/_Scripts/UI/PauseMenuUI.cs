using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Pause menu. Sprint 13.4: run summary chips (22.1f: time to the boss instead of the wave, time, kills, coins),
    /// the current build (ability icons with levels), <c>Resume</c> / <c>Settings</c> (opens the shared <see cref="SettingsPopupUI"/>
    /// instead of duplicated volume sliders) / <c>Quit to Menu</c> with a themed confirmation.
    /// The legacy slider fields stay optional for older scenes and tests.
    /// </summary>
    public class PauseMenuUI : MonoBehaviour
    {
        [SerializeField] private Button pauseButton;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private TextMeshProUGUI musicValueText;
        [SerializeField] private TextMeshProUGUI sfxValueText;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button quitToMenuButton;

        [Header("Quit Confirmation")]
        [SerializeField] private GameObject quitConfirmPanel;
        [SerializeField] private Button confirmQuitButton;
        [SerializeField] private Button cancelQuitButton;
        [SerializeField] private TextMeshProUGUI quitConfirmText;

        [Header("Sprint 13: summary & build")]
        [SerializeField] private Button settingsButton;
        [SerializeField] private SettingsPopupUI settingsPopup;
        [Tooltip("22.1f: time left to the map's boss (\"06:12\"), or BOSS in the boss fight.")]
        [FormerlySerializedAs("waveValueText")]
        [SerializeField] private TMP_Text bossValueText;
        [SerializeField] private LocalizedText bossCaption;
        [Tooltip("Hidden in a run without a boss and once the boss moment has passed without a fight.")]
        [SerializeField] private GameObject bossChip;
        [SerializeField] private TMP_Text timeValueText;
        [SerializeField] private TMP_Text killsValueText;
        [SerializeField] private TMP_Text coinsValueText;
        [SerializeField] private Transform buildContainer;
        [SerializeField] private AbilityHudSlotUI buildSlotPrefab;
        [SerializeField] private KeyHintBadgeUI pauseKeyHint;

        private GameManager gameManager;
        private AudioManager audioManager;
        private RunStatistics runStatistics;
        private WaveManager waveManager;
        private MapBossDirector bossDirector;
        private ProjectB.Elements.ElementPower elementPower;
        private ProjectB.Elements.HeroElementStatus heroElementStatus;
        private EnemyScaling enemyScaling;
        private HeroAbilities heroAbilities;
        private GameInputService gameInput;
        private InputModeService inputModeService;
        private Action<InputMode> cachedInputModeHandler;
        private Action cachedSettingsClosedHandler;
        private AbilityCardPopup abilityCard;
        private ThemedButton reactionsButton;
        private ReactionCodexUI reactionCodex;
        private System.Func<ProjectB.Elements.ReactionId, bool> cachedIsDiscovered;
        private SaveManager saveManager;
        private AutoPickToggleUI autoPickToggle;
        private bool isSubscribedToGameOver;
        private bool isSubscribedToPause;
        private readonly List<AbilityHudSlotUI> buildSlots = new List<AbilityHudSlotUI>(12);
        private readonly char[] buffer = new char[16];

        public bool IsPanelOpen => pausePanel != null && pausePanel.activeSelf;
        public bool IsQuitConfirmOpen => quitConfirmPanel != null && quitConfirmPanel.activeSelf;
        public bool IsReactionCodexOpen => reactionCodex != null && reactionCodex.IsOpen;
        public ThemedButton ReactionsButton => reactionsButton;
        public ReactionCodexUI ReactionCodex => reactionCodex;

        [Inject]
        public void Construct(
            GameManager gameManager,
            AudioManager audioManager = null,
            RunStatistics runStatistics = null,
            WaveManager waveManager = null,
            HeroAbilities heroAbilities = null,
            GameInputService gameInput = null,
            InputModeService inputModeService = null,
            SaveManager saveManager = null,
            MapBossDirector bossDirector = null,
            ProjectB.Elements.ElementPower elementPower = null,
            ProjectB.Elements.HeroElementStatus heroElementStatus = null,
            EnemyScaling enemyScaling = null)
        {
            if (this.gameManager != null)
            {
                if (isSubscribedToGameOver)
                {
                    this.gameManager.OnGameOver -= HandleGameOver;
                    isSubscribedToGameOver = false;
                }
                if (isSubscribedToPause)
                {
                    this.gameManager.OnPauseStateChanged -= HandlePauseStateChanged;
                    isSubscribedToPause = false;
                }
            }

            UnsubscribeInputMode();

            this.gameManager = gameManager;
            this.audioManager = audioManager;
            this.runStatistics = runStatistics;
            this.waveManager = waveManager;
            this.heroAbilities = heroAbilities;
            this.gameInput = gameInput;
            this.inputModeService = inputModeService;
            this.saveManager = saveManager;
            this.bossDirector = bossDirector;
            this.elementPower = elementPower;
            this.heroElementStatus = heroElementStatus;
            this.enemyScaling = enemyScaling;

            if (this.gameManager != null)
            {
                if (!isSubscribedToGameOver)
                {
                    this.gameManager.OnGameOver += HandleGameOver;
                    isSubscribedToGameOver = true;
                }
                if (!isSubscribedToPause)
                {
                    this.gameManager.OnPauseStateChanged += HandlePauseStateChanged;
                    isSubscribedToPause = true;
                }
            }

            SubscribeInputMode();
        }

        private void Awake()
        {
            if (pauseButton != null) pauseButton.onClick.AddListener(OnPauseClicked);
            if (resumeButton != null) resumeButton.onClick.AddListener(OnResumeClicked);
            if (quitToMenuButton != null) quitToMenuButton.onClick.AddListener(OnQuitToMenuClicked);
            if (confirmQuitButton != null) confirmQuitButton.onClick.AddListener(OnConfirmQuitClicked);
            if (cancelQuitButton != null) cancelQuitButton.onClick.AddListener(OnCancelQuitClicked);
            if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
            if (musicSlider != null) musicSlider.onValueChanged.AddListener(OnMusicSliderChanged);
            if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSfxSliderChanged);

            if (settingsPopup != null)
            {
                cachedSettingsClosedHandler ??= RestorePauseFocus;
                settingsPopup.OnClosed += cachedSettingsClosedHandler;
            }

            if (quitConfirmPanel != null) quitConfirmPanel.SetActive(false);
            if (pausePanel != null) pausePanel.SetActive(false);
        }

        private void OnDestroy()
        {
            UnsubscribeInputMode();
            if (settingsPopup != null && cachedSettingsClosedHandler != null)
            {
                settingsPopup.OnClosed -= cachedSettingsClosedHandler;
            }

            if (pauseButton != null) pauseButton.onClick.RemoveListener(OnPauseClicked);
            if (resumeButton != null) resumeButton.onClick.RemoveListener(OnResumeClicked);
            if (quitToMenuButton != null) quitToMenuButton.onClick.RemoveListener(OnQuitToMenuClicked);
            if (confirmQuitButton != null) confirmQuitButton.onClick.RemoveListener(OnConfirmQuitClicked);
            if (cancelQuitButton != null) cancelQuitButton.onClick.RemoveListener(OnCancelQuitClicked);
            if (settingsButton != null) settingsButton.onClick.RemoveListener(OnSettingsClicked);
            if (musicSlider != null) musicSlider.onValueChanged.RemoveListener(OnMusicSliderChanged);
            if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(OnSfxSliderChanged);

            if (gameManager != null)
            {
                if (isSubscribedToGameOver)
                {
                    gameManager.OnGameOver -= HandleGameOver;
                    isSubscribedToGameOver = false;
                }
                if (isSubscribedToPause)
                {
                    gameManager.OnPauseStateChanged -= HandlePauseStateChanged;
                    isSubscribedToPause = false;
                }
            }
        }

        private void Update()
        {
            if (gameInput != null && (gameInput.WasPausePressedThisFrame() || gameInput.WasCancelPressedThisFrame()))
            {
                HandlePauseOrBackInput();
            }
        }

        public void HandlePauseOrBackInput()
        {
            if (abilityCard != null && abilityCard.IsOpen)
            {
                abilityCard.Hide();
            }
            else if (IsReactionCodexOpen)
            {
                reactionCodex.Hide();
            }
            else if (settingsPopup != null && settingsPopup.IsOpen)
            {
                settingsPopup.Hide();
            }
            else if (IsQuitConfirmOpen)
            {
                OnCancelQuitClicked();
            }
            else if (IsPanelOpen)
            {
                OnResumeClicked();
            }
            else if (gameManager != null && gameManager.CanPause)
            {
                OnPauseClicked();
            }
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
            else if (IsPanelOpen && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
            {
                RestorePauseFocus();
            }
        }

        private void RestorePauseFocus()
        {
            if (!IsPanelOpen) return;
            RefreshSummary(); // the language may have changed in Settings
            if (abilityCard != null && abilityCard.IsOpen)
            {
                abilityCard.FocusClose();
            }
            else if (IsReactionCodexOpen)
            {
                UiFocusHelper.SetFirstSelected(reactionCodex.CloseButton, inputModeService);
            }
            else if (IsQuitConfirmOpen)
            {
                UiFocusHelper.SetFirstSelected(cancelQuitButton, inputModeService);
            }
            else if (settingsPopup == null || !settingsPopup.IsOpen)
            {
                UiFocusHelper.SetFirstSelected(resumeButton, inputModeService);
            }
        }

        public void OnPauseClicked()
        {
            if (gameManager != null)
            {
                if (!gameManager.PauseGame()) return;
                audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
                return;
            }

            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            ShowPausePanel();
        }

        internal bool CanInspectFromHud => gameManager != null && gameManager.CanPause;

        internal void InspectFromHud(AbilityData data)
        {
            if (!CanInspectFromHud) return;
            OnPauseClicked();
            ShowAbilityCard(data, resumeButton);
        }

        private void InspectSlot(AbilityHudSlotUI slot) => ShowAbilityCard(slot.CurrentData, slot.InspectButton);

        private void ShowAbilityCard(AbilityData data, Selectable source)
        {
            if (!IsPanelOpen) return;
            if (abilityCard == null) abilityCard = AbilityCardPopup.Create(pausePanel.transform);
            abilityCard.Show(data, heroAbilities, source);
        }

        public void OnResumeClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            audioManager?.SaveSettings();

            if (gameManager != null)
            {
                gameManager.ResumeGame();
                return;
            }

            HidePausePanel();
        }

        private void HandlePauseStateChanged(bool paused)
        {
            if (paused)
            {
                ShowPausePanel();
            }
            else
            {
                HidePausePanel();
            }
        }

        private void ShowPausePanel()
        {
            SyncAudioControls();
            RefreshSummary();
            RefreshBuild();
            RefreshAutoPickToggle();
            EnsureReactionsButton();

            if (quitConfirmPanel != null) quitConfirmPanel.SetActive(false);
            if (pausePanel != null)
            {
                pausePanel.SetActive(true);
            }
            UiFocusHelper.SetFirstSelected(resumeButton, inputModeService);
        }

        private void HidePausePanel()
        {
            abilityCard?.Hide(restoreFocus: false);
            if (IsReactionCodexOpen) reactionCodex.Hide();
            if (settingsPopup != null && settingsPopup.IsOpen) settingsPopup.Hide();
            if (quitConfirmPanel != null) quitConfirmPanel.SetActive(false);
            if (pausePanel != null)
            {
                pausePanel.SetActive(false);
            }
            UiFocusHelper.ClearSelection();
        }

        public void OnSettingsClicked()
        {
            if (settingsPopup != null) settingsPopup.Show();
        }

        /// <summary>Sprint 21.7e: "Reactions" under Settings, a copy of the Settings button.</summary>
        private void EnsureReactionsButton()
        {
            if (reactionsButton != null || settingsButton == null) return;
            Transform template = settingsButton.transform;
            reactionsButton = ReactionCodexButton.Create(settingsButton, template.parent, template.GetSiblingIndex() + 1,
                OnReactionsClicked);
        }

        /// <summary>The codex in a run: element numbers of the hero's level and bonuses, "on you" at this minute (22.4b).</summary>
        public void OnReactionsClicked()
        {
            if (!IsPanelOpen) return;
            if (reactionCodex == null) reactionCodex = ReactionCodexUI.Create(pausePanel.transform);
            cachedIsDiscovered ??= IsReactionDiscovered;
            reactionCodex.Show(cachedIsDiscovered,
                ReactionCodexFigures.InRun(elementPower, heroElementStatus, enemyScaling),
                reactionsButton != null ? reactionsButton.Button : resumeButton);
        }

        private bool IsReactionDiscovered(ProjectB.Elements.ReactionId reaction) =>
            ReactionCodexButton.IsDiscovered(saveManager, reaction);

        private void RefreshAutoPickToggle()
        {
            bool available = saveManager != null && saveManager.AutoPickCardsAvailable && pausePanel != null;
            if (available && autoPickToggle == null)
            {
                Transform window = pausePanel.transform.Find("Window");
                autoPickToggle = new AutoPickToggleUI(window != null ? window : pausePanel.transform, ToggleAutoPick);
                RectTransform rect = autoPickToggle.Rect;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
                rect.anchoredPosition = new Vector2(-28, -32);
                rect.sizeDelta = new Vector2(262, 62);
                var layout = rect.gameObject.AddComponent<LayoutElement>();
                layout.ignoreLayout = true;
            }

            if (autoPickToggle == null) return;
            autoPickToggle.Rect.gameObject.SetActive(available);
            if (available) autoPickToggle.Refresh(saveManager.AutoPickCardsEnabled);
        }

        private void ToggleAutoPick()
        {
            if (saveManager == null || !saveManager.AutoPickCardsAvailable) return;
            saveManager.SetAutoPickCards(!saveManager.AutoPickCardsEnabled);
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            RefreshAutoPickToggle();
        }

        public void OnQuitToMenuClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);

            if (quitConfirmPanel != null)
            {
                quitConfirmPanel.SetActive(true);
                UiFocusHelper.SetFirstSelected(cancelQuitButton, inputModeService);
                return;
            }

            OnConfirmQuitClicked();
        }

        public void OnCancelQuitClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            if (quitConfirmPanel != null)
            {
                quitConfirmPanel.SetActive(false);
            }
            UiFocusHelper.SetFirstSelected(quitToMenuButton != null ? quitToMenuButton : resumeButton, inputModeService);
        }

        public void OnConfirmQuitClicked()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            audioManager?.SaveSettings();

            if (quitConfirmPanel != null) quitConfirmPanel.SetActive(false);
            if (pausePanel != null)
            {
                pausePanel.SetActive(false);
            }

            gameManager?.AbandonRunAndGoToMenu();
        }

        public enum BossChipState : byte
        {
            Hidden = 0,
            Countdown = 1,
            Fight = 2
        }

        /// <summary>
        /// What the boss chip shows (22.1f): the time left before the map's boss, BOSS in the fight, nothing in a run
        /// without a boss, after the victory or once the boss moment has passed without a fight.
        /// </summary>
        public static BossChipState GetBossChipState(RunPhase phase, float runSeconds, float bossSeconds, out int secondsLeft)
        {
            secondsLeft = 0;
            if (bossSeconds <= 0f) return BossChipState.Hidden;
            if (phase == RunPhase.Boss) return BossChipState.Fight;
            if (phase != RunPhase.Horde || runSeconds >= bossSeconds) return BossChipState.Hidden;
            secondsLeft = Mathf.CeilToInt(bossSeconds - runSeconds);
            return BossChipState.Countdown;
        }

        /// <summary>Boss / time / kills / coins chips.</summary>
        public void RefreshSummary()
        {
            float runSeconds = runStatistics != null ? runStatistics.PlayTime : 0f;
            RefreshBossChip(runSeconds);
            if (timeValueText != null)
            {
                int len = UiFormat.WriteClock(buffer, 0, Mathf.FloorToInt(runSeconds));
                timeValueText.SetCharArray(buffer, 0, len);
            }
            SetNumber(killsValueText, runStatistics != null ? runStatistics.EnemiesKilled : 0);
            SetNumber(coinsValueText, runStatistics != null ? runStatistics.CoinsEarned : 0);
        }

        private void RefreshBossChip(float runSeconds)
        {
            int secondsLeft = 0;
            BossChipState state = bossDirector != null
                ? GetBossChipState(bossDirector.Phase, runSeconds, bossDirector.BossSeconds, out secondsLeft)
                : BossChipState.Hidden;
            if (bossChip != null) bossChip.SetActive(state != BossChipState.Hidden);
            if (state == BossChipState.Hidden) return;

            if (state == BossChipState.Countdown)
            {
                if (bossValueText != null)
                {
                    int len = UiFormat.WriteClock(buffer, 0, secondsLeft);
                    bossValueText.SetCharArray(buffer, 0, len);
                }
                if (bossCaption != null) bossCaption.SetKey("ui.pause.boss_in_caption");
            }
            else
            {
                if (bossValueText != null) bossValueText.text = Loc.Get("ui.hud.boss_upper", "BOSS");
                if (bossCaption != null) bossCaption.SetKey("ui.pause.fight_caption");
            }
        }

        private void SetNumber(TMP_Text text, int value)
        {
            if (text == null) return;
            int len = UiFormat.WriteGrouped(buffer, 0, value);
            text.SetCharArray(buffer, 0, len);
        }

        /// <summary>Current build: every equipped ability as a slot with its level.</summary>
        public void RefreshBuild()
        {
            if (heroAbilities == null) return;

            int index = 0;
            if (buildContainer != null && buildSlotPrefab != null)
            {
                var actives = heroAbilities.ActiveAbilities;
                for (int i = 0; i < actives.Count; i++)
                {
                    if (actives[i] == null) continue;
                    GetBuildSlot(index++).SetAbility(actives[i].Data, actives[i].Level);
                }

                var passives = heroAbilities.PassiveAbilities;
                for (int i = 0; i < passives.Count; i++)
                {
                    if (passives[i] == null) continue;
                    GetBuildSlot(index++).SetAbility(passives[i].Data, passives[i].Level);
                }

                for (int i = index; i < buildSlots.Count; i++)
                {
                    buildSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private AbilityHudSlotUI GetBuildSlot(int index)
        {
            while (buildSlots.Count <= index)
            {
                var slot = Instantiate(buildSlotPrefab, buildContainer);
                slot.SetInspectHandler(InspectSlot);
                buildSlots.Add(slot);
            }
            return buildSlots[index];
        }

        private void SyncAudioControls()
        {
            float musicVol = audioManager != null ? audioManager.MusicVolume : SaveData.DEFAULT_MUSIC_VOLUME;
            float sfxVol = audioManager != null ? audioManager.SfxVolume : SaveData.DEFAULT_SFX_VOLUME;

            if (musicSlider != null) musicSlider.SetValueWithoutNotify(musicVol);
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(sfxVol);
            UpdateLabels(musicVol, sfxVol);
        }

        private void OnMusicSliderChanged(float value)
        {
            audioManager?.SetMusicVolume(value, saveImmediately: false);
            UpdateLabels(value, sfxSlider != null ? sfxSlider.value : SaveData.DEFAULT_SFX_VOLUME);
        }

        private void OnSfxSliderChanged(float value)
        {
            audioManager?.SetSfxVolume(value, saveImmediately: false);
            UpdateLabels(musicSlider != null ? musicSlider.value : SaveData.DEFAULT_MUSIC_VOLUME, value);
        }

        private void UpdateLabels(float music, float sfx)
        {
            if (musicValueText != null) musicValueText.text = $"{Mathf.RoundToInt(music * 100f)}%";
            if (sfxValueText != null) sfxValueText.text = $"{Mathf.RoundToInt(sfx * 100f)}%";
        }

        private void HandleGameOver(int _, int __)
        {
            abilityCard?.Hide(restoreFocus: false);
            if (IsReactionCodexOpen) reactionCodex.Hide();
            if (settingsPopup != null && settingsPopup.IsOpen) settingsPopup.Hide();
            if (quitConfirmPanel != null)
            {
                quitConfirmPanel.SetActive(false);
            }
            if (pausePanel != null)
            {
                pausePanel.SetActive(false);
            }
        }
    }
}
