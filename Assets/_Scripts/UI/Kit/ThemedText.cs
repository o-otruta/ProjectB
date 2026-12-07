using UnityEngine;
using TMPro;

namespace ProjectB.UI
{
    /// <summary>
    /// Binds a TMP text to a <see cref="UiTextStyle"/> of <see cref="UiTheme"/>: font, material preset
    /// (Title / Number / CardTitle / Body; weights in <c>UiFontBuilder.TextWeightSpec</c>) and size. Auto-sized texts keep their auto-size and get the style size as the maximum.
    /// Applied on Awake and by the editor <c>Apply Theme</c> tool.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class ThemedText : MonoBehaviour
    {
        [SerializeField] private UiTextStyle style = UiTextStyle.Body;
        [SerializeField] private bool applySize = true;
        [SerializeField, Min(0.1f)] private float sizeScale = 1f;
        [SerializeField] private bool useHeavyFlat;

        public UiTextStyle Style => style;

        private void Awake()
        {
            ApplyTheme(UiTheme.Current);
        }

        public void Configure(UiTextStyle textStyle, float scale = 1f, bool setSize = true, bool heavyFlat = false)
        {
            style = textStyle;
            sizeScale = scale;
            applySize = setSize;
            useHeavyFlat = heavyFlat;
            ApplyTheme(UiTheme.Current);
        }

        /// <summary>Keeps the style but renders the text at <paramref name="size"/> (survives later theme applies).</summary>
        public void SetFontSize(float size)
        {
            UiTheme theme = UiTheme.Current;
            float baseSize = theme != null ? theme.GetFontSize(style) : 0f;
            if (baseSize <= 0f || size <= 0f) return;
            sizeScale = size / baseSize;
            applySize = true;
            ApplyTheme(theme);
        }

        /// <summary>Styles whose preset carries a drop shadow for text over the live arena (Title / Number).</summary>
        private static bool IsShadowedStyle(UiTextStyle textStyle)
        {
            return textStyle == UiTextStyle.Number || textStyle == UiTextStyle.Display || textStyle == UiTextStyle.H1;
        }

        public void ApplyTheme(UiTheme theme)
        {
            if (theme == null) return;
            var text = GetComponent<TMP_Text>();
            if (text == null) return;

            TMP_FontAsset font = theme.GetFont(style);
            // Text on a button face is flat (no drop shadow): the button label itself, and shadowed presets
            // (Number / Display / H1) placed on a button, e.g. the coin cost on a Buy button.
            bool skipOutline = GetComponentInParent<ThemedButton>(true) is ThemedButton parentBtn
                && (parentBtn.Label == text || IsShadowedStyle(style));
            bool flatHeavy = useHeavyFlat || skipOutline;
            if (flatHeavy && theme.bodyBoldFont != null)
            {
                font = theme.bodyBoldFont;
            }
            if (font != null && text.font != font) text.font = font;

            Material preset = theme.GetMaterial(style);
            Material targetMat = text.fontSharedMaterial;
            if (flatHeavy)
            {
                targetMat = (theme.heavyFlatMaterial != null && theme.bodyBoldFont != null)
                    ? theme.heavyFlatMaterial
                    : (font != null ? font.material : text.fontSharedMaterial);
            }
            else if (preset != null && font != null && preset.mainTexture == font.atlasTexture)
            {
                targetMat = preset;
            }
            else if (font != null)
            {
                targetMat = font.material;
            }

            if (text.fontSharedMaterial != targetMat)
            {
                text.fontSharedMaterial = targetMat;
            }

            if (!applySize) return;
            float size = theme.GetFontSize(style) * sizeScale;
            if (text.enableAutoSizing)
            {
                if (!Mathf.Approximately(text.fontSizeMax, size)) text.fontSizeMax = size;
                float minSize = Mathf.Min(text.fontSizeMin, size * 0.6f);
                if (!Mathf.Approximately(text.fontSizeMin, minSize)) text.fontSizeMin = minSize;
            }
            else
            {
                if (!Mathf.Approximately(text.fontSize, size)) text.fontSize = size;
            }
        }
    }
}
