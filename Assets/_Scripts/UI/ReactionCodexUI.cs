using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Elements;

namespace ProjectB.UI
{
    /// <summary>
    /// Sprint 21.7e: the reaction codex — all 11 reactions with their formula (two element icons), name and one line
    /// of effect. Reactions already seen on the save are bright with a check mark; the rest are muted but keep their
    /// formula, because planning a build matters more than a riddle. Two columns in landscape, one in portrait; the
    /// title and the counter share a line, the check mark ends the name line. Built in code once, opened from the
    /// pause menu and the abilities screen.
    /// <para>Plan 22.4b: the numbers of the element table (<see cref="ReactionCodexFigures"/>). Over the reactions — the
    /// power line and the statuses Burning and Poisoned; under them — "On you": what puddles do to the hero in health
    /// points, whose puddles hurt him, his elemental protection and how statuses slow him. In the pause the numbers are
    /// the run's (hero level and bonuses, run time, protection), in the menu those of a run's start. All of it no longer
    /// fits one 16:9 screen, so the list scrolls (wheel, drag, and up / down on the keyboard or the gamepad while the
    /// close button has the focus) and shows a thin scrollbar.</para>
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
        private const float SECTION_GAP = 28f;
        private const float ROW_PAD_X = 14f;
        private const float ROW_PAD_Y = 10f;
        private const float ICON_SIZE = 48f;
        private const float PLUS_WIDTH = 32f;
        private const float FORMULA_WIDTH = ICON_SIZE * 2f + PLUS_WIDTH + 4f;
        private const float CHECK_SIZE = 40f;
        private const float LINE_ICON = 40f;
        private const float LINE_ICON_GAP = 12f;
        private const float SCROLLBAR_WIDTH = 8f;
        /// <summary>Share of the visible list one up / down press scrolls.</summary>
        private const float SCROLL_STEP = 0.6f;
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
            /// <summary>A status row: one element icon, no formula and no check mark.</summary>
            public bool Single;
        }

        private sealed class Line
        {
            public Image Icon;
            public TMP_Text Text;
        }

        private readonly Row[] rows = new Row[ReactionIds.All.Length];
        private readonly Row[] statusRows = new Row[ReactionCodexText.StatusElements.Length];
        private readonly Line[] onYouLines = new Line[ReactionCodexText.OnYouLineCount];
        private RectTransform card;
        private RectTransform viewport;
        private RectTransform content;
        private ScrollRect scroll;
        private Scrollbar scrollbar;
        private TMP_Text title;
        private TMP_Text counter;
        private TMP_Text powerLine;
        private TMP_Text onYouTitle;
        private TMP_Text ownersLine;
        private TMP_Text onYouTime;
        private TMP_Text protectionLine;
        private TMP_Text slowLine;
        private TMP_Text wetLine;
        private Button close;
        private Selectable previousFocus;
        private Func<ReactionId, bool> isDiscovered;
        private ReactionCodexFigures figures;

        public bool IsOpen => gameObject.activeSelf;
        public int RowCount => rows.Length;
        public int DiscoveredCount { get; private set; }
        public string TitleText => title != null ? title.text : string.Empty;
        public string CounterText => counter != null ? counter.text : string.Empty;
        public Button CloseButton => close;
        public int Columns { get; private set; } = 1;
        /// <summary>Whether the list needs scrolling at the current size.</summary>
        public bool IsScrollable => scroll != null && scroll.vertical;

        /// <summary>The power line over the statuses: hero level and element power (pause) or the level-1 note (menu).</summary>
        public string PowerText => powerLine != null ? powerLine.text : string.Empty;
        public int StatusRowCount => statusRows.Length;
        public string OnYouTitleText => onYouTitle != null ? onYouTitle.text : string.Empty;
        public string OnYouTimeText => onYouTime != null ? onYouTime.text : string.Empty;
        /// <summary>"Your own puddles hurt you…"; empty (and hidden) while only enemy puddles hurt the hero.</summary>
        public string OwnersText => ownersLine != null && ownersLine.gameObject.activeSelf ? ownersLine.text : string.Empty;
        /// <summary>"Elemental Protection: -30%…"; empty (and hidden) without protection.</summary>
        public string ProtectionText =>
            protectionLine != null && protectionLine.gameObject.activeSelf ? protectionLine.text : string.Empty;
        public int OnYouLineCount => onYouLines.Length;
        public string SlowText => slowLine != null ? slowLine.text : string.Empty;
        public string WetText => wetLine != null ? wetLine.text : string.Empty;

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

        /// <summary>Opens with the numbers of a run's start (the menu).</summary>
        /// <param name="discovered">Whether the save has seen a reaction; null shows every reaction as unseen.</param>
        public void Show(Func<ReactionId, bool> discovered, Selectable source = null) =>
            Show(discovered, ReactionCodexFigures.AtRunStart(), source);

        /// <param name="discovered">Whether the save has seen a reaction; null shows every reaction as unseen.</param>
        /// <param name="numbers">The run's numbers (pause) or those of a run's start (menu).</param>
        public void Show(Func<ReactionId, bool> discovered, in ReactionCodexFigures numbers, Selectable source = null)
        {
            isDiscovered = discovered;
            figures = numbers;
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

        /// <summary>For tests: name and description of a status row (Burning, Poisoned).</summary>
        public bool TryGetStatusRow(int index, out string name, out string description)
        {
            name = description = string.Empty;
            if (index < 0 || index >= statusRows.Length || statusRows[index] == null) return false;
            name = statusRows[index].Name.text;
            description = statusRows[index].Description.text;
            return true;
        }

        /// <summary>For tests: one line of "On you" (Burning, Poisoned, current, Explosion).</summary>
        public string GetOnYouLine(int index) =>
            index >= 0 && index < onYouLines.Length && onYouLines[index] != null ? onYouLines[index].Text.text : string.Empty;

        /// <summary>Screen rectangle of a row in canvas units (tests check the layout).</summary>
        public RectTransform GetRowRect(int index) => index >= 0 && index < rows.Length ? rows[index]?.Rect : null;

        public RectTransform Card => card;
        public RectTransform Viewport => viewport;
        /// <summary>The scrolled list: every row and line is its direct child (tests check the layout).</summary>
        public RectTransform Content => content;

        /// <summary>Scrolls the list by a share of its visible height: + up, − down (keyboard and gamepad).</summary>
        public void ScrollBy(float viewports)
        {
            if (!IsScrollable) return;
            float hidden = content.rect.height - viewport.rect.height;
            if (hidden <= 0f) return;
            float step = viewports * viewport.rect.height / hidden;
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + step);
        }

        private void Refresh()
        {
            UiTheme theme = UiTheme.Current;
            ElementConfig elements = ElementConfig.Default;
            ReactionConfig reactions = ReactionConfig.Default;
            ElementPower power = figures.Power ?? ElementPower.Default;
            title.text = Loc.Get("ui.reaction.codex_title", "REACTIONS");
            powerLine.text = ReactionCodexText.PowerLine(in figures);

            for (int i = 0; i < statusRows.Length; i++)
            {
                Row row = statusRows[i];
                Element element = ReactionCodexText.StatusElements[i];
                ElementGlyph glyph = ElementGlyphs.Of(element);
                SetGlyph(row.First, glyph, elements, true);
                row.Name.text = ReactionCodexText.StatusName(element);
                row.Name.color = elements.GetGlyphColor(glyph);
                row.Description.text = ReactionCodexText.StatusDescription(element, power, elements);
                row.Description.color = theme.textPrimary;
                row.Background.color = theme.surface;
            }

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
                row.Description.text = ReactionHints.Describe(row.Reaction, reactions, power);
                row.Description.color = seen ? theme.textPrimary : theme.textSecondary;
                row.Background.color = seen ? theme.surface : UiTheme.WithAlpha(theme.surface, 0.55f);
                row.Check.gameObject.SetActive(seen);
            }
            counter.text = Loc.Format("ui.reaction.codex_counter", DiscoveredCount, rows.Length);

            onYouTitle.text = Loc.Get(ReactionCodexText.OnYouTitleKey, "On you");
            SetOptionalLine(ownersLine, ReactionCodexText.OwnersLine(in figures));
            onYouTime.text = ReactionCodexText.OnYouTime(in figures);
            SetOptionalLine(protectionLine, ReactionCodexText.ProtectionLine(in figures));
            for (int i = 0; i < onYouLines.Length; i++)
            {
                SetGlyph(onYouLines[i].Icon, ReactionCodexText.OnYouGlyph(i), elements, true);
                onYouLines[i].Text.text = ReactionCodexText.OnYouLine(i, in figures, reactions);
                onYouLines[i].Text.color = ReactionCodexText.IsOnYouHealing(i, in figures)
                    ? theme.success
                    : theme.textPrimary;
            }
            slowLine.text = ReactionCodexText.SlowLine(elements);
            wetLine.text = ReactionCodexText.WetLine(in figures);
        }

        /// <summary>A line that shows only when it has text (whose puddles hurt, protection).</summary>
        private static void SetOptionalLine(TMP_Text line, string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            line.text = show ? text : string.Empty;
            if (line.gameObject.activeSelf != show) line.gameObject.SetActive(show);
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

            float contentWidth = width - MARGIN * 2f;
            float columnWidth = (contentWidth - COLUMN_GAP * (Columns - 1)) / Columns;
            // The check mark ends the name line, so the description runs the full width under it.
            float textWidth = columnWidth - ROW_PAD_X * 2f - FORMULA_WIDTH;
            float nameWidth = textWidth - CHECK_SIZE - 8f;
            float rowHeight = 96f;
            for (int i = 0; i < rows.Length; i++) rowHeight = Mathf.Max(rowHeight, RowHeight(rows[i], textWidth, nameWidth));
            for (int i = 0; i < statusRows.Length; i++)
                rowHeight = Mathf.Max(rowHeight, RowHeight(statusRows[i], textWidth, nameWidth));
            rowHeight = Mathf.Ceil(rowHeight);
            float rowStep = rowHeight + ROW_GAP;

            // Power line, then the statuses on enemies over the reactions.
            float y = PlaceText(powerLine, 0f, contentWidth) + ROW_GAP;
            for (int i = 0; i < statusRows.Length; i++)
                PlaceRow(statusRows[i], i % Columns, y + i / Columns * rowStep, columnWidth, rowHeight, textWidth, nameWidth);
            y += Mathf.CeilToInt(statusRows.Length / (float)Columns) * rowStep;

            int perColumn = Mathf.CeilToInt(rows.Length / (float)Columns);
            for (int i = 0; i < rows.Length; i++)
                PlaceRow(rows[i], i / perColumn, y + i % perColumn * rowStep, columnWidth, rowHeight, textWidth, nameWidth);
            y += perColumn * rowStep - ROW_GAP + SECTION_GAP;

            // "On you": title, whose puddles hurt, the run time line, the damage lines in health points, the
            // protection, the slows.
            y = PlaceText(onYouTitle, y, contentWidth);
            if (ownersLine.gameObject.activeSelf) y = PlaceText(ownersLine, y, contentWidth);
            y = PlaceText(onYouTime, y, contentWidth) + ROW_GAP;
            float lineTextWidth = columnWidth - LINE_ICON - LINE_ICON_GAP;
            float lineHeight = LINE_ICON;
            for (int i = 0; i < onYouLines.Length; i++)
            {
                TMP_Text text = onYouLines[i].Text;
                lineHeight = Mathf.Max(lineHeight, text.GetPreferredValues(text.text, lineTextWidth, 0f).y);
            }
            lineHeight = Mathf.Ceil(lineHeight);
            for (int i = 0; i < onYouLines.Length; i++)
            {
                float x = i % Columns * (columnWidth + COLUMN_GAP);
                float top = y + i / Columns * (lineHeight + ROW_GAP);
                Place(onYouLines[i].Icon.rectTransform, x, -(top + lineHeight * 0.5f), LINE_ICON, LINE_ICON, 0f, 0.5f);
                Place(onYouLines[i].Text.rectTransform, x + LINE_ICON + LINE_ICON_GAP, -top, lineTextWidth, lineHeight, 0f, 1f);
            }
            y += Mathf.CeilToInt(onYouLines.Length / (float)Columns) * (lineHeight + ROW_GAP);
            if (protectionLine.gameObject.activeSelf) y = PlaceText(protectionLine, y, contentWidth) + ROW_GAP * 0.5f;
            y = PlaceText(slowLine, y, contentWidth) + ROW_GAP * 0.5f;
            y = PlaceText(wetLine, y, contentWidth);
            float contentHeight = Mathf.Ceil(y);

            float height = Mathf.Min(maxHeight, HEADER + contentHeight + BOTTOM);
            card.sizeDelta = new Vector2(width, height);

            viewport.offsetMin = new Vector2(MARGIN, BOTTOM);
            viewport.offsetMax = new Vector2(-MARGIN, -HEADER);
            content.sizeDelta = new Vector2(0f, contentHeight);
            bool scrolls = contentHeight > height - HEADER - BOTTOM + 0.5f;
            scroll.vertical = scrolls;
            if (scrollbar.gameObject.activeSelf != scrolls) scrollbar.gameObject.SetActive(scrolls);
            if (scrolls) scrollbar.size = Mathf.Clamp((height - HEADER - BOTTOM) / contentHeight, 0.1f, 1f);
        }

        private static float RowHeight(Row row, float textWidth, float nameWidth)
        {
            float nameHeight = row.Name.GetPreferredValues(row.Name.text, row.Single ? textWidth : nameWidth, 0f).y;
            float descHeight = row.Description.GetPreferredValues(row.Description.text, textWidth, 0f).y;
            return nameHeight + descHeight + ROW_PAD_Y * 2f;
        }

        private static void PlaceRow(Row row, int column, float top, float columnWidth, float rowHeight, float textWidth,
            float nameWidth)
        {
            RectTransform rect = row.Rect;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(column * (columnWidth + COLUMN_GAP), -top);
            rect.sizeDelta = new Vector2(columnWidth, rowHeight);
            LayoutRow(row, rowHeight, textWidth, row.Single ? textWidth : nameWidth);
        }

        /// <summary>A full-width text line at <paramref name="top"/>; returns its bottom.</summary>
        private static float PlaceText(TMP_Text text, float top, float width)
        {
            float height = Mathf.Ceil(text.GetPreferredValues(text.text, width, 0f).y);
            Place(text.rectTransform, 0f, -top, width, height, 0f, 1f);
            return top + height;
        }

        private static void LayoutRow(Row row, float height, float textWidth, float nameWidth)
        {
            float iconY = -height * 0.5f;
            if (row.Single)
            {
                Place(row.First.rectTransform, ROW_PAD_X + (FORMULA_WIDTH - ICON_SIZE) * 0.5f, iconY, ICON_SIZE,
                    ICON_SIZE, 0f, 0.5f);
            }
            else
            {
                Place(row.First.rectTransform, ROW_PAD_X, iconY, ICON_SIZE, ICON_SIZE, 0f, 0.5f);
                Place(row.Plus.rectTransform, ROW_PAD_X + ICON_SIZE, iconY, PLUS_WIDTH, ICON_SIZE, 0f, 0.5f);
                Place(row.Second.rectTransform, ROW_PAD_X + ICON_SIZE + PLUS_WIDTH, iconY, ICON_SIZE, ICON_SIZE, 0f, 0.5f);
            }

            float textX = ROW_PAD_X + FORMULA_WIDTH;
            float nameHeight = row.Name.GetPreferredValues(row.Name.text, nameWidth, 0f).y;
            float descHeight = row.Description.GetPreferredValues(row.Description.text, textWidth, 0f).y;
            float top = -(height - nameHeight - descHeight) * 0.5f;
            Place(row.Name.rectTransform, textX, top, nameWidth, nameHeight, 1f, 1f);
            Place(row.Description.rectTransform, textX, top - nameHeight, textWidth, descHeight, 1f, 1f);

            if (row.Single) return;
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
            // Up / down with the close button focused scroll the list: it is the codex's only selectable.
            dismiss.gameObject.AddComponent<MoveScrolls>().Codex = this;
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
            scrollbar = BuildScrollbar(card, theme);
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            powerLine = AddText("Power", content, 30f, UiTextStyle.Caption, theme.textSecondary);
            for (int i = 0; i < statusRows.Length; i++)
            {
                statusRows[i] = BuildRow(ReactionId.None, content, theme,
                    "Status " + ReactionCodexText.StatusElements[i]);
                statusRows[i].Single = true;
                statusRows[i].Plus.gameObject.SetActive(false);
                statusRows[i].Second.gameObject.SetActive(false);
                statusRows[i].Check.gameObject.SetActive(false);
            }
            for (int i = 0; i < rows.Length; i++)
                rows[i] = BuildRow(ReactionIds.All[i], content, theme, "Row " + ReactionIds.Id(ReactionIds.All[i]));

            onYouTitle = AddText("On You", content, 36f, UiTextStyle.H2, theme.textPrimary);
            ownersLine = AddText("On You Owners", content, 30f, UiTextStyle.Body, theme.textPrimary);
            onYouTime = AddText("On You Time", content, 30f, UiTextStyle.Caption, theme.textSecondary);
            for (int i = 0; i < onYouLines.Length; i++)
            {
                Image icon = AddImage(NewRect("On You Icon " + i, content), null, Color.white, false);
                icon.preserveAspect = true;
                TMP_Text text = AddText("On You Line " + i, content, 32f, UiTextStyle.Body, theme.textPrimary);
                text.alignment = TextAlignmentOptions.MidlineLeft;
                onYouLines[i] = new Line { Icon = icon, Text = text };
            }
            protectionLine = AddText("Protection", content, 30f, UiTextStyle.Body, theme.textPrimary);
            slowLine = AddText("Slow", content, 30f, UiTextStyle.Body, theme.textSecondary);
            wetLine = AddText("Wet", content, 30f, UiTextStyle.Body, theme.textSecondary);
        }

        /// <summary>A thin bar in the right margin of the card; shown only while the list scrolls.</summary>
        private static Scrollbar BuildScrollbar(RectTransform parent, UiTheme theme)
        {
            RectTransform bar = NewRect("Scrollbar", parent);
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = Vector2.one;
            bar.pivot = new Vector2(0.5f, 0.5f);
            float x = -MARGIN * 0.5f;
            bar.offsetMin = new Vector2(x - SCROLLBAR_WIDTH * 0.5f, BOTTOM);
            bar.offsetMax = new Vector2(x + SCROLLBAR_WIDTH * 0.5f, -HEADER);
            RectTransform area = NewRect("Sliding Area", bar);
            Stretch(area);
            RectTransform handle = NewRect("Handle", area);
            Stretch(handle);
            Image handleImage = AddImage(handle, theme.pillSprite, theme.textDisabled);
            var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImage;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scrollbar.transition = Selectable.Transition.None;
            return scrollbar;
        }

        private static Row BuildRow(ReactionId reaction, RectTransform parent, UiTheme theme, string name)
        {
            RectTransform rect = NewRect(name, parent);
            Image background = AddImage(rect, theme.rowSprite != null ? theme.rowSprite : theme.panelSprite,
                theme.surface, false);

            Image first = AddImage(NewRect("First", rect), null, Color.white, false);
            first.preserveAspect = true;
            TMP_Text plus = AddText("Plus", rect, 34f, UiTextStyle.H2, theme.textSecondary);
            plus.text = "+";
            plus.alignment = TextAlignmentOptions.Center;
            Image second = AddImage(NewRect("Second", rect), null, Color.white, false);
            second.preserveAspect = true;

            TMP_Text nameText = AddText("Name", rect, 36f, UiTextStyle.H2, theme.textPrimary);
            nameText.alignment = TextAlignmentOptions.TopLeft;
            TMP_Text description = AddText("Description", rect, 34f, UiTextStyle.Body, theme.textPrimary);
            description.alignment = TextAlignmentOptions.TopLeft;
            Image check = AddImage(NewRect("Check", rect), theme.iconCheck, theme.success, false);
            check.preserveAspect = true;

            return new Row
            {
                Reaction = reaction, Rect = rect, Background = background, First = first, Plus = plus,
                Second = second, Name = nameText, Description = description, Check = check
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

        /// <summary>Up / down on the focused close button scroll the codex (keyboard arrows, gamepad stick and d-pad).</summary>
        private sealed class MoveScrolls : MonoBehaviour, IMoveHandler
        {
            public ReactionCodexUI Codex;

            public void OnMove(AxisEventData eventData)
            {
                if (Codex == null) return;
                if (eventData.moveDir == MoveDirection.Up) Codex.ScrollBy(SCROLL_STEP);
                else if (eventData.moveDir == MoveDirection.Down) Codex.ScrollBy(-SCROLL_STEP);
            }
        }
    }
}
