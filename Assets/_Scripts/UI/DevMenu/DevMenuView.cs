#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// The DEV menu shell: the "DEV" button, a panel that always fits the screen, a header with FPS and the run line,
    /// the tab strip and one scrollable content per tab. Landscape docks the panel on the left with the tabs in a
    /// column, so the right of the arena stays visible; portrait docks it at the bottom with the tabs in a grid above
    /// the content. A tab is built the first time it is shown; a new screen size rebuilds the panel.
    /// </summary>
    public sealed class DevMenuView
    {
        public const string ToggleButtonName = "CheatToggleBtn";
        private const float Margin = 20f;
        private const float HeaderHeight = 64f;
        private const float TabHeight = 58f;
        private const float TabColumnWidth = 200f;
        private const int PortraitTabColumns = 4;
        private const float ContentPadding = 12f;
        private const float RefreshInterval = 0.25f;

        private readonly RectTransform area;
        private readonly IReadOnlyList<IDevMenuTab> tabs;
        private readonly Func<string> status;

        private GameObject panel;
        private ScrollRect scroll;
        private TextMeshProUGUI statusLabel;
        private RectTransform[] contents;
        private DevMenuBuilder[] builders;
        private Button[] tabButtons;
        private float contentWidth;
        private Vector2 builtForSize;
        private float nextRefresh;

        public bool IsOpen => panel != null && panel.activeSelf;
        public int ActiveTab { get; private set; }
        public bool IsLandscape { get; private set; }
        public GameObject Panel => panel;

        public DevMenuView(RectTransform area, IReadOnlyList<IDevMenuTab> tabs, Func<string> status)
        {
            this.area = area;
            this.tabs = tabs;
            this.status = status;
            BuildToggleButton();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            EnsurePanel();
            panel.SetActive(true);
            ShowTab(ActiveTab);
        }

        public void Close()
        {
            if (panel != null) panel.SetActive(false);
        }

        public void ShowTab(int index)
        {
            EnsurePanel();
            ActiveTab = Mathf.Clamp(index, 0, tabs.Count - 1);
            for (int i = 0; i < contents.Length; i++)
            {
                bool active = i == ActiveTab;
                if (active && builders[i] == null) BuildTab(i);
                if (contents[i] != null) contents[i].gameObject.SetActive(active);
            }
            scroll.StopMovement();
            scroll.content = contents[ActiveTab];
            tabs[ActiveTab].OnShown();
            Refresh();
        }

        public int IndexOf(string title)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i].Title == title) return i;
            }
            return -1;
        }

        /// <summary>Refreshes the open panel a few times a second and rebuilds it when the screen size changed.</summary>
        public void Tick(float unscaledTime)
        {
            if (!IsOpen) return;
            if (SizeChanged())
            {
                Rebuild();
                return;
            }
            if (unscaledTime < nextRefresh) return;
            nextRefresh = unscaledTime + RefreshInterval;
            Refresh();
        }

        public void Refresh()
        {
            if (panel == null) return;
            if (statusLabel != null) statusLabel.text = status();
            builders[ActiveTab]?.Refresh();
            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool active = i == ActiveTab;
                ((Image)tabButtons[i].targetGraphic).color = active ? DevMenuStyle.TabActive : DevMenuStyle.TabIdle;
                tabButtons[i].GetComponentInChildren<TextMeshProUGUI>().color = active ? DevMenuStyle.Panel : Color.white;
            }
        }

        private bool SizeChanged()
        {
            Vector2 size = area.rect.size;
            return Mathf.Abs(size.x - builtForSize.x) > 1f || Mathf.Abs(size.y - builtForSize.y) > 1f;
        }

        private void Rebuild()
        {
            bool open = IsOpen;
            if (panel != null)
            {
                panel.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(panel);
                else UnityEngine.Object.DestroyImmediate(panel);
                panel = null;
            }
            if (open) Open();
        }

        private void EnsurePanel()
        {
            if (panel != null) return;
            BuildPanel();
        }

        private void BuildToggleButton()
        {
            Button toggle = DevMenuBuilder.CreateButton(area, "DEV", DevMenuStyle.ToggleButton, 26f, Toggle, ToggleButtonName);
            var rt = (RectTransform)toggle.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(28f, 200f);
            rt.sizeDelta = new Vector2(124f, 68f);
        }

        private void BuildPanel()
        {
            Vector2 size = area.rect.size;
            builtForSize = size;
            IsLandscape = size.x > size.y;
            float pad = DevMenuStyle.Padding;

            float width = IsLandscape ? Mathf.Min(1040f, size.x * 0.62f) : size.x - 2f * pad;
            float height = IsLandscape ? size.y - 2f * Margin : Mathf.Min(size.y * 0.64f, 1350f);

            panel = new GameObject("DevMenuPanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(area, false);
            panel.GetComponent<Image>().color = DevMenuStyle.Panel;
            var panelRt = (RectTransform)panel.transform;
            panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = IsLandscape ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0f);
            panelRt.anchoredPosition = IsLandscape ? new Vector2(Margin, 0f) : new Vector2(0f, pad);
            panelRt.sizeDelta = new Vector2(width, height);

            BuildHeader(panelRt, pad);

            int tabRows = Mathf.CeilToInt(tabs.Count / (float)PortraitTabColumns);
            float tabsHeight = tabRows * TabHeight + (tabRows - 1) * DevMenuStyle.Spacing;
            float top = HeaderHeight + pad;

            RectTransform tabStrip = Rect("Tabs", panelRt);
            RectTransform body;
            if (IsLandscape)
            {
                Place(tabStrip, pad, top, TabColumnWidth, height - top - pad);
                var column = tabStrip.gameObject.AddComponent<VerticalLayoutGroup>();
                column.spacing = DevMenuStyle.Spacing;
                column.childControlWidth = true;
                column.childControlHeight = false;
                column.childForceExpandWidth = true;
                column.childForceExpandHeight = false;
                body = Rect("Body", panelRt);
                Place(body, 2f * pad + TabColumnWidth, top, width - 3f * pad - TabColumnWidth, height - top - pad);
            }
            else
            {
                Place(tabStrip, pad, top, width - 2f * pad, tabsHeight);
                var grid = tabStrip.gameObject.AddComponent<GridLayoutGroup>();
                grid.spacing = new Vector2(DevMenuStyle.Spacing, DevMenuStyle.Spacing);
                grid.cellSize = new Vector2((width - 2f * pad - (PortraitTabColumns - 1) * DevMenuStyle.Spacing) / PortraitTabColumns, TabHeight);
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = PortraitTabColumns;
                body = Rect("Body", panelRt);
                float bodyTop = top + tabsHeight + pad;
                Place(body, pad, bodyTop, width - 2f * pad, height - bodyTop - pad);
            }

            tabButtons = new Button[tabs.Count];
            for (int i = 0; i < tabs.Count; i++)
            {
                int index = i;
                Button tab = DevMenuBuilder.CreateButton(tabStrip, tabs[i].Title, DevMenuStyle.TabIdle, 24f, () => ShowTab(index), "Tab_" + tabs[i].Title);
                ((RectTransform)tab.transform).sizeDelta = new Vector2(0f, TabHeight);
                tabButtons[i] = tab;
            }

            body.gameObject.AddComponent<Image>().color = DevMenuStyle.Scroll;
            body.gameObject.AddComponent<RectMask2D>();
            scroll = body.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = body;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            float bodyWidth = body.sizeDelta.x;
            contentWidth = bodyWidth - 2f * ContentPadding;
            contents = new RectTransform[tabs.Count];
            builders = new DevMenuBuilder[tabs.Count];
            for (int i = 0; i < tabs.Count; i++) contents[i] = CreateContent(body, tabs[i].Title);
        }

        private void BuildHeader(RectTransform panelRt, float pad)
        {
            RectTransform header = Rect("Header", panelRt);
            Place(header, pad, pad * 0.5f, panelRt.sizeDelta.x - 2f * pad, HeaderHeight);
            var row = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = DevMenuStyle.Spacing;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = true;

            TextMeshProUGUI title = DevMenuBuilder.CreateText(header, "DEV (F1)", 28f, DevMenuStyle.Title, TextAlignmentOptions.MidlineLeft);
            title.gameObject.AddComponent<LayoutElement>().preferredWidth = 130f;

            statusLabel = DevMenuBuilder.CreateText(header, status(), 22f, DevMenuStyle.Status, TextAlignmentOptions.MidlineLeft);
            statusLabel.enableAutoSizing = true;
            statusLabel.fontSizeMin = DevMenuStyle.ButtonFontMin;
            statusLabel.fontSizeMax = 22f;
            statusLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            Button close = DevMenuBuilder.CreateButton(header, "X", DevMenuStyle.Danger, 28f, Close, "CloseBtn");
            var closeLayout = close.gameObject.AddComponent<LayoutElement>();
            closeLayout.preferredWidth = HeaderHeight;
            closeLayout.minWidth = HeaderHeight;
        }

        private RectTransform CreateContent(RectTransform body, string title)
        {
            RectTransform content = Rect("Content_" + title, body);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            int p = Mathf.RoundToInt(ContentPadding);
            layout.padding = new RectOffset(p, p, p, p);
            layout.spacing = DevMenuStyle.Spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            content.gameObject.SetActive(false);
            return content;
        }

        private void BuildTab(int index)
        {
            var builder = new DevMenuBuilder(contents[index], contentWidth, Refresh);
            builders[index] = builder;
            tabs[index].Build(builder);
            builder.EndRow();
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Places <paramref name="rt"/> by its top-left corner inside a parent anchored the same way.</summary>
        private static void Place(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(width, height);
        }
    }
}
#endif
