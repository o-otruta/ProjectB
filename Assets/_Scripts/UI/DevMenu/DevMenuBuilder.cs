#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Builds the content of one DEV menu tab into a vertical container: section titles, text lines and buttons that
    /// flow into rows of equal width (as many per row as the content width allows, the last row padded). Labels and
    /// colours given as functions are refreshed by <see cref="Refresh"/>, which the menu calls a few times a second
    /// and after every click, so a tab never keeps its own label fields.
    /// </summary>
    public sealed class DevMenuBuilder
    {
        private struct Dynamic
        {
            public TextMeshProUGUI Label;
            public Func<string> Text;
            public Image Background;
            public Func<Color> Color;
        }

        private readonly List<Dynamic> dynamics;
        private readonly Action afterClick;
        private readonly float contentWidth;
        private Transform row;
        private int rowCount;

        /// <summary>Container the next items go into.</summary>
        public Transform Root { get; }

        /// <summary>Buttons per flow row at this content width.</summary>
        public int PerRow { get; }

        public DevMenuBuilder(Transform root, float contentWidth, Action afterClick)
            : this(root, contentWidth, afterClick, new List<Dynamic>())
        {
        }

        private DevMenuBuilder(Transform root, float contentWidth, Action afterClick, List<Dynamic> dynamics, int maxPerRow = 0)
        {
            Root = root;
            this.contentWidth = contentWidth;
            this.afterClick = afterClick;
            this.dynamics = dynamics;
            PerRow = ButtonsPerRow(contentWidth);
            if (maxPerRow > 0) PerRow = Mathf.Min(PerRow, maxPerRow);
        }

        /// <summary>How many buttons of at least <see cref="DevMenuStyle.MinButtonWidth"/> fit one row.</summary>
        public static int ButtonsPerRow(float contentWidth)
        {
            int fit = Mathf.FloorToInt((contentWidth + DevMenuStyle.Spacing) / (DevMenuStyle.MinButtonWidth + DevMenuStyle.Spacing));
            return Mathf.Clamp(fit, 1, DevMenuStyle.MaxButtonsPerRow);
        }

        /// <summary>
        /// A builder that writes into <paramref name="container"/> and shares this one's refresh list;
        /// <paramref name="maxPerRow"/> caps its row (long names need wider buttons).
        /// </summary>
        public DevMenuBuilder Into(Transform container, int maxPerRow = 0)
        {
            EndRow();
            return new DevMenuBuilder(container, contentWidth, afterClick, dynamics, maxPerRow);
        }

        /// <summary>An empty vertical container in the flow; fill it later with <see cref="Into"/>.</summary>
        public Transform Group(string name)
        {
            EndRow();
            var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            go.transform.SetParent(Root, false);
            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.spacing = DevMenuStyle.Spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return go.transform;
        }

        /// <summary>Removes everything in <paramref name="container"/> (its dynamic labels drop out of the refresh list).</summary>
        public void Clear(Transform container)
        {
            if (container == null) return;
            var removed = new HashSet<TextMeshProUGUI>(container.GetComponentsInChildren<TextMeshProUGUI>(true));
            dynamics.RemoveAll(d => d.Label == null || removed.Contains(d.Label));
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                GameObject child = container.GetChild(i).gameObject;
                child.SetActive(false);
                child.transform.SetParent(null, false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(child);
                else UnityEngine.Object.DestroyImmediate(child);
            }
            if (row != null && row.parent == null)
            {
                row = null;
                rowCount = 0;
            }
        }

        public void Section(string title)
        {
            EndRow();
            TextMeshProUGUI label = CreateText(Root, title.ToUpperInvariant(), DevMenuStyle.SectionFont, DevMenuStyle.Section,
                TextAlignmentOptions.BottomLeft);
            SetHeight(label.gameObject, 40f);
        }

        /// <summary>A text line; <paramref name="text"/> is read again on every refresh.</summary>
        /// <summary>A wrapping text line (as tall as its text); <paramref name="text"/> is read again on every refresh.</summary>
        public TextMeshProUGUI Text(Func<string> text, Color color)
        {
            TextMeshProUGUI label = Paragraph(text(), color);
            dynamics.Add(new Dynamic { Label = label, Text = text });
            return label;
        }

        public TextMeshProUGUI Note(string text) => Paragraph(text, DevMenuStyle.Body);

        private TextMeshProUGUI Paragraph(string text, Color color)
        {
            EndRow();
            TextMeshProUGUI label = CreateText(Root, text, DevMenuStyle.BodyFont, color, TextAlignmentOptions.MidlineLeft);
            // The vertical layout asks TMP for its wrapped height, so long lines grow instead of being cut.
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            return label;
        }

        /// <summary>A button with a fixed label and colour in the current flow row.</summary>
        public Button Button(string label, Action onClick, Color color) => AddButton(label, null, onClick, null, color);

        /// <summary>A button in the current flow row; label and colour functions are refreshed with the tab.</summary>
        public Button Button(Func<string> label, Action onClick, Func<Color> color = null) =>
            AddButton(label(), label, onClick, color, DevMenuStyle.Neutral);

        private Button AddButton(string text, Func<string> label, Action onClick, Func<Color> color, Color fixedColor)
        {
            Transform target = NextRowSlot();
            Button button = CreateButton(target, text, color != null ? color() : fixedColor, DevMenuStyle.ButtonFont, () =>
            {
                onClick?.Invoke();
                afterClick?.Invoke();
            });
            button.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            if (label != null || color != null)
            {
                dynamics.Add(new Dynamic
                {
                    Label = button.GetComponentInChildren<TextMeshProUGUI>(),
                    Text = label ?? (() => text),
                    Background = button.targetGraphic as Image,
                    Color = color,
                });
            }
            return button;
        }

        /// <summary>"Name: ON / OFF" button, green while on.</summary>
        public Button Toggle(string name, Func<bool> isOn, Action<bool> set) =>
            Button(() => name + (isOn() ? ": ON" : ": OFF"), () => set(!isOn()),
                () => isOn() ? DevMenuStyle.On : DevMenuStyle.Neutral);

        /// <summary>Closes the current flow row; the next button starts a new one.</summary>
        public void EndRow()
        {
            if (row == null) return;
            // Invisible spacers keep the buttons of a short last row as wide as the full rows above it.
            for (int i = rowCount; i < PerRow; i++)
            {
                var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
                spacer.transform.SetParent(row, false);
                spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
            }
            row = null;
            rowCount = 0;
        }

        public void Refresh()
        {
            for (int i = dynamics.Count - 1; i >= 0; i--)
            {
                Dynamic d = dynamics[i];
                if (d.Label == null)
                {
                    dynamics.RemoveAt(i);
                    continue;
                }
                string text = d.Text();
                if (d.Label.text != text) d.Label.text = text;
                if (d.Background != null && d.Color != null) d.Background.color = d.Color();
            }
        }

        private Transform NextRowSlot()
        {
            if (row == null || rowCount >= PerRow)
            {
                EndRow();
                row = CreateRow(Root).transform;
            }
            rowCount++;
            return row;
        }

        // ---- Shared widgets (the menu shell uses them too) -------------------------------------------------

        public static GameObject CreateRow(Transform parent, float height = DevMenuStyle.RowHeight)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var layout = go.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = DevMenuStyle.Spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            SetHeight(go, height);
            return go;
        }

        public static void SetHeight(GameObject go, float height)
        {
            var element = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            element.minHeight = height;
            element.preferredHeight = height;
            ((RectTransform)go.transform).sizeDelta = new Vector2(0f, height);
        }

        public static TextMeshProUGUI CreateText(Transform parent, string text, float size, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static Button CreateButton(Transform parent, string label, Color color, float fontSize, Action onClick, string name = null)
        {
            var go = new GameObject(name ?? "Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            if (onClick != null) button.onClick.AddListener(() => onClick());

            TextMeshProUGUI tmp = CreateText(go.transform, label, fontSize, Color.white, TextAlignmentOptions.Center);
            var rt = (RectTransform)tmp.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(8f, 4f);
            rt.offsetMax = new Vector2(-8f, -4f);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = DevMenuStyle.ButtonFontMin;
            tmp.fontSizeMax = fontSize;
            return button;
        }
    }
}
#endif
