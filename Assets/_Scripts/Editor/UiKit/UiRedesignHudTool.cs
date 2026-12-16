using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectB.Data.Platform;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// UI redesign (variant A), step 4 — gameplay HUD in <c>Gameplay.unity</c>, restyled in place (idempotent):
    /// HP becomes a compact bar pinned under the hero; the XP bar gets a gold "LV n" tag; the run timer leads the top
    /// with the bar to the map's boss under it (22.1f, it was the wave track); the "🔒 +N" locked-slot chips are removed.
    /// </summary>
    public static class UiRedesignHudTool
    {
        public const string GAMEPLAY_SCENE = "Assets/_Scenes/Gameplay.unity";
        public const string SLOT_PREFAB_PATH = "Assets/_Prefabs/UI/AbilityHudSlot.prefab";
        public const string TIMER_HUD_NAME = "RunTimerHud";
        public const string LEGACY_TIMER_HUD_NAME = "WaveHud";
        public const string BOSS_TRACK_NAME = "BossTrack";
        /// <summary>The boss badge that lands on a reached boss moment of the bar to the boss (author's mockup 16.12.2026),
        /// and its skull.</summary>
        public const float BOSS_BADGE_SIZE = 52f;
        public const float BOSS_SKULL_SIZE = 26f;
        /// <summary>Offset of the four dark copies of the skull under it: its dark outline on the mockup.</summary>
        public const float BOSS_SKULL_OUTLINE = 2f;
        public const float BOSS_TRACK_HEIGHT = 52f;
        public const float BOSS_BAR_HEIGHT = BossTrackBarSpec.Height;
        /// <summary>Side of the small diamond at a mini-boss moment on the bar to the boss (author 16.12.2026).</summary>
        public const float BOSS_MARK_SIZE = 11f;
        /// <summary>The skull always shown at the boss's moment, the end of the bar to the boss (author 16.12.2026).</summary>
        public const float BOSS_END_SKULL_SIZE = 24f;
        /// <summary>The diamond on the badge landed on a mini-boss moment, and its dark outline.</summary>
        public const float BOSS_BADGE_DIAMOND_SIZE = 15f;
        public const float BOSS_BADGE_DIAMOND_OUTLINE = 2f;
        public const float BOSS_TRACK_WIDTH_PORTRAIT = 440f;
        public const float BOSS_TRACK_WIDTH_LANDSCAPE = 420f;
        /// <summary>Offset below timer HUD top for BossTrack centered beneath the timer (22.9).</summary>
        public const float BOSS_TRACK_LOCAL_Y_PORTRAIT = -74f;
        public const float BOSS_TRACK_LOCAL_Y_LANDSCAPE = -70f;
        public const float LEVEL_BADGE_SIZE = 40f;

        // 22.9 Run HUD layout (Portrait & Landscape follow the same structure):
        // full-width thin XP bar at the very top, then row of Pause + hanging gold ribbon (left),
        // RunTimer centered (with BossTrack directly beneath it), and Coins/Kills (right).
        public const float XP_BAR_HEIGHT = 16f;
        /// <summary>Canvas units from the hero's feet down to the HP bar's centre (author 15.12.2026: -30 covered the feet).</summary>
        public const float HP_BAR_FOLLOW_OFFSET_Y = -42f;
        public const float PAUSE_TOP_Y = -26f;
        public const float PAUSE_SIZE_PORTRAIT = 92f;
        public const float PAUSE_SIZE_LANDSCAPE = 84f;
        public const float LEVEL_RIBBON_X_PORTRAIT = 130f;
        public const float LEVEL_RIBBON_WIDTH_PORTRAIT = 76f;
        public const float LEVEL_RIBBON_HEIGHT_PORTRAIT = 88f;
        public const float LEVEL_RIBBON_X_LANDSCAPE = 122f;
        public const float LEVEL_RIBBON_WIDTH_LANDSCAPE = 72f;
        public const float LEVEL_RIBBON_HEIGHT_LANDSCAPE = 84f;
        public const float TIMER_HUD_TOP_Y = -18f;
        public const float TIMER_WIDTH = 240f;
        public const float TIMER_HEIGHT_PORTRAIT = 70f;
        public const float TIMER_HEIGHT_LANDSCAPE = 68f;
        public const float TIMER_SCALE = 1.65f;
        public const float BOSS_BAR_TOP_Y_PORTRAIT = -126f;
        public const float BOSS_BAR_WIDTH_PORTRAIT = 880f;
        public const float BOSS_NAME_HEIGHT_PORTRAIT = 48f;
        public const float BOSS_BAR_TOP_Y_LANDSCAPE = -90f;
        public const float BOSS_BAR_WIDTH_LANDSCAPE = 600f;
        public const float BOSS_NAME_HEIGHT_LANDSCAPE = 40f;
        public const float BOSS_NAME_GAP = 2f;
        /// <summary>Boss name above the bar: H1 (Russo One, hard shadow) at 64 × 0.62 ≈ 40 units.</summary>
        public const float BOSS_NAME_SCALE = 0.62f;
        public const float BOSS_BAR_HEIGHT_PORTRAIT = BOSS_NAME_HEIGHT_PORTRAIT + BOSS_NAME_GAP + BossHpBarSpec.BarHeight;
        public const float BOSS_BAR_HEIGHT_LANDSCAPE = BOSS_NAME_HEIGHT_LANDSCAPE + BOSS_NAME_GAP + BossHpBarSpec.BarHeight;
        public const float COMBO_WIDTH_PORTRAIT = 260f;
        public const float COMBO_HEIGHT_PORTRAIT = 112f;
        public const float COMBO_WIDTH_LANDSCAPE = 226f;
        public const float COMBO_HEIGHT_LANDSCAPE = 106f;
        public const float ABILITY_HUD_TOP_Y_LANDSCAPE = PAUSE_TOP_Y - PAUSE_SIZE_LANDSCAPE - 16f;
        public const float TOP_STACK_OFFSET = -156f;
        public const float TOP_STACK_OFFSET_LANDSCAPE = -152f;
        public const float RIGHT_RAIL_TOP_OFFSET_LANDSCAPE = -90f;
        public const float STACK_SPACING_LANDSCAPE = 12f;
        public const float COMPASS_TOP_CLEARANCE = 16f;
        public const float TOP_GRADIENT_ALPHA = 0.52f;
        public const float TOP_GRADIENT_OVERBLEED = 4f;
        public const float TOP_GRADIENT_HEIGHT_PORTRAIT = 220f;
        public const float TOP_GRADIENT_HEIGHT_LANDSCAPE = 188f;

        [MenuItem("ProjectB/UI/Redesign/Apply HUD (HP Under Hero, Boss Track)")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[UiRedesignHudTool] HUD restyled.");
        }

        [MenuItem("ProjectB/UI/Redesign/Apply Run HUD Sketch (22.9)")]
        public static void ApplyRunHudMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(GAMEPLAY_SCENE, OpenSceneMode.Single);
            ApplyRunHudLayout(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[UiRedesignHudTool] 22.9 Run HUD layout applied.");
        }

        public static void Apply(Scene scene)
        {
            Transform hud = FindSafeAreaHud(scene);
            if (hud == null)
            {
                Debug.LogError("[UiRedesignHudTool] SafeAreaHUD not found.");
                return;
            }

            RestyleSlotPrefab();
            RestyleHpBar(hud.Find("HpBar"));
            RemoveLockedChips(hud.Find("AbilityHud"));
            RestyleAbilityHud(hud.Find("AbilityHud"));
            RestyleUltimate(hud.Find("UltimateButton"));
            ApplyRunHudLayout(scene);
        }

        /// <summary>
        /// 22.9: Idempotently applies the Run HUD layout sketch and fixes bugs 17 & 18 in <c>Gameplay.unity</c>
        /// without touching shared UI prefabs or <c>MainMenu.unity</c>. Ends with Portrait presets applied as default.
        /// </summary>
        public static void ApplyRunHudLayout(Scene scene)
        {
            Transform hud = FindSafeAreaHud(scene);
            if (hud == null)
            {
                Debug.LogError("[UiRedesignHudTool] SafeAreaHUD not found.");
                return;
            }

            BuildTopGradientScrim(hud);
            RestyleXpBar(hud.Find("XpBar"));
            BuildBossTrack(FindTimerHud(hud));
            CompactTopRow(hud);
            BuildBossHealthBar(hud.Find("BossHealthBar"));
            RestyleCombo(hud.Find("ComboHud"));
            AlignLandscapeAbilityHud(hud.Find("AbilityHud"));
            ConfigureTopStack(hud);
            ConfigureCompassBounds(hud);

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (var rr in root.GetComponentsInChildren<ResponsiveRect>(true))
                {
                    rr.ApplyLayoutMode(LayoutMode.Portrait);
                    EditorUtility.SetDirty(rr);
                }
                foreach (var ag in root.GetComponentsInChildren<AdaptiveLayoutGroup>(true))
                {
                    ag.ApplyLayoutMode(LayoutMode.Portrait);
                    EditorUtility.SetDirty(ag);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static Transform FindSafeAreaHud(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "SafeAreaHUD") return t;
                }
            }
            return null;
        }

        /// <summary>
        /// Re-applies the 22.9 top-bar geometry (full-width XP bar, hanging bookmark ribbon, centered timer + boss track,
        /// frameless counters).
        /// </summary>
        public static void ApplyTopBarFrameless(Scene scene)
        {
            ApplyRunHudLayout(scene);
        }

        // ------------------------------------------------------------------ top gradient scrim

        private static void BuildTopGradientScrim(Transform hud)
        {
            Transform existing = hud.Find("TopGradientScrim");
            GameObject go = existing != null ? existing.gameObject : Go("TopGradientScrim", hud);
            go.transform.SetSiblingIndex(0);

            if (go.TryGetComponent(out Canvas extraCanvas))
            {
                Object.DestroyImmediate(extraCanvas);
            }

            Image img = GetOrAdd<Image>(go);
            img.sprite = Theme.solidSprite;
            img.type = Image.Type.Simple;
            img.material = null;
            img.raycastTarget = false;
            EditorUtility.SetDirty(img);

            UiVerticalGradient grad = GetOrAdd<UiVerticalGradient>(go);
            grad.Configure(1f, 0f, 1.5f, 0f, 4);
            EditorUtility.SetDirty(grad);

            ThemedGraphic tg = GetOrAdd<ThemedGraphic>(go);
            tg.Configure(UiColor.Background, TOP_GRADIENT_ALPHA, UiSprite.Solid);
            EditorUtility.SetDirty(tg);

            SafeAreaTopBleed bleed = GetOrAdd<SafeAreaTopBleed>(go);
            bleed.Configure(true, true, true, TOP_GRADIENT_OVERBLEED, TOP_GRADIENT_HEIGHT_PORTRAIT);
            EditorUtility.SetDirty(bleed);

            Presets(Rt(go),
                P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, TOP_GRADIENT_HEIGHT_PORTRAIT)),
                P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, TOP_GRADIENT_HEIGHT_LANDSCAPE)));
        }

        // ------------------------------------------------------------------ HP under the hero

        private static void RestyleHpBar(Transform hp)
        {
            if (hp == null) return;
            var size = new Vector2(UiKitGenerator.HpBarSpec.BarWidth, UiKitGenerator.HpBarSpec.BarHeight);
            var centre = P(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            Presets(Rt(hp), centre, centre);

            var ui = hp.GetComponent<HpBarUI>();
            SetBool(ui, "followHero", true);
            // The compact bar shows only the current HP through ProgressBarUI; drop the "cur / max" text writer.
            Set(ui, "hpText", null);
            EditorUtility.SetDirty(ui);

            var bar = hp.GetComponent<ProgressBarUI>();
            if (bar != null)
            {
                SetInt(bar, "labelFormat", (int)ProgressLabelFormat.Current);
                EditorUtility.SetDirty(bar);
            }

            ApplyHpBar(hp);
            Transform label = hp.Find("Label");
            if (label != null)
            {
                GetOrAdd<ThemedText>(label.gameObject).Configure(UiTextStyle.Number, 0.64f);
                Place(Rt(label), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(160f, 34f));
            }
        }

        /// <summary>
        /// The hero's HP bar takes <c>kit_hp_frame</c> / <c>kit_hp_fill</c> (<see cref="UiKitGenerator.HpBarSpec"/>: small
        /// rounded corners, the cropped fill stays inside the frame) and sits <see cref="HP_BAR_FOLLOW_OFFSET_Y"/> under
        /// the hero's feet. Idempotent.
        /// </summary>
        public static void ApplyHpBar(Transform hp)
        {
            if (hp == null) return;

            if (hp.TryGetComponent(out HpBarUI ui))
            {
                var so = new SerializedObject(ui);
                so.FindProperty("followScreenOffset").vector2Value = new Vector2(0f, HP_BAR_FOLLOW_OFFSET_Y);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Transform frame = hp.Find("Frame");
            if (frame != null && frame.TryGetComponent(out ThemedGraphic frameTheme))
            {
                var so = new SerializedObject(frameTheme);
                so.FindProperty("sprite").intValue = (int)UiSprite.HpFrame;
                so.ApplyModifiedPropertiesWithoutUndo();
                frameTheme.ApplyTheme(Theme);
                EditorUtility.SetDirty(frameTheme);
                EditorUtility.SetDirty(frame.GetComponent<Image>());
            }

            Sprite fill = Theme.hpFillSprite;
            if (fill == null) Debug.LogError("[UiRedesignHudTool] UiTheme.hpFillSprite missing: run GenerateFramesOnly and EnsureThemeAsset.");
            float inset = UiKitGenerator.HpBarSpec.Outline;
            foreach (string child in new[] { "Ghost", "Fill" })
            {
                Transform t = hp.Find(child);
                if (t == null) continue;
                Stretch(Rt(t), inset, 0f, inset, 0f);
                if (fill != null && t.TryGetComponent(out Image image))
                {
                    image.sprite = fill;
                    image.type = Image.Type.Filled;
                    image.fillMethod = Image.FillMethod.Horizontal;
                    image.fillOrigin = (int)Image.OriginHorizontal.Left;
                    EditorUtility.SetDirty(image);
                }
                EditorUtility.SetDirty(t.gameObject);
            }
        }

        /// <summary>Applies <see cref="ApplyHpBar"/> to <c>Gameplay.unity</c> alone and saves it.</summary>
        public static void ApplyHpBarToGameplay()
        {
            Scene scene = SceneManager.GetSceneByPath(GAMEPLAY_SCENE);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(GAMEPLAY_SCENE, OpenSceneMode.Additive);
            Transform hud = FindSafeAreaHud(scene);
            ApplyHpBar(hud != null ? hud.Find("HpBar") : null);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // ------------------------------------------------------------------ XP + level bookmark ribbon

        private static void RestyleXpBar(Transform xp)
        {
            if (xp == null) return;
            RectPreset fullTop = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, XP_BAR_HEIGHT));
            Presets(Rt(xp), fullTop, fullTop);

            Transform frame = xp.Find("Frame");
            if (frame != null)
            {
                frame.SetSiblingIndex(0);
                Stretch(Rt(frame));
                GetOrAdd<ThemedGraphic>(frame.gameObject).Configure(UiColor.SurfaceSunken, 0.95f, UiSprite.Solid);
                if (frame.TryGetComponent(out Image fImg))
                {
                    fImg.sprite = Theme.solidSprite;
                    fImg.type = Image.Type.Simple;
                    fImg.material = null;
                    fImg.raycastTarget = false;
                    EditorUtility.SetDirty(fImg);
                }
                EditorUtility.SetDirty(frame.gameObject);
            }

            Transform fill = xp.Find("Fill");
            Image fillImg = fill != null ? fill.GetComponent<Image>() : null;
            if (fill != null)
            {
                fill.SetSiblingIndex(frame != null ? 1 : 0);
                Stretch(Rt(fill), 0f, 2f, 0f, 0f);
                GetOrAdd<ThemedGraphic>(fill.gameObject).Configure(UiColor.XpFill, 1f, UiSprite.BarFill);
                if (fillImg != null)
                {
                    fillImg.sprite = Theme.barFillSprite;
                    fillImg.type = Image.Type.Filled;
                    fillImg.fillMethod = Image.FillMethod.Horizontal;
                    fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                    fillImg.material = Theme.surfaceMaterial;
                    fillImg.raycastTarget = false;
                    EditorUtility.SetDirty(fillImg);
                }
                EditorUtility.SetDirty(fill.gameObject);
            }

            if (xp.TryGetComponent(out ProgressBarUI progress))
            {
                progress.EditorSetup(fillImg, null, null, ProgressLabelFormat.None, UiColor.XpFill);
                progress.EditorSetupSplitLabel(null, null, null, null, 0f, UiColor.Background);
                EditorUtility.SetDirty(progress);
            }

            Transform old = xp.Find("LevelTag");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var tag = Img(xp, "LevelTag", UiSprite.LevelRibbon, UiColor.Gold, 1f, false, true);
            tag.type = Image.Type.Simple;
            tag.material = Theme.surfaceMaterial;
            tag.transform.SetAsLastSibling();
            Presets(Rt(tag),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(LEVEL_RIBBON_X_PORTRAIT, 0f), new Vector2(LEVEL_RIBBON_WIDTH_PORTRAIT, LEVEL_RIBBON_HEIGHT_PORTRAIT)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(LEVEL_RIBBON_X_LANDSCAPE, 0f), new Vector2(LEVEL_RIBBON_WIDTH_LANDSCAPE, LEVEL_RIBBON_HEIGHT_LANDSCAPE)));

            var text = Txt(tag.transform, "Text", "1", UiTextStyle.Button, UiColor.TextDark, TextAlignmentOptions.Center, true, 0.85f);
            text.gameObject.GetComponent<ThemedText>().Configure(UiTextStyle.Button, 0.85f, setSize: true, heavyFlat: true);
            Stretch(Rt(text), 6f, 26f, 6f, 4f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.enableAutoSizing = true;
            text.fontSizeMin = Theme.minTextSize;
            text.fontSizeMax = Theme.ReadableSize(Theme.buttonSize * 0.85f);
            EditorUtility.SetDirty(text);

            // No text inside the thin full-width bar; remove legacy LabelGroup so no orphaned TMP_Text remains.
            Transform labelGroup = xp.Find("LabelGroup");
            if (labelGroup != null) Object.DestroyImmediate(labelGroup.gameObject);
            if (xp.TryGetComponent(out XpBarUI xpUi))
            {
                Set(xpUi, "progressBar", progress);
                Set(xpUi, "levelBadgeText", text);
                EditorUtility.SetDirty(xpUi);
            }
        }

        // ------------------------------------------------------------------ run timer + bar to the boss

        /// <summary>The run timer HUD under <paramref name="hud"/>; renames the old "WaveHud" (22.1f).</summary>
        public static Transform FindTimerHud(Transform hud)
        {
            if (hud == null) return null;
            Transform timerHud = hud.Find(TIMER_HUD_NAME);
            if (timerHud != null) return timerHud;
            timerHud = hud.Find(LEGACY_TIMER_HUD_NAME);
            if (timerHud != null)
            {
                timerHud.name = TIMER_HUD_NAME;
                EditorUtility.SetDirty(timerHud.gameObject);
            }
            return timerHud;
        }

        /// <summary>
        /// 22.1f: the timer leads the top of the HUD; under it (portrait) or beside it (landscape) the bar from 0:00 to the
        /// map's boss with mini-boss marks, a runner and the boss's skull at the end (<see cref="BossTrackUI"/>). The old
        /// "WAVE n" text and wave track go away. Idempotent: the bar is rebuilt from scratch.
        /// </summary>
        public static void BuildBossTrack(Transform timerHud)
        {
            if (timerHud == null) return;
            foreach (string legacy in new[] { "WaveText", "WaveTrack", BOSS_TRACK_NAME })
            {
                Transform old = timerHud.Find(legacy);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            var timerUi = timerHud.GetComponent<RunTimerHudUI>();
            Transform timer = timerHud.Find("TimerText");
            if (timerUi != null && timer != null)
            {
                timerUi.EditorSetup(timer.GetComponent<TextMeshProUGUI>());
                EditorUtility.SetDirty(timerUi);
            }

            GameObject track = Go(BOSS_TRACK_NAME, timerHud);
            GameObject content = Go("Content", track.transform);
            Stretch(Rt(content));

            // The bar is outlined black around a dark two-shade track, like the boss HP bar's track, with no shading or
            // shadows, and keeps its round ends (author 16.12.2026). It ends half a badge before the right edge, so the
            // boss's badge fits.
            var bar = Img(content.transform, "Bar", UiSprite.TrackFrame, UiColor.White, 1f, false, true);
            bar.material = null;
            bar.pixelsPerUnitMultiplier = BossTrackBarSpec.Scale;
            RectTransform barRect = Rt(bar);
            barRect.anchorMin = new Vector2(0f, 0.5f);
            barRect.anchorMax = new Vector2(1f, 0.5f);
            barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.offsetMin = new Vector2(0f, -BOSS_BAR_HEIGHT * 0.5f);
            barRect.offsetMax = new Vector2(-BOSS_BADGE_SIZE * 0.5f, BOSS_BAR_HEIGHT * 0.5f);

            // The fill is the track's shape inside the outline, round ends included, and grows by width (BossTrackUI), so
            // neither end sticks out of the frame. Flat like the boss HP fills: tinted gold, no surface material.
            var fill = Img(bar.transform, "Fill", UiSprite.TrackFill, UiColor.Gold, 1f, false, true);
            fill.material = null;
            fill.pixelsPerUnitMultiplier = BossTrackBarSpec.Scale;
            const float o = BossTrackBarSpec.Outline;
            Stretch(Rt(fill), o, o, o, o);
            Rt(fill).anchorMax = new Vector2(0f, 1f);
            fill.enabled = false;

            // A small diamond (a square turned by 45°) at each mini-boss moment. Its colours (upcoming / passed) are set
            // by BossTrackUI, so the diamond is not theme-bound.
            var mark = Img(bar.transform, "MiniBossMark", UiSprite.Solid, UiColor.Warning, 1f, false, false);
            Place(Rt(mark), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOSS_MARK_SIZE, BOSS_MARK_SIZE));
            Rt(mark).localRotation = Quaternion.Euler(0f, 0f, 45f);

            // The skull at the boss's moment, always shown: white with a black outline like the bar's (author 16.12.2026).
            GameObject bossMark = Go("BossMark", bar.transform);
            Place(Rt(bossMark), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(BOSS_END_SKULL_SIZE, BOSS_END_SKULL_SIZE));
            AddSkull(bossMark.transform, BOSS_END_SKULL_SIZE, BossHpBarSpec.OutlineColor);

            // The badge lands along a lane laid like the bar but drawn last, over the fill and the diamonds.
            GameObject lane = Go("PingLane", content.transform);
            RectTransform laneRect = Rt(lane);
            laneRect.anchorMin = barRect.anchorMin;
            laneRect.anchorMax = barRect.anchorMax;
            laneRect.pivot = barRect.pivot;
            laneRect.offsetMin = barRect.offsetMin;
            laneRect.offsetMax = barRect.offsetMax;
            BossTrackPingUI ping = BuildBossTrackPing(lane.transform);

            var ui = track.AddComponent<BossTrackUI>();
            ui.EditorSetup(content, fill, mark, Rt(bossMark), ping);
            EditorUtility.SetDirty(ui);

            ApplyTimerHudLayout(timerHud);
        }

        /// <summary>
        /// The boss badge over the bar to the boss (<see cref="BossTrackPingUI"/>): a glow burst, a fainter echo ring, the
        /// badge with its icon (the skull on the boss's moment, a diamond on a mini-boss's), the closing ring and a glint,
        /// all centred on a point of the bar and hidden until a boss moment comes.
        /// </summary>
        private static BossTrackPingUI BuildBossTrackPing(Transform lane)
        {
            GameObject root = Go("Ping", lane);
            Place(Rt(root), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOSS_BADGE_SIZE, BOSS_BADGE_SIZE));
            Image flash = PingLayer(root.transform, "Flash", UiSprite.Glow);
            Image echo = PingLayer(root.transform, "Echo", UiSprite.BossPing);
            Image badge = PingLayer(root.transform, "Badge", UiSprite.BossBadge);
            badge.gameObject.AddComponent<CanvasGroup>();
            GameObject skull = Go("Skull", badge.transform);
            Place(Rt(skull), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOSS_SKULL_SIZE, BOSS_SKULL_SIZE));
            AddSkull(skull.transform, BOSS_SKULL_SIZE, BossBadgeSpec.SkullOutline);
            skull.SetActive(false);
            // A mini-boss has no skull, only the diamond: white with a dark outline, like the skull (author 16.12.2026).
            GameObject diamond = Go("Diamond", badge.transform);
            Place(Rt(diamond), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(BOSS_BADGE_DIAMOND_SIZE, BOSS_BADGE_DIAMOND_SIZE));
            Rt(diamond).localRotation = Quaternion.Euler(0f, 0f, 45f);
            var diamondOutline = Img(diamond.transform, "Outline", UiSprite.Solid, UiColor.White, 1f, false, false);
            Stretch(Rt(diamondOutline), -BOSS_BADGE_DIAMOND_OUTLINE, -BOSS_BADGE_DIAMOND_OUTLINE, -BOSS_BADGE_DIAMOND_OUTLINE,
                -BOSS_BADGE_DIAMOND_OUTLINE);
            diamondOutline.color = BossBadgeSpec.SkullOutline;
            var diamondFace = Img(diamond.transform, "Icon", UiSprite.Solid, UiColor.White, 1f, false, false);
            Stretch(Rt(diamondFace));
            diamondFace.color = Theme.white;
            diamond.SetActive(false);
            Image ring = PingLayer(root.transform, "Ring", UiSprite.BossPing);
            Image twinkle = PingLayer(root.transform, "Twinkle", UiSprite.Twinkle);
            var ping = root.AddComponent<BossTrackPingUI>();
            ping.EditorSetup(badge, skull, diamond, ring, echo, flash, twinkle);
            root.transform.SetAsLastSibling();
            root.SetActive(false);
            return ping;
        }

        /// <summary>A white skull with an outline of <paramref name="outlineColor"/>: four shifted copies under it.</summary>
        private static void AddSkull(Transform parent, float size, Color outlineColor)
        {
            foreach (Vector2 offset in new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down })
            {
                var outline = Icon(parent, "IconOutline", Theme.iconSkull, size, outlineColor);
                Place(Rt(outline), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), offset * BOSS_SKULL_OUTLINE, new Vector2(size, size));
            }
            var icon = Icon(parent, "Icon", Theme.iconSkull, size, Theme.white);
            Place(Rt(icon), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
        }

        private static Image PingLayer(Transform root, string name, UiSprite sprite)
        {
            var image = Img(root, name, sprite, UiColor.White, 1f, false, false);
            Stretch(Rt(image));
            image.enabled = false;
            return image;
        }

        /// <summary>Presets of the timer HUD, its timer and the bar to the boss below it in both orientations (22.9).</summary>
        private static void ApplyTimerHudLayout(Transform timerHud)
        {
            if (timerHud == null) return;

            Presets(Rt(timerHud),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, TIMER_HUD_TOP_Y), new Vector2(BOSS_TRACK_WIDTH_PORTRAIT, 126f)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, TIMER_HUD_TOP_Y), new Vector2(BOSS_TRACK_WIDTH_LANDSCAPE, 122f)));

            Transform timer = timerHud.Find("TimerText");
            if (timer != null)
            {
                GetOrAdd<ThemedText>(timer.gameObject).Configure(UiTextStyle.Number, TIMER_SCALE);
                if (timer.TryGetComponent(out TMP_Text timerTmp))
                {
                    timerTmp.alignment = TextAlignmentOptions.Center;
                    timerTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    timerTmp.overflowMode = TextOverflowModes.Overflow;
                    EditorUtility.SetDirty(timerTmp);
                }
                Presets(Rt(timer),
                    P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(TIMER_WIDTH, TIMER_HEIGHT_PORTRAIT)),
                    P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(TIMER_WIDTH, TIMER_HEIGHT_LANDSCAPE)));
            }

            Transform track = timerHud.Find(BOSS_TRACK_NAME);
            if (track == null) return;
            Presets(Rt(track),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, BOSS_TRACK_LOCAL_Y_PORTRAIT), new Vector2(BOSS_TRACK_WIDTH_PORTRAIT, BOSS_TRACK_HEIGHT)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, BOSS_TRACK_LOCAL_Y_LANDSCAPE), new Vector2(BOSS_TRACK_WIDTH_LANDSCAPE, BOSS_TRACK_HEIGHT)));
        }

        // ------------------------------------------------------------------ compact top row

        /// <summary>Squircle pause button below XP bar, timer + boss track, and frameless coin / kill counters.</summary>
        private static void CompactTopRow(Transform hud)
        {
            Transform pause = hud.Find("PauseButton");
            if (pause != null)
            {
                Presets(Rt(pause),
                    P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, PAUSE_TOP_Y), new Vector2(PAUSE_SIZE_PORTRAIT, PAUSE_SIZE_PORTRAIT)),
                    P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, PAUSE_TOP_Y), new Vector2(PAUSE_SIZE_LANDSCAPE, PAUSE_SIZE_LANDSCAPE)));
                var pImg = pause.GetComponent<Image>();
                if (pImg != null && Theme.squircleSprite != null)
                {
                    pImg.sprite = Theme.squircleSprite;
                    pImg.type = Image.Type.Sliced;
                }
                if (pause.TryGetComponent(out ThemedButton ptb))
                {
                    Image pIcon = pause.Find("Icon")?.GetComponent<Image>();
                    if (pIcon != null) Rt(pIcon).anchoredPosition = new Vector2(0f, 7f);
                    ptb.EditorSetup(ButtonStyle.Secondary, pImg, null, pIcon, ButtonSound.None, customSprite: true);
                }
                Transform keyHint = pause.Find("KeyHintHost");
                if (keyHint != null)
                {
                    Place(Rt(keyHint), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-4f, -4f), new Vector2(36f, 24f));
                }
            }

            ApplyTimerHudLayout(FindTimerHud(hud));
            ApplyFramelessCounters(hud);
        }

        public const string COUNTERS_NAME = "Counters";

        /// <summary>
        /// Coins and kills live in one top-right <see cref="AdaptiveLayoutGroup"/>: a column in Portrait, a row in
        /// Landscape. Each counter is as wide as its number, so large values push the neighbour aside instead of
        /// overlapping it (fixed 168 / 148 px slots overlapped at five-digit kill counts).
        /// </summary>
        public static void ApplyFramelessCounters(Transform hud)
        {
            Transform counters = hud.Find(COUNTERS_NAME);
            if (counters == null)
            {
                var go = new GameObject(COUNTERS_NAME, typeof(RectTransform));
                Undo.RegisterCreatedObjectUndo(go, "Create HUD counters");
                counters = go.transform;
                counters.SetParent(hud, false);
                Transform firstCounter = hud.Find("CoinHud");
                if (firstCounter != null) counters.SetSiblingIndex(firstCounter.GetSiblingIndex());
            }
            counters.gameObject.layer = hud.gameObject.layer;

            Transform coins = counters.Find("CoinHud") ?? hud.Find("CoinHud");
            Transform kills = counters.Find("KillsHud") ?? hud.Find("KillsHud");
            if (coins != null) { coins.SetParent(counters, false); coins.SetSiblingIndex(0); }
            if (kills != null) { kills.SetParent(counters, false); kills.SetSiblingIndex(coins != null ? 1 : 0); }

            Presets(Rt(counters),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(196f, 88f)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -34f), new Vector2(320f, 44f)));

            AdaptiveLayoutGroup stack = GetOrAdd<AdaptiveLayoutGroup>(counters.gameObject);
            stack.childControlWidth = true;
            stack.childControlHeight = true;
            stack.childForceExpandWidth = false;
            stack.childForceExpandHeight = false;
            stack.padding = new RectOffset(0, 0, 0, 0);
            stack.SetSettings(LayoutMode.Portrait, new StackModeSettings
            {
                axis = LayoutAxis.Vertical, spacing = 4f, childAlignment = TextAnchor.UpperRight
            });
            stack.SetSettings(LayoutMode.Landscape, new StackModeSettings
            {
                axis = LayoutAxis.Horizontal, spacing = 20f, childAlignment = TextAnchor.MiddleRight
            });
            EditorUtility.SetDirty(stack);

            ContentSizeFitter fitter = GetOrAdd<ContentSizeFitter>(counters.gameObject);
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            EditorUtility.SetDirty(fitter);

            foreach (Transform counter in new[] { coins, kills })
            {
                if (counter == null) continue;

                // The parent group places and sizes the counter now; a ResponsiveRect would fight it.
                if (counter.TryGetComponent(out ResponsiveRect oldPresets)) Undo.DestroyObjectImmediate(oldPresets);
                EditorUtility.SetDirty(LE(counter.gameObject, minW: -1f, prefW: -1f, flexW: -1f, minH: 42f, prefH: 42f, flexH: -1f));

                ThemedGraphic tg = GetOrAdd<ThemedGraphic>(counter.gameObject);
                tg.Configure(UiColor.SurfaceSunken, 0f, UiSprite.None);
                EditorUtility.SetDirty(tg);

                if (counter.TryGetComponent(out Image img))
                {
                    img.sprite = null;
                    img.enabled = false;
                    img.raycastTarget = false;
                    img.material = null;
                    EditorUtility.SetDirty(img);
                }

                if (counter.TryGetComponent(out HorizontalLayoutGroup hl))
                {
                    hl.padding = new RectOffset(0, 0, 0, 0);
                    hl.spacing = 8f;
                    hl.childAlignment = TextAnchor.MiddleRight;
                    hl.childControlWidth = true;
                    hl.childControlHeight = true;
                    hl.childForceExpandWidth = false;
                    hl.childForceExpandHeight = false;
                    EditorUtility.SetDirty(hl);
                }

                Transform icon = counter.Find("Icon");
                if (icon != null)
                {
                    EditorUtility.SetDirty(LE(icon.gameObject, minW: 36f, prefW: 36f, flexW: -1f, minH: 36f, prefH: 36f, flexH: -1f));
                }

                Transform value = counter.Find("Value");
                if (value != null)
                {
                    EditorUtility.SetDirty(LE(value.gameObject, minW: -1f, prefW: -1f, flexW: -1f, minH: -1f, prefH: -1f, flexH: -1f));

                    ThemedText valTt = GetOrAdd<ThemedText>(value.gameObject);
                    valTt.Configure(UiTextStyle.Number, 0.78f);
                    EditorUtility.SetDirty(valTt);

                    ThemedGraphic valTg = GetOrAdd<ThemedGraphic>(value.gameObject);
                    valTg.Configure(UiColor.TextPrimary);
                    EditorUtility.SetDirty(valTg);

                    if (value.TryGetComponent(out TMP_Text valTmp))
                    {
                        valTmp.alignment = TextAlignmentOptions.MidlineRight;
                        valTmp.textWrappingMode = TextWrappingModes.NoWrap;
                        valTmp.overflowMode = TextOverflowModes.Overflow;
                        EditorUtility.SetDirty(valTmp);
                    }
                }

                LayoutRebuilder.ForceRebuildLayoutImmediate(Rt(counter));
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(Rt(counters));
        }

        // ------------------------------------------------------------------ boss bar, combo, stack & compass

        /// <summary>
        /// Boss HP bar by the author's mockup (16.12.2026): the boss's name (H1, black outline) over a steel bar with pointed
        /// ends, no panel and no HP number; the fill is split into <see cref="BossHpBarSpec.Segments"/> segments by dark
        /// lines and takes the boss's own fill at runtime (<see cref="BossHealthBarUI.Show"/>). Idempotent: the bar's
        /// insides are rebuilt, <c>BarPanel</c> stays the shown / hidden root.
        /// </summary>
        public static void BuildBossHealthBar(Transform bossBar)
        {
            if (bossBar == null) return;
            Presets(Rt(bossBar),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, BOSS_BAR_TOP_Y_PORTRAIT), new Vector2(BOSS_BAR_WIDTH_PORTRAIT, BOSS_BAR_HEIGHT_PORTRAIT)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, BOSS_BAR_TOP_Y_LANDSCAPE), new Vector2(BOSS_BAR_WIDTH_LANDSCAPE, BOSS_BAR_HEIGHT_LANDSCAPE)));
            EditorUtility.SetDirty(bossBar.gameObject);

            var ui = bossBar.GetComponent<BossHealthBarUI>();
            Transform panel = bossBar.Find("BarPanel");
            if (ui == null || panel == null) return;

            // No panel behind the bar: the name reads over the arena by its outline.
            if (panel.TryGetComponent(out ThemedGraphic panelTheme)) Object.DestroyImmediate(panelTheme);
            if (panel.TryGetComponent(out Image panelImage)) Object.DestroyImmediate(panelImage);
            if (panel.TryGetComponent(out CanvasRenderer panelRenderer)) Object.DestroyImmediate(panelRenderer);
            Stretch(Rt(panel));

            Transform name = panel.Find("BossNameText");
            if (name != null)
            {
                // A black outline, thicker at the bottom, instead of the hard shadow (author 16.12.2026).
                GetOrAdd<ThemedText>(name.gameObject).Configure(UiTextStyle.H1, BOSS_NAME_SCALE, outline: true);
                GetOrAdd<ThemedGraphic>(name.gameObject).Configure(UiColor.TextPrimary);
                var tmp = name.GetComponent<TextMeshProUGUI>();
                tmp.alignment = TextAlignmentOptions.Bottom;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = TextOverflowModes.Ellipsis;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = Theme.minTextSize;
                tmp.fontSizeMax = Theme.h1Size * BOSS_NAME_SCALE;
                EditorUtility.SetDirty(tmp);
                Presets(Rt(name),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, BOSS_NAME_HEIGHT_PORTRAIT)),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, BOSS_NAME_HEIGHT_LANDSCAPE)));
            }

            Transform oldBar = panel.Find("HpBar");
            if (oldBar != null) Object.DestroyImmediate(oldBar.gameObject);
            GameObject hpBar = Go("HpBar", panel);
            RectTransform hpRect = Rt(hpBar);
            hpRect.anchorMin = new Vector2(0f, 0f);
            hpRect.anchorMax = new Vector2(1f, 0f);
            hpRect.pivot = new Vector2(0.5f, 0f);
            hpRect.anchoredPosition = Vector2.zero;
            hpRect.sizeDelta = new Vector2(0f, BossHpBarSpec.BarHeight);

            var frame = Img(hpBar.transform, "Frame", UiSprite.BossHpFrame, UiColor.White);
            frame.pixelsPerUnitMultiplier = BossHpBarSpec.Scale;
            Stretch(Rt(frame));

            const float ix = BossHpBarSpec.TrackInsetX, iy = BossHpBarSpec.TrackInsetY;
            // Damage trail: flat bright cream, so it reads against every fill (kit_bar_fill shading made it muddy beige).
            var ghost = Img(hpBar.transform, "Ghost", UiSprite.Solid, UiColor.Ghost, 0.85f, false, false);
            ghost.material = null;
            Stretch(Rt(ghost), ix, iy, ix, iy);
            MakeHorizontalFill(ghost);

            // The fill's sprite and colour come from the boss at runtime; the default fill stands in the scene.
            var fill = Img(hpBar.transform, "Fill", UiSprite.BossHpFill, UiColor.White, 1f, false, false);
            fill.material = null;
            Stretch(Rt(fill), ix, iy, ix, iy);
            MakeHorizontalFill(fill);

            GameObject segments = Go("Segments", hpBar.transform);
            Stretch(Rt(segments), ix, iy, ix, iy);
            for (int i = 1; i < BossHpBarSpec.Segments; i++)
            {
                var divider = Img(segments.transform, "Divider", UiSprite.Solid, UiColor.Background, 0.9f);
                float x = (float)i / BossHpBarSpec.Segments;
                RectTransform d = Rt(divider);
                d.anchorMin = new Vector2(x, 0f);
                d.anchorMax = new Vector2(x, 1f);
                d.pivot = new Vector2(0.5f, 0.5f);
                d.anchoredPosition = Vector2.zero;
                d.sizeDelta = new Vector2(BossHpBarSpec.DividerWidth, 0f);
            }

            var progress = hpBar.AddComponent<ProgressBarUI>();
            progress.EditorSetup(fill, ghost, null, ProgressLabelFormat.None, UiColor.White);
            EditorUtility.SetDirty(progress);

            Set(ui, "barRoot", panel.gameObject);
            Set(ui, "bossNameText", name != null ? name.GetComponent<TextMeshProUGUI>() : null);
            Set(ui, "hpValueText", null);
            Set(ui, "progressBar", progress);
            EditorUtility.SetDirty(ui);
        }

        private static void MakeHorizontalFill(Image image)
        {
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            image.fillAmount = 1f;
        }

        private static void RestyleCombo(Transform comboHud)
        {
            if (comboHud == null) return;
            Presets(Rt(comboHud),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, TOP_STACK_OFFSET), new Vector2(COMBO_WIDTH_PORTRAIT, COMBO_HEIGHT_PORTRAIT)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, RIGHT_RAIL_TOP_OFFSET_LANDSCAPE), new Vector2(COMBO_WIDTH_LANDSCAPE, COMBO_HEIGHT_LANDSCAPE)));

            Transform content = comboHud.Find("Content");
            if (content == null) return;
            // Combo floats over the arena without a panel; the combo timer is shown by fading the texts.
            if (content.TryGetComponent(out Image bg))
            {
                Undo.DestroyObjectImmediate(bg);
            }
            CanvasGroup fadeGroup = GetOrAdd<CanvasGroup>(content.gameObject);
            fadeGroup.interactable = false;
            fadeGroup.blocksRaycasts = false;
            if (comboHud.TryGetComponent(out ComboHudUI comboUi))
            {
                var so = new SerializedObject(comboUi);
                so.FindProperty("fadeGroup").objectReferenceValue = fadeGroup;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Transform comboText = content.Find("ComboText");
            if (comboText != null)
            {
                GetOrAdd<ThemedText>(comboText.gameObject).Configure(UiTextStyle.Number, 1.3f);
                Rt(comboText).anchoredPosition = new Vector2(0f, -4f);
                Rt(comboText).sizeDelta = new Vector2(-16f, 62f);
            }
            Transform bonusText = content.Find("BonusText");
            if (bonusText != null)
            {
                // H2 preset = legible over grass without a panel; right/center aligned cleanly inside ComboHud.
                GetOrAdd<ThemedText>(bonusText.gameObject).Configure(UiTextStyle.H2, 1f, setSize: false);
                if (bonusText.TryGetComponent(out TMP_Text bonusTmp))
                {
                    bonusTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    bonusTmp.enableAutoSizing = true;
                    bonusTmp.fontSizeMin = Theme.minTextSize;
                    bonusTmp.fontSizeMax = Theme.ReadableSize(Theme.microSize);
                    bonusTmp.alignment = TextAlignmentOptions.MidlineRight;
                    EditorUtility.SetDirty(bonusTmp);
                }
                Rt(bonusText).anchoredPosition = new Vector2(0f, -70f);
                Rt(bonusText).sizeDelta = new Vector2(-16f, 34f);
            }
            Transform timerBg = content.Find("TimerBarBg");
            if (timerBg != null)
            {
                Undo.DestroyObjectImmediate(timerBg.gameObject);
            }
        }

        private static void AlignLandscapeAbilityHud(Transform abilityHud)
        {
            if (abilityHud == null || !abilityHud.TryGetComponent(out ResponsiveRect rr)) return;
            RectPreset l = rr.GetPreset(LayoutMode.Landscape);
            if (!l.captured) return;
            l.anchoredPosition = new Vector2(24f, ABILITY_HUD_TOP_Y_LANDSCAPE);
            rr.SetPreset(LayoutMode.Landscape, l);
            EditorUtility.SetDirty(rr);
        }

        private static void ConfigureTopStack(Transform hud)
        {
            var stack = hud.GetComponent<HudTopStack>();
            if (stack == null) return;

            SetFloat(stack, "topOffset", TOP_STACK_OFFSET);
            SetFloat(stack, "landscapeTopOffset", TOP_STACK_OFFSET_LANDSCAPE);
            SetFloat(stack, "landscapeRightTopOffset", RIGHT_RAIL_TOP_OFFSET_LANDSCAPE);
            SetFloat(stack, "landscapeSpacing", STACK_SPACING_LANDSCAPE);

            // Bug 17 fix: ComboHud becomes an active Portrait stack entry (immediately below BossHealthBar),
            // so ReactionToast / WaveEventBanner / AchievementPopup / AutoPickToast stack cleanly below it without overlap.
            var so = new SerializedObject(stack);
            SerializedProperty entries = so.FindProperty("entries");
            Transform comboTf = hud.Find("ComboHud");
            if (entries != null && comboTf != null)
            {
                for (int i = 0; i < entries.arraySize; i++)
                {
                    SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                    if (entry.FindPropertyRelative("slot").objectReferenceValue == comboTf)
                    {
                        entry.FindPropertyRelative("landscapeOnly").boolValue = false;
                        entry.FindPropertyRelative("landscapeChannel").enumValueIndex = (int)HudStackChannel.RightRail;
                    }
                }
            }
            SerializedProperty followers = so.FindProperty("priorityFollowers");
            if (followers != null) followers.arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();

            Transform pause = hud.Find("PauseButton");
            Transform levelTag = hud.Find("XpBar/LevelTag");
            Transform timerHud = FindTimerHud(hud);
            Transform timerText = timerHud != null ? timerHud.Find("TimerText") : null;
            Transform bossTrack = timerHud != null ? timerHud.Find(BOSS_TRACK_NAME) : null;
            GameObject bossTrackContent = bossTrack != null ? bossTrack.Find("Content")?.gameObject : null;
            Transform counters = hud.Find(COUNTERS_NAME);

            stack.EditorSetupTopBand(
                portraitTopRefs: new[] { pause as RectTransform, levelTag as RectTransform, timerText as RectTransform, counters as RectTransform },
                landTimer: timerText as RectTransform,
                track: bossTrack as RectTransform,
                trackContent: bossTrackContent,
                landRight: counters as RectTransform);
            EditorUtility.SetDirty(stack);
        }

        private static void ConfigureCompassBounds(Transform hud)
        {
            var compass = hud.Find("SecretCompassIndicator")?.GetComponent<SecretCompassIndicatorUI>();
            if (compass == null) return;

            Transform timerHud = FindTimerHud(hud);
            Transform bossBar = hud.Find("BossHealthBar");
            compass.EditorSetupTopObstructions(new[]
            {
                hud.Find("XpBar") as RectTransform,
                hud.Find("PauseButton") as RectTransform,
                hud.Find("XpBar/LevelTag") as RectTransform,
                timerHud != null ? timerHud.Find("TimerText") as RectTransform : null,
                timerHud != null ? timerHud.Find(BOSS_TRACK_NAME + "/Content") as RectTransform : null,
                hud.Find(COUNTERS_NAME) as RectTransform,
                bossBar != null ? bossBar.Find("BarPanel") as RectTransform : null
            }, COMPASS_TOP_CLEARANCE, bossBar != null ? bossBar.GetComponent<BossHealthBarUI>() : null);
            EditorUtility.SetDirty(compass);
        }

        private static void RestyleAbilityHud(Transform abilityHud)
        {
            if (abilityHud == null) return;
            Transform actives = abilityHud.Find("ActiveSlots");
            Transform passives = abilityHud.Find("PassiveSlots");
            // Portrait VerticalLayoutGroup stacks sibling 0 on top (actives) and sibling 1 below (passives). In play mode
            // AbilityHudUI draws the passive row first and reverses the group (fewer draw calls, same picture).
            if (actives != null) actives.SetSiblingIndex(0);
            if (passives != null) passives.SetSiblingIndex(1);

            if (abilityHud.TryGetComponent(out AbilityHudUI ui))
            {
                SetFloat(ui, "slotSize", 84f);
                EditorUtility.SetDirty(ui);
            }
            foreach (Transform row in new[] { actives, passives })
            {
                if (row == null) continue;
                var alg = GetOrAdd<AdaptiveLayoutGroup>(row.gameObject);
                alg.SetSettings(LayoutMode.Portrait, new StackModeSettings { axis = LayoutAxis.Horizontal, spacing = 8f, childAlignment = TextAnchor.MiddleLeft });
                alg.SetSettings(LayoutMode.Landscape, new StackModeSettings { axis = LayoutAxis.Vertical, spacing = 8f, childAlignment = TextAnchor.UpperCenter });
                EditorUtility.SetDirty(alg);

                var r = row.GetComponent<ResponsiveRect>();
                if (r != null)
                {
                    var p = r.GetPreset(LayoutMode.Portrait);
                    if (p.captured)
                    {
                        p.sizeDelta = new Vector2(560f, 88f);
                        r.SetPreset(LayoutMode.Portrait, p);
                        p.ApplyTo(Rt(row));
                    }
                    var l = r.GetPreset(LayoutMode.Landscape);
                    if (l.captured)
                    {
                        l.anchoredPosition = row == actives ? Vector2.zero : new Vector2(98f, 0f);
                        l.sizeDelta = new Vector2(88f, 560f);
                        r.SetPreset(LayoutMode.Landscape, l);
                    }
                    EditorUtility.SetDirty(r);
                }
                else
                {
                    Rt(row).sizeDelta = new Vector2(560f, 88f);
                }
            }
            var hudR = abilityHud.GetComponent<ResponsiveRect>();
            if (hudR != null)
            {
                var p = hudR.GetPreset(LayoutMode.Portrait);
                if (p.captured)
                {
                    p.sizeDelta = new Vector2(560f, 192f);
                    hudR.SetPreset(LayoutMode.Portrait, p);
                    p.ApplyTo(Rt(abilityHud));
                }
                var l = hudR.GetPreset(LayoutMode.Landscape);
                if (l.captured)
                {
                    l.sizeDelta = new Vector2(190f, l.sizeDelta.y);
                    hudR.SetPreset(LayoutMode.Landscape, l);
                }
                EditorUtility.SetDirty(hudR);
            }
        }

        private static void RestyleUltimate(Transform ult)
        {
            if (ult == null) return;
            Presets(Rt(ult),
                P(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 148f), new Vector2(192f, 192f)),
                P(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-44f, 72f), new Vector2(168f, 168f)));

            // Transparent root hit surface; RingTrack -> Ring -> Face gives crisp black borders on both sides of the arc.
            var rootImg = ult.GetComponent<Image>();
            if (rootImg != null)
            {
                rootImg.sprite = Theme.circleSprite;
                rootImg.type = Image.Type.Simple;
                rootImg.material = null;
                rootImg.color = Color.clear;
                rootImg.raycastTarget = true;
            }

            Transform oldTrack = ult.Find("RingTrack");
            if (oldTrack != null) Object.DestroyImmediate(oldTrack.gameObject);
            var ringTrack = Img(ult, "RingTrack", UiSprite.Circle, UiColor.SurfaceSunken, 1f, false, true);
            Stretch(Rt(ringTrack), -12f, -12f, -12f, -12f);

            Transform ringT = ult.Find("Ring");
            Image ring = ringT != null ? ringT.GetComponent<Image>() : null;
            if (ring != null)
            {
                ring.sprite = Theme.ringThinSprite;
                ring.color = Theme.gold;
                ring.type = Image.Type.Filled;
                ring.fillMethod = Image.FillMethod.Radial360;
                ring.fillOrigin = (int)Image.Origin360.Top;
                ring.fillClockwise = true;
                Stretch(Rt(ring), -4f, -4f, -4f, -4f);
            }

            Transform oldFace = ult.Find("Face");
            if (oldFace != null) Object.DestroyImmediate(oldFace.gameObject);
            var faceImg = Img(ult, "Face", UiSprite.Circle, UiColor.SurfaceRaised, 1f, false, false);
            Stretch(Rt(faceImg), 14f, 14f, 14f, 14f);

            Transform readyGlow = ult.Find("ReadyGlow");
            int idx = 0;
            if (readyGlow != null) readyGlow.SetSiblingIndex(idx++);
            ringTrack.transform.SetSiblingIndex(idx++);
            if (ringT != null) ringT.SetSiblingIndex(idx++);
            faceImg.transform.SetSiblingIndex(idx++);

            // Clip square pixel ultimate icon cleanly inside a circular mask.
            Transform icon = ult.Find("Icon") ?? ult.Find("IconMask/Icon");
            if (icon != null)
            {
                Transform maskT = ult.Find("IconMask");
                if (maskT == null)
                {
                    var maskImg = Img(ult, "IconMask", UiSprite.Circle, UiColor.White, 1f, false, false);
                    maskImg.type = Image.Type.Simple;
                    maskImg.material = null;
                    var mask = maskImg.gameObject.AddComponent<Mask>();
                    mask.showMaskGraphic = false;
                    maskT = maskImg.transform;
                }
                else if (maskT.TryGetComponent(out Image maskImg))
                {
                    maskImg.material = null;
                }
                maskT.SetSiblingIndex(idx++);
                Place(Rt(maskT), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 3f), new Vector2(108f, 108f));
                icon.SetParent(maskT, false);
                Place(Rt(icon), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(98f, 98f));
            }

            Transform status = ult.Find("StatusText");
            if (status != null)
            {
                GetOrAdd<ThemedText>(status.gameObject).Configure(UiTextStyle.Number, 0.68f);
                Place(Rt(status), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(180f, 38f));
            }
            Transform label = ult.Find("LabelText");
            if (label != null) label.gameObject.SetActive(false);

            Transform keyHint = ult.Find("KeyHintHost");
            if (keyHint != null)
            {
                Place(Rt(keyHint), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-6f, -6f), new Vector2(84f, 28f));
            }

            if (ult.TryGetComponent(out Button btn))
            {
                btn.targetGraphic = faceImg;
            }
            if (ult.TryGetComponent(out UltimateButtonUI ui))
            {
                Set(ui, "backgroundImage", faceImg);
                Set(ui, "chargeRingImage", ring);
                SetBool(ui, "showChargePercent", true);
                EditorUtility.SetDirty(ui);
            }
        }

        /// <summary>Restyles the shared AbilityHudSlot prefab: squircle tile, circular gold level badge.</summary>
        public static void RestyleSlotPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SLOT_PREFAB_PATH);
            if (root == null) return;
            try
            {
                Transform bg = root.transform.Find("Background");
                if (bg != null && bg.TryGetComponent(out Image bgImg))
                {
                    bgImg.sprite = Theme.squircleSprite != null ? Theme.squircleSprite : Theme.cardSprite;
                    bgImg.type = Image.Type.Sliced;
                    bgImg.material = Theme.surfaceMaterial;
                }
                Transform border = root.transform.Find("Border");
                if (border != null && border.TryGetComponent(out Image borderImg))
                {
                    borderImg.sprite = Theme.slotFrameSprite;
                    borderImg.type = Image.Type.Sliced;
                    Stretch(Rt(border), 1f, 6f, 1f, 0f);
                }
                Transform icon = root.transform.Find("Icon");
                if (icon != null)
                {
                    Stretch(Rt(icon), 10f, 14f, 10f, 8f);
                }
                Transform badge = root.transform.Find("LevelBadge");
                Image badgeImg = null;
                if (badge != null)
                {
                    badgeImg = badge.GetComponent<Image>();
                    if (badgeImg != null)
                    {
                        badgeImg.sprite = Theme.circleSprite;
                        badgeImg.type = Image.Type.Simple;
                        badgeImg.material = Theme.surfaceMaterial;
                        badgeImg.color = Theme.gold;
                    }
                    // 40 units: two digits at the readability floor (UiTheme.minTextSize, plan 21.12).
                    Place(Rt(badge), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(-4f, 4f), new Vector2(LEVEL_BADGE_SIZE, LEVEL_BADGE_SIZE));
                    Transform text = badge.Find("Text");
                    if (text != null && text.TryGetComponent(out TMP_Text tmp))
                    {
                        GetOrAdd<ThemedText>(text.gameObject).Configure(UiTextStyle.Caption, 1f);
                        if (Theme.bodyBoldFont != null)
                        {
                            tmp.font = Theme.bodyBoldFont;
                            tmp.fontSharedMaterial = Theme.heavyFlatMaterial != null ? Theme.heavyFlatMaterial : Theme.bodyBoldFont.material;
                        }
                        tmp.color = Theme.textDark;
                        tmp.alignment = TextAlignmentOptions.Center;
                        Stretch(Rt(text), 0f, 2f, 0f, 0f);
                    }
                }
                if (root.TryGetComponent(out AbilityHudSlotUI slotUi))
                {
                    Set(slotUi, "levelBadgeBackground", badgeImg);
                }
                PrefabUtility.SaveAsPrefabAsset(root, SLOT_PREFAB_PATH);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------ slots

        private static void RemoveLockedChips(Transform abilityHud)
        {
            if (abilityHud == null) return;
            var ui = abilityHud.GetComponent<AbilityHudUI>();
            foreach (string row in new[] { "ActiveSlots", "PassiveSlots" })
            {
                Transform chip = abilityHud.Find(row + "/LockedChip");
                if (chip != null) Object.DestroyImmediate(chip.gameObject);
            }
            if (ui != null)
            {
                Set(ui, "activeLockedChip", null);
                Set(ui, "activeLockedChipText", null);
                Set(ui, "passiveLockedChip", null);
                Set(ui, "passiveLockedChipText", null);
                SetBool(ui, "hideLockedSlots", true);
                EditorUtility.SetDirty(ui);
            }
        }

        // ------------------------------------------------------------------ presets

        private static void Presets(RectTransform rt, RectPreset portrait, RectPreset landscape)
        {
            portrait.ApplyTo(rt);
            var r = GetOrAdd<ResponsiveRect>(rt.gameObject);
            r.SetPreset(LayoutMode.Portrait, portrait);
            r.SetPreset(LayoutMode.Landscape, landscape);
            EditorUtility.SetDirty(r);
        }

        private static RectPreset P(Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            return new RectPreset { captured = true, anchorMin = aMin, anchorMax = aMax, pivot = pivot, anchoredPosition = pos, sizeDelta = size };
        }
    }
}
