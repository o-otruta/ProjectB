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
        private readonly TMP_Text label;
        public RectTransform Rect { get; }
        public Button Button { get; }

        public AutoPickToggleUI(Transform parent, Action onClick)
        {
            UiTheme theme = UiTheme.Current;
            Rect = (RectTransform)new GameObject("Auto-Pick", typeof(RectTransform)).transform;
            Rect.SetParent(parent, false);
            Rect.gameObject.layer = parent.gameObject.layer;
            face = Rect.gameObject.AddComponent<Image>();
            face.sprite = theme.buttonSprite;
            if (face.sprite != null) face.type = Image.Type.Sliced;
            Button = Rect.gameObject.AddComponent<Button>();
            Button.targetGraphic = face;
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
            // Toy kit_button face (the old look, kept here by the author 16.12.2026): the label clears its bottom lip.
            label.rectTransform.offsetMin = new Vector2(14, 23);
            label.rectTransform.offsetMax = new Vector2(-14, -4);
        }

        public void Refresh(bool enabled, string keyHint = null)
        {
            var theme = UiTheme.Current;
            face.color = enabled ? UiTheme.Shade(theme.success, 0.28f) : theme.surfaceRaised;
            label.color = theme.textPrimary;
            label.text = enabled ? Loc.Get("ui.auto_pick.on") : Loc.Get("ui.auto_pick.off");
            if (!string.IsNullOrEmpty(keyHint)) label.text += "  [" + keyHint + "]";
        }
    }
}
