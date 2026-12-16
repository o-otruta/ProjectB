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
    /// Game Over run time badge by the author's mockup (16.12.2026), in place in <c>Gameplay.unity</c> (idempotent): the
    /// line "TIME 07:33" under the title and the NEW BEST row below it become one row of two pills — the dark time pill
    /// with the stopwatch and the run time, and on a new record the gold NEW BEST pill with a star, glints and a light
    /// streak that sweeps across it (<see cref="ShineSweepUI"/>). Art: <see cref="TimeBadgeSpec"/>. Run after
    /// <c>UiKitGenerator.GenerateFramesOnly</c> and <c>UiThemeApplier.EnsureThemeAsset</c>.
    /// </summary>
    public static class GameOverTimeBadgeTool
    {
        public const string BADGE_NAME = "TimeBadge";
        private const float PILL_GAP = 20f;
        private const int PAD_LEFT = 28;
        private const int PAD_RIGHT = 34;
        private const float ICON_SIZE = TimeBadgeSpec.IconSize;
        private const float TEXT_SCALE = 1.1f;
        private const float CONTENT_SPACING = 12f;

        [MenuItem("ProjectB/UI/Game Over Time Badge")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(UiRedesignHudTool.GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[GameOverTimeBadgeTool] Run time badge built.");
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
            Transform layout = gameOver.transform.Find("Content/Layout");
            if (layout == null)
            {
                Debug.LogWarning("[GameOverTimeBadgeTool] Content/Layout not found.");
                return;
            }

            // The badge takes the place of the old time line; the old NEW BEST row goes with it.
            int index = -1;
            foreach (string old in new[] { BADGE_NAME, RunTimeUiTool.RUN_TIME_TEXT_NAME, "WaveText", "BestRow" })
            {
                Transform t = layout.Find(old);
                if (t == null) continue;
                if (index < 0) index = t.GetSiblingIndex();
                Object.DestroyImmediate(t.gameObject);
            }

            float height = TimeBadgeSpec.PillHeight;
            GameObject badge = Go(BADGE_NAME, layout);
            if (index >= 0) badge.transform.SetSiblingIndex(index);
            HL(badge, PILL_GAP, null, TextAnchor.MiddleCenter);
            LE(badge, minH: height, prefH: height);

            // Time pill: stopwatch + "TIME 07:33".
            Image timePill = Pill(badge.transform, "TimePill", UiSprite.TimePill);
            Image watch = Img(timePill.transform, "Icon", UiSprite.Stopwatch, UiColor.BadgeTimeText);
            watch.preserveAspect = true;
            LE(watch.gameObject, minW: ICON_SIZE, prefW: ICON_SIZE, minH: ICON_SIZE, prefH: ICON_SIZE);
            TextMeshProUGUI time = Label(timePill.transform, RunTimeUiTool.RUN_TIME_TEXT_NAME, "TIME 00:00", UiColor.BadgeTimeText);

            // NEW BEST pill: glow and the sweeping streak under a mask in the pill's shape, rim colours, star, label, glints.
            Image bestPill = Pill(badge.transform, "BestPill", UiSprite.BestPill);
            Image mask = Img(bestPill.transform, "ShineMask", UiSprite.BestPill, UiColor.White);
            mask.pixelsPerUnitMultiplier = TimeBadgeSpec.Scale;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            LE(mask.gameObject, ignore: true);
            Stretch(Rt(mask));
            // The glow from end to end, inside the rim, under the streak.
            Image glow = Img(mask.transform, "Glow", UiSprite.BestGlow, UiColor.White);
            Stretch(Rt(glow), 0f, TimeBadgeSpec.BestRim, 0f, TimeBadgeSpec.BestRim);
            Image shine = Img(mask.transform, "Shine", UiSprite.BestShine, UiColor.White);
            Place(Rt(shine), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(TimeBadgeSpec.ShineWidth, TimeBadgeSpec.ShineHeight));
            // Top and bottom rim colours over the pill's own rim, clipped by the mask to the pill's shape.
            Image rimLight = Img(mask.transform, "RimLight", UiSprite.BestRimLight, UiColor.White);
            Stretch(Rt(rimLight));

            Image star = Img(bestPill.transform, "Star", UiSprite.BadgeStar, UiColor.White);
            star.preserveAspect = true;
            LE(star.gameObject, minW: ICON_SIZE, prefW: ICON_SIZE, minH: ICON_SIZE, prefH: ICON_SIZE);
            string newBest = ProjectB.Core.Loc.Get("ui.gameover.new_best", "NEW BEST!");
            TextMeshProUGUI label = Label(bestPill.transform, "Text", newBest, UiColor.BadgeGoldText);
            Localize(label);

            RectTransform[] glints =
            {
                Glint(bestPill.transform, "GlintTopLeft", new Vector2(0f, 1f), new Vector2(32f, -6f), 40f),
                Glint(bestPill.transform, "GlintBottomRight", new Vector2(1f, 0f), new Vector2(-28f, 12f), 32f),
                Glint(bestPill.transform, "GlintTop", new Vector2(1f, 1f), new Vector2(-58f, -8f), 22f)
            };
            bestPill.gameObject.AddComponent<ShineSweepUI>().EditorSetup(Rt(shine), glints);
            bestPill.gameObject.SetActive(false);

            Set(gameOver, "runTimeText", time);
            Set(gameOver, "runTimeBadge", badge);
            Set(gameOver, "newBestBadge", bestPill.gameObject);
            Set(gameOver, "newBestRow", null);
            EditorUtility.SetDirty(gameOver);
        }

        private static Image Pill(Transform parent, string name, UiSprite sprite)
        {
            Image pill = Img(parent, name, sprite, UiColor.White);
            pill.pixelsPerUnitMultiplier = TimeBadgeSpec.Scale;
            HL(pill.gameObject, CONTENT_SPACING, Pad(PAD_LEFT, PAD_RIGHT, 0, 0), TextAnchor.MiddleCenter);
            LE(pill.gameObject, minH: TimeBadgeSpec.PillHeight, prefH: TimeBadgeSpec.PillHeight);
            return pill;
        }

        private static TextMeshProUGUI Label(Transform parent, string name, string text, UiColor color)
        {
            TextMeshProUGUI label = Txt(parent, name, text, UiTextStyle.Button, color, TextAlignmentOptions.Center, true, TEXT_SCALE);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            LE(label.gameObject, minH: TimeBadgeSpec.PillHeight * 0.7f);
            return label;
        }

        private static void Localize(TMP_Text text)
        {
            LocalizedText localized = text.gameObject.AddComponent<LocalizedText>();
            var so = new SerializedObject(localized);
            so.FindProperty("key").stringValue = "ui.gameover.new_best";
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static RectTransform Glint(Transform pill, string name, Vector2 anchor, Vector2 position, float size)
        {
            Image glint = Img(pill, name, UiSprite.Twinkle, UiColor.White);
            LE(glint.gameObject, ignore: true);
            Place(Rt(glint), anchor, new Vector2(0.5f, 0.5f), position, new Vector2(size, size));
            return Rt(glint);
        }
    }
}
