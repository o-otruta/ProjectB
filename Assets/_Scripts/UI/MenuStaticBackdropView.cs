using UnityEngine;
using UnityEngine.UI;
using ProjectB.Data;

namespace ProjectB.UI
{
    /// <summary>
    /// Look of the main-menu static backdrop (the pre-rendered fight shown when the live fight is off or too slow):
    /// tinted toward <see cref="UiTheme.background"/> and drifting slowly (zoom and pan), so it reads as a backdrop
    /// and never as a frozen fight. Lives on the backdrop <see cref="Image"/>, next to its envelope
    /// <see cref="AspectRatioFitter"/>; the object has its own nested canvas, so the drift does not rebatch the menu.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class MenuStaticBackdropView : MonoBehaviour
    {
        private const float TWO_PI = Mathf.PI * 2f;
        // The vertical drift runs slower than the horizontal one, so the path never repeats as a plain line.
        private const float VERTICAL_DRIFT_RATE = 0.62f;
        private const float VERTICAL_DRIFT_SHARE = 0.5f;

        private Image image;
        private RectTransform rect;
        private AttractModeConfig config;
        private float driftTime;

        public void Configure(AttractModeConfig attractConfig)
        {
            config = attractConfig;
            ApplyTint();
        }

        private void Awake()
        {
            image = GetComponent<Image>();
            rect = (RectTransform)transform;
        }

        private void OnEnable()
        {
            driftTime = 0f;
            ApplyTint();
            ApplyDrift();
        }

        private void OnDisable()
        {
            if (rect == null) return;
            rect.localScale = Vector3.one;
            rect.anchoredPosition = Vector2.zero;
        }

        private void Update()
        {
            driftTime += Time.unscaledDeltaTime;
            ApplyDrift();
        }

        private void ApplyTint()
        {
            if (image == null) image = GetComponent<Image>();
            UiTheme theme = UiTheme.Current;
            if (image == null || theme == null || config == null) return;
            Color tint = Color.Lerp(theme.white, theme.background, config.staticBackdropDim);
            tint.a = 1f;
            image.color = tint;
        }

        private void ApplyDrift()
        {
            if (rect == null || config == null) return;

            float period = Mathf.Max(5f, config.staticBackdropDriftPeriodSeconds);
            float phase = TWO_PI * driftTime / period;

            float zoomMin = Mathf.Max(1f, config.staticBackdropZoomMin);
            float zoomMax = Mathf.Max(zoomMin, config.staticBackdropZoomMax);
            float zoom = Mathf.Lerp(zoomMin, zoomMax, 0.5f - 0.5f * Mathf.Cos(phase));
            rect.localScale = new Vector3(zoom, zoom, 1f);

            // At most half the zoom margin, so the backdrop always covers the screen.
            float pan = Mathf.Min(config.staticBackdropPan, (zoomMin - 1f) * 0.5f);
            Rect size = rect.rect;
            rect.anchoredPosition = new Vector2(
                pan * size.width * Mathf.Sin(phase),
                pan * VERTICAL_DRIFT_SHARE * size.height * Mathf.Sin(phase * VERTICAL_DRIFT_RATE));
        }
    }
}
