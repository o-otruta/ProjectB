using System;
using ProjectB.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Onboarding spotlight step (21.16), the look of every dimmed onboarding step (first LevelUp, first-run Game Over,
    /// the menu steps): a full-screen dim over a host (a stretched screen panel) that fills in from the screen edges onto
    /// one UI element over <see cref="FILL_SECONDS"/> of real time, an optional caption above it
    /// (<see cref="FtueCaption"/>) and a quiet "Click to skip" in the top-right corner. The element is raised above the
    /// dim with a nested sorting-override canvas and a raycaster, so it stays clickable.
    /// A click or tap anywhere off the element skips the step: the dim goes away and <c>skipped</c> runs.
    /// The dim is the host's last child and ignores its layout. Zero-GC per frame; the mesh and the caption layout are
    /// rebuilt only when the screen or the element moves.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FtueFocusDim : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>
        /// Share of the screen's brightness still seen outside the focus, as the eye reads it (sRGB). Darker than a modal
        /// backdrop (author, 10.12.2026: the lighter dim did not lead the eye). The project blends UI in linear space,
        /// where an alpha of 0.9 still leaves ~36 % of the perceived brightness: bright Constellation stars on the black
        /// sky stayed fully readable, so the alpha is derived from this target instead (<see cref="DimAlpha"/>).
        /// </summary>
        public const float DIM_VISIBLE_BRIGHTNESS = 0.25f;
        private const float SRGB_GAMMA = 2.2f;
        /// <summary>Real seconds for the dim to close in from the screen edges onto the target.</summary>
        public const float FILL_SECONDS = 0.7f;
        /// <summary>
        /// The focus covers the target grown by this factor, so a pulsing target (<see cref="PulseUI"/>, +4 % at the peak)
        /// stays inside the clear hole without rebuilding the dim every frame.
        /// </summary>
        public const float TARGET_PULSE_ALLOWANCE = 1.05f;
        /// <summary>Skip label size as a share of the theme Caption size: readable, quieter than any caption.</summary>
        public const float SKIP_SCALE = 1.15f;

        private FocusSpotlightGraphic dimGraphic;
        private RectTransform dimRect;
        private CanvasGroup textGroup;
        private FtueCaption caption;
        private TMP_Text skipLabel;
        private LocalizationService localization;
        private InputModeService inputMode;

        private RectTransform target;
        private Canvas raisedCanvas;
        private GraphicRaycaster raisedRaycaster;
        private bool targetHadCanvas;
        private bool savedOverrideSorting;
        private int savedSortingOrder;
        private Action onSkip;

        private Vector2 trackedHostSize;
        private Vector3 trackedTargetPosition;
        private Vector2 trackedTargetSize;
        private bool captionLayoutDirty;

        public RectTransform Target => target;
        public bool IsVisible => target != null && gameObject.activeSelf;
        public FocusSpotlightGraphic DimGraphic => dimGraphic;
        public TMP_Text Caption => caption != null ? caption.Text : null;
        public RectTransform CaptionRect => caption != null ? caption.Rect : null;
        public TMP_Text SkipLabel => skipLabel;
        /// <summary>Opacity of the caption and the skip label: they fade in with the fill.</summary>
        public float TextAlpha => textGroup != null ? textGroup.alpha : 1f;
        /// <summary>0 when the step starts, 1 once the dim has closed onto the target.</summary>
        public float FillProgress => dimGraphic != null ? dimGraphic.Progress : 0f;

        /// <summary>
        /// Dim alpha that leaves <see cref="DIM_VISIBLE_BRIGHTNESS"/> of the perceived brightness behind it: blending a
        /// near-black dim in linear space scales the linear colour by (1 - alpha), which the eye reads as
        /// (1 - alpha)^(1/2.2).
        /// </summary>
        public static float DimAlpha => QualitySettings.activeColorSpace == ColorSpace.Linear
            ? 1f - Mathf.Pow(DIM_VISIBLE_BRIGHTNESS, SRGB_GAMMA)
            : 1f - DIM_VISIBLE_BRIGHTNESS;

        /// <summary>Creates the (hidden) dim as the last child of <paramref name="host"/>, stretched over it.</summary>
        /// <param name="localizationService">Skip label text; English without it.</param>
        /// <param name="inputModeService">"Tap" on touch, "Click" otherwise; the detected start mode without it.</param>
        public static FtueFocusDim Create(RectTransform host, LocalizationService localizationService = null,
            InputModeService inputModeService = null)
        {
            if (host == null) return null;
            var go = new GameObject("FtueFocusDim", typeof(RectTransform), typeof(CanvasRenderer), typeof(FocusSpotlightGraphic),
                typeof(LayoutElement), typeof(FtueFocusDim));
            var rect = (RectTransform)go.transform;
            rect.SetParent(host, false);
            Stretch(rect);
            go.GetComponent<LayoutElement>().ignoreLayout = true;

            var dim = go.GetComponent<FtueFocusDim>();
            dim.dimRect = rect;
            dim.dimGraphic = go.GetComponent<FocusSpotlightGraphic>();
            dim.dimGraphic.raycastTarget = true;
            dim.localization = localizationService;
            dim.inputMode = inputModeService;
            // The texts fade through a group: it reaches TMP sub-meshes too (a sprite in a caption).
            var texts = new GameObject("Texts", typeof(RectTransform), typeof(CanvasGroup));
            var textsRect = (RectTransform)texts.transform;
            textsRect.SetParent(rect, false);
            Stretch(textsRect);
            dim.textGroup = texts.GetComponent<CanvasGroup>();
            dim.textGroup.interactable = false;
            dim.textGroup.blocksRaycasts = false;
            dim.caption = FtueCaption.Create(textsRect, "Caption");
            dim.skipLabel = NewSkipLabel(textsRect);
            dim.ApplyTheme();
            go.SetActive(false);
            return dim;
        }

        public void ApplyTheme()
        {
            if (dimGraphic == null) dimGraphic = GetComponent<FocusSpotlightGraphic>();
            UiTheme theme = UiTheme.Current;
            if (theme == null) return;
            if (dimGraphic != null) dimGraphic.color = UiTheme.WithAlpha(theme.overlay, DimAlpha);
            if (Caption != null) Caption.color = theme.textPrimary;
            if (skipLabel != null) skipLabel.color = theme.textSecondary;
        }

        /// <summary>Dims the host and keeps <paramref name="newTarget"/> bright and clickable above the dim.</summary>
        public void Show(RectTransform newTarget, Action skipped, string captionText = null)
        {
            if (newTarget == null)
            {
                Hide();
                return;
            }

            bool newStep = target != newTarget || !gameObject.activeSelf;
            if (target != newTarget)
            {
                LowerTarget();
                target = newTarget;
                RaiseTarget();
            }

            onSkip = skipped;
            transform.SetAsLastSibling();
            if (caption != null && caption.SetText(captionText)) captionLayoutDirty = true;
            if (skipLabel != null)
            {
                string skip = SkipText();
                if (skipLabel.text != skip) skipLabel.text = skip;
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (newStep && dimGraphic != null) dimGraphic.Progress = 0f;
            TrackFocus(true);
            ApplyTextAlpha();
        }

        private string SkipText()
        {
            InputMode mode = inputMode != null ? inputMode.Mode : InputModeService.DetectInitialMode();
            bool touch = mode == InputMode.Touch;
            string key = touch ? LocalizationService.KEY_FTUE_SKIP_TAP : LocalizationService.KEY_FTUE_SKIP_CLICK;
            string fallback = touch ? "Tap to skip" : "Click to skip";
            return localization != null ? localization.Get(key, fallback) : fallback;
        }

        private void Update()
        {
            Tick(Time.unscaledDeltaTime);
        }

        /// <summary>Advances the fill by <paramref name="unscaledDeltaTime"/> and follows the target (tests call it directly).</summary>
        public void Tick(float unscaledDeltaTime)
        {
            if (!IsVisible || dimGraphic == null) return;
            if (dimGraphic.Progress < 1f)
            {
                dimGraphic.Progress += unscaledDeltaTime / FILL_SECONDS;
                ApplyTextAlpha();
            }
            TrackFocus(false);
        }

        /// <summary>The caption and the skip label fade in with the fill (group alpha: no text mesh rebuild).</summary>
        private void ApplyTextAlpha()
        {
            if (textGroup == null) return;
            float p = dimGraphic != null ? dimGraphic.Progress : 1f;
            textGroup.alpha = p * p * (3f - 2f * p);
        }

        /// <summary>
        /// The focus is the target's own rect and position, without its scale: the pulsing button must not rebuild the
        /// dim every frame (<see cref="TARGET_PULSE_ALLOWANCE"/> leaves room for it). Re-read only when the screen or the
        /// target moves.
        /// </summary>
        private void TrackFocus(bool force)
        {
            if (dimRect == null || dimGraphic == null || target == null) return;
            Vector2 hostSize = dimRect.rect.size;
            Vector3 position = target.position;
            Vector2 size = target.rect.size;
            bool moved = force || hostSize != trackedHostSize || position != trackedTargetPosition || size != trackedTargetSize;
            if (moved)
            {
                trackedHostSize = hostSize;
                trackedTargetPosition = position;
                trackedTargetSize = size;
                dimGraphic.SetFocus(FtueCaption.RectIn(dimRect, target, TARGET_PULSE_ALLOWANCE));
            }

            if ((moved || captionLayoutDirty) && caption != null && caption.IsShown)
            {
                caption.PlaceAround(dimGraphic.FinalHole);
            }
            captionLayoutDirty = false;
        }

        /// <summary>Removes the dim and puts the target back into its canvas. Does not call the skip callback.</summary>
        public void Hide()
        {
            onSkip = null;
            LowerTarget();
            target = null;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!IsVisible) return;
            Action skipped = onSkip;
            Hide();
            skipped?.Invoke();
        }

        private static TMP_Text NewSkipLabel(RectTransform parent)
        {
            var go = new GameObject("SkipLabel", typeof(RectTransform), typeof(CanvasRenderer));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-FtueCaption.SCREEN_MARGIN, -FtueCaption.SCREEN_MARGIN);
            rect.sizeDelta = new Vector2(720f, 60f);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.TopRight;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            go.AddComponent<ThemedText>().Configure(UiTextStyle.Caption, SKIP_SCALE);
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private void RaiseTarget()
        {
            if (target == null) return;
            Canvas parentCanvas = transform.parent != null ? transform.parent.GetComponentInParent<Canvas>() : null;
            int order = parentCanvas != null ? parentCanvas.sortingOrder : 0;

            targetHadCanvas = target.TryGetComponent(out raisedCanvas);
            if (!targetHadCanvas) raisedCanvas = target.gameObject.AddComponent<Canvas>();
            savedOverrideSorting = raisedCanvas.overrideSorting;
            // A nested canvas without the override reports its parent's order: switch it on to read its own value.
            raisedCanvas.overrideSorting = true;
            savedSortingOrder = raisedCanvas.sortingOrder;
            if (parentCanvas != null) raisedCanvas.sortingLayerID = parentCanvas.sortingLayerID;
            raisedCanvas.sortingOrder = order + 1;

            raisedRaycaster = target.GetComponent<GraphicRaycaster>();
            if (raisedRaycaster == null) raisedRaycaster = target.gameObject.AddComponent<GraphicRaycaster>();
            else raisedRaycaster = null; // not ours: keep it
        }

        private void LowerTarget()
        {
            if (target == null) return;
            if (raisedRaycaster != null) DestroyComponent(raisedRaycaster);
            raisedRaycaster = null;

            if (raisedCanvas != null)
            {
                if (targetHadCanvas)
                {
                    raisedCanvas.sortingOrder = savedSortingOrder;
                    raisedCanvas.overrideSorting = savedOverrideSorting;
                }
                else
                {
                    DestroyComponent(raisedCanvas);
                }
            }
            raisedCanvas = null;
            targetHadCanvas = false;
        }

        private static void DestroyComponent(Component component)
        {
            if (Application.isPlaying) Destroy(component);
            else DestroyImmediate(component);
        }

        private void OnDestroy()
        {
            LowerTarget();
        }
    }
}
