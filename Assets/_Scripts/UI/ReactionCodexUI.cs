using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Elements;

namespace ProjectB.UI
{
    /// <summary>
    /// Sprint 21.7e: the reaction codex — all 11 reactions with their formula (two element icons), name and one line
    /// of effect. Reactions already seen on the save are bright with a check mark; the rest are muted but keep their
    /// formula, because planning a build matters more than a riddle. Two columns in landscape, one in portrait. The
    /// title and the counter share a line, the check mark ends the name line and the paddings are tight, so all 11
    /// rows fit a 16:9 screen in both orientations without scrolling (a hidden sixth row in landscape looked like a
    /// missing reaction); the list scrolls only where they do not fit, e.g. 4:3. Built in code once, opened from the
    /// pause menu and the abilities screen.
    /// </summary>
    public sealed class ReactionCodexUI : MonoBehaviour
    {
        /// <summary>Screen edge → card.</summary>
        private const float OUTER = 16f;
        /// <summary>Card edge → rows, left and right.</summary>
        private const float MARGIN = 24f;
        private const float HEADER = 84f;
        private const float BOTTOM = 12f;
        private const float ROW_GAP = 8f;
        private const float COLUMN_GAP = 16f;
        private const float ROW_PAD_X = 14f;
        private const float ROW_PAD_Y = 10f;
        private const float ICON_SIZE = 48f;
        private const float PLUS_WIDTH = 32f;
        private const float FORMULA_WIDTH = ICON_SIZE * 2f + PLUS_WIDTH + 4f;
        private const float CHECK_SIZE = 40f;
        private const float LANDSCAPE_MAX_WIDTH = 1888f;
        private const float PORTRAIT_MAX_WIDTH = 1040f;
        /// <summary>Title and counter: one band, both aligned by the baseline.</summary>
        private const float TITLE_TOP = 34f;
        private const float TITLE_BOTTOM = 90f;

        private sealed class Row
        {
            public ReactionId Reaction;
            public RectTransform Rect;
            public Image Background;
            public Image First;
            public TMP_Text Plus;
            public Image Second;
            public TMP_Text Name;
            public TMP_Text Description;
            public Image Check;
            public bool Discovered;
        }

        private readonly Row[] rows = new Row[ReactionIds.All.Length];
        private RectTransform card;
        private RectTransform viewport;
        private RectTransform content;
        private ScrollRect scroll;
        private TMP_Text title;
        private TMP_Text counter;
        private Button close;
        private Selectable previousFocus;
        private Func<ReactionId, bool> isDiscovered;

        public bool IsOpen => gameObject.activeSelf;
        public int RowCount => rows.Length;
        public int DiscoveredCount { get; private set; }
        public string TitleText => title != null ? title.text : string.Empty;
        public string CounterText => counter != null ? counter.text : string.Empty;
        public Button CloseButton => close;
        public int Columns { get; private set; } = 1;
        /// <summary>Whether the rows need scrolling at the current size.</summary>
        public bool IsScrollable => scroll != null && scroll.vertical;

        /// <summary>Raised after the codex closes (the caller restores its own focus).</summary>
        public event Action Closed;

        public static ReactionCodexUI Create(Transform parent)
        {
            var root = (RectTransform)new GameObject("Reaction Codex", typeof(RectTransform)).transform;
            root.SetParent(parent, false);
            root.gameObject.layer = parent.gameObject.layer;
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.gameObject.SetActive(false);
            var codex = root.gameObject.AddComponent<ReactionCodexUI>();
            codex.Build();
            return codex;
        }

        /// <param name="discovered">Whether the save has seen a reaction; null shows every reaction as unseen.</param>
        public void Show(Func<ReactionId, bool> discovered, Selectable source = null)
        {
            isDiscovered = discovered;
            previousFocus = source;
            Refresh();
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Resize();
            scroll.verticalNormalizedPosition = 1f;
            UiFocusHelper.SetFirstSelected(close);
        }

        public void Hide()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            if (previousFocus != null) UiFocusHelper.SetFirstSelected(previousFocus);
            previousFocus = null;
            Closed?.Invoke();
        }

