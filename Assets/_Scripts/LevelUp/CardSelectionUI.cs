using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Ads;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.UI;

namespace ProjectB.LevelUp
{
    public class CardSelectionUI : MonoBehaviour
    {
        [SerializeField] private GameObject selectionPanel;
        [SerializeField] private CardUI[] cardSlots;
        private UpgradeManager pickLimitSource;
        [SerializeField] private int freeCardsCount = 3;

        [Header("Reroll")]
        [SerializeField] private Button rerollButton;
        [SerializeField] private TMP_Text rerollButtonText;
        [SerializeField] private KeyHintBadgeUI rerollKeyHint;
        [SerializeField] private GameObject rerollFreeBadge;
        [SerializeField] private TMP_Text rerollFreeBadgeText;
        [SerializeField] private Image rerollIcon;

        [Header("Sprint 13: header")]
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text levelText;
        [SerializeField] private CanvasGroup panelGroup;

        [Header("UI redesign: current build strip")]
        [SerializeField] private LevelUpBuildBarUI buildBar;

        [Header("Animation")]
        [SerializeField] private float cardBounceDuration = 0.28f;
        [SerializeField] private float cardStaggerDelay = 0.06f;
        [SerializeField] private float cardOvershootScale = 1.08f;
        [SerializeField] private float selectFeedbackDuration = 0.18f;

        private System.Action<CardData> onCardSelectedCallback;
        private System.Func<List<CardData>, bool, List<CardData>> onRerollCallback;
        private List<CardData> currentCards;
        private AdManager adManager;
        private HeroAbilities heroAbilities;
        private AudioManager audioManager;
        private HeroExperience heroExperience;
        private GameInputService gameInput;
        private InputModeService inputModeService;
        private InputConfig inputConfig;
        private GameEventBus eventBus;
        private RunClock runClock;
        private RunRulesConfig runRulesConfig;
        private System.Func<float> unscaledTimeProvider;
        private System.Func<bool> cachedIsInputLockedCheck;
        private System.Action<CardData>[] cachedSlotClickHandlers;
        private System.Action cachedRefreshSlots;
        private System.Action<InputMode> cachedInputModeHandler;
        private AbilityCardPopup abilityCard;
        private AutoPickToggleUI autoPickToggle;
        private bool IsAbilityCardOpen => abilityCard != null && abilityCard.IsOpen;
        private readonly char[] levelBuffer = new char[16];

        private int freeRerollsAvailable;
        private bool hasRerolledThisLevelUp;

        // Sprint 21.6d: Constellation "Banish" — built once at runtime, one small Danger button per card + counter.
        private const float BANISH_BUTTON_SIZE = 72f;
        private const float BANISH_ICON_SIZE = 40f;
        private const float BANISH_BUTTON_INSET = 14f;
        private const float BANISH_HEADER_GAP = 4f;

        /// <summary>Width of the rarity band hidden under the Banish button, from the card's right edge, plus a gap.</summary>
        public static float BanishHeaderReserve => BANISH_BUTTON_INSET + BANISH_BUTTON_SIZE * 0.5f + BANISH_HEADER_GAP;
        private ThemedButton[] banishButtons;
        private TMP_Text banishCounterText;
        private bool isAnimatingCards;
        private float animationElapsed;
        private float inputUnlockTime;
        private bool pendingInitialFocus;

        public event System.Action OnCardsShown;
        public event System.Action OnCardChosen;

        public bool IsActive => selectionPanel != null && selectionPanel.activeSelf;
        public bool IsInputLocked => IsActive && GetUnscaledTime() < inputUnlockTime;
        public IReadOnlyList<CardData> CurrentOfferedCards => currentCards;
        public int FreeSlotsCount => freeCardsCount;

        /// <summary>Card slot view by index (null if out of range); used by onboarding to point at the first card.</summary>
        public CardUI GetCardSlot(int index)
        {
            return cardSlots != null && index >= 0 && index < cardSlots.Length ? cardSlots[index] : null;
        }

        /// <summary>Rect holding the offered cards (the onboarding spotlight frames it); the selection panel without slots.</summary>
        public RectTransform CardsArea
        {
            get
            {
                CardUI first = GetCardSlot(0);
                if (first != null && first.transform.parent is RectTransform row) return row;
                return selectionPanel != null ? selectionPanel.transform as RectTransform : null;
            }
        }
        public int FreeRerollsAvailable => freeRerollsAvailable;
        public int BanishChargesAvailable => pickLimitSource != null ? pickLimitSource.BanishChargesRemaining : 0;
        public bool IsBanishVisible => banishCounterText != null && banishCounterText.gameObject.activeSelf;
        public string BanishCounterLabel => banishCounterText != null ? banishCounterText.text : string.Empty;
        public Button GetBanishButton(int index) =>
            banishButtons != null && index >= 0 && index < banishButtons.Length && banishButtons[index] != null
                ? banishButtons[index].Button : null;
        public bool HasRerolledCurrentOffer => hasRerolledThisLevelUp;
        public bool CanFreeReroll =>
            IsActive
            && onRerollCallback != null
            && !hasRerolledThisLevelUp
            && freeRerollsAvailable > 0;

