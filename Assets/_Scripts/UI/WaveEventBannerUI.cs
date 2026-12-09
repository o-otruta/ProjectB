using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.Enemies;

namespace ProjectB.UI
{
    /// <summary>
    /// Two-phase HUD banner announcing active Wave Events and Wave Mutators (Sprint 20):
    /// shows an expanded announcement card for <see cref="announceDuration"/> seconds, then collapses in-place
    /// into a compact status chip (both Portrait and Landscape) so it stays legible without blocking the arena.
    /// Zero GC allocations during Update.
    /// </summary>
    public class WaveEventBannerUI : MonoBehaviour, ILayoutModeConsumer
    {
        private readonly string[] cachedSecondsLabels = new string[61];
        private readonly string[] cachedMutatorWaveLabels = new string[8];
        private readonly string[] cachedAmbushLabels =
        {
            "CLEARED!",
            "1/3 LEFT",
            "2/3 LEFT",
            "3/3 LEFT"
        };


        [SerializeField] private GameObject bannerRoot;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Outline borderOutline;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI subtitleText;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private Image progressFillImage;
        [SerializeField] private RectTransform progressBarRoot;

        [Header("Two-Phase Collapse")]
        [SerializeField, Min(0f)] private float announceDuration = 2f;
        [SerializeField, Min(0.05f)] private float collapseDuration = 0.25f;
        [SerializeField] private Vector2 portraitExpandedSize = new Vector2(820f, 176f);
        [SerializeField] private Vector2 portraitCompactSize = new Vector2(640f, 72f);
        [SerializeField] private Vector2 landscapeExpandedSize = new Vector2(420f, 128f);
        [SerializeField] private Vector2 landscapeCompactSize = new Vector2(380f, 64f);

        private WaveEventManager waveEventManager;
        private GameEventBus eventBus;
        private bool isSubscribed;
        private WaveEventType activeType = WaveEventType.None;
        private WaveMutatorType activeMutatorType = WaveMutatorType.None;
        private float punchScale = 1f;
        private int lastDisplayedSeconds = -1;
        private int lastDisplayedRemainingElites = -1;
        private int lastDisplayedRemainingWaves = -1;
        private Action cachedLanguageChanged;
        private LayoutMode currentLayoutMode = LayoutMode.Portrait;
        private LayoutModeBinding layoutBinding;
        private bool isCompact;
        private float announceRemaining;
        private float collapseBlend;
        private bool layoutDirty;

        public bool IsCompact => isCompact;
        public float AnnounceDuration => announceDuration;
        public LayoutMode CurrentLayoutMode => currentLayoutMode;

        public string GetCachedSecondsLabel(int seconds)
        {
            if (string.IsNullOrEmpty(cachedSecondsLabels[0])) RefreshLocalizedLabels();
            if (seconds >= 0 && seconds < cachedSecondsLabels.Length)
            {
                return cachedSecondsLabels[seconds];
            }
            return cachedSecondsLabels[cachedSecondsLabels.Length - 1];
        }

        public string GetCachedMutatorWaveLabel(int waves)
        {
            if (string.IsNullOrEmpty(cachedMutatorWaveLabels[0])) RefreshLocalizedLabels();
            if (waves >= 0 && waves < cachedMutatorWaveLabels.Length)
            {
                return cachedMutatorWaveLabels[waves];
            }
            return cachedMutatorWaveLabels[cachedMutatorWaveLabels.Length - 1];
        }

        private void RefreshLocalizedLabels()
        {
            string secUnit = Loc.Get("ui.unit.seconds", "s");
            for (int i = 0; i < cachedSecondsLabels.Length; i++)
            {
                cachedSecondsLabels[i] = $"{i}{secUnit}";
            }
            for (int i = 0; i < cachedMutatorWaveLabels.Length; i++)
            {
                cachedMutatorWaveLabels[i] = i == 1
                    ? Loc.Format("mutator.waves_left.one", i)
                    : Loc.Format("mutator.waves_left.many", i);
            }
            cachedAmbushLabels[0] = Loc.Get("event.ambush.cleared", "CLEARED!");
            cachedAmbushLabels[1] = Loc.Format("event.ambush.left", 1);
            cachedAmbushLabels[2] = Loc.Format("event.ambush.left", 2);
            cachedAmbushLabels[3] = Loc.Format("event.ambush.left", 3);
        }

