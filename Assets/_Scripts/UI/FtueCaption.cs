using TMPro;
using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Onboarding caption (21.16): one short line in the theme H1 style (× <see cref="SCALE"/>, upper case; the Title
    /// preset's hard shadow keeps it readable over the live arena), placed centred above a focus rect, below it when the
    /// top of the screen has no room, and kept inside its parent's margins. The spotlight dim (<see cref="FtueFocusDim"/>)
    /// places it around its hole every frame. Never catches the pointer. The text is measured only when it or the
    /// available width changes: zero-GC per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FtueCaption : MonoBehaviour
    {
        /// <summary>Gap between the focus and the caption, canvas units.</summary>
        public const float GAP = 24f;
        /// <summary>Distance of the caption from the screen edges, canvas units.</summary>
        public const float SCREEN_MARGIN = 32f;
        /// <summary>Caption size as a share of the theme H1 size (the controls picture uses the same style).</summary>
        public const float SCALE = 0.8f;
        private const float MAX_WIDTH = 1100f;
        private const float MIN_WIDTH = 200f;

        private TMP_Text text;
        private CanvasGroup group;
        private RectTransform rect;
        private RectTransform space;

        private Vector2 size;
        private float measuredWidth = -1f;
        private string measuredText;

        public TMP_Text Text => text;
        public RectTransform Rect => rect;
        /// <summary>Fades the caption, TMP sub-meshes included (a sprite in the text).</summary>
        public CanvasGroup Group => group;
        public bool IsShown => gameObject.activeSelf;

        /// <summary>
        /// Creates the (hidden) caption under <paramref name="parent"/>: the focus rects it is placed around live in the
        /// parent's local space, and the parent's rect is the screen it stays inside.
        /// </summary>
        public static FtueCaption Create(RectTransform parent, string name = "FtueCaption")
        {
            if (parent == null) return null;
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasGroup));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            go.AddComponent<ThemedText>().Configure(UiTextStyle.H1, SCALE);
            tmp.fontStyle = FontStyles.UpperCase;
            UiTheme theme = UiTheme.Current;
            if (theme != null) tmp.color = theme.textPrimary;

            var caption = go.AddComponent<FtueCaption>();
            caption.rect = r;
            caption.text = tmp;
            caption.space = parent;
            caption.group = go.GetComponent<CanvasGroup>();
            caption.group.interactable = false;
            caption.group.blocksRaycasts = false;
            go.SetActive(false);
            return caption;
        }

        /// <summary>Sets the text and shows the caption; an empty text hides it. Returns whether it is shown.</summary>
        public bool SetText(string value)
        {
            bool hasText = !string.IsNullOrEmpty(value);
            if (hasText && text != null && text.text != value) text.text = value;
            if (gameObject.activeSelf != hasText) gameObject.SetActive(hasText);
            return hasText;
        }

        /// <summary>Hides the caption.</summary>
        public void Hide() => SetText(null);

        /// <summary>Places the caption around <paramref name="focus"/>, given in the parent's local space.</summary>
        public void PlaceAround(Rect focus)
        {
            if (rect == null || space == null) return;
            Rect screen = space.rect;
            Vector2 half = Measure(screen.width) * 0.5f;
            float above = focus.yMax + GAP + half.y;
            float below = focus.yMin - GAP - half.y;
            bool fitsAbove = above + half.y <= screen.yMax - SCREEN_MARGIN;
            Vector2 position = new Vector2(focus.center.x, fitsAbove ? above : below);

            float minX = screen.xMin + SCREEN_MARGIN + half.x;
            float maxX = Mathf.Max(minX, screen.xMax - SCREEN_MARGIN - half.x);
            position.x = Mathf.Clamp(position.x, minX, maxX);
            rect.anchoredPosition = position - screen.center;
        }

        /// <summary>
        /// Rect of <paramref name="target"/> in <paramref name="space"/>'s local space from its own rect and position,
        /// without its scale (a pulsing target must not move a caption or rebuild a dim every frame), grown by
        /// <paramref name="allowance"/> around its centre.
        /// </summary>
        public static Rect RectIn(RectTransform space, RectTransform target, float allowance = 1f)
        {
            Rect r = target.rect;
            Transform parent = target.parent;
            Vector3 min = space.InverseTransformPoint(parent != null
                ? parent.TransformPoint(target.localPosition + new Vector3(r.xMin, r.yMin, 0f))
                : target.TransformPoint(new Vector3(r.xMin, r.yMin, 0f)));
            Vector3 max = space.InverseTransformPoint(parent != null
                ? parent.TransformPoint(target.localPosition + new Vector3(r.xMax, r.yMax, 0f))
                : target.TransformPoint(new Vector3(r.xMax, r.yMax, 0f)));
            Vector2 center = (min + max) * 0.5f;
            Vector2 half = new Vector2(Mathf.Abs(max.x - min.x), Mathf.Abs(max.y - min.y)) * (0.5f * allowance);
            return new Rect(center - half, half * 2f);
        }

        private Vector2 Measure(float screenWidth)
        {
            float maxWidth = Mathf.Max(MIN_WIDTH, Mathf.Min(MAX_WIDTH, screenWidth - SCREEN_MARGIN * 2f));
            if (ReferenceEquals(measuredText, text.text) && Mathf.Approximately(measuredWidth, maxWidth)) return size;

            measuredText = text.text;
            measuredWidth = maxWidth;
            Vector2 preferred = text.GetPreferredValues(text.text, maxWidth, float.PositiveInfinity);
            size = new Vector2(Mathf.Ceil(Mathf.Min(preferred.x, maxWidth)) + 2f, Mathf.Ceil(preferred.y) + 2f);
            rect.sizeDelta = size;
            return size;
        }
    }
}