        public bool CanRerollCurrentOffer =>
            onRerollCallback != null
            && !hasRerolledThisLevelUp
            && (freeRerollsAvailable > 0 || (adManager != null && adManager.CanShowRewarded()));

        public string RerollButtonLabel
        {
            get
            {
                if (onRerollCallback == null) return string.Empty;
                if (hasRerolledThisLevelUp) return Loc.Get("ui.levelup.rerolled", "Rerolled");
                if (freeRerollsAvailable > 0) return Loc.Format("ui.levelup.reroll_free", freeRerollsAvailable);
                if (adManager != null && adManager.CanShowRewarded()) return Loc.Get("ui.levelup.reroll_ad", "<sprite name=\"ad\"> Reroll");
                return Loc.Get("ui.levelup.reroll_unavailable", "Reroll unavailable");
            }
        }

        [Inject]
        public void Construct(
            AdManager adManager = null,
            HeroAbilities heroAbilities = null,
            AudioManager audioManager = null,
            HeroExperience heroExperience = null,
            GameInputService gameInput = null,
            InputModeService inputModeService = null,
            InputConfig inputConfig = null,
            GameEventBus eventBus = null,
            RunClock runClock = null,
            RunRulesConfig runRulesConfig = null)
        {
            UnsubscribeInputMode();
            this.adManager = adManager;
            this.heroAbilities = heroAbilities;
            this.audioManager = audioManager;
            this.heroExperience = heroExperience;
            this.gameInput = gameInput;
            this.inputModeService = inputModeService;
            if (inputConfig != null) this.inputConfig = inputConfig;
            if (eventBus != null) this.eventBus = eventBus;
            this.runClock = runClock;
            this.runRulesConfig = runRulesConfig;
            SubscribeInputMode();
        }

        public void SetInputConfig(InputConfig config) => inputConfig = config;
        public void SetUnscaledTimeProviderForTest(System.Func<float> provider) => unscaledTimeProvider = provider;

        private void Awake()
        {
            cachedIsInputLockedCheck ??= IsInputLockedCheck;
            if (inputConfig == null && Application.isPlaying)
            {
                RootServices.TryResolve(out inputConfig);
            }
            if (rerollButton != null)
            {
                rerollButton.onClick.AddListener(OnRerollClicked);
            }
            if (rerollKeyHint != null)
            {
                // Brown key badge on the gold reroll button (mockup 16.12.2026).
                UiTheme theme = UiTheme.Current;
                rerollKeyHint.SetTint(theme.levelUpRerollKeyFill, theme.levelUpRerollKeyRim, theme.levelUpRerollKeyText);
            }
            Hide();
        }