        private void HandleLanguageChanged()
        {
            RefreshLocalizedLabels();
            lastDisplayedSeconds = -1;
            lastDisplayedRemainingElites = -1;
            lastDisplayedRemainingWaves = -1;
        }

        [Inject]
        public void Construct(WaveEventManager waveEventManager, GameEventBus eventBus)
        {
            this.waveEventManager = waveEventManager;
            this.eventBus = eventBus;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void Awake()
        {
            var graphics = GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                {
                    graphics[i].raycastTarget = false;
                }
            }
            // The event bar shrinks every frame while an event runs.
            UiCanvasIsolation.Isolate(gameObject);
            Hide();
        }

        private void Start()
        {
            Subscribe();
        }

        private void OnEnable()
        {
            layoutBinding ??= new LayoutModeBinding(ApplyLayoutMode);
            if (layoutBinding.Enable())
            {
                currentLayoutMode = layoutBinding.Service.Mode;
            }
            Subscribe();
            if (bannerRoot != null && bannerRoot.activeSelf)
            {
                ApplyVisualPhase(isCompact, snap: true);
            }
        }

        private void OnDisable()
        {
            layoutBinding?.Disable();
            Unsubscribe();
        }

        public void ApplyLayoutMode(LayoutMode mode)
        {
            currentLayoutMode = mode;
            layoutDirty = true;
            if (bannerRoot != null && bannerRoot.activeSelf)
            {
                ApplyVisualPhase(isCompact, snap: true);
            }
        }

        private void Subscribe()
        {
            RefreshLocalizedLabels();
            cachedLanguageChanged ??= HandleLanguageChanged;
            LocalizationService.Current.LanguageChanged -= cachedLanguageChanged;
            LocalizationService.Current.LanguageChanged += cachedLanguageChanged;

            if (eventBus != null && !isSubscribed)
            {
                eventBus.Subscribe<WaveEventStartedEvent>(OnWaveEventStarted);
                eventBus.Subscribe<WaveEventEndedEvent>(OnWaveEventEnded);
                eventBus.Subscribe<WaveMutatorStartedEvent>(OnWaveMutatorStarted);
                eventBus.Subscribe<WaveMutatorEndedEvent>(OnWaveMutatorEnded);
                eventBus.Subscribe<GameOverEvent>(OnGameOver);
                isSubscribed = true;
            }
        }

        private void Unsubscribe()
        {
            if (cachedLanguageChanged != null)
            {
                LocalizationService.Current.LanguageChanged -= cachedLanguageChanged;
            }
            if (eventBus != null && isSubscribed)
            {
                eventBus.Unsubscribe<WaveEventStartedEvent>(OnWaveEventStarted);
                eventBus.Unsubscribe<WaveEventEndedEvent>(OnWaveEventEnded);
                eventBus.Unsubscribe<WaveMutatorStartedEvent>(OnWaveMutatorStarted);
                eventBus.Unsubscribe<WaveMutatorEndedEvent>(OnWaveMutatorEnded);
                eventBus.Unsubscribe<GameOverEvent>(OnGameOver);
                isSubscribed = false;
            }
        }

        private void OnWaveEventStarted(WaveEventStartedEvent evt)
        {
            activeMutatorType = WaveMutatorType.None;
            activeType = evt.EventType;
            lastDisplayedSeconds = -1;
            lastDisplayedRemainingElites = -1;
            lastDisplayedRemainingWaves = -1;
            punchScale = currentLayoutMode == LayoutMode.Landscape ? 1.07f : 1.12f;
            isCompact = false;
            announceRemaining = announceDuration;
            collapseBlend = 0f;
            layoutDirty = false;

            if (bannerRoot != null)
            {
                bannerRoot.SetActive(true);
                bannerRoot.transform.localScale = new Vector3(punchScale, punchScale, 1f);
            }

            ApplyVisualPhase(compact: false, snap: true);

            Color accent = GetEventAccentColor(evt.EventType);
            if (borderOutline != null) borderOutline.effectColor = accent;
            if (backgroundImage != null)
            {
                UiTheme theme = UiTheme.Current;
                backgroundImage.color = evt.EventType == WaveEventType.BloodMoon
                    ? UiTheme.WithAlpha(UiTheme.Shade(theme.danger, 0.22f), 0.94f)
                    : UiTheme.WithAlpha(theme.surface, 0.94f);
            }
            if (titleText != null)
            {
                titleText.text = string.IsNullOrEmpty(evt.Title) ? Loc.Get("event.default_title", "WAVE EVENT") : evt.Title;
                titleText.color = accent;
            }
            if (subtitleText != null)
            {
                subtitleText.text = evt.Subtitle ?? string.Empty;
            }
            if (progressFillImage != null)
            {
                progressFillImage.color = accent;
                progressFillImage.fillAmount = 1f;
            }

            RefreshStatusText();
        }

