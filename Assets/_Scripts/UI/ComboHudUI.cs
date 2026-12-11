using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;

namespace ProjectB.UI
{
    public class ComboHudUI : MonoBehaviour
    {
        private static readonly string[] CachedComboLabels = BuildComboLabels(501);
        // Index = milestone tier; percents come from ComboConfig (via the tracker), text from localization.
        private string[] cachedBonusLabels = new string[ComboConfig.DefaultMilestoneCount + 1];


        [SerializeField] private GameObject rootContainer;
        [SerializeField] private TextMeshProUGUI comboText;
        [SerializeField] private TextMeshProUGUI bonusText;

        [Header("Expiry and reset")]
        [SerializeField] private CanvasGroup fadeGroup;
        [SerializeField] private Image timerFill;
        [SerializeField, Min(0.01f)] private float resetDuration = 0.18f;
        [Tooltip("Remaining combo time (0..1) below which the counter starts blinking.")]
        [SerializeField, Range(0.05f, 1f)] private float blinkStartThreshold = 0.35f;
        [SerializeField, Range(0f, 1f)] private float blinkMinAlpha = 0.3f;
        [Tooltip("Blink rate (Hz) when blinking starts and right before the combo expires.")]
        [SerializeField, Min(0.1f)] private float blinkRateStart = 1.5f;
        [SerializeField, Min(0.1f)] private float blinkRateEnd = 4f;

        /// <summary>
        /// Seconds (unscaled) between rewrites of a climbing count: in a dense fight the combo grows by a kill every
        /// frame or two, and each rewrite lays the label out again. The punch still answers every kill.
        /// </summary>
        public const float MinComboRewriteInterval = 0.1f;

        private RunComboTracker comboTracker;
        private UiCountPacer comboPacer;
        private bool isSubscribed;
        private float blinkPhase;
        private float punchScale = 1f;
        private float resetRemaining;
        private int lastDisplayedCombo = -1;
        private int lastDisplayedTier = -1;
        private Action cachedLanguageChanged;

        private static string[] BuildComboLabels(int count)
        {
            var arr = new string[count];
            for (int i = 0; i < count; i++)
            {
                arr[i] = $"x{i}";
            }
            return arr;
        }

        public static string GetCachedComboLabel(int combo)
        {
            if (combo >= 0 && combo < CachedComboLabels.Length)
            {
                return CachedComboLabels[combo];
            }
            return $"x{combo}";
        }