        private void OnDestroy()
        {
            UnsubscribeInputMode();
            if (rerollButton != null)
            {
                rerollButton.onClick.RemoveListener(OnRerollClicked);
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
            RefreshAutoPickLabel();
            if (mode == InputMode.Touch)
            {
                UiFocusHelper.ClearSelection();
            }
            else if (IsActive && !IsInputLocked && UnityEngine.EventSystems.EventSystem.current != null &&
                     UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == null)
            {
                if (IsAbilityCardOpen) abilityCard.FocusClose();
                else FocusFirstCard();
            }
        }

        private void Update()
        {
            TickInputLock();

            if (IsActive && !IsInputLocked && onCardSelectedCallback != null && gameInput != null)
            {
                if (IsAbilityCardOpen)
                {
                    if (gameInput.WasCancelPressedThisFrame() || gameInput.WasPausePressedThisFrame()) abilityCard.Hide();
                }
                else if (gameInput.WasAutoPickPressedThisFrame() && pickLimitSource != null && pickLimitSource.AutoPickAvailable)
                    EnableAutoPick();
                else if (gameInput.WasCardPressedThisFrame(0)) TrySelectSlotByIndex(0);
                else if (gameInput.WasCardPressedThisFrame(1)) TrySelectSlotByIndex(1);
                else if (gameInput.WasCardPressedThisFrame(2)) TrySelectSlotByIndex(2);
                else if (gameInput.WasRerollPressedThisFrame() && CanRerollCurrentOffer) OnRerollClicked();
            }

            if (!isAnimatingCards || !IsActive || cardSlots == null) return;

            animationElapsed += Time.unscaledDeltaTime;
            float duration = Mathf.Max(0.05f, cardBounceDuration);
            bool allDone = true;

            for (int i = 0; i < cardSlots.Length; i++)
            {
                var slot = cardSlots[i];
                if (slot == null || !slot.gameObject.activeSelf) continue;

                float startTime = i * Mathf.Max(0f, cardStaggerDelay);
                float localTime = animationElapsed - startTime;
                float t = Mathf.Clamp01(localTime / duration);

                if (t < 1f)
                {
                    allDone = false;
                }

                float scale = EvaluateBounceScale(t, cardOvershootScale);
                slot.transform.localScale = new Vector3(scale, scale, 1f);
            }

            if (allDone)
            {
                isAnimatingCards = false;
                ResetSlotScales();
            }
        }

        public void ShowCards(
            List<CardData> selectedCards,
            System.Action<CardData> onSelected,
            System.Func<List<CardData>, bool, List<CardData>> onReroll = null,
            int freeRerolls = 0)
        {
            onCardSelectedCallback = onSelected;
            onRerollCallback = onReroll;
            currentCards = selectedCards;
            freeRerollsAvailable = Mathf.Max(0, freeRerolls);
            hasRerolledThisLevelUp = false;

            RefreshSlots();
            RefreshRerollButton();
            RefreshHeader();
            RefreshAutoPickToggle();
            if (buildBar != null)
            {
                buildBar.InspectSlot ??= InspectBuildSlot;
                buildBar.Refresh(heroAbilities);
            }

            if (selectionPanel != null)
                selectionPanel.SetActive(true);
            RefreshBanish();

            if (panelGroup != null)
            {
                panelGroup.interactable = true;
                UiTween.Fade(panelGroup, 0f, 1f, UiTheme.Current.durationNormal);
            }
            if (titleText != null && Application.isPlaying)
            {
                UiTween.Scale(titleText.transform, Vector3.one * 0.6f, Vector3.one, UiTheme.Current.durationSlow, 0f, UiEase.OutBack);
            }

            StartBounceAnimation();
            ArmInputLock();
            PublishOfferShown(isReroll: false);
            OnCardsShown?.Invoke();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// Automation-only card pick: selects a free slot immediately, bypassing input lock and feedback delay.
        /// Never picks ad-gated slots (>= freeCardsCount).
        /// </summary>
        public bool SelectCardForAutomation(int slotIndex)
        {
            if (!IsActive || onCardSelectedCallback == null || currentCards == null) return false;
            if (slotIndex < 0 || slotIndex >= freeCardsCount || slotIndex >= currentCards.Count) return false;

            CardData card = currentCards[slotIndex];
            if (card == null) return false;

            var callback = onCardSelectedCallback;
            PublishCardSelected(card);
            onCardSelectedCallback = null;
            onRerollCallback = null;
            currentCards = null;
            freeRerollsAvailable = 0;
            hasRerolledThisLevelUp = false;

            OnCardChosen?.Invoke();
            Hide();
            callback.Invoke(card);
            return true;
        }

        /// <summary>
        /// Automation-only free reroll: consumes a free reroll if available, bypassing input lock.
        /// Never uses rewarded ad rerolls.
        /// </summary>
        public bool TryFreeRerollForAutomation()
        {
            if (!CanFreeReroll) return false;
            ExecuteReroll(usedFreeReroll: true);
            return true;
        }
#endif

        private void PublishOfferShown(bool isReroll)
        {
            if (eventBus == null || currentCards == null) return;
            int count = currentCards.Count;
            CardData c0 = count > 0 ? currentCards[0] : null;
            CardData c1 = count > 1 ? currentCards[1] : null;
            CardData c2 = count > 2 ? currentCards[2] : null;
            int level = heroExperience != null ? heroExperience.CurrentLevel : 1;
            eventBus.Publish(new CardOfferShownEvent(level, c0, c1, c2, count, freeCardsCount, isReroll));
        }

        private void PublishCardSelected(CardData selectedCard, bool wasAutoPicked = false)
        {
            if (eventBus == null) return;
            int count = currentCards != null ? currentCards.Count : 0;
            CardData c0 = count > 0 ? currentCards[0] : null;
            CardData c1 = count > 1 ? currentCards[1] : null;
            CardData c2 = count > 2 ? currentCards[2] : null;
            int level = heroExperience != null ? heroExperience.CurrentLevel : 1;
            eventBus.Publish(new CardSelectedEvent(level, selectedCard, c0, c1, c2, count, freeCardsCount,
                hasRerolledThisLevelUp, wasAutoPicked));
        }

        private void RefreshAutoPickToggle()
        {
            bool available = pickLimitSource != null && pickLimitSource.AutoPickAvailable && selectionPanel != null;
            if (autoPickToggle == null && available)
            {
                autoPickToggle = new AutoPickToggleUI(selectionPanel.transform, EnableAutoPick, pill: true);
                var rect = autoPickToggle.Rect;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
                rect.anchoredPosition = new Vector2(-26, 220);
                rect.sizeDelta = new Vector2(345, 68);
                var responsive = rect.gameObject.AddComponent<ResponsiveRect>();
                responsive.SetPreset(LayoutMode.Portrait, RectPreset.Capture(rect));
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
                rect.anchoredPosition = new Vector2(-34, -26);
                responsive.SetPreset(LayoutMode.Landscape, RectPreset.Capture(rect));
                responsive.ApplyLayoutMode(responsive.AppliedMode);
            }
            if (autoPickToggle == null) return;
            autoPickToggle.Rect.gameObject.SetActive(available);
            RefreshAutoPickLabel();
        }

        private void RefreshAutoPickLabel()
        {
            if (autoPickToggle == null) return;
            string keyHint = inputModeService?.Mode == InputMode.KeyboardMouse
                ? GameInputService.GetKeyboardKeyLabel(gameInput?.AutoPickAction) : null;
            // The visible offer is manual. Turning auto-pick on immediately resolves it.
            autoPickToggle.Refresh(false, keyHint);
        }

        private void EnableAutoPick()
        {
            if (!IsActive || IsInputLocked || IsAbilityCardOpen || onCardSelectedCallback == null ||
                (adManager != null && adManager.IsShowingAd) || pickLimitSource == null || !pickLimitSource.AutoPickAvailable)
                return;

            int index = pickLimitSource.FindAutoPick(currentCards, freeCardsCount);
            if (index < 0) return;
            pickLimitSource.EnableAutoPick();
            CompleteSelection(currentCards[index], wasAutoPicked: true);
        }

        public bool TrySelectSlotByIndex(int slotIndex)
        {
            if (IsAbilityCardOpen || IsInputLocked || !IsActive || onCardSelectedCallback == null || cardSlots == null || currentCards == null) return false;
            if (slotIndex < 0 || slotIndex >= cardSlots.Length || slotIndex >= currentCards.Count) return false;

            CardUI slot = cardSlots[slotIndex];
            if (slot == null || !slot.gameObject.activeSelf) return false;

            slot.Activate();
            return true;
        }

        public void TickInputLock()
        {
            if (!IsActive) return;
            if (pendingInitialFocus && !IsInputLocked)
            {
                pendingInitialFocus = false;
                FocusFirstCard();
            }
        }

        private bool IsInputLockedCheck() => IsInputLocked;

        private void InspectBuildSlot(AbilityHudSlotUI slot)
        {
            if (IsInputLocked || !IsActive || onCardSelectedCallback == null) return;
            if (abilityCard == null) abilityCard = AbilityCardPopup.Create(selectionPanel.transform);
            abilityCard.Show(slot.CurrentData, heroAbilities, slot.InspectButton);
        }

        private float GetUnscaledTime() => unscaledTimeProvider != null ? unscaledTimeProvider() : Time.unscaledTime;

        private float ResolveInputDelay()
        {
            if (inputConfig != null) return Mathf.Max(0f, inputConfig.cardSelectInputDelay);
            return Application.isPlaying ? 0.4f : 0f;
        }

        private void ArmInputLock()
        {
            float delay = ResolveInputDelay();
            UiFocusHelper.ClearSelection();
            if (delay > 0f)
            {
                inputUnlockTime = GetUnscaledTime() + delay;
                pendingInitialFocus = true;
            }
            else
            {
                inputUnlockTime = 0f;
                pendingInitialFocus = false;
                FocusFirstCard();
            }
        }

        private void FocusFirstCard()
        {
            if (cardSlots == null) return;
            for (int i = 0; i < cardSlots.Length; i++)
            {
                CardUI slot = cardSlots[i];
                if (slot == null || !slot.gameObject.activeSelf || !slot.IsInteractable) continue;
                Button btn = slot.CardButton;
                if (btn != null && btn.interactable)
                {
                    UiFocusHelper.SetFirstSelected(btn, inputModeService);
                    return;
                }
            }
        }

        private void RefreshHeader()
        {
            if (titleText != null) titleText.text = Loc.Get("ui.levelup.title", "LEVEL UP!");
            if (levelText != null && heroExperience != null)
            {
                int lv = heroExperience.CurrentLevel;
                if (LocalizationService.Current.ActiveEntries.ContainsKey("ui.levelup.subtitle"))
                {
                    levelText.text = Loc.Format("ui.levelup.subtitle", lv);
                }
                else
                {
                    int len = UiFormat.WriteString(levelBuffer, 0, Loc.Get("ui.levelup.level_prefix", "Level "));
                    len = UiFormat.WriteInt(levelBuffer, len, lv);
                    levelText.SetCharArray(levelBuffer, 0, len);
                }
            }
        }

        public void Hide()
        {
            abilityCard?.Hide(restoreFocus: false);
            isAnimatingCards = false;
            pendingInitialFocus = false;
            inputUnlockTime = 0f;
            ResetSlotScales();

            if (selectionPanel != null)
                selectionPanel.SetActive(false);

            UiFocusHelper.ClearSelection();
        }

        public void TriggerReroll()
        {
            OnRerollClicked();
        }

        public void SetPickLimitSource(UpgradeManager source) => pickLimitSource = source;

        /// <summary>
        /// Sprint 21.7e: the ability whose element a card shows — the new ability, or the owned active an upgrade
        /// card improves. Null for weapon and stat cards.
        /// </summary>
        public static AbilityData ResolveElementAbility(CardData card, HeroAbilities heroAbilities)
        {
            switch (card)
            {
                case AbilityCardData abilityCard:
                    return abilityCard.abilityData;
                case AbilityModifierCardData modCard when heroAbilities != null && !string.IsNullOrEmpty(modCard.targetAbilityId):
                    ActiveAbility owned = heroAbilities.GetActiveAbilityById(modCard.targetAbilityId);
                    return owned != null ? owned.Data : null;
                default:
                    return null;
            }
        }

        public static string FormatLevelBadge(CardData card, HeroAbilities heroAbilities, out Color badgeColor)
        {
            switch (card)
            {
                case AbilityCardData abilityCard:
                    if (abilityCard.abilityData != null && abilityCard.abilityData.type == AbilityType.Passive)
                    {
                        badgeColor = new Color(0.14f, 0.64f, 0.76f, 1f);
                        return Loc.Get("ui.card.new_passive", "NEW PASSIVE");
                    }
                    if (abilityCard.abilityData != null && abilityCard.abilityData.type == AbilityType.Active)
                    {
                        badgeColor = new Color(0.86f, 0.44f, 0.14f, 1f);
                        return Loc.Get("ui.card.new_active", "NEW ACTIVE");
                    }
                    badgeColor = new Color(0.18f, 0.72f, 0.32f, 1f);
                    return Loc.Get("ui.card.new", "NEW!");

                case AbilityModifierCardData modCard:
                    badgeColor = new Color(0.16f, 0.56f, 0.88f, 1f);
                    int cur = heroAbilities != null ? heroAbilities.GetAbilityLevel(modCard.targetAbilityId) : 0;
                    if (cur > 0)
                    {
                        int next = cur + 1;
                        if (next % ActiveAbility.OVERDRIVE_LEVEL_INTERVAL == 0 &&
                            heroAbilities.GetActiveAbilityById(modCard.targetAbilityId) != null)
                        {
                            badgeColor = new Color(0.95f, 0.72f, 0.14f, 1f);
                            string tierLabel = ActiveAbility.GetOverdriveTierLabel(ActiveAbility.CalculateOverdriveTier(next));
                            return Loc.Format("ui.card.lv_progress_od", cur, next, tierLabel);
                        }
                        if (next >= heroAbilities.MaxAbilityLevel)
                        {
                            // Last upgrade before the Constellation level cap (Path of Mastery raises it).
                            badgeColor = new Color(0.86f, 0.30f, 0.30f, 1f);
                            return Loc.Format("ui.card.lv_progress_od", cur, next, Loc.Get("ui.card.max", "MAX"));
                        }
                        return Loc.Format("ui.card.lv_progress", cur, next);
                    }
                    return Loc.Get("ui.card.upgrade", "UPGRADE");

                case StatUpgradeCardData:
                    badgeColor = new Color(0.45f, 0.35f, 0.72f, 1f);
                    return Loc.Get("ui.card.stat_boost", "STAT BOOST");

                case WeaponUpgradeCardData:
                    int weaponLevel = heroAbilities != null ? heroAbilities.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID) : 0;
                    if (weaponLevel > 0)
                    {
                        int next = weaponLevel + 1;
                        // Weapon passive slot has no Overdrive (21.20h).
                        if (next >= heroAbilities.MaxAbilityLevel)
                        {
                            badgeColor = new Color(0.86f, 0.30f, 0.30f, 1f);
                            return Loc.Format("ui.card.lv_progress_od", weaponLevel, next, Loc.Get("ui.card.max", "MAX"));
                        }
                        badgeColor = new Color(0.16f, 0.56f, 0.88f, 1f);
                        return Loc.Format("ui.card.lv_progress", weaponLevel, next);
                    }
                    badgeColor = new Color(0.14f, 0.64f, 0.76f, 1f);
                    return Loc.Get("ui.card.new_passive", "NEW PASSIVE");

                default:
                    badgeColor = Color.clear;
                    return string.Empty;
            }
        }

        public static string FormatCardDescription(CardData card, RunRulesConfig rules, float runSeconds)
        {
            if (card == null) return string.Empty;
            if (card is StatUpgradeCardData stat && stat.statType == StatType.CoinBag)
            {
                string template = Loc.Desc(card);
                int coins = RunRulesConfig.CalculateCoinBagAmount(rules, runSeconds);
                try
                {
                    return string.Format(template, coins);
                }
                catch (System.FormatException)
                {
                    return template;
                }
            }
            return Loc.Desc(card);
        }

        /// <summary>
        /// Level progress a card grants: a new ability or first weapon upgrade goes 0 → 1, a modifier or subsequent
        /// weapon upgrade cur → cur + 1, both against the current ability level cap. Stat cards have no ability level (cap 0).
        /// </summary>
        public static void GetLevelProgress(CardData card, HeroAbilities heroAbilities, out int current, out int next, out int cap)
        {
            current = 0;
            next = 0;
            cap = 0;
            int maxLevel = heroAbilities != null ? heroAbilities.MaxAbilityLevel : 0;
            switch (card)
            {
                case AbilityCardData:
                    current = 0;
                    next = 1;
                    cap = maxLevel;
                    break;
                case AbilityModifierCardData modCard:
                    current = heroAbilities != null ? heroAbilities.GetAbilityLevel(modCard.targetAbilityId) : 0;
                    if (current <= 0) return;
                    next = current + 1;
                    cap = maxLevel;
                    break;
                case WeaponUpgradeCardData:
                    current = heroAbilities != null ? heroAbilities.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID) : 0;
                    next = current + 1;
                    cap = maxLevel;
                    break;
            }
        }

