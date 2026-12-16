using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;

namespace ProjectB.UI
{
    internal sealed class AutoPickToggleUI
    {
        private readonly Image face;
        private readonly Image fill;
        private readonly TMP_Text label;
        public RectTransform Rect { get; }
        public Button Button { get; }

        /// <param name="pill">
        /// The LevelUp look (mockup 16.12.2026): a dark pill with a thin lighter rim. Without it — the toy kit_button
        /// face the pause menu keeps (author 16.12.2026).
        /// </param>
        public AutoPickToggleUI(Transform parent, Action onClick, bool pill = false)
        {
            UiTheme theme = UiTheme.Current;
            Rect = (RectTransform)new GameObject("Auto-Pick", typeof(RectTransform)).transform;
            Rect.SetParent(parent, false);
            Rect.gameObject.layer = parent.gameObject.layer;
            face = Rect.gameObject.AddComponent<Image>();
            face.sprite = pill ? theme.levelUpFaceSprite : theme.buttonSprite;
            if (face.sprite != null) face.type = Image.Type.Sliced;
            if (pill)
            {
                // The rim's colour fills the pill and the fill sits PILL_RIM inside it.
                face.pixelsPerUnitMultiplier = theme.levelUpSpriteScale * PILL_SPRITE_RADIUS / PILL_RADIUS;
                var fillRect = (RectTransform)new GameObject("Fill", typeof(RectTransform)).transform;
                fillRect.SetParent(Rect, false);
                fillRect.gameObject.layer = Rect.gameObject.layer;
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = new Vector2(PILL_RIM, PILL_RIM);
                fillRect.offsetMax = new Vector2(-PILL_RIM, -PILL_RIM);
                fill = fillRect.gameObject.AddComponent<Image>();
                fill.sprite = theme.levelUpFaceSprite;
                fill.type = Image.Type.Sliced;
                fill.pixelsPerUnitMultiplier = theme.levelUpSpriteScale * PILL_SPRITE_RADIUS / (PILL_RADIUS - PILL_RIM);
                fill.raycastTarget = false;
            }
            Button = Rect.gameObject.AddComponent<Button>();
            Button.targetGraphic = fill != null ? fill : face;
            Button.colors = theme.GetInteractionColors(Button.colors);
            Button.onClick.AddListener(() => onClick());

            var textObject = new GameObject("Label", typeof(RectTransform));
            textObject.transform.SetParent(Rect, false);
            textObject.layer = Rect.gameObject.layer;
            label = textObject.AddComponent<TextMeshProUGUI>();
            // Button label: same font / flat material as every ThemedButton label.
            label.font = theme.GetFont(UiTextStyle.Button);
            Material labelMaterial = theme.GetMaterial(UiTextStyle.Button);
            if (labelMaterial != null && label.font != null && labelMaterial.mainTexture == label.font.atlasTexture)
            {
                label.fontSharedMaterial = labelMaterial;
            }
            label.fontSize = 27;
            label.enableAutoSizing = true;
            label.fontSizeMin = 21;
            label.fontSizeMax = 27;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            // Toy kit_button face: the label clears its bottom lip.
            label.rectTransform.offsetMin = pill ? new Vector2(14, 4) : new Vector2(14, 23);
            label.rectTransform.offsetMax = new Vector2(-14, -4);
        }

        private const float PILL_RADIUS = 34f;
        private const float PILL_RIM = 3f;
        /// <summary>Corner radius of kit_lu_face in UI units (LevelUpScreenSpec.CardRadius).</summary>
        private const float PILL_SPRITE_RADIUS = 22f;

        public void Refresh(bool enabled, string keyHint = null)
        {
            var theme = UiTheme.Current;
            if (fill != null)
            {
                Color on = UiTheme.Shade(theme.success, 0.28f);
                fill.color = enabled ? on : theme.levelUpPillFill;
                face.color = enabled ? UiTheme.Shade(theme.success, 0.6f) : theme.levelUpPillRim;
            }
            else
            {
                face.color = enabled ? UiTheme.Shade(theme.success, 0.28f) : theme.surfaceRaised;
            }
            label.color = theme.textPrimary;
            label.text = enabled ? Loc.Get("ui.auto_pick.on") : Loc.Get("ui.auto_pick.off");
            if (!string.IsNullOrEmpty(keyHint)) label.text += "  [" + keyHint + "]";
        }
    }
}