        /// <summary>For tests: name, description and state of one row.</summary>
        public bool TryGetRow(int index, out ReactionId reaction, out string name, out string description,
            out bool discovered)
        {
            reaction = ReactionId.None;
            name = description = string.Empty;
            discovered = false;
            if (index < 0 || index >= rows.Length || rows[index] == null) return false;
            Row row = rows[index];
            reaction = row.Reaction;
            name = row.Name.text;
            description = row.Description.text;
            discovered = row.Discovered;
            return true;
        }

        /// <summary>Screen rectangle of a row in canvas units (tests check the layout).</summary>
        public RectTransform GetRowRect(int index) => index >= 0 && index < rows.Length ? rows[index]?.Rect : null;

        public RectTransform Card => card;
        public RectTransform Viewport => viewport;

        private void Refresh()
        {
            UiTheme theme = UiTheme.Current;
            ElementConfig elements = ElementConfig.Default;
            ReactionConfig reactions = ReactionConfig.Default;
            title.text = Loc.Get("ui.reaction.codex_title", "REACTIONS");
            DiscoveredCount = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                Row row = rows[i];
                ReactionLook look = reactions.GetLook(row.Reaction);
                bool seen = isDiscovered != null && isDiscovered(row.Reaction);
                row.Discovered = seen;
                if (seen) DiscoveredCount++;

                SetGlyph(row.First, look.first, elements, seen);
                SetGlyph(row.Second, look.second, elements, seen);
                row.Plus.color = seen ? theme.textSecondary : theme.textDisabled;
                row.Name.text = ReactionHints.Name(row.Reaction);
                row.Name.color = seen ? look.color : theme.textSecondary;
                row.Description.text = ReactionHints.Describe(row.Reaction, reactions);
                row.Description.color = seen ? theme.textPrimary : theme.textSecondary;
                row.Background.color = seen ? theme.surface : UiTheme.WithAlpha(theme.surface, 0.55f);
                row.Check.gameObject.SetActive(seen);
            }
            counter.text = Loc.Format("ui.reaction.codex_counter", DiscoveredCount, rows.Length);
        }

        private static void SetGlyph(Image image, ElementGlyph glyph, ElementConfig elements, bool bright)
        {
            image.sprite = elements.GetGlyphIcon(glyph);
            Color color = elements.GetGlyphColor(glyph);
            image.color = bright ? color : UiTheme.WithAlpha(color, 0.55f);
            image.enabled = image.sprite != null;
        }

        private void OnRectTransformDimensionsChange()
        {
            if (card != null && IsOpen) Resize();
        }

        private void Resize()
        {
            Rect area = ((RectTransform)transform).rect;
            if (area.width <= 0f || area.height <= 0f) return;

            bool landscape = area.width > area.height * 1.15f;
            Columns = landscape ? 2 : 1;
            float width = Mathf.Min(landscape ? LANDSCAPE_MAX_WIDTH : PORTRAIT_MAX_WIDTH, area.width - OUTER * 2f);
            float maxHeight = area.height - OUTER * 2f;

            // The counter follows the title on its line.
            float titleWidth = title.GetPreferredValues(title.text, float.PositiveInfinity, 0f).x;
            RectTransform counterRect = counter.rectTransform;
            counterRect.offsetMin = new Vector2(MARGIN + 4f + Mathf.Min(titleWidth, width * 0.5f) + 24f, -TITLE_BOTTOM);

            float columnWidth = (width - MARGIN * 2f - COLUMN_GAP * (Columns - 1)) / Columns;
            // The check mark ends the name line, so the description runs the full width under it.
            float textWidth = columnWidth - ROW_PAD_X * 2f - FORMULA_WIDTH;
            float nameWidth = textWidth - CHECK_SIZE - 8f;
            float rowHeight = 0f;
            for (int i = 0; i < rows.Length; i++)
            {
                Row row = rows[i];
                float nameHeight = row.Name.GetPreferredValues(row.Name.text, nameWidth, 0f).y;
                float descHeight = row.Description.GetPreferredValues(row.Description.text, textWidth, 0f).y;
                rowHeight = Mathf.Max(rowHeight, nameHeight + descHeight + ROW_PAD_Y * 2f);
            }
            rowHeight = Mathf.Ceil(Mathf.Max(rowHeight, 96f));

            int perColumn = Mathf.CeilToInt(rows.Length / (float)Columns);
            float contentHeight = perColumn * rowHeight + (perColumn - 1) * ROW_GAP;
            float height = Mathf.Min(maxHeight, HEADER + contentHeight + BOTTOM);
            card.sizeDelta = new Vector2(width, height);

            viewport.offsetMin = new Vector2(MARGIN, BOTTOM);
            viewport.offsetMax = new Vector2(-MARGIN, -HEADER);
            content.sizeDelta = new Vector2(0f, contentHeight);
            scroll.vertical = contentHeight > height - HEADER - BOTTOM + 0.5f;

            for (int i = 0; i < rows.Length; i++)
            {
                int column = i / perColumn;
                int line = i % perColumn;
                RectTransform rect = rows[i].Rect;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(column * (columnWidth + COLUMN_GAP), -line * (rowHeight + ROW_GAP));
                rect.sizeDelta = new Vector2(columnWidth, rowHeight);
                LayoutRow(rows[i], rowHeight, textWidth, nameWidth);
            }
        }

        private static void LayoutRow(Row row, float height, float textWidth, float nameWidth)
        {
            float iconY = -height * 0.5f;
            Place(row.First.rectTransform, ROW_PAD_X, iconY, ICON_SIZE, ICON_SIZE, 0f, 0.5f);
            Place(row.Plus.rectTransform, ROW_PAD_X + ICON_SIZE, iconY, PLUS_WIDTH, ICON_SIZE, 0f, 0.5f);
            Place(row.Second.rectTransform, ROW_PAD_X + ICON_SIZE + PLUS_WIDTH, iconY, ICON_SIZE, ICON_SIZE, 0f, 0.5f);

            float textX = ROW_PAD_X + FORMULA_WIDTH;
            float nameHeight = row.Name.GetPreferredValues(row.Name.text, nameWidth, 0f).y;
            float descHeight = row.Description.GetPreferredValues(row.Description.text, textWidth, 0f).y;
            float top = -(height - nameHeight - descHeight) * 0.5f;
            Place(row.Name.rectTransform, textX, top, nameWidth, nameHeight, 1f, 1f);
            Place(row.Description.rectTransform, textX, top - nameHeight, textWidth, descHeight, 1f, 1f);

            RectTransform check = row.Check.rectTransform;
            check.anchorMin = check.anchorMax = new Vector2(1f, 1f);
            check.pivot = new Vector2(1f, 0.5f);
            check.anchoredPosition = new Vector2(-ROW_PAD_X, top - nameHeight * 0.5f);
            check.sizeDelta = new Vector2(CHECK_SIZE, CHECK_SIZE);
        }

        /// <summary>Places a child by its top-left corner (pivot y picks the vertical reference).</summary>
        private static void Place(RectTransform rect, float x, float y, float width, float height, float pivotX,
            float pivotY)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, pivotY);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private void Build()
        {
            UiTheme theme = UiTheme.Current;
            RectTransform backdropRect = NewRect("Backdrop", transform);
            Stretch(backdropRect);
            Image backdrop = AddImage(backdropRect, null, theme.overlay);
            var outside = backdrop.gameObject.AddComponent<Button>();
            outside.transition = Selectable.Transition.None;
            outside.navigation = new Navigation { mode = Navigation.Mode.None };
            outside.onClick.AddListener(Hide);

            card = NewRect("Card", transform);
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            AddImage(card, theme.panelSprite, theme.surfaceSunken);

            title = AddText("Title", card, 46f, UiTextStyle.H1, theme.textPrimary);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.offsetMin = new Vector2(MARGIN + 4f, -TITLE_BOTTOM);
            titleRect.offsetMax = new Vector2(-110f, -TITLE_TOP);
            title.alignment = TextAlignmentOptions.BaselineLeft;

            // On the title's line, right after it (x is set in Resize).
            counter = AddText("Counter", card, 30f, UiTextStyle.Caption, theme.textSecondary);
            counter.textWrappingMode = TextWrappingModes.NoWrap;
            counter.overflowMode = TextOverflowModes.Ellipsis;
            RectTransform counterRect = counter.rectTransform;
            counterRect.anchorMin = new Vector2(0f, 1f);
            counterRect.anchorMax = new Vector2(1f, 1f);
            counterRect.pivot = new Vector2(0f, 1f);
            counterRect.offsetMin = new Vector2(MARGIN + 4f, -TITLE_BOTTOM);
            counterRect.offsetMax = new Vector2(-110f, -TITLE_TOP);
            counter.alignment = TextAlignmentOptions.BaselineLeft;

            RectTransform dismiss = NewRect("Close", card);
            dismiss.anchorMin = dismiss.anchorMax = dismiss.pivot = new Vector2(1f, 1f);
            dismiss.anchoredPosition = new Vector2(-22f, -22f);
            dismiss.sizeDelta = new Vector2(64f, 64f);
            Image face = AddImage(dismiss, theme.circleSprite, theme.surfaceRaised);
            close = dismiss.gameObject.AddComponent<Button>();
            close.targetGraphic = face;
            close.navigation = new Navigation { mode = Navigation.Mode.None };
            close.colors = theme.GetInteractionColors(close.colors);
            close.onClick.AddListener(Hide);
            RectTransform cross = NewRect("Cross", dismiss);
            cross.sizeDelta = new Vector2(28f, 28f);
            AddImage(cross, theme.iconClose, theme.textPrimary, false);

            viewport = NewRect("Viewport", card);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.gameObject.AddComponent<RectMask2D>();
            Image hit = AddImage(viewport, null, Color.clear);
            hit.raycastTarget = true;
            content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            scroll = card.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            for (int i = 0; i < rows.Length; i++) rows[i] = BuildRow(ReactionIds.All[i], content, theme);
        }

        private static Row BuildRow(ReactionId reaction, RectTransform parent, UiTheme theme)
        {
            RectTransform rect = NewRect("Row " + ReactionIds.Id(reaction), parent);
            Image background = AddImage(rect, theme.rowSprite != null ? theme.rowSprite : theme.panelSprite,
                theme.surface, false);

            Image first = AddImage(NewRect("First", rect), null, Color.white, false);
            first.preserveAspect = true;
            TMP_Text plus = AddText("Plus", rect, 34f, UiTextStyle.H2, theme.textSecondary);
            plus.text = "+";
            plus.alignment = TextAlignmentOptions.Center;
            Image second = AddImage(NewRect("Second", rect), null, Color.white, false);
            second.preserveAspect = true;

            TMP_Text name = AddText("Name", rect, 36f, UiTextStyle.H2, theme.textPrimary);
            name.alignment = TextAlignmentOptions.TopLeft;
            TMP_Text description = AddText("Description", rect, 34f, UiTextStyle.Body, theme.textPrimary);
            description.alignment = TextAlignmentOptions.TopLeft;
            Image check = AddImage(NewRect("Check", rect), theme.iconCheck, theme.success, false);
            check.preserveAspect = true;

            return new Row
            {
                Reaction = reaction, Rect = rect, Background = background, First = first, Plus = plus,
                Second = second, Name = name, Description = description, Check = check
            };
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Image AddImage(RectTransform rect, Sprite sprite, Color color, bool raycast = true)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            if (sprite != null && sprite.border.sqrMagnitude > 0f) image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private static TMP_Text AddText(string name, RectTransform parent, float size, UiTextStyle style, Color color)
        {
            RectTransform rect = NewRect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            rect.gameObject.AddComponent<ThemedText>().Configure(style, setSize: false);
            text.fontSize = size;
            text.color = color;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            return text;
        }
    }
}