        public static float EvaluateBounceScale(float normalizedTime, float overshoot = 1.08f)
        {
            float t = Mathf.Clamp01(normalizedTime);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;

            const float peakT = 0.72f;
            if (t < peakT)
            {
                float u = t / peakT;
                float inv = 1f - u;
                return (1f - inv * inv * inv) * overshoot;
            }

            float settleU = (t - peakT) / (1f - peakT);
            float smooth = settleU * settleU * (3f - 2f * settleU);
            return Mathf.Lerp(overshoot, 1f, smooth);
        }

        private void RefreshSlots()
        {
            if (cardSlots == null) return;

            bool adsSupported = adManager == null || adManager.IsAdsAvailable;
            bool canWatchAd = adManager != null && adManager.CanShowRewarded();
            int count = currentCards != null ? currentCards.Count : 0;

            for (int i = 0; i < cardSlots.Length; i++)
            {
                if (cardSlots[i] == null) continue;

                bool requiresAd = i >= freeCardsCount;
                if (requiresAd && !adsSupported)
                {
                    cardSlots[i].gameObject.SetActive(false);
                    continue;
                }

                if (i < count)
                {
                    int slotIndex = i;
                    CardData cardData = currentCards[slotIndex];
                    string badgeLabel = FormatLevelBadge(cardData, heroAbilities, out Color badgeColor);

                    cachedIsInputLockedCheck ??= IsInputLockedCheck;
                    cardSlots[i].gameObject.SetActive(true);
                    cardSlots[i].Setup(
                        cardData,
                        GetSlotClickHandler(slotIndex),
                        requiresAd,
                        canWatchAd,
                        badgeLabel,
                        badgeColor,
                        cachedIsInputLockedCheck,
                        FormatCardDescription(cardData, runRulesConfig, runClock != null ? runClock.Seconds : 0f));
                    GetLevelProgress(cardData, heroAbilities, out int current, out int next, out int cap);
                    cardSlots[i].SetLevelProgress(current, next, cap);
                    AbilityData elementAbility = ResolveElementAbility(cardData, heroAbilities);
                    // Short form: the full "+ water → Steam" line shrank the description of four-reaction cards.
                    cardSlots[i].ShowElement(elementAbility, cardData is AbilityCardData
                        ? ReactionHints.BuildCompactLine(elementAbility,
                            ReactionHints.BuildElementMask(heroAbilities, elementAbility), 0)
                        : null);
                }
                else
                {
                    cardSlots[i].gameObject.SetActive(false);
                }
            }
        }