        private void OnWaveEventEnded(WaveEventEndedEvent _)
        {
            if (activeMutatorType == WaveMutatorType.None)
            {
                Hide();
            }
            else
            {
                activeType = WaveEventType.None;
                lastDisplayedSeconds = -1;
                lastDisplayedRemainingElites = -1;
            }
        }

        private void OnWaveMutatorStarted(WaveMutatorStartedEvent evt)
        {
            activeType = WaveEventType.None;
            activeMutatorType = evt.MutatorType;
            lastDisplayedSeconds = -1;
            lastDisplayedRemainingElites = -1;
            lastDisplayedRemainingWaves = -1;
            punchScale = currentLayoutMode == LayoutMode.Landscape ? 1.07f : 1.12f;
            isCompact = false;
            announceRemaining = announceDuration;
            collapseBlend = 0f;
            layoutDirty = false;

            if (bannerRoot != null)
            {
                bannerRoot.SetActive(true);
                bannerRoot.transform.localScale = new Vector3(punchScale, punchScale, 1f);
            }

            ApplyVisualPhase(compact: false, snap: true);

            Color accent = GetMutatorAccentColor(evt.MutatorType);
            if (borderOutline != null) borderOutline.effectColor = accent;
            if (backgroundImage != null)
            {
                UiTheme theme = UiTheme.Current;
                backgroundImage.color = UiTheme.WithAlpha(theme.surfaceRaised, 0.94f);
            }
            if (titleText != null)
            {
                titleText.text = string.IsNullOrEmpty(evt.Title) ? Loc.Get("event.default_title", "WAVE EVENT") : evt.Title;
                titleText.color = accent;
            }
            if (subtitleText != null)
            {
                subtitleText.text = evt.Subtitle ?? string.Empty;
            }
            if (progressFillImage != null)
            {
                progressFillImage.color = accent;
                progressFillImage.fillAmount = 1f;
            }

            RefreshStatusText();
        }

        private void OnWaveMutatorEnded(WaveMutatorEndedEvent _)
        {
            if (activeType == WaveEventType.None)
            {
                Hide();
            }
            else
            {
                activeMutatorType = WaveMutatorType.None;
                lastDisplayedRemainingWaves = -1;
            }
        }

        private void OnGameOver(GameOverEvent _)
        {
            Hide();
        }

        private void Update()
        {
            TickBanner(Time.deltaTime, Time.unscaledDeltaTime);
        }

        public void TickBanner(float gameplayDeltaTime, float unscaledDeltaTime)
        {
            if ((activeType == WaveEventType.None && activeMutatorType == WaveMutatorType.None) || bannerRoot == null || !bannerRoot.activeSelf) return;

            if (layoutDirty)
            {
                layoutDirty = false;
                ApplyVisualPhase(isCompact, snap: true);
            }

            if (punchScale > 1.001f)
            {
                punchScale = Mathf.Lerp(punchScale, 1f, Mathf.Clamp01(unscaledDeltaTime * 9f));
                bannerRoot.transform.localScale = new Vector3(punchScale, punchScale, 1f);
            }
            else if (punchScale != 1f)
            {
                punchScale = 1f;
                bannerRoot.transform.localScale = Vector3.one;
            }

            if (!isCompact)
            {
                if (announceDuration <= 0f)
                {
                    EnterCompactPhase(snap: true);
                }
                else if (gameplayDeltaTime > 0f)
                {
                    announceRemaining -= gameplayDeltaTime;
                    if (announceRemaining <= 0f)
                    {
                        EnterCompactPhase(snap: false);
                    }
                }
            }
            else if (collapseBlend < 1f)
            {
                float step = collapseDuration > 0f ? Mathf.Max(0f, unscaledDeltaTime) / collapseDuration : 1f;
                collapseBlend = Mathf.MoveTowards(collapseBlend, 1f, step);
                ApplyBannerRootSize(UiTween.Evaluate(UiEase.OutCubic, collapseBlend));
            }

            RefreshStatusText();
        }

