using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// The game's own loading screen (21.17), shown by <c>BootRouter</c> from the first frame of the <c>Boot</c> scene until
    /// the start scene has run its first frames. On CrazyGames the portal's loader is gone as soon as the engine has
    /// started, and the shader warmup plus the start scene's load used to leave 4–7 s of black canvas; on our own page it
    /// takes over from the HTML loader. The game's logo (<see cref="UiTheme.logoSprite"/>; the gold STARLIT / HORDE type when
    /// the theme has none) and a kit progress bar on the theme background, drawn over every other canvas and blocking clicks to the scene loading under it, then faded out.
    /// Built in code from <see cref="UiTheme"/>, so there is no scene or prefab to keep in step with the theme; survives the
    /// scene load. The bar never moves backwards and eases towards the reported progress on unscaled time.
    /// </summary>
    public sealed class BootLoadingScreen : MonoBehaviour
    {
        /// <summary>Above every scene canvas (HUD, menu, FTUE dim, DEV menu sit far lower).</summary>
        public const int SORTING_ORDER = 30000;
        private const float LOGO_TOP_SIZE = 74f;
        private const float LOGO_BOTTOM_SIZE = 78f;
        private const float LOGO_CENTER_Y = 64f;
        /// <summary>Width of the logo picture; its height follows the picture's aspect.</summary>
        private const float LOGO_IMAGE_WIDTH = 640f;
        /// <summary>Gap between the logo picture's bottom and the bar's top.</summary>
        private const float LOGO_IMAGE_GAP = 24f;
        private const float BAR_WIDTH = 520f;
        private const float BAR_HEIGHT = 30f;
        private const float BAR_CENTER_Y = -96f;
        private const float BAR_FILL_INSET = 5f;
        /// <summary>Bar fill speed, share of the bar per second: quick enough to keep up, slow enough to read as motion.</summary>
        private const float FILL_SPEED = 1.6f;

        private CanvasGroup group;
        private Image fill;
        private Image blocker;
        private float target;
        private float shown;

        /// <summary>Progress the bar shows now, 0–1.</summary>
        public float ShownProgress => shown;

        /// <summary>Highest progress reported so far, 0–1.</summary>
        public float TargetProgress => target;

        public bool IsFading { get; private set; }

        /// <summary>Builds the screen on top of everything; it lives across scene loads until faded out.</summary>
        public static BootLoadingScreen Create(UiTheme theme)
        {
            var root = new GameObject(nameof(BootLoadingScreen), typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(AdaptiveCanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            if (Application.isPlaying) DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SORTING_ORDER;

            var screen = root.AddComponent<BootLoadingScreen>();
            screen.group = root.GetComponent<CanvasGroup>();
            screen.Build(root.transform, theme != null ? theme : UiTheme.Current);
            return screen;
        }

        /// <summary>Raises the target progress (0–1); lower values are ignored, so the bar never goes back.</summary>
        public void SetProgress(float progress)
        {
            target = Mathf.Max(target, Mathf.Clamp01(progress));
        }

        /// <summary>Lets clicks through and fades out over <paramref name="seconds"/> of unscaled time, then destroys itself.</summary>
        public void FadeOutAndDestroy(float seconds)
        {
            if (IsFading) return;
            IsFading = true;
            SetProgress(1f);
            shown = 1f;
            ApplyFill();
            if (blocker != null) blocker.raycastTarget = false;
            group.blocksRaycasts = false;
            if (!Application.isPlaying || seconds <= 0f || !isActiveAndEnabled)
            {
                DestroySelf();
                return;
            }
            StartCoroutine(FadeOut(seconds));
        }

        private void Update()
        {
            if (IsFading) return;
            shown = Mathf.MoveTowards(shown, target, FILL_SPEED * Time.unscaledDeltaTime);
            ApplyFill();
        }

        private IEnumerator FadeOut(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1f - Mathf.SmoothStep(0f, 1f, t / seconds);
                yield return null;
            }
            DestroySelf();
        }

        private void DestroySelf()
        {
            if (Application.isPlaying) Destroy(gameObject);
            else DestroyImmediate(gameObject);
        }

        private void ApplyFill()
        {
            if (fill != null) fill.fillAmount = shown;
        }

        private void Build(Transform root, UiTheme theme)
        {
            blocker = NewImage(root, "Background", UiColor.Background, UiSprite.None);
            Stretch((RectTransform)blocker.transform);
            blocker.raycastTarget = true;

            if (theme != null && theme.logoSprite != null) BuildLogoImage(root, theme.logoSprite, theme.logoArtRect);
            else BuildLogoText(root, theme);
            BuildBar(root);
        }

        /// <summary>Fallback without a logo picture: the gold STARLIT / HORDE type.</summary>
        private static void BuildLogoText(Transform root, UiTheme theme)
        {
            var logo = new GameObject("Logo", typeof(RectTransform), typeof(VerticalLayoutGroup));
            logo.transform.SetParent(root, false);
            var logoRect = (RectTransform)logo.transform;
            logoRect.anchorMin = logoRect.anchorMax = new Vector2(0.5f, 0.5f);
            logoRect.pivot = new Vector2(0.5f, 0.5f);
            logoRect.sizeDelta = new Vector2(BAR_WIDTH + 200f, LOGO_TOP_SIZE + LOGO_BOTTOM_SIZE + 8f);
            logoRect.anchoredPosition = new Vector2(0f, LOGO_CENTER_Y);
            var layout = logo.GetComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 0f;
            NewLogoLine(logo.transform, "TitleTop", "STARLIT", LOGO_TOP_SIZE, theme);
            NewLogoLine(logo.transform, "TitleBottom", "HORDE", LOGO_BOTTOM_SIZE, theme);
        }

        /// <summary>The logo picture: the "Logo" rect is its art box, the image with the glow reaches past it (<see cref="UiLogoArt"/>).</summary>
        private static void BuildLogoImage(Transform root, Sprite sprite, Rect art)
        {
            var go = new GameObject("Logo", typeof(RectTransform));
            go.transform.SetParent(root, false);
            float height = LOGO_IMAGE_WIDTH / UiLogoArt.ArtAspect(sprite, art);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(LOGO_IMAGE_WIDTH, height);
            rect.anchoredPosition = new Vector2(0f, BAR_CENTER_Y + BAR_HEIGHT * 0.5f + LOGO_IMAGE_GAP);

            var imageGo = new GameObject("LogoImage", typeof(RectTransform), typeof(Image));
            imageGo.transform.SetParent(go.transform, false);
            UiLogoArt.FitImageToArt((RectTransform)imageGo.transform, art);
            var image = imageGo.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        private void BuildBar(Transform root)
        {
            Image bar = NewImage(root, "Bar", UiColor.SurfaceSunken, UiSprite.BarFrame);
            var barRect = (RectTransform)bar.transform;
            barRect.anchorMin = barRect.anchorMax = new Vector2(0.5f, 0.5f);
            barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.sizeDelta = new Vector2(BAR_WIDTH, BAR_HEIGHT);
            barRect.anchoredPosition = new Vector2(0f, BAR_CENTER_Y);

            fill = NewImage(bar.transform, "Fill", UiColor.Gold, UiSprite.BarFill);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;
            var fillRect = (RectTransform)fill.transform;
            Stretch(fillRect);
            fillRect.offsetMin = new Vector2(BAR_FILL_INSET, BAR_FILL_INSET);
            fillRect.offsetMax = new Vector2(-BAR_FILL_INSET, -BAR_FILL_INSET);
        }

        private static void NewLogoLine(Transform parent, string name, string text, float fontSize, UiTheme theme)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            tmp.fontSize = fontSize;
            go.AddComponent<ThemedText>().Configure(UiTextStyle.Display, theme != null ? fontSize / theme.displaySize : 1f, setSize: true);
            go.AddComponent<ThemedGraphic>().Configure(UiColor.Gold);
            go.GetComponent<LayoutElement>().preferredHeight = fontSize + 4f;
        }

        private static Image NewImage(Transform parent, string name, UiColor color, UiSprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            go.AddComponent<ThemedGraphic>().Configure(color, 1f, sprite);
            return image;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