        private void RefreshRerollButton()
        {
            bool adsSupported = adManager == null || adManager.IsAdsAvailable;
            bool showButton = onRerollCallback != null && (freeRerollsAvailable > 0 || adsSupported);
            if (rerollButton != null)
            {
                rerollButton.gameObject.SetActive(showButton);
                if (showButton)
                {
                    rerollButton.interactable = CanRerollCurrentOffer;
                }
            }

            bool hasFreeBadge = rerollFreeBadge != null;
            bool showFree = showButton && !hasRerolledThisLevelUp && freeRerollsAvailable > 0;
            if (hasFreeBadge) rerollFreeBadge.SetActive(showFree);
            if (rerollIcon != null)
            {
                rerollIcon.gameObject.SetActive(showButton && !hasRerolledThisLevelUp);
            }
            if (rerollFreeBadgeText != null && showFree)
            {
                rerollFreeBadgeText.text = freeRerollsAvailable == 1
                    ? Loc.Get("ui.levelup.free_badge", "FREE")
                    : Loc.Format("ui.levelup.free_badge_multi", freeRerollsAvailable);
            }

            if (rerollButtonText != null && showButton)
            {
                if (!hasFreeBadge)
                {
                    rerollButtonText.text = RerollButtonLabel;
                }
                else if (hasRerolledThisLevelUp)
                {
                    rerollButtonText.text = Loc.Get("ui.levelup.rerolled", "Rerolled");
                }
                else if (freeRerollsAvailable > 0)
                {
                    rerollButtonText.text = Loc.Get("ui.levelup.reroll_cards", "Reroll cards");
                }
                else if (adManager != null && adManager.CanShowRewarded())
                {
                    rerollButtonText.text = Loc.Get("ui.levelup.reroll_ad", "<sprite name=\"ad\"> Reroll");
                }
                else
                {
                    rerollButtonText.text = Loc.Get("ui.levelup.reroll_unavailable", "Reroll unavailable");
                }
            }
            if (rerollKeyHint != null)
            {
                rerollKeyHint.SetAllowed(showButton && CanRerollCurrentOffer);
            }
        }

