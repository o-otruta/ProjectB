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
        public const float BOSS_NODE_SIZE = 52f;
        public const float BOSS_TRACK_HEIGHT = 56f;
        public const float BOSS_BAR_HEIGHT = 18f;
        public const float BOSS_MARK_SIZE = 24f;
        public const float BOSS_RUNNER_SIZE = 32f;
        public const float BOSS_TRACK_WIDTH_PORTRAIT = 600f;
        /// <summary>Landscape: the bar starts this far right of the timer HUD's left edge (after the 206 px timer).</summary>
        public const float BOSS_TRACK_LEFT_LANDSCAPE = 222f;
        public const float LEVEL_BADGE_SIZE = 40f;
        public const float LEVEL_TAG_WIDTH = 118f;

        // Portrait top layout: row 1 = pause / timer / coins+kills, row 2 = XP bar, row 3 = bar to the boss.
        public const float XP_TOP_Y = -132f;               // below the 96 px pause button
        public const float TRACK_TOP_Y_PORTRAIT = -186f;   // relative to the screen top (the timer HUD sits at -6 -> -180 inside)
        public const float TIMER_HEIGHT = 80f;
        public const float TIMER_SCALE = 1.75f;
        public const float PILL_HEIGHT = 50f;
        public const float TOP_STACK_OFFSET = -266f;
        public const float TOP_STACK_OFFSET_LANDSCAPE = -96f;
        public const float RIGHT_RAIL_TOP_OFFSET_LANDSCAPE = -88f;
        public const float STACK_SPACING_LANDSCAPE = 12f;
        public const float TOP_GRADIENT_ALPHA = 0.52f;
        public const float TOP_GRADIENT_OVERBLEED = 4f;
        public const float TOP_GRADIENT_HEIGHT_PORTRAIT = 300f;
        public const float TOP_GRADIENT_HEIGHT_LANDSCAPE = 152f;

        [MenuItem("ProjectB/UI/Redesign/Apply HUD (HP Under Hero, Boss Track)")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[UiRedesignHudTool] HUD restyled.");
        }

        public static void Apply(Scene scene)
        {
            Transform hud = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "SafeAreaHUD") hud = t;
                }
            }
            if (hud == null)
            {
                Debug.LogError("[UiRedesignHudTool] SafeAreaHUD not found.");
                return;
            }

            RestyleSlotPrefab();
            BuildTopGradientScrim(hud);
            RestyleHpBar(hud.Find("HpBar"));
            RestyleXpBar(hud.Find("XpBar"));
            BuildBossTrack(FindTimerHud(hud));
            RemoveLockedChips(hud.Find("AbilityHud"));
            RestyleAbilityHud(hud.Find("AbilityHud"));
            CompactTopRow(hud);
            RestyleCombo(hud.Find("ComboHud"));
            RestyleUltimate(hud.Find("UltimateButton"));

            var stack = hud.GetComponent<HudTopStack>();
            if (stack != null)
            {
                SetFloat(stack, "topOffset", TOP_STACK_OFFSET);
                SetFloat(stack, "landscapeTopOffset", TOP_STACK_OFFSET_LANDSCAPE);
                SetFloat(stack, "landscapeRightTopOffset", RIGHT_RAIL_TOP_OFFSET_LANDSCAPE);
                SetFloat(stack, "landscapeSpacing", STACK_SPACING_LANDSCAPE);
                EditorUtility.SetDirty(stack);
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>
        /// Updates only the top-bar widgets in <c>Gameplay.unity</c> (adds the top gradient scrim, removes pill
        /// capsules from CoinHud / KillsHud, tightens spacing, and aligns Landscape optical centerline
        /// to Y = -51 px) without altering PauseButton, HpBar, AbilityHud, UltimateButton, or HudTopStack panels.
        /// </summary>
        public static void ApplyTopBarFrameless(Scene scene)
        {
            Transform hud = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "SafeAreaHUD") hud = t;
                }
            }
            if (hud == null)
            {
                Debug.LogError("[UiRedesignHudTool] SafeAreaHUD not found.");
                return;
            }

            BuildTopGradientScrim(hud);

            Transform xp = hud.Find("XpBar");
            if (xp != null && xp.TryGetComponent(out ResponsiveRect xpRr))
            {
                RectPreset landscape = xpRr.GetPreset(LayoutMode.Landscape);
                landscape.captured = true;
                landscape.anchoredPosition = new Vector2(242f, -34f);
                landscape.sizeDelta = new Vector2(316f, 34f);
                xpRr.SetPreset(LayoutMode.Landscape, landscape);
                RectPreset portrait = xpRr.GetPreset(LayoutMode.Portrait);
                if (portrait.captured) portrait.ApplyTo(Rt(xp));
                EditorUtility.SetDirty(xpRr);
            }

            ApplyTimerHudLayout(FindTimerHud(hud));
            ApplyFramelessCounters(hud);

            EditorSceneManager.MarkSceneDirty(scene);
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
            var centre = P(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(168f, 28f));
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

            foreach (string child in new[] { "Ghost", "Fill" })
            {
                Transform t = hp.Find(child);
                if (t != null) Stretch(Rt(t), 4f, 4f, 4f, 4f);
            }
            Transform label = hp.Find("Label");
            if (label != null)
            {
                GetOrAdd<ThemedText>(label.gameObject).Configure(UiTextStyle.Number, 0.64f);
                Place(Rt(label), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(160f, 34f));
            }
        }

        // ------------------------------------------------------------------ XP + level tag

        private static void RestyleXpBar(Transform xp)
        {
            if (xp == null) return;
            Presets(Rt(xp),
                P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(LEVEL_TAG_WIDTH * 0.5f, XP_TOP_Y), new Vector2(-48f - LEVEL_TAG_WIDTH, 38f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(242f, -34f), new Vector2(316f, 34f)));

            Transform old = xp.Find("LevelTag");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var tag = Img(xp, "LevelTag", UiSprite.Squircle, UiColor.Gold, 1f, false, true);
            Place(Rt(tag), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(8f, 0f), new Vector2(LEVEL_TAG_WIDTH + 12f, 56f));
            var text = Txt(tag.transform, "Text", "LV 1", UiTextStyle.Caption, UiColor.TextDark, TextAlignmentOptions.Center, true, 1.05f);
            Object.DestroyImmediate(text.GetComponent<ThemedText>());
            Stretch(Rt(text), 8f, 14f, 8f, 2f);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.font = Theme.bodyBoldFont != null ? Theme.bodyBoldFont : (Theme.displayFont != null ? Theme.displayFont : text.font);
            if (text.font != null)
            {
                text.fontSharedMaterial = (Theme.heavyFlatMaterial != null && Theme.bodyBoldFont != null)
                    ? Theme.heavyFlatMaterial
                    : text.font.material;
            }
            text.fontSize = Theme.captionSize * 1.05f;

            // The tag now carries the level: the old in-bar label group goes away.
            Transform labelGroup = xp.Find("LabelGroup");
            if (labelGroup != null) labelGroup.gameObject.SetActive(false);
            Set(xp.GetComponent<XpBarUI>(), "levelBadgeText", text);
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

            var bar = Img(content.transform, "Bar", UiSprite.BarFrame, UiColor.SurfaceSunken, 0.9f, false, true);
            RectTransform barRect = Rt(bar);
            barRect.anchorMin = new Vector2(0f, 0.5f);
            barRect.anchorMax = new Vector2(1f, 0.5f);
            barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.offsetMin = new Vector2(0f, -BOSS_BAR_HEIGHT * 0.5f);
            barRect.offsetMax = new Vector2(-BOSS_NODE_SIZE * 0.5f, BOSS_BAR_HEIGHT * 0.5f);

            var fill = Img(bar.transform, "Fill", UiSprite.BarFill, UiColor.Gold, 1f, false, true);
            Stretch(Rt(fill), 2f, 2f, 2f, 2f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;

            // Colours of the marks (upcoming / passed) are set by BossTrackUI, so the mark is not theme-bound.
            var mark = Img(bar.transform, "MiniBossMark", UiSprite.Circle, UiColor.Warning, 1f, false, false);
            Place(Rt(mark), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOSS_MARK_SIZE, BOSS_MARK_SIZE));

            var runner = Img(bar.transform, "Runner", UiSprite.Knob, UiColor.White, 1f, false, true);
            Place(Rt(runner), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BOSS_RUNNER_SIZE, BOSS_RUNNER_SIZE));

            var bossNode = Img(content.transform, "BossNode", UiSprite.Squircle, UiColor.Danger, 1f, false, true);
            Place(Rt(bossNode), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(BOSS_NODE_SIZE, BOSS_NODE_SIZE));
            var skull = Icon(bossNode.transform, "Icon", Theme.iconSkull, 30f, Theme.white);
            Place(Rt(skull), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(30f, 30f));

            var ui = track.AddComponent<BossTrackUI>();
            ui.EditorSetup(content, fill, Rt(runner), mark);
            EditorUtility.SetDirty(ui);

            ApplyTimerHudLayout(timerHud);
        }

        /// <summary>Presets of the timer HUD, its timer and the bar to the boss in both orientations.</summary>
        private static void ApplyTimerHudLayout(Transform timerHud)
        {
            if (timerHud == null) return;

            Presets(Rt(timerHud),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(420f, 128f)),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -15f), new Vector2(652f, 72f)));

            Transform timer = timerHud.Find("TimerText");
            if (timer != null)
            {
                GetOrAdd<ThemedText>(timer.gameObject).Configure(UiTextStyle.Number, TIMER_SCALE);
                Presets(Rt(timer),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(0f, TIMER_HEIGHT)),
                    P(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(206f, 72f)));
            }

            Transform track = timerHud.Find(BOSS_TRACK_NAME);
            if (track == null) return;
            Presets(Rt(track),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, TRACK_TOP_Y_PORTRAIT + 6f), new Vector2(BOSS_TRACK_WIDTH_PORTRAIT, BOSS_TRACK_HEIGHT)),
                P(new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, -2f), new Vector2(-BOSS_TRACK_LEFT_LANDSCAPE, BOSS_TRACK_HEIGHT)));
        }

        // ------------------------------------------------------------------ compact top row

        /// <summary>Squircle pause button, timer, and frameless coin / kill counters.</summary>
        private static void CompactTopRow(Transform hud)
        {
            Transform pause = hud.Find("PauseButton");
            if (pause != null)
            {
                Rt(pause).sizeDelta = new Vector2(96f, 96f);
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
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -14f), new Vector2(196f, 88f)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -29f), new Vector2(320f, 44f)));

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

        // ------------------------------------------------------------------ combo & ultimate & slots

        private static void RestyleCombo(Transform comboHud)
        {
            if (comboHud == null) return;
            Presets(Rt(comboHud),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, TOP_STACK_OFFSET), new Vector2(226f, 160f)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, RIGHT_RAIL_TOP_OFFSET_LANDSCAPE), new Vector2(226f, 106f)));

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
                Rt(comboText).anchoredPosition = new Vector2(0f, -10f);
                Rt(comboText).sizeDelta = new Vector2(-20f, 62f);
            }
            Transform bonusText = content.Find("BonusText");
            if (bonusText != null)
            {
                // H2 preset = outlined Rubik, readable over grass without a panel; size stays micro.
                GetOrAdd<ThemedText>(bonusText.gameObject).Configure(UiTextStyle.H2, 1f, setSize: false);
                if (bonusText.TryGetComponent(out TMP_Text bonusTmp))
                {
                    bonusTmp.textWrappingMode = TextWrappingModes.NoWrap;
                    bonusTmp.enableAutoSizing = true;
                    bonusTmp.fontSizeMin = Theme.minTextSize;
                    bonusTmp.fontSizeMax = Theme.ReadableSize(Theme.microSize);
                }
                Rt(bonusText).anchoredPosition = new Vector2(0f, -72f);
                Rt(bonusText).sizeDelta = new Vector2(-24f, 34f);
            }
            Transform timerBg = content.Find("TimerBarBg");
            if (timerBg != null)
            {
                Undo.DestroyObjectImmediate(timerBg.gameObject);
            }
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
