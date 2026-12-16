using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Game Over "RUN STATS" panel by the author's mockup (16.12.2026), in place in <c>Gameplay.unity</c> (idempotent): the
    /// three stat cards (kills, level, best combo) and the coin and shard pills under them become one panel in the left
    /// column — a striped band with a tab holding a medal and the title, then a tinted row per stat: icon, caption on the
    /// left, value on the right, and last the achievements unlocked this run (<see cref="RunAchievementsList"/>, which
    /// also replaces their old card). Rows and achievements scroll as one block under the band, capped per layout mode
    /// (<see cref="AdaptiveScrollHeight"/>). The combo row shows from x2, the shards
    /// row only when the run earned shards (<see cref="GameOverUI"/>). Titles and numbers are flat Rubik Bold. Art:
    /// <see cref="RunStatsSpec"/>. Run after <c>UiKitGenerator.GenerateFramesOnly</c> and <c>UiThemeApplier.EnsureThemeAsset</c>.
    /// </summary>
    public static class GameOverRunStatsTool
    {
        public const string PANEL_NAME = "RunStats";
        private const float ROW_GAP = 10f;
        private const int SIDE_PAD = 22;
        private const int TOP_GAP = 14;
        private const int BOTTOM_PAD = 16;
        private const float ICON_SIZE = 34f;
        private const float CAPTION_SCALE = 0.82f;
        private const float VALUE_SCALE = 0.8f;
        private const float TITLE_SCALE = 0.7f;
        private const float ACH_ROW_HEIGHT = 44f;
        private const float SCROLLBAR_WIDTH = 6f;
        private const float SCROLLBAR_INSET = 8f;
        /// <summary>
        /// Body caps: landscape fits four rows with the ad buttons still on a 16:9 screen (800×450 included); portrait
        /// shows everything a run normally has.
        /// </summary>
        private const float LANDSCAPE_BODY_MAX = 256f;
        private const float PORTRAIT_BODY_MAX = 700f;
        private const float ACH_ROW_GAP = 8f;

        [MenuItem("ProjectB/UI/Game Over Run Stats")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(UiRedesignHudTool.GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[GameOverRunStatsTool] Run stats panel built.");
        }

        public static void Apply(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (GameOverUI gameOver in root.GetComponentsInChildren<GameOverUI>(true)) Build(gameOver);
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }

        public static void Build(GameOverUI gameOver)
        {
            Transform left = gameOver.transform.Find("Content/Layout/Columns/LeftColumn");
            if (left == null)
            {
                Debug.LogWarning("[GameOverRunStatsTool] Content/Layout/Columns/LeftColumn not found.");
                return;
            }

            // The panel takes the place of the stat cards and the reward pills.
            int index = -1;
            foreach (string old in new[] { PANEL_NAME, "StatChips", "Rewards", "RunAchievementsSection" })
            {
                Transform t = left.Find(old);
                if (t == null) continue;
                if (index < 0) index = t.GetSiblingIndex();
                Object.DestroyImmediate(t.gameObject);
            }

            UiTheme theme = Theme;
            Image panel = Img(left, PANEL_NAME, UiSprite.StatsPanel, UiColor.White);
            panel.pixelsPerUnitMultiplier = RunStatsSpec.Scale;
            if (index >= 0) panel.transform.SetSiblingIndex(index);
            VL(panel.gameObject, ROW_GAP, Pad(SIDE_PAD, SIDE_PAD, (int)RunStatsSpec.BandHeight + TOP_GAP, BOTTOM_PAD), TextAnchor.UpperCenter);
            LE(panel.gameObject, flexH: 0f, flexW: 1f);

            // Striped band under the tab, clipped to the panel's inner shape.
            Image mask = Img(panel.transform, "BandMask", UiSprite.StatsBandMask, UiColor.White);
            mask.pixelsPerUnitMultiplier = RunStatsSpec.Scale;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            LE(mask.gameObject, ignore: true);
            float border = RunStatsSpec.PanelBorder;
            Band(Rt(mask), true, border, RunStatsSpec.BandHeight - border - RunStatsSpec.BandLine, border, border);
            Image stripes = Img(mask.transform, "Stripes", UiSprite.Stripes, UiColor.White);
            stripes.type = Image.Type.Tiled;
            stripes.pixelsPerUnitMultiplier = RunStatsSpec.Scale;
            Stretch(Rt(stripes));

            // Title tab: medal + "RUN STATS", as wide as its content.
            Image tab = Img(panel.transform, "Tab", UiSprite.StatsTab, UiColor.White);
            tab.pixelsPerUnitMultiplier = RunStatsSpec.Scale;
            LE(tab.gameObject, ignore: true);
            Place(Rt(tab), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -border),
                new Vector2(300f, RunStatsSpec.TabHeight + RunStatsSpec.TabShadow));
            int tabPad = (int)(RunStatsSpec.TabHalo + RunStatsSpec.TabSlant) + 20;
            HL(tab.gameObject, 10f, Pad(tabPad, tabPad, 0, (int)RunStatsSpec.TabShadow), TextAnchor.MiddleCenter);
            tab.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            Image medal = Img(tab.transform, "Medal", UiSprite.Medal, UiColor.White);
            medal.preserveAspect = true;
            LE(medal.gameObject, minW: RunStatsSpec.MedalSize, prefW: RunStatsSpec.MedalSize, minH: RunStatsSpec.MedalSize, prefH: RunStatsSpec.MedalSize);
            TextMeshProUGUI title = Txt(tab.transform, "Title", Loc("ui.gameover.run_stats", "RUN STATS"), UiTextStyle.H2,
                UiColor.TextPrimary, TextAlignmentOptions.Center, true, TITLE_SCALE);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Flat(title, TITLE_SCALE);
            Localize(title, "ui.gameover.run_stats");

            // Body: the rows and the achievements scroll as one block under the fixed band, as tall as they are up to a
            // cap per layout mode (short in landscape).
            Transform rows = ScrollBody(panel.transform, RunStatsSpec.BandHeight + TOP_GAP, BOTTOM_PAD,
                PORTRAIT_BODY_MAX, LANDSCAPE_BODY_MAX, out AdaptiveScrollHeight body);

            TMP_Text kills = Row(rows, "KillsRow", UiColor.StatRowKills, theme.iconSkull, "ui.pause.kills_caption", "KILLS", out _, out _, out _);
            TMP_Text level = Row(rows, "LevelRow", UiColor.StatRowLevel, theme.iconStar, "ui.gameover.level_caption", "LEVEL",
                out _, out Image levelIcon, out LocalizedText levelCaption);
            TMP_Text combo = Row(rows, "ComboRow", UiColor.StatRowCombo, theme.iconFlame, "ui.gameover.best_combo", "BEST COMBO",
                out GameObject comboRow, out _, out _);
            TMP_Text coins = Row(rows, "CoinsRow", UiColor.StatRowCoins, theme.iconCoin, "ui.pause.coins_caption", "COINS",
                out GameObject coinsRow, out Image coinIcon, out _, themedValue: false);
            TMP_Text shards = Row(rows, "ShardsRow", UiColor.StatRowShards, theme.iconShard, "ui.gameover.shards_caption", "BOSS SHARDS",
                out GameObject shardsRow, out Image shardIcon, out _, themedValue: false);
            CurrencyLabel coinsLabel = Currency(coinsRow, CurrencyType.Coins, coins, coinIcon, 1.0f);
            CurrencyLabel shardsLabel = Currency(shardsRow, CurrencyType.Shards, shards, shardIcon, 0.85f);
            shardsRow.SetActive(false);
            RunAchievementsList achievements = Achievements(rows);

            Set(gameOver, "killsValueText", kills);
            Set(gameOver, "levelValueText", level);
            Set(gameOver, "levelChipIcon", levelIcon);
            Set(gameOver, "levelChipCaption", levelCaption);
            Set(gameOver, "comboValueText", combo);
            Set(gameOver, "comboChip", comboRow);
            Set(gameOver, "coinsLabel", coinsLabel);
            Set(gameOver, "shardsLabel", shardsLabel);
            Set(gameOver, "shardsChip", shardsRow);
            Set(gameOver, "runAchievements", achievements);
            Set(gameOver, "runStatsBody", body);
            EditorUtility.SetDirty(gameOver);
        }

        private static TMP_Text Row(Transform panel, string name, UiColor tint, Sprite icon, string captionKey, string captionFallback,
            out GameObject row, out Image iconImage, out LocalizedText caption, bool themedValue = true)
        {
            Image plate = Img(panel, name, UiSprite.StatRow, tint);
            plate.pixelsPerUnitMultiplier = RunStatsSpec.Scale;
            row = plate.gameObject;
            HL(row, 14f, Pad(16, 22, 0, 0), TextAnchor.MiddleLeft);
            LE(row, minH: RunStatsSpec.RowHeight, prefH: RunStatsSpec.RowHeight);

            iconImage = Icon(row.transform, "Icon", icon, ICON_SIZE);
            LE(iconImage.gameObject, minW: ICON_SIZE, prefW: ICON_SIZE, minH: ICON_SIZE, prefH: ICON_SIZE);

            TextMeshProUGUI captionText = Txt(row.transform, "Caption", Loc(captionKey, captionFallback), UiTextStyle.Body,
                UiColor.TextSecondary, TextAlignmentOptions.MidlineLeft, true, CAPTION_SCALE);
            captionText.textWrappingMode = TextWrappingModes.NoWrap;
            captionText.overflowMode = TextOverflowModes.Ellipsis;
            LE(captionText.gameObject, minH: RunStatsSpec.RowHeight * 0.7f, flexW: 1f);
            caption = Localize(captionText, captionKey);

            TextMeshProUGUI value = Txt(row.transform, "Value", "0", UiTextStyle.H2, UiColor.TextPrimary,
                TextAlignmentOptions.MidlineRight, themedValue, VALUE_SCALE);
            value.textWrappingMode = TextWrappingModes.NoWrap;
            Flat(value, VALUE_SCALE);
            LE(value.gameObject, minH: RunStatsSpec.RowHeight * 0.8f);
            return value;
        }

        /// <summary>
        /// Rubik Bold without the H2 preset's soft shadow: at 800×450 the shadow smears round the letters like an
        /// outline (author 16.12.2026).
        /// </summary>
        internal static void Flat(TMP_Text text, float scale)
        {
            text.GetComponent<ThemedText>().Configure(UiTextStyle.H2, scale, true, heavyFlat: true);
        }

        /// <summary>
        /// The last section: "ACHIEVEMENTS UNLOCKED", their number and a line after it, then their rows
        /// (<see cref="RunAchievementsList"/> builds them when the screen opens). Hidden until the run unlocks one.
        /// </summary>
        private static RunAchievementsList Achievements(Transform panel)
        {
            GameObject section = Go("Achievements", panel);
            VL(section, ROW_GAP, Pad(0, 0, 2, 0), TextAnchor.UpperLeft);
            LE(section, flexH: 0f);

            GameObject header = Go("Header", section.transform);
            HL(header, 12f, Pad(4, 0, 0, 0), TextAnchor.MiddleLeft);
            TextMeshProUGUI title = Txt(header.transform, "Title", Loc("ui.gameover.achievements_header", "ACHIEVEMENTS UNLOCKED"),
                UiTextStyle.Body, UiColor.TextSecondary, TextAlignmentOptions.MidlineLeft, true, CAPTION_SCALE);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            LE(title.gameObject, minH: RunStatsSpec.RowHeight * 0.6f, prefH: RunStatsSpec.RowHeight * 0.6f);
            Localize(title, "ui.gameover.achievements_header");
            TextMeshProUGUI count = Txt(header.transform, "Count", "0", UiTextStyle.H2, UiColor.Gold,
                TextAlignmentOptions.MidlineLeft, true, CAPTION_SCALE);
            count.textWrappingMode = TextWrappingModes.NoWrap;
            Flat(count, CAPTION_SCALE);
            // As tall as the caption, so the bold digit does not make the header taller.
            LE(count.gameObject, minH: RunStatsSpec.RowHeight * 0.6f, prefH: RunStatsSpec.RowHeight * 0.6f);
            Image line = Img(header.transform, "Line", UiSprite.Solid, UiColor.TextSecondary, 0.3f);
            LE(line.gameObject, minH: 2f, prefH: 2f, flexW: 1f);

            GameObject list = Go("Rows", section.transform);
            VL(list, ACH_ROW_GAP, null, TextAnchor.UpperLeft);

            RunAchievementsList achievements = section.AddComponent<RunAchievementsList>();
            Set(achievements, "container", Rt(list));
            Set(achievements, "countText", count);
            SetFloat(achievements, "rowHeight", ACH_ROW_HEIGHT);
            SetFloat(achievements, "rowSpriteScale", RunStatsSpec.Scale);
            SetFloat(achievements, "textScale", CAPTION_SCALE);
            section.SetActive(false);
            return achievements;
        }

        /// <summary>
        /// A panel's scrolling body: a clipped viewport sized by <see cref="AdaptiveScrollHeight"/>, the content column
        /// in it, and a slim scroll bar at the panel's right edge (from <paramref name="barTop"/> under the panel's top to
        /// <paramref name="barBottom"/> above its bottom) that shows only when the content is taller.
        /// </summary>
        internal static Transform ScrollBody(Transform panel, float barTop, float barBottom, float portraitMax, float landscapeMax,
            out AdaptiveScrollHeight fit)
        {
            GameObject view = Go("Body", panel, typeof(RectMask2D), typeof(Image));
            Image hit = view.GetComponent<Image>();
            hit.color = Color.clear;
            hit.raycastTarget = true;
            LE(view, minH: RunStatsSpec.RowHeight, prefH: RunStatsSpec.RowHeight, flexH: 0f);

            GameObject content = Go("Content", view.transform);
            RectTransform contentRt = Rt(content);
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            VL(content, ROW_GAP, null, TextAnchor.UpperLeft);
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = view.AddComponent<ScrollRect>();
            scroll.content = contentRt;
            scroll.viewport = Rt(view);
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            // Slim bar in the panel's right padding, beside the body.
            GameObject bar = Go("Scrollbar", panel, typeof(Image), typeof(Scrollbar));
            Image track = bar.GetComponent<Image>();
            track.sprite = Theme.GetSprite(UiSprite.Solid);
            track.color = Color.clear;
            LE(bar, ignore: true);
            RectTransform barRt = Rt(bar);
            barRt.anchorMin = new Vector2(1f, 0f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(1f, 0.5f);
            barRt.offsetMin = new Vector2(-SCROLLBAR_INSET - SCROLLBAR_WIDTH, barBottom);
            barRt.offsetMax = new Vector2(-SCROLLBAR_INSET, -barTop);
            GameObject area = Go("SlidingArea", bar.transform);
            Stretch(Rt(area));
            Image handle = Img(area.transform, "Handle", UiSprite.Solid, UiColor.TextSecondary, 0.45f);
            Stretch(Rt(handle));
            Scrollbar scrollbar = bar.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = Rt(handle);
            scrollbar.targetGraphic = handle;
            scrollbar.transition = Selectable.Transition.None;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            fit = view.AddComponent<AdaptiveScrollHeight>();
            Set(fit, "content", contentRt);
            Set(fit, "scroll", scroll);
            SetFloat(fit, "portraitMaxHeight", portraitMax);
            SetFloat(fit, "landscapeMaxHeight", landscapeMax);
            return content.transform;
        }

        private static CurrencyLabel Currency(GameObject row, CurrencyType type, TMP_Text amount, Image icon, float countUp)
        {
            CurrencyLabel label = row.AddComponent<CurrencyLabel>();
            label.EditorSetup(type, amount, icon, "+");
            SetFloat(label, "countUpDuration", countUp);
            SetBool(label, "pulseWhileCounting", true);
            SetFloat(label, "pulseAmplitude", 0.24f);
            SetFloat(label, "pulseCycles", 4f);
            return label;
        }

        private static string Loc(string key, string fallback) => ProjectB.Core.Loc.Get(key, fallback);

        internal static LocalizedText Localize(TMP_Text text, string key)
        {
            LocalizedText localized = text.gameObject.AddComponent<LocalizedText>();
            var so = new SerializedObject(localized);
            so.FindProperty("key").stringValue = key;
            so.ApplyModifiedPropertiesWithoutUndo();
            return localized;
        }
    }
}
