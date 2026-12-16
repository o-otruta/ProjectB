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
    /// Game Over "DAMAGE BREAKDOWN" panel by the author's mockup (16.12.2026), in place in <c>Gameplay.unity</c>
    /// (idempotent): a dark panel whose rim runs corner to corner from warm grey to dusky violet, halftone dots shrinking
    /// from both sides towards the middle, the title with the run's reactions beside it and a line under them, then the rows (<see cref="DamageBreakdownList"/>)
    /// in a body that scrolls past a cap per layout mode (<see cref="AdaptiveScrollHeight"/>). The panel keeps its name
    /// and place in the right column. Art: <see cref="BreakdownSpec"/>. Run after <c>UiKitGenerator.GenerateFramesOnly</c>
    /// and <c>UiThemeApplier.EnsureThemeAsset</c>.
    /// </summary>
    public static class GameOverBreakdownTool
    {
        public const string PANEL_NAME = "DamageBreakdownSection";
        private const int SIDE_PAD = 22;
        private const int TOP_PAD = 16;
        private const int BOTTOM_PAD = 12;
        private const float GAP = 10f;
        private const float TITLE_SCALE = 0.8f;
        private const float SUMMARY_SCALE = 0.82f;
        private const float LINE_HEIGHT = 2f;
        /// <summary>Room under the last row for its bar's glow.</summary>
        private const int GLOW_PAD = 12;
        /// <summary>
        /// Body caps: landscape shows three rows and the edge of a fourth, so the panel is about as tall as RUN STATS
        /// beside it; portrait shows five.
        /// </summary>
        private const float LANDSCAPE_BODY_MAX = 250f;
        private const float PORTRAIT_BODY_MAX = 420f;

        [MenuItem("ProjectB/UI/Game Over Damage Breakdown")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(UiRedesignHudTool.GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[GameOverBreakdownTool] Damage breakdown panel built.");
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
            Transform old = FindDescendant(gameOver.transform, PANEL_NAME);
            if (old == null)
            {
                Debug.LogWarning($"[GameOverBreakdownTool] {PANEL_NAME} not found.");
                return;
            }
            Transform column = old.parent;
            int index = old.GetSiblingIndex();
            Object.DestroyImmediate(old.gameObject);

            Image panel = Img(column, PANEL_NAME, UiSprite.BreakdownPanel, UiColor.White);
            panel.pixelsPerUnitMultiplier = BreakdownSpec.Scale;
            panel.transform.SetSiblingIndex(index);
            VL(panel.gameObject, GAP, Pad(SIDE_PAD, SIDE_PAD, TOP_PAD, BOTTOM_PAD), TextAnchor.UpperLeft);
            // No width wish of its own: the columns share the screen as before, and long names give way.
            LE(panel.gameObject, flexH: 0f, minW: 0f, prefW: 0f, flexW: 1f);

            // Halftone dots down both sides, inside the rim.
            Image dots = Img(panel.transform, "Halftone", UiSprite.Halftone, UiColor.White);
            dots.type = Image.Type.Tiled;
            dots.pixelsPerUnitMultiplier = BreakdownSpec.HalftoneScale;
            LE(dots.gameObject, ignore: true);
            float border = BreakdownSpec.PanelBorder;
            Stretch(Rt(dots), border, border, border, border);

            // Header: the title, and the run's reactions on the right.
            GameObject header = Go("Header", panel.transform);
            HL(header, 16f, null, TextAnchor.MiddleLeft);
            TextMeshProUGUI title = Txt(header.transform, "Title", Loc("ui.gameover.breakdown_header", "DAMAGE BREAKDOWN"),
                UiTextStyle.H2, UiColor.TextSecondary, TextAlignmentOptions.Left, true, TITLE_SCALE);
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            GameOverRunStatsTool.Flat(title, TITLE_SCALE);
            float titleHeight = Mathf.Ceil(title.fontSize * 1.25f);
            LE(title.gameObject, minH: titleHeight, prefH: titleHeight);
            GameOverRunStatsTool.Localize(title, "ui.gameover.breakdown_header");
            TextMeshProUGUI reactions = Txt(header.transform, "Reactions", string.Empty, UiTextStyle.Body, UiColor.TextSecondary,
                TextAlignmentOptions.Right, true, SUMMARY_SCALE);
            reactions.textWrappingMode = TextWrappingModes.NoWrap;
            reactions.overflowMode = TextOverflowModes.Ellipsis;
            // The title keeps its width; the reactions take the rest and give way first.
            LE(reactions.gameObject, minH: titleHeight, prefH: titleHeight, minW: 0f, prefW: 0f, flexW: 1f);
            reactions.gameObject.SetActive(false);

            Image line = Img(panel.transform, "Line", UiSprite.Solid, UiColor.TextSecondary, 0.3f);
            LE(line.gameObject, minH: LINE_HEIGHT, prefH: LINE_HEIGHT);

            float barTop = TOP_PAD + titleHeight + GAP + LINE_HEIGHT + GAP;
            Transform rows = GameOverRunStatsTool.ScrollBody(panel.transform, barTop, BOTTOM_PAD,
                PORTRAIT_BODY_MAX, LANDSCAPE_BODY_MAX, out AdaptiveScrollHeight body);
            rows.GetComponent<VerticalLayoutGroup>().padding = Pad(0, 0, 0, GLOW_PAD);

            // The rim over everything, tinted corner to corner.
            Image rim = Img(panel.transform, "Rim", UiSprite.BreakdownRim, UiColor.White);
            rim.pixelsPerUnitMultiplier = BreakdownSpec.Scale;
            LE(rim.gameObject, ignore: true);
            Stretch(Rt(rim));
            rim.gameObject.AddComponent<UiCornerGradient>().Configure(
                UiColor.BreakdownRimLight, UiColor.BreakdownRimDark, UiColor.BreakdownRimLight, UiColor.BreakdownRimDark);

            DamageBreakdownList list = panel.gameObject.AddComponent<DamageBreakdownList>();
            Set(list, "container", Rt(rows));
            Set(list, "summaryText", reactions);
            SetFloat(list, "spriteScale", BreakdownSpec.Scale);
            SetFloat(list, "barHeight", BreakdownSpec.BarHeight);
            SetFloat(list, "barGlow", BreakdownSpec.BarGlow);

            Set(gameOver, "damageBreakdown", list);
            Set(gameOver, "breakdownBody", body);
            EditorUtility.SetDirty(gameOver);
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }

        private static string Loc(string key, string fallback) => ProjectB.Core.Loc.Get(key, fallback);
    }
}