        private void EnterCompactPhase(bool snap)
        {
            isCompact = true;
            collapseBlend = snap ? 1f : 0f;
            ApplyChildLayout(compact: true);
            if (snap)
            {
                ApplyBannerRootSize(1f);
            }
        }

        private void ApplyVisualPhase(bool compact, bool snap)
        {
            isCompact = compact;
            collapseBlend = compact ? 1f : 0f;
            ApplyChildLayout(compact);
            if (snap || !compact)
            {
                ApplyBannerRootSize(compact ? 1f : 0f);
            }
        }

        private Vector2 GetExpandedSize()
        {
            return currentLayoutMode == LayoutMode.Landscape ? landscapeExpandedSize : portraitExpandedSize;
        }

        private Vector2 GetCompactSize()
        {
            return currentLayoutMode == LayoutMode.Landscape ? landscapeCompactSize : portraitCompactSize;
        }

        private void ApplyBannerRootSize(float compactT)
        {
            if (transform is not RectTransform rt) return;
            Vector2 expanded = GetExpandedSize();
            Vector2 compact = GetCompactSize();
            rt.sizeDelta = Vector2.LerpUnclamped(expanded, compact, Mathf.Clamp01(compactT));
        }

        private RectTransform ResolveProgressBarRoot()
        {
            if (progressBarRoot != null) return progressBarRoot;
            if (progressFillImage != null && bannerRoot != null)
            {
                Transform parent = progressFillImage.transform.parent;
                if (parent != null && parent != bannerRoot.transform && parent != transform)
                {
                    return parent as RectTransform;
                }
            }
            return null;
        }