        [Inject]
        public void Construct(RunComboTracker comboTracker)
        {
            this.comboTracker = comboTracker;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void Awake()
        {
            // Timer bar, punch and expiry blink run every frame of a combo: a nested canvas keeps them from
            // re-batching the whole HUD.
            UiCanvasIsolation.Isolate(gameObject);
            if (rootContainer != null)
            {
                rootContainer.SetActive(false);
            }
        }

        private void Start()
        {
            Subscribe();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            RefreshBonusLabels();
            cachedLanguageChanged ??= HandleLanguageChanged;
            LocalizationService.Current.LanguageChanged -= cachedLanguageChanged;
            LocalizationService.Current.LanguageChanged += cachedLanguageChanged;

            if (comboTracker != null && !isSubscribed)
            {
                comboTracker.OnComboChanged += HandleComboChanged;
                isSubscribed = true;
            }
            RefreshDisplay();
        }

        private void Unsubscribe()
        {
            if (cachedLanguageChanged != null)
            {
                LocalizationService.Current.LanguageChanged -= cachedLanguageChanged;
            }
            if (comboTracker != null && isSubscribed)
            {
                comboTracker.OnComboChanged -= HandleComboChanged;
                isSubscribed = false;
            }
        }

        private void HandleLanguageChanged()
        {
            RefreshBonusLabels();
            lastDisplayedTier = -1;
            RefreshDisplay();
        }

        private void RefreshBonusLabels()
        {
            int tiers = comboTracker != null ? comboTracker.MilestoneTierCount : ComboConfig.DefaultMilestoneCount;
            if (cachedBonusLabels.Length != tiers + 1) cachedBonusLabels = new string[tiers + 1];
            cachedBonusLabels[0] = string.Empty;
            for (int tier = 1; tier <= tiers; tier++)
            {
                float percent = comboTracker != null
                    ? comboTracker.GetBonusPercentForTier(tier)
                    : ComboConfig.GetDefaultBonusPercentForTier(tier);
                cachedBonusLabels[tier] = percent > 0f ? Loc.Format("ui.hud.combo_bonus", Mathf.RoundToInt(percent)) : string.Empty;
            }
        }

        private void HandleComboChanged(int combo, int tier, float bonusPercent)
        {
            if (combo == 0 && lastDisplayedCombo >= 2 && rootContainer != null && fadeGroup != null)
            {
                resetRemaining = resetDuration;
                // The fade shows the final count, even if the paced label had not caught up with it yet.
                WriteComboLabel(lastDisplayedCombo, force: true);
                lastDisplayedCombo = 0;
                SetTimer(0f);
                fadeGroup.alpha = 1f;
                return;
            }
            if (combo >= 2 && combo > lastDisplayedCombo)
            {
                punchScale = 1.24f;
            }
            RefreshDisplay();
        }

        private void Update()
        {
            if (comboTracker == null || rootContainer == null || !rootContainer.activeSelf) return;

            if (resetRemaining > 0f)
            {
                resetRemaining = Mathf.Max(0f, resetRemaining - Time.deltaTime);
                float remaining = resetRemaining / resetDuration;
                fadeGroup.alpha = remaining;
                float scale = Mathf.Lerp(0.85f, 1f, remaining);
                rootContainer.transform.localScale = new Vector3(scale, scale, 1f);
                if (resetRemaining == 0f) RefreshDisplay();
                return;
            }

            WriteComboLabel(comboTracker.CurrentCombo, force: false);
            float time = comboTracker.NormalizedRemainingTime;
            SetTimer(time);
            UpdateExpiryBlink(time);

            if (punchScale > 1.001f)
            {
                punchScale = Mathf.Lerp(punchScale, 1f, Mathf.Clamp01(Time.unscaledDeltaTime * 10f));
                rootContainer.transform.localScale = new Vector3(punchScale, punchScale, 1f);
            }
            else if (punchScale != 1f)
            {
                punchScale = 1f;
                rootContainer.transform.localScale = Vector3.one;
            }
        }

        private void SetTimer(float remaining)
        {
            if (timerFill != null) timerFill.rectTransform.localScale = new Vector3(remaining, 1f, 1f);
        }

        private void UpdateExpiryBlink(float remaining)
        {
            if (fadeGroup == null) return;

            if (remaining >= blinkStartThreshold)
            {
                blinkPhase = 0f;
                if (fadeGroup.alpha != 1f) fadeGroup.alpha = 1f;
                return;
            }

            // Scaled time: the blink freezes with the combo timer on pause / level-up.
            float urgency = 1f - Mathf.Clamp01(remaining / blinkStartThreshold);
            float rate = Mathf.Lerp(blinkRateStart, blinkRateEnd, urgency);
            blinkPhase = Mathf.Repeat(blinkPhase + Time.deltaTime * rate, 1f);
            float wave = 0.5f + 0.5f * Mathf.Cos(blinkPhase * 2f * Mathf.PI);
            fadeGroup.alpha = Mathf.Lerp(blinkMinAlpha, 1f, wave);
        }

        public void RefreshDisplay()
        {
            int combo = comboTracker != null ? comboTracker.CurrentCombo : 0;
            int tier = comboTracker != null ? comboTracker.CurrentMilestoneTier : 0;
            bool visible = combo >= 2;
            if (!visible && resetRemaining > 0f) return;
            resetRemaining = 0f;

            if (rootContainer != null && rootContainer.activeSelf != visible)
            {
                rootContainer.SetActive(visible);
                if (!visible)
                {
                    punchScale = 1f;
                    rootContainer.transform.localScale = Vector3.one;
                }
            }

            if (!visible)
            {
                lastDisplayedCombo = combo;
                lastDisplayedTier = tier;
                return;
            }

            Color tierColor = GetTierColor(tier);
            if (timerFill != null) timerFill.color = tierColor;

            lastDisplayedCombo = combo;
            WriteComboLabel(combo, force: false);
            if (comboText != null)
            {
                comboText.color = tierColor;
            }

            if (bonusText != null && tier != lastDisplayedTier)
            {
                lastDisplayedTier = tier;
                string bonusLabel = tier >= 0 && tier < cachedBonusLabels.Length
                    ? cachedBonusLabels[tier]
                    : string.Empty;
                bonusText.text = bonusLabel;
                bonusText.gameObject.SetActive(!string.IsNullOrEmpty(bonusLabel));
            }
            if (bonusText != null)
            {
                bonusText.color = UiTheme.Current.textPrimary;
            }

            float time = comboTracker.NormalizedRemainingTime;
            SetTimer(time);
            UpdateExpiryBlink(time);
        }

        /// <summary>The count label, paced by <see cref="MinComboRewriteInterval"/> while it climbs (Update catches up).</summary>
        private void WriteComboLabel(int combo, bool force)
        {
            if (comboText == null || combo < 2) return;
            if (force) comboPacer.Clear();
            if (comboPacer.ShouldWrite(combo, Time.unscaledTime, MinComboRewriteInterval))
                comboText.text = GetCachedComboLabel(combo);
        }

        private static Color GetTierColor(int tier)
        {
            UiTheme theme = UiTheme.Current;
            return tier switch
            {
                1 => theme.gold,
                2 => theme.warning,
                3 => theme.danger,
                4 => theme.rarityEpic,
                _ => theme.gold
            };
        }
    }
}
