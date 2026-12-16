using TMPro;
using UnityEngine;
using ProjectB.UI;

namespace ProjectB.LevelUp
{
    /// <summary>
    /// Plan 21.12: layout rules of the LevelUp card rarity band at the text floor. Pure helpers: <see cref="CardUI"/>
    /// decides when to apply them.
    /// </summary>
    public static class CardHeaderFit
    {
        /// <summary>
        /// Moves a right-anchored element (level badge, NEW sticker) left from its authored position until its right
        /// edge is <paramref name="reserve"/> units clear of the parent's right edge. Starts from the
        /// <see cref="ResponsiveRect"/> preset of the current layout mode, so repeated calls do not add up; without a
        /// preset the element is left alone. Returns how far it moved (≥ 0).
        /// </summary>
        public static float KeepClearOfRight(RectTransform rect, float reserve)
        {
            if (rect == null) return 0f;
            var responsive = rect.GetComponent<ResponsiveRect>();
            if (responsive == null || !responsive.HasPreset(responsive.AppliedMode)) return 0f;

            RectPreset preset = responsive.GetPreset(responsive.AppliedMode);
            if (!Mathf.Approximately(preset.anchorMin.x, 1f) || !Mathf.Approximately(preset.anchorMax.x, 1f)) return 0f;

            float rightEdge = preset.anchoredPosition.x + (1f - preset.pivot.x) * preset.sizeDelta.x;
            float shift = Mathf.Max(0f, rightEdge + Mathf.Max(0f, reserve));
            Vector2 position = new Vector2(preset.anchoredPosition.x - shift, preset.anchoredPosition.y);
            if (rect.anchoredPosition != position) rect.anchoredPosition = position;
            return shift;
        }

        /// <summary>Right inset of a child stretched inside its parent (the text padding of a pill); 0 otherwise.</summary>
        public static float RightPadding(RectTransform child)
        {
            if (child == null || !Mathf.Approximately(child.anchorMax.x, 1f)) return 0f;
            return Mathf.Max(0f, -child.offsetMax.x);
        }

        /// <summary>
        /// Distance from the parent's right edge to the left edge of what a right-anchored element shows: the whole rect,
        /// or only the text of a right-aligned label (<paramref name="rightAlignedText"/>) when that is narrower.
        /// </summary>
        public static float LeftEdgeFromRight(RectTransform rect, TMP_Text rightAlignedText = null)
        {
            if (rect == null) return 0f;
            float width = rect.rect.width;
            float right = -(rect.anchoredPosition.x + (1f - rect.pivot.x) * width);
            if (rightAlignedText != null && !string.IsNullOrEmpty(rightAlignedText.text))
            {
                width = Mathf.Min(width, PreferredWidth(rightAlignedText, MaxSize(rightAlignedText)));
            }
            return right + width;
        }

        /// <summary>
        /// True when <paramref name="text"/> does not fit on one line of its box at <paramref name="floor"/>: the label
        /// should wrap instead of shrinking below the floor or ending in an ellipsis.
        /// </summary>
        public static bool NeedsSecondLine(TMP_Text text, float floor)
        {
            if (text == null || string.IsNullOrEmpty(text.text)) return false;
            Vector4 margin = text.margin;
            float available = text.rectTransform.rect.width - margin.x - margin.z;
            if (available <= 0f) return false;
            return PreferredWidth(text, floor) > available + 0.5f;
        }

        private static float MaxSize(TMP_Text text) => text.enableAutoSizing ? text.fontSizeMax : text.fontSize;

        /// <summary>One-line width of the label's text at <paramref name="size"/>; leaves the label's sizing as it was.</summary>
        private static float PreferredWidth(TMP_Text text, float size)
        {
            bool autoSize = text.enableAutoSizing;
            float current = text.fontSize;
            text.enableAutoSizing = false;
            text.fontSize = size;
            // TMP's preferred width counts the label's side margins too: take them off, only the text is measured.
            Vector4 margin = text.margin;
            float width = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity).x
                          - margin.x - margin.z;
            text.fontSize = current;
            text.enableAutoSizing = autoSize;
            return width;
        }
    }
}