        private void StartBounceAnimation()
        {
            if (cardSlots == null)
            {
                isAnimatingCards = false;
                return;
            }

            if (!Application.isPlaying)
            {
                isAnimatingCards = false;
                ResetSlotScales();
                return;
            }

            isAnimatingCards = true;
            animationElapsed = 0f;
            for (int i = 0; i < cardSlots.Length; i++)
            {
                if (cardSlots[i] != null && cardSlots[i].gameObject.activeSelf)
                {
                    cardSlots[i].transform.localScale = Vector3.zero;
                }
            }
        }

        private void ResetSlotScales()
        {
            if (cardSlots == null) return;
            for (int i = 0; i < cardSlots.Length; i++)
            {
                if (cardSlots[i] != null)
                {
                    cardSlots[i].transform.localScale = Vector3.one;
                }
            }
        }

        private void OnRerollClicked()
        {
            if (IsInputLocked || onRerollCallback == null || hasRerolledThisLevelUp) return;

            if (freeRerollsAvailable > 0)
            {
                audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
                ExecuteReroll(usedFreeReroll: true);
                return;
            }

            if (adManager != null && adManager.CanShowRewarded())
            {
                audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
                adManager.ShowRewarded(
                    AdPlacement.LevelUpReroll,
                    onRewardGranted: () => ExecuteReroll(usedFreeReroll: false),
                    onFailed: RefreshRerollButton);
                return;
            }

            RefreshRerollButton();
        }

