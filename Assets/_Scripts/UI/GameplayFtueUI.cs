using System;
using TMPro;
using UnityEngine;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.UI
{
    /// <summary>
    /// First-Time User Experience (Sprint 12.2, reworked in 21.16): onboarding during the player's first run
    /// (<c>SaveManager.IsFirstRun</c>):
    /// 1) the controls picture (<see cref="FtueControlsHint"/>) until the first movement; the run itself waits for it
    ///    (<see cref="RunStartGate"/>), so no enemy comes meanwhile;
    /// 2) the first LevelUp: the cards in the spotlight dim (<see cref="FtueFocusDim"/>), "Choose an upgrade";
    /// 3) the first ready ultimate after the first LevelUp or wave 2+: the pulsing ring around the button only, without a
    ///    dim, a caption or a stopped fight; hidden while not playing.
    /// The author's call (10.12.2026): only these steps; the barrel kick and the Boss Shard hint were dropped, the dim is
    /// kept for the steps that wait for a choice, and the ultimate needs no words. Zero-GC during <c>Update</c>.
    /// </summary>
    public sealed class GameplayFtueUI : MonoBehaviour
    {
        private const float MOVE_THRESHOLD_SQR = 0.01f;

        // The pills below were the hints before 21.16; the scene objects stay hidden. The move hint's parent hosts the
        // controls picture, the LevelUp hint's parent hosts the LevelUp spotlight, the ring is the ultimate hint.
        [Header("Movement Hint")]
        [SerializeField] private GameObject moveHintRoot;
        [SerializeField] private CanvasGroup moveHintGroup;
        [SerializeField] private TMP_Text moveHintText;
        [SerializeField, Min(0.05f)] private float moveDismissDistance = 0.35f;

        [Header("First LevelUp Hint")]
        [SerializeField] private GameObject levelUpHintRoot;
        [SerializeField] private CanvasGroup levelUpHintGroup;
        [SerializeField] private TMP_Text levelUpHintText;

        [Header("First Ready Ultimate Hint")]
        [SerializeField] private GameObject ultimateHintRoot;
        [SerializeField] private CanvasGroup ultimateHintGroup;
        [SerializeField] private TMP_Text ultimateHintText;
        [SerializeField] private GameObject ultimateHighlightRing;

        private SaveManager saveManager;
        private LocalizationService localization;
        private GameManager gameManager;
        private WaveManager waveManager;
        private VirtualJoystick virtualJoystick;
        private HeroMovement heroMovement;
        private HeroUltimate heroUltimate;
        private CardSelectionUI cardSelectionUI;
        private GameEventBus eventBus;
        private MoveInputService moveInputService;
        private InputModeService inputModeService;
        private RunStartGate startGate;

        private FtueControlsHint controlsHint;
        private FtueFocusDim levelUpDim;

        private Action<WaveCompletedEvent> cachedWaveCompletedHandler;
        private Action cachedUltimateChangedHandler;
        private Action cachedCardsShownHandler;
        private Action cachedCardChosenHandler;
        private Action cachedLevelUpSkippedHandler;

        private Vector3 heroStartPos;
        private bool initialized;
        private bool subscribed;
        private bool isFtueActive;
        private bool isShowingMoveHint;
        private bool isShowingLevelUpHint;
        private bool isShowingUltimateHint;
        private bool hasDismissedMoveHint;
        private bool hasCompletedFirstLevelUp;
        private bool hasDismissedUltimateHint;
        private bool reachedWaveTwo;

        public bool IsFtueActive => isFtueActive;
        public bool IsMoveHintVisible => isShowingMoveHint;
        public bool IsLevelUpHintVisible => isShowingLevelUpHint;
        public bool IsUltimateHintVisible => isShowingUltimateHint;
        public bool HasDismissedMoveHint => hasDismissedMoveHint;
        public bool HasCompletedFirstLevelUp => hasCompletedFirstLevelUp;
        public bool HasDismissedUltimateHint => hasDismissedUltimateHint;
        public FtueControlsHint ControlsHint => controlsHint;
        /// <summary>Spotlight on the cards of the first LevelUp.</summary>
        public FtueFocusDim LevelUpDim => levelUpDim;

        [Inject]
        public void Construct(
            SaveManager saveManager,
            LocalizationService localization = null,
            GameManager gameManager = null,
            WaveManager waveManager = null,
            VirtualJoystick virtualJoystick = null,
            HeroMovement heroMovement = null,
            HeroUltimate heroUltimate = null,
            CardSelectionUI cardSelectionUI = null,
            GameEventBus eventBus = null,
            MoveInputService moveInputService = null,
            InputModeService inputModeService = null,
            RunStartGate startGate = null)
        {
            this.saveManager = saveManager;
            this.localization = localization;
            this.gameManager = gameManager;
            this.waveManager = waveManager;
            this.virtualJoystick = virtualJoystick;
            this.heroMovement = heroMovement;
            this.heroUltimate = heroUltimate;
            this.cardSelectionUI = cardSelectionUI;
            this.eventBus = eventBus;
            this.moveInputService = moveInputService;
            this.inputModeService = inputModeService;
            this.startGate = startGate;
        }

        private void Start()
        {
            InitializeFtue();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        public void InitializeFtue()
        {
            if (initialized) return;
            initialized = true;

            HideLegacyHints();

            isFtueActive = saveManager != null && saveManager.IsFirstRun;
            if (!isFtueActive) return;

            CacheDelegates();
            Subscribe();
            EnsureControlsHintBuilt();

            if (heroMovement != null)
            {
                heroStartPos = heroMovement.transform.position;
            }
            if (waveManager != null && waveManager.CurrentWave >= 2)
            {
                reachedWaveTwo = true;
            }

            ShowMoveHint();
        }

        /// <summary>The HUD panel that held the old move pill, under the pause and LevelUp panels.</summary>
        private RectTransform HudHost =>
            (moveHintRoot != null ? moveHintRoot.transform.parent : transform) as RectTransform;

        private RectTransform UltimateButton =>
            ultimateHighlightRing != null ? ultimateHighlightRing.transform.parent as RectTransform : null;

        private void Update()
        {
            TickFtue();
        }

        /// <summary>Advances the steps (tests call it directly).</summary>
        public void TickFtue()
        {
            if (!isFtueActive) return;
            bool playing = gameManager == null || gameManager.CurrentState == GameState.Playing;

            if (!hasDismissedMoveHint && playing && HasMovedSinceStart())
            {
                DismissMoveHint();
                startGate?.Release();
            }

            if (!hasDismissedUltimateHint)
            {
                EvaluateUltimateHint();
            }
        }

        private bool HasMovedSinceStart()
        {
            if ((moveInputService != null && moveInputService.Direction.sqrMagnitude > MOVE_THRESHOLD_SQR)
                || (virtualJoystick != null && virtualJoystick.Direction.sqrMagnitude > MOVE_THRESHOLD_SQR))
            {
                return true;
            }
            if (heroMovement == null) return false;
            Vector3 delta = heroMovement.transform.position - heroStartPos;
            delta.y = 0f;
            return delta.sqrMagnitude >= moveDismissDistance * moveDismissDistance;
        }

        /// <summary>The controls picture is built in code next to the old move pill on the first run only.</summary>
        private void EnsureControlsHintBuilt()
        {
            if (controlsHint != null) return;
            RectTransform host = HudHost;
            if (host == null) return;

            controlsHint = FtueControlsHint.Create(host, inputModeService, localization);
            if (moveHintRoot != null) controlsHint.transform.SetSiblingIndex(moveHintRoot.transform.GetSiblingIndex() + 1);
        }

        private string Text(string key, string fallback)
        {
            return localization != null ? localization.Get(key, fallback) : fallback;
        }

        private void CacheDelegates()
        {
            cachedWaveCompletedHandler ??= HandleWaveCompleted;
            cachedUltimateChangedHandler ??= HandleUltimateStateChanged;
            cachedCardsShownHandler ??= HandleCardsShown;
            cachedCardChosenHandler ??= HandleCardChosen;
            cachedLevelUpSkippedHandler ??= HandleLevelUpSkipped;
        }

        private void Subscribe()
        {
            if (subscribed) return;
            subscribed = true;

            eventBus?.Subscribe(cachedWaveCompletedHandler);
            if (heroUltimate != null) heroUltimate.OnStateChanged += cachedUltimateChangedHandler;
            if (cardSelectionUI != null)
            {
                cardSelectionUI.OnCardsShown += cachedCardsShownHandler;
                cardSelectionUI.OnCardChosen += cachedCardChosenHandler;
            }
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;

            eventBus?.Unsubscribe(cachedWaveCompletedHandler);
            if (heroUltimate != null) heroUltimate.OnStateChanged -= cachedUltimateChangedHandler;
            if (cardSelectionUI != null)
            {
                cardSelectionUI.OnCardsShown -= cachedCardsShownHandler;
                cardSelectionUI.OnCardChosen -= cachedCardChosenHandler;
            }
        }

        private void HideLegacyHints()
        {
            if (moveHintRoot != null) moveHintRoot.SetActive(false);
            if (levelUpHintRoot != null) levelUpHintRoot.SetActive(false);
            if (ultimateHintRoot != null) ultimateHintRoot.SetActive(false);
            if (ultimateHighlightRing != null) ultimateHighlightRing.SetActive(false);
        }

        private void ShowMoveHint()
        {
            if (hasDismissedMoveHint) return;
            isShowingMoveHint = true;
            if (controlsHint != null) controlsHint.Show();
        }

        /// <summary>First movement: the controls picture goes away.</summary>
        public void DismissMoveHint()
        {
            if (hasDismissedMoveHint) return;
            hasDismissedMoveHint = true;
            isShowingMoveHint = false;
            if (controlsHint != null) controlsHint.Hide();
        }

        private void HandleCardsShown()
        {
            if (!isFtueActive || hasCompletedFirstLevelUp) return;

            RectTransform cards = cardSelectionUI != null ? cardSelectionUI.CardsArea : null;
            if (cards == null) return;

            if (levelUpDim == null)
            {
                Transform hostTransform = levelUpHintRoot != null ? levelUpHintRoot.transform.parent : cards.parent;
                levelUpDim = FtueFocusDim.Create(hostTransform as RectTransform, localization, inputModeService);
            }
            isShowingLevelUpHint = true;
            levelUpDim?.Show(cards, cachedLevelUpSkippedHandler, Text(LocalizationService.KEY_FTUE_LEVELUP_HINT, "Choose an upgrade"));
        }

        private void HandleLevelUpSkipped()
        {
            isShowingLevelUpHint = false;
        }

        private void HandleCardChosen()
        {
            if (!isFtueActive) return;

            if (!hasCompletedFirstLevelUp)
            {
                hasCompletedFirstLevelUp = true;
                isShowingLevelUpHint = false;
                if (levelUpDim != null) levelUpDim.Hide();
                EvaluateUltimateHint();
            }
        }

        private void HandleWaveCompleted(WaveCompletedEvent evt)
        {
            if (!isFtueActive) return;

            if (evt.NextWave >= 2)
            {
                reachedWaveTwo = true;
                EvaluateUltimateHint();
            }
        }

        private void HandleUltimateStateChanged()
        {
            if (!isFtueActive) return;

            if (heroUltimate != null && (heroUltimate.IsActive || heroUltimate.CooldownRemaining > 0f))
            {
                DismissUltimateHint();
            }
            else
            {
                EvaluateUltimateHint();
            }
        }

        /// <summary>Shown while the ultimate is ready and the fight runs; pause and LevelUp hide it until play resumes.</summary>
        private void EvaluateUltimateHint()
        {
            if (!isFtueActive || hasDismissedUltimateHint) return;

            bool unlockMet = hasCompletedFirstLevelUp || reachedWaveTwo || (waveManager != null && waveManager.CurrentWave >= 2);
            bool playing = gameManager == null || gameManager.CurrentState == GameState.Playing;
            bool ultReady = heroUltimate != null && heroUltimate.IsReady;
            bool shouldShow = unlockMet && playing && ultReady && UltimateButton != null;
            if (shouldShow == isShowingUltimateHint) return;

            isShowingUltimateHint = shouldShow;
            if (ultimateHighlightRing != null) ultimateHighlightRing.SetActive(shouldShow);
        }

        /// <summary>The ultimate was used: the hint never comes back this run.</summary>
        private void DismissUltimateHint()
        {
            if (hasDismissedUltimateHint) return;
            hasDismissedUltimateHint = true;
            isShowingUltimateHint = false;
            if (ultimateHighlightRing != null) ultimateHighlightRing.SetActive(false);
        }
    }
}