        private void ApplyChildLayout(bool compact)
        {
            bool landscape = currentLayoutMode == LayoutMode.Landscape;
            RectTransform barRoot = ResolveProgressBarRoot();

            if (subtitleText != null)
            {
                bool showSub = !compact;
                if (subtitleText.gameObject.activeSelf != showSub)
                {
                    subtitleText.gameObject.SetActive(showSub);
                }
            }

            if (!landscape && !compact)
            {
                ConfigureText(titleText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -12f), new Vector2(-40f, 56f), TextAlignmentOptions.Center, 24f, 46f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                ConfigureText(subtitleText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -70f), new Vector2(-40f, 34f), TextAlignmentOptions.Center, 16f, 26f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                ConfigureText(statusText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -106f), new Vector2(-40f, 30f), TextAlignmentOptions.Center, 16f, 24f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
                SetRect(barRoot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 16f), new Vector2(-72f, 16f));
            }
            else if (!landscape && compact)
            {
                ConfigureText(titleText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(-78f, -10f), new Vector2(-204f, 34f), TextAlignmentOptions.MidlineLeft, 16f, 26f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                ConfigureText(statusText, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-22f, -10f), new Vector2(176f, 34f), TextAlignmentOptions.MidlineRight, 16f, 24f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
                SetRect(barRoot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 14f), new Vector2(-44f, 8f));
            }
            else if (landscape && !compact)
            {
                ConfigureText(titleText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -10f), new Vector2(-32f, 36f), TextAlignmentOptions.Center, 18f, 30f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                ConfigureText(subtitleText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -46f), new Vector2(-32f, 30f), TextAlignmentOptions.Center, 12f, 19f,
                    TextWrappingModes.Normal, TextOverflowModes.Ellipsis);
                ConfigureText(statusText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -78f), new Vector2(-32f, 24f), TextAlignmentOptions.Center, 14f, 20f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
                SetRect(barRoot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 15f), new Vector2(-36f, 9f));
            }
            else
            {
                ConfigureText(titleText, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(-64f, -9f), new Vector2(-164f, 30f), TextAlignmentOptions.MidlineLeft, 13f, 21f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Ellipsis);
                ConfigureText(statusText, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(-16f, -9f), new Vector2(136f, 30f), TextAlignmentOptions.MidlineRight, 13f, 20f,
                    TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
                SetRect(barRoot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 14f), new Vector2(-34f, 7f));
            }
        }

        private static void ConfigureText(
            TMP_Text tmp,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            TextAlignmentOptions alignment,
            float minSize,
            float maxSize,
            TextWrappingModes wrap,
            TextOverflowModes overflow)
        {
            if (tmp == null) return;
            SetRect(tmp.rectTransform, anchorMin, anchorMax, pivot, anchoredPos, sizeDelta);
            tmp.alignment = alignment;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = minSize;
            tmp.fontSizeMax = maxSize;
            tmp.textWrappingMode = wrap;
            tmp.overflowMode = overflow;
        }

        private static void SetRect(
            RectTransform rt,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPos,
            Vector2 sizeDelta)
        {
            if (rt == null) return;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
        }

        private void RefreshStatusText()
        {
            if (waveEventManager == null) return;

            if (activeMutatorType != WaveMutatorType.None)
            {
                int remaining = Mathf.Max(0, waveEventManager.MutatorWavesRemaining);
                int total = Mathf.Max(1, waveEventManager.MutatorTotalWaves);
                if (statusText != null && remaining != lastDisplayedRemainingWaves)
                {
                    lastDisplayedRemainingWaves = remaining;
                    statusText.text = GetCachedMutatorWaveLabel(remaining);
                }
                if (progressFillImage != null)
                {
                    progressFillImage.fillAmount = Mathf.Clamp01((float)remaining / total);
                }
                return;
            }

            if (activeType == WaveEventType.EliteAmbush)
            {
                int remaining = Mathf.Clamp(waveEventManager.AmbushRemainingElites, 0, cachedAmbushLabels.Length - 1);
                int total = Mathf.Max(1, waveEventManager.AmbushTotalElites);
                if (statusText != null && remaining != lastDisplayedRemainingElites)
                {
                    lastDisplayedRemainingElites = remaining;
                    statusText.text = cachedAmbushLabels[remaining];
                }
                if (progressFillImage != null)
                {
                    progressFillImage.fillAmount = Mathf.Clamp01((float)remaining / total);
                }
                return;
            }

            int secs = Mathf.Max(0, Mathf.CeilToInt(waveEventManager.RemainingTime));
            if (statusText != null && secs != lastDisplayedSeconds)
            {
                lastDisplayedSeconds = secs;
                statusText.text = GetCachedSecondsLabel(secs);
            }
            if (progressFillImage != null)
            {
                // The timer drains every frame; pixel steps rebuild the bar only when its edge visibly moves.
                UiFill.SetPixelStep(progressFillImage, waveEventManager.NormalizedRemainingTime);
            }
        }

        public void Hide()
        {
            activeType = WaveEventType.None;
            activeMutatorType = WaveMutatorType.None;
            lastDisplayedSeconds = -1;
            lastDisplayedRemainingElites = -1;
            lastDisplayedRemainingWaves = -1;
            punchScale = 1f;
            isCompact = false;
            announceRemaining = 0f;
            collapseBlend = 0f;
            layoutDirty = false;
            if (bannerRoot != null)
            {
                bannerRoot.transform.localScale = Vector3.one;
                bannerRoot.SetActive(false);
            }
        }

        public static Color GetMutatorAccentColor(WaveMutatorType type)
        {
            UiTheme theme = UiTheme.Current;
            return type switch
            {
                WaveMutatorType.Fog => theme.passiveSlot,
                WaveMutatorType.EliteSurge => theme.rarityEpic,
                WaveMutatorType.GlassHorde => theme.warning,
                _ => theme.textPrimary
            };
        }

        public static Color GetEventAccentColor(WaveEventType type)
        {
            UiTheme theme = UiTheme.Current;
            return type switch
            {
                WaveEventType.SwarmRush => theme.warning,
                WaveEventType.GoldGoblin => theme.gold,
                WaveEventType.BloodMoon => theme.danger,
                WaveEventType.EliteAmbush => theme.rarityEpic,
                WaveEventType.CorridorHorde => theme.accent,
                _ => theme.textPrimary
            };
        }
    }
}