        private void ExecuteReroll(bool usedFreeReroll)
        {
            if (onRerollCallback == null || hasRerolledThisLevelUp) return;

            List<CardData> rerolled = onRerollCallback.Invoke(currentCards, usedFreeReroll);
            if (usedFreeReroll && freeRerollsAvailable > 0)
            {
                freeRerollsAvailable--;
            }

            hasRerolledThisLevelUp = true;
            if (rerolled != null && rerolled.Count > 0)
            {
                currentCards = rerolled;
                RefreshSlots();
                RefreshBanish();
                StartBounceAnimation();
                ArmInputLock();
                PublishOfferShown(isReroll: true);
            }
            RefreshRerollButton();
        }

        private void OnCardClicked(int slotIndex, CardData card)
        {
            if (IsInputLocked || onCardSelectedCallback == null) return;

            bool requiresAd = slotIndex >= freeCardsCount;
            if (!requiresAd)
            {
                audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
                CompleteSelection(card);
                return;
            }

            if (adManager == null || !adManager.CanShowRewarded())
            {
                RefreshSlots();
                return;
            }

            ShowAdForCard(card);
        }

        // One handler per slot, built once: a lambda in RefreshSlots allocated a closure per card on every LevelUp.
        private System.Action<CardData> GetSlotClickHandler(int slotIndex)
        {
            if (cachedSlotClickHandlers == null || cachedSlotClickHandlers.Length != cardSlots.Length)
            {
                cachedSlotClickHandlers = new System.Action<CardData>[cardSlots.Length];
            }

            var handler = cachedSlotClickHandlers[slotIndex];
            if (handler == null)
            {
                handler = clickedCard => OnCardClicked(slotIndex, clickedCard);
                cachedSlotClickHandlers[slotIndex] = handler;
            }
            return handler;
        }

        // Kept apart from OnCardClicked: the lambda captures the card, and C# builds the closure on entry to the
        // method that declares it — in OnCardClicked that was every free pick, not only the card behind an ad.
        private void ShowAdForCard(CardData card)
        {
            cachedRefreshSlots ??= RefreshSlots;
            adManager.ShowRewarded(
                AdPlacement.LevelUpThirdCard,
                onRewardGranted: () => CompleteSelection(card),
                onFailed: cachedRefreshSlots);
        }

        private void CompleteSelection(CardData card, bool wasAutoPicked = false)
        {
            if (onCardSelectedCallback == null) return;

            var callback = onCardSelectedCallback;
            PublishCardSelected(card, wasAutoPicked);
            onCardSelectedCallback = null; // Защита от двойного клика (мультитач на смартфонах)
            onRerollCallback = null;
            currentCards = null;
            freeRerollsAvailable = 0;
            hasRerolledThisLevelUp = false;
            RefreshBanish();

            OnCardChosen?.Invoke();

            if (wasAutoPicked) pickLimitSource?.ShowAutoPickToast(card);

            if (!wasAutoPicked && Application.isPlaying && isActiveAndEnabled && selectFeedbackDuration > 0f)
            {
                PlaySelectFeedback(card);
                StartCoroutine(FinishSelectionAfterFeedback(callback, card));
                return;
            }

            Hide();
            callback.Invoke(card);
        }

        /// <summary>Banish the card in <paramref name="slotIndex"/>: it leaves the run pool and a fresh card takes its slot.</summary>
        public bool TryBanishSlot(int slotIndex)
        {
            if (IsAbilityCardOpen || IsInputLocked || !IsActive || onCardSelectedCallback == null || pickLimitSource == null) return false;
            if (currentCards == null || slotIndex < 0 || slotIndex >= currentCards.Count) return false;
            if (adManager != null && adManager.IsShowingAd) return false;

            if (!pickLimitSource.TryBanish(currentCards[slotIndex], currentCards, out CardData replacement)) return false;

            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            currentCards[slotIndex] = replacement;
            RefreshSlots();
            RefreshBanish();
            PublishOfferShown(isReroll: true);

            CardUI slot = GetCardSlot(slotIndex);
            if (slot != null && Application.isPlaying)
            {
                UiTween.Scale(slot.transform, Vector3.one * 0.85f, Vector3.one, UiTheme.Current.durationNormal, 0f, UiEase.OutBack);
            }
            // Keep keyboard / gamepad focus on the same card when the banish button disappears.
            if (BanishChargesAvailable <= 0 && slot != null && slot.CardButton != null)
            {
                UiFocusHelper.SetFirstSelected(slot.CardButton, inputModeService);
            }
            return true;
        }

