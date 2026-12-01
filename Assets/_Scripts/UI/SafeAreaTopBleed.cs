using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Extends a top-anchored HUD scrim (such as <c>TopGradientScrim</c> inside <c>SafeAreaHUD</c>) past the parent's
    /// <see cref="SafeAreaFitter"/> insets to the physical screen edges while keeping the fade height anchored inside the
    /// safe area and syncing <see cref="UiVerticalGradient.SetSolidTopPadding"/> so the cutout band stays uniformly shaded.
    /// Zero GC allocations in runtime callbacks.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaTopBleed : MonoBehaviour
    {
        [SerializeField] private bool bleedTop = true;
        [SerializeField] private bool bleedLeft = true;
        [SerializeField] private bool bleedRight = true;
        [SerializeField, Min(0f)] private float extraBleed = 4f;
        [SerializeField, Min(0f)] private float fallbackFadeHeight = 300f;

        private RectTransform rectTransform;
        private ResponsiveRect responsiveRect;
        private UiVerticalGradient gradient;
        private Canvas.WillRenderCanvases preRenderHandler;

        private bool hasApplied;
        private Vector2 lastOuterSize;
        private Vector2 lastSafeAnchorMin;
        private Vector2 lastSafeAnchorMax;
        private Vector2 lastSafeOffsetMin;
        private Vector2 lastSafeOffsetMax;
        private float lastFadeHeight;
        private Vector2 appliedOffsetMin;
        private Vector2 appliedOffsetMax;

        public bool BleedTop => bleedTop;
        public bool BleedLeft => bleedLeft;
        public bool BleedRight => bleedRight;
        public float ExtraBleed => extraBleed;
        public float FallbackFadeHeight => fallbackFadeHeight;

        public void Configure(
            bool top = true,
            bool left = true,
            bool right = true,
            float edgeOverbleed = 4f,
            float defaultFadeHeight = 300f)
        {
            bleedTop = top;
            bleedLeft = left;
            bleedRight = right;
            extraBleed = Mathf.Max(0f, edgeOverbleed);
            fallbackFadeHeight = Mathf.Max(0f, defaultFadeHeight);
            hasApplied = false;
        }

        public void ApplyNow()
        {
            CacheComponents();
            hasApplied = false;
            ApplyIfNeeded();
        }

        private void Awake()
        {
            CacheComponents();
            ApplyIfNeeded();
        }

        private void OnEnable()
        {
            CacheComponents();
            Canvas.preWillRenderCanvases += preRenderHandler;
            hasApplied = false;
            ApplyIfNeeded();
        }

        private void OnDisable()
        {
            if (preRenderHandler != null)
            {
                Canvas.preWillRenderCanvases -= preRenderHandler;
            }
        }

        private void LateUpdate()
        {
            ApplyIfNeeded();
        }

        private void CacheComponents()
        {
            if (rectTransform == null) rectTransform = (RectTransform)transform;
            if (responsiveRect == null) responsiveRect = GetComponent<ResponsiveRect>();
            if (gradient == null) gradient = GetComponent<UiVerticalGradient>();
            if (preRenderHandler == null) preRenderHandler = ApplyIfNeeded;
        }

        private void ApplyIfNeeded()
        {
            if (rectTransform == null) return;

            RectTransform safeParent = rectTransform.parent as RectTransform;
            RectTransform outerContainer = safeParent != null ? safeParent.parent as RectTransform : null;
            if (safeParent == null || outerContainer == null) return;

            Vector2 outerSize = outerContainer.rect.size;
            if (outerSize.x <= 0.01f || outerSize.y <= 0.01f) return;

            float fadeHeight = ResolveFadeHeight();
            Vector2 safeAnchorMin = safeParent.anchorMin;
            Vector2 safeAnchorMax = safeParent.anchorMax;
            Vector2 safeOffsetMin = safeParent.offsetMin;
            Vector2 safeOffsetMax = safeParent.offsetMax;

            if (hasApplied &&
                lastOuterSize == outerSize &&
                lastSafeAnchorMin == safeAnchorMin &&
                lastSafeAnchorMax == safeAnchorMax &&
                lastSafeOffsetMin == safeOffsetMin &&
                lastSafeOffsetMax == safeOffsetMax &&
                Mathf.Approximately(lastFadeHeight, fadeHeight) &&
                rectTransform.offsetMin == appliedOffsetMin &&
                rectTransform.offsetMax == appliedOffsetMax)
            {
                return;
            }

            float topInset = Mathf.Max(0f, outerSize.y * (1f - safeAnchorMax.y) - safeOffsetMax.y);
            float leftInset = Mathf.Max(0f, outerSize.x * safeAnchorMin.x + safeOffsetMin.x);
            float rightInset = Mathf.Max(0f, outerSize.x * (1f - safeAnchorMax.x) - safeOffsetMax.x);

            float topBleed = bleedTop ? topInset + extraBleed : 0f;
            float leftBleed = bleedLeft ? leftInset + extraBleed : 0f;
            float rightBleed = bleedRight ? rightInset + extraBleed : 0f;

            Vector2 targetOffsetMin = new Vector2(-leftBleed, -fadeHeight);
            Vector2 targetOffsetMax = new Vector2(rightBleed, topBleed);

            rectTransform.anchorMin = new Vector2(0f, 1f);
            rectTransform.anchorMax = new Vector2(1f, 1f);
            rectTransform.pivot = new Vector2(0.5f, 1f);
            rectTransform.offsetMin = targetOffsetMin;
            rectTransform.offsetMax = targetOffsetMax;

            if (gradient != null)
            {
                gradient.SetSolidTopPadding(topBleed);
            }

            lastOuterSize = outerSize;
            lastSafeAnchorMin = safeAnchorMin;
            lastSafeAnchorMax = safeAnchorMax;
            lastSafeOffsetMin = safeOffsetMin;
            lastSafeOffsetMax = safeOffsetMax;
            lastFadeHeight = fadeHeight;
            appliedOffsetMin = targetOffsetMin;
            appliedOffsetMax = targetOffsetMax;
            hasApplied = true;
        }

        private float ResolveFadeHeight()
        {
            if (responsiveRect != null && responsiveRect.HasPreset(responsiveRect.AppliedMode))
            {
                return Mathf.Max(0f, responsiveRect.GetPreset(responsiveRect.AppliedMode).sizeDelta.y);
            }
            return Mathf.Max(0f, fallbackFadeHeight);
        }
    }
}