        private void EnsureBanishUi()
        {
            if (banishButtons != null || cardSlots == null) return;
            UiTheme theme = UiTheme.Current;
            banishButtons = new ThemedButton[cardSlots.Length];
            for (int i = 0; i < cardSlots.Length; i++)
            {
                CardUI slot = cardSlots[i];
                if (slot == null) continue;
                banishButtons[i] = CreateBanishButton(slot.transform, i, theme);
            }

            Transform counterParent = cardSlots.Length > 0 && cardSlots[0] != null ? cardSlots[0].transform.parent : null;
            if (counterParent == null) return;
            var counterGo = new GameObject("BanishCounter", typeof(RectTransform));
            counterGo.layer = counterParent.gameObject.layer;
            var rt = (RectTransform)counterGo.transform;
            rt.SetParent(counterParent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 6f);
            rt.sizeDelta = new Vector2(0f, 44f);
            if (counterGo.AddComponent<LayoutElement>() is LayoutElement le) le.ignoreLayout = true;
            var text = counterGo.AddComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            text.richText = true;
            text.spriteAsset = theme != null ? theme.iconSpriteAsset : null;
            counterGo.AddComponent<ThemedText>().Configure(UiTextStyle.Caption);
            banishCounterText = text;
            counterGo.SetActive(false);
        }

        private ThemedButton CreateBanishButton(Transform parent, int slotIndex, UiTheme theme)
        {
            var go = new GameObject("BanishButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-BANISH_BUTTON_INSET, -BANISH_BUTTON_INSET);
            rt.sizeDelta = new Vector2(BANISH_BUTTON_SIZE, BANISH_BUTTON_SIZE);
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var face = go.GetComponent<Image>();
            var button = go.GetComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(() => TryBanishSlot(slotIndex));

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.layer = go.layer;
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.SetParent(rt, false);
            iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = new Vector2(0f, 3f);
            iconRt.sizeDelta = new Vector2(BANISH_ICON_SIZE, BANISH_ICON_SIZE);
            var icon = iconGo.GetComponent<Image>();
            icon.sprite = theme != null ? theme.iconBan : null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var themed = go.AddComponent<ThemedButton>();
            themed.SetStyle(ButtonStyle.Danger);
            themed.SetIcon(icon);
            themed.BindInputMode(inputModeService);
            go.SetActive(false);
            return themed;
        }

        private void RefreshBanish()
        {
            int charges = BanishChargesAvailable;
            bool show = charges > 0 && IsActive && onCardSelectedCallback != null && currentCards != null;
            if (!show && banishButtons == null) return;
            EnsureBanishUi();
            if (banishButtons == null) return;

            int count = currentCards != null ? currentCards.Count : 0;
            for (int i = 0; i < banishButtons.Length; i++)
            {
                ThemedButton b = banishButtons[i];
                if (b == null) continue;
                bool slotVisible = show && i < count && cardSlots[i] != null && cardSlots[i].gameObject.activeSelf;
                if (b.gameObject.activeSelf != slotVisible) b.gameObject.SetActive(slotVisible);
                if (slotVisible) b.transform.SetAsLastSibling();
                // 21.12: the level badge and the NEW sticker step out from under the button.
                if (cardSlots[i] != null) cardSlots[i].SetHeaderRightReserve(slotVisible ? BanishHeaderReserve : 0f);
            }

            if (banishCounterText == null) return;
            banishCounterText.gameObject.SetActive(show);
            if (show)
            {
                banishCounterText.color = UiTheme.Current.textSecondary;
                banishCounterText.text = Loc.Format("ui.levelup.banish_counter", charges);
            }
        }

        /// <summary>Chosen card "punches", the others fade (Sprint 13.4).</summary>
        private void PlaySelectFeedback(CardData card)
        {
            isAnimatingCards = false;
            ResetSlotScales();
            if (panelGroup != null) panelGroup.interactable = false;
            if (cardSlots == null) return;
            for (int i = 0; i < cardSlots.Length; i++)
            {
                CardUI slot = cardSlots[i];
                if (slot == null || !slot.gameObject.activeSelf) continue;
                if (slot.CurrentData == card) UiTween.Punch(slot.transform, 0.1f, selectFeedbackDuration);
                else slot.SetDimmed(true);
            }
        }

        private System.Collections.IEnumerator FinishSelectionAfterFeedback(System.Action<CardData> callback, CardData card)
        {
            yield return new WaitForSecondsRealtime(selectFeedbackDuration);
            Hide();
            callback.Invoke(card);
        }
    }
}
