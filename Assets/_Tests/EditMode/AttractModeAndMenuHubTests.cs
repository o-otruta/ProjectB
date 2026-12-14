using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.Enemies;
using ProjectB.Meta;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    public class AttractModeAndMenuHubTests
    {
        private const string MainMenuPath = "Assets/_Scenes/MainMenu.unity";
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        private sealed class InMemorySaveStorage : ISaveStorage
        {
            private readonly Dictionary<string, string> store = new Dictionary<string, string>();
            public bool HasKey(string key) => store.ContainsKey(key);
            public string GetString(string key) => store.TryGetValue(key, out string v) ? v : null;
            public void SetString(string key, string value) => store[key] = value;
            public void DeleteKey(string key) => store.Remove(key);
            public void Save() { }
        }

        [Test]
        public void RunLaunchContext_ModeHeroAndFadeHooks_WorkCleanly()
        {
            var ctx = new RunLaunchContext();
            Assert.AreEqual(RunLaunchMode.Normal, ctx.Mode);
            Assert.IsFalse(ctx.IsAttract);

            HeroData switchedHero = null;
            System.Action<HeroData> handler = h => switchedHero = h;
            ctx.BindAttractSession(handler);

            HeroData mockHero = Track(ScriptableObject.CreateInstance<HeroData>());
            ctx.SetAttract(mockHero, 12345);
            Assert.IsTrue(ctx.IsAttract);
            Assert.AreSame(mockHero, ctx.ResolveHero(null));
            Assert.AreEqual(12345, ctx.AttractSeed);

            HeroData mockHero2 = Track(ScriptableObject.CreateInstance<HeroData>());
            ctx.NotifyAttractHeroChanged(mockHero2);
            Assert.AreSame(mockHero2, switchedHero);

            bool peakCalled = false;
            ctx.RequestAttractFade(() => peakCalled = true);
            Assert.IsTrue(peakCalled, "Without bound fade host, RequestAttractFade invokes callback directly");

            ctx.UnbindAttractSession(handler);
            ctx.SetNormal();
            Assert.IsFalse(ctx.IsAttract);
            Assert.IsNull(ctx.AttractHeroOverride);
        }

        [Test]
        public void MenuBackgroundState_SlowDevice_StepsDownToCalmFightThenBackdrop_ForTheSessionOnly()
        {
            var bg = new MenuBackgroundState();
            Assert.AreSame(bg, MenuBackgroundState.Current);
            var shown = new List<MenuBackgroundMode>();
            bg.Changed += shown.Add;

            Assert.AreEqual(MenuBackgroundMode.Live, bg.EffectiveMode, "The menu starts with the live fight");
            Assert.IsTrue(bg.CanStepDown);
            bg.ReportLiveTooSlow();
            Assert.IsTrue(bg.IsLiveCalm, "First step: the live fight turns calm");
            Assert.AreEqual(MenuBackgroundMode.Live, bg.EffectiveMode, "A calm fight is still the live background");
            Assert.IsEmpty(shown, "The background does not change for a calm fight");
            Assert.IsTrue(bg.CanStepDown, "The calm fight is checked once more");

            bg.ReportLiveTooSlow();
            Assert.AreEqual(MenuBackgroundMode.Static, bg.EffectiveMode, "Second step: even the calm fight was too slow");
            Assert.IsTrue(bg.IsAutoStatic);
            Assert.IsFalse(bg.CanStepDown);
            CollectionAssert.AreEqual(new[] { MenuBackgroundMode.Static }, shown);
            bg.ReportLiveTooSlow();
            CollectionAssert.AreEqual(new[] { MenuBackgroundMode.Static }, shown, "No step past the backdrop");

            // Nothing is saved: the next session (a new root scope) tries the full fight again.
            var nextSession = new MenuBackgroundState();
            Assert.AreEqual(MenuBackgroundMode.Live, nextSession.EffectiveMode);
            Assert.IsFalse(nextSession.IsLiveCalm, "Next session the full fight is tried again");
            Assert.IsTrue(nextSession.CanStepDown);
            MenuBackgroundState.SetCurrent(null);
        }

        [Test]
        public void MenuSettings_HaveNoMenuBackgroundSwitch()
        {
            Assert.IsNull(typeof(SettingsPopupUI).GetField("menuBackgroundRow",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
                "The Live / Static switch was removed from the settings (author, 09.12.2026)");
            Assert.IsNull(typeof(SaveData).GetField("menuBackgroundMode"), "The background is not a saved setting");

            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                SettingsPopupUI settings = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    settings ??= root.GetComponentInChildren<SettingsPopupUI>(true);
                }
                Assert.IsNotNull(settings, "MainMenu SettingsPopupUI missing");
                foreach (Transform t in settings.GetComponentsInChildren<Transform>(true))
                {
                    Assert.AreNotEqual("MenuBackgroundRow", t.name, "The settings window has no menu background row");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void HubCardChoice_ASeriesOfPresses_SettlesIntoOneChoice_TheLast()
        {
            var cfg = Resources.Load<AttractModeConfig>(AttractModeConfig.RESOURCE_PATH);
            float settle = cfg.selectionSettleSeconds;
            Assert.Greater(settle, 0f, "browsing must not switch the background on every press");
            var mage = ScriptableObject.CreateInstance<HeroData>();
            var ranger = ScriptableObject.CreateInstance<HeroData>();
            try
            {
                var choice = new SettlingChoice<HeroData>();
                Assert.IsFalse(choice.TryTake(0f, settle, out _), "nothing offered");

                choice.Offer(mage, 10f);
                choice.Offer(ranger, 10f + settle * 0.5f);
                Assert.IsFalse(choice.TryTake(10f + settle * 1.2f, settle, out _), "each press starts the wait again");
                Assert.IsTrue(choice.HasPending);
                Assert.IsTrue(choice.TryTake(10f + settle * 1.6f, settle, out HeroData taken));
                Assert.AreSame(ranger, taken, "the last press counts");
                Assert.IsFalse(choice.TryTake(20f, settle, out _), "one change for the series");

                choice.Offer(mage, 30f);
                choice.Clear();
                Assert.IsFalse(choice.TryTake(40f, settle, out _), "a dropped choice changes nothing");
            }
            finally
            {
                Object.DestroyImmediate(mage);
                Object.DestroyImmediate(ranger);
            }
        }

        [Test]
        public void AttractLaunch_CarriesTheHubMap_AndTheRunScheduleFollowsInGameMapsOnly()
        {
            var forest = ScriptableObject.CreateInstance<MapData>();
            var swamp = ScriptableObject.CreateInstance<MapData>();
            var ice = ScriptableObject.CreateInstance<MapData>();
            var swampArena = ScriptableObject.CreateInstance<ArenaConfig>();
            var catalog = ScriptableObject.CreateInstance<MapCatalog>();
            var save = new SaveManager(new InMemorySaveStorage());
            try
            {
                forest.id = "forest";
                forest.inGame = true;
                forest.runSchedule = RunScheduleProvider.LoadDefault();
                swamp.id = "swamp";
                swamp.prerequisite = forest;
                swamp.inGame = true;
                swamp.runSchedule = forest.runSchedule;
                swamp.attractArena = swampArena;
                ice.id = "ice";
                ice.prerequisite = swamp;
                catalog.maps = new[] { forest, swamp, ice };
                var maps = new MapSelectionService(save, catalog);
                var launch = new RunLaunchContext();

                launch.SetAttract(null, 7, forest);
                Assert.IsTrue(launch.IsAttract);
                Assert.AreSame(forest, launch.MapOverride, "the menu fight runs on the hub's map");
                Assert.AreSame(forest, new RunScheduleProvider(launch, maps).Map);

                // A Locked map that is already in-game with its arena shows behind the menu...
                launch.SetAttract(null, 7, swamp);
                Assert.AreSame(swamp, new RunScheduleProvider(launch, maps).Map);
                // ...yet a real run still blocks it until unlocked.
                launch.SetNormal(swamp);
                Assert.AreSame(forest, new RunScheduleProvider(launch, maps).Map);

                // A ComingSoon map never changes the schedule even in attract mode.
                launch.SetAttract(null, 7, ice);
                Assert.AreSame(forest, new RunScheduleProvider(launch, maps).Map);

                launch.SetAttract();
                Assert.IsNull(launch.MapOverride);
                Assert.AreSame(forest, new RunScheduleProvider(launch, maps).Map);
            }
            finally
            {
                save.Dispose();
                Object.DestroyImmediate(catalog);
                Object.DestroyImmediate(swampArena);
                Object.DestroyImmediate(ice);
                Object.DestroyImmediate(swamp);
                Object.DestroyImmediate(forest);
            }
        }

        [Test]
        public void AttractCalmPace_LowersPopulation_AndGameSpeedSurvivesStateChanges()
        {
            var cfg = Resources.Load<AttractModeConfig>(AttractModeConfig.RESOURCE_PATH);
            var ctx = new RunLaunchContext();
            ctx.SetAttract(null, 1);
            var director = new SpawnDirector(null, null, null, null, null, ctx, cfg);
            float full = director.EvaluateTargetAliveForState(1f);
            director.AttractPopulationScale = cfg.calmPopulationScale;
            float calm = director.EvaluateTargetAliveForState(1f);
            Assert.AreEqual(full * cfg.calmPopulationScale, calm, 0.01f, "The calm fight keeps fewer enemies alive");

            // Attract has no HitStopService: the GameManager itself keeps the slow motion through a state change.
            float timeScaleBefore = Time.timeScale;
            var go = Track(new GameObject("GameManager_CalmPace"));
            var game = go.AddComponent<GameManager>();
            try
            {
                game.SetGameplaySpeed(cfg.calmTimeScale);
                Assert.AreEqual(cfg.calmTimeScale, Time.timeScale, 0.001f);
                Assert.IsTrue(game.PauseGame());
                Assert.AreEqual(0f, Time.timeScale);
                Assert.IsTrue(game.ResumeGame());
                Assert.AreEqual(cfg.calmTimeScale, Time.timeScale, 0.001f, "Resume must not drop the calm slow motion");
            }
            finally
            {
                Time.timeScale = timeScaleBefore;
            }
        }

        [Test]
        public void AttractFrameGuard_SkipsWarmupAndSpikes_GivesOneVerdict()
        {
            var guard = new AttractFrameGuard();

            // 30 fps after the warm-up passes a 40 ms threshold; the first frames and a load hitch do not count.
            guard.Begin(warmupSeconds: 2f, windowSeconds: 3f, thresholdMs: 40f);
            for (int i = 0; i < 10; i++) Assert.AreEqual(AttractFrameVerdict.Pending, guard.Observe(0.2f), "Warm-up of slow first frames");
            Assert.AreEqual(AttractFrameVerdict.Pending, guard.Observe(1.2f), "A 1.2 s hitch is skipped");
            AttractFrameVerdict verdict = AttractFrameVerdict.Pending;
            for (int i = 0; i < 400 && verdict == AttractFrameVerdict.Pending; i++) verdict = guard.Observe(1f / 30f);
            Assert.AreEqual(AttractFrameVerdict.FastEnough, verdict);
            Assert.AreEqual(1000f / 30f, guard.AverageMs, 0.5f);
            Assert.AreEqual(AttractFrameVerdict.FastEnough, guard.Observe(0.2f), "One verdict per fight: later slow frames do not change it");

            // 20 fps is too slow.
            guard.Begin(warmupSeconds: 0.5f, windowSeconds: 3f, thresholdMs: 40f);
            verdict = AttractFrameVerdict.Pending;
            for (int i = 0; i < 400 && verdict == AttractFrameVerdict.Pending; i++) verdict = guard.Observe(0.05f);
            Assert.AreEqual(AttractFrameVerdict.TooSlow, verdict);
        }

        [Test]
        public void AttractModeConfig_SlowDeviceSteps_KeepTheFightLiveUnlessItIsUnplayable()
        {
            var cfg = Resources.Load<AttractModeConfig>(AttractModeConfig.RESOURCE_PATH);
            Assert.IsNotNull(cfg);
            // A slow device first gets a calm live fight; the still backdrop is only for a calm fight below 15 fps.
            Assert.GreaterOrEqual(cfg.perfCalmAvgFrameMs, 33.4f, "A device holding 30 fps keeps the full fight");
            Assert.GreaterOrEqual(cfg.perfStaticAvgFrameMs, 66f, "The backdrop only below 15 fps of the calm fight");
            Assert.Less(cfg.calmTimeScale, 1f, "The calm fight plays in slow motion");
            Assert.Less(cfg.calmPopulationScale, 1f, "The calm fight keeps fewer enemies alive");
            Assert.GreaterOrEqual(cfg.perfWarmupSeconds, 1.5f, "Warm-up must cover the first shader compiles of the fight");
            Assert.IsNotNull(cfg.staticFallbackSprite);
            Assert.LessOrEqual(cfg.staticBackdropPan, (cfg.staticBackdropZoomMin - 1f) * 0.5f + 1e-4f,
                "The drift must stay inside the zoom margin, or the backdrop edge shows");
            Assert.Greater(cfg.staticBackdropDim, 0f, "Without a tint the backdrop reads as a frozen fight");
        }

        [Test]
        public void MainMenuScene_StaticBackdrop_HasDriftViewOnItsOwnCanvas_BehindTheHub()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                MenuAttractHost host = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    host ??= root.GetComponentInChildren<MenuAttractHost>(true);
                }
                Assert.IsNotNull(host, "MenuAttractHost missing");
                var image = new SerializedObject(host).FindProperty("staticBackdropImage").objectReferenceValue as Image;
                Assert.IsNotNull(image, "MenuAttractHost.staticBackdropImage");
                Assert.IsNotNull(image.GetComponent<MenuStaticBackdropView>(), "Backdrop tint and drift");
                Assert.IsNotNull(image.GetComponent<AspectRatioFitter>(), "Envelope fit");
                Canvas nested = image.GetComponent<Canvas>();
                Assert.IsNotNull(nested, "The drifting backdrop needs its own canvas, or it rebatches the hub every frame");
                Assert.IsFalse(nested.overrideSorting, "Nested canvas keeps hierarchy order: behind the hub");
                Assert.AreEqual(0, image.transform.GetSiblingIndex(), "Backdrop is the first child of the menu canvas");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void MenuFtueFlow_NeverPointsToHiddenHubButtonsOverOverlays()
        {
            using var save = new SaveManager(new InMemorySaveStorage());
            save.RecordRunResult(new RunResult { coinsEarned = 5 });
            save.AddCoins(500, saveImmediately: false);
            save.AddBossShards(1, saveImmediately: false);

            // While a star is buyable and the player is inside the Abilities overlay -> return to hub first.
            Assert.AreEqual(MenuFtueStep.OpenPlayTab, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_ABILITIES, canAffordStar: true));
            Assert.AreEqual(MenuFtueStep.BuyStar, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_CONSTELLATIONS, canAffordStar: true));
            Assert.AreEqual(MenuFtueStep.OpenConstellation, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_PLAY, canAffordStar: true));

            // After the flow is completed there are no reminders anywhere.
            save.MarkFtueMenuFlowCompleted(saveImmediately: false);
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_PLAY, false));
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_ABILITIES, false));
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_ACHIEVEMENTS, false));
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_CONSTELLATIONS, false));
        }

        private static float ComputeScaleFactor(LayoutMode mode, float w, float h, LayoutConfig cfg)
        {
            Vector2 refRes = cfg.GetReferenceResolution(mode);
            float match = AdaptiveLayoutMath.GetMatchWidthOrHeight(mode, w, h, refRes);
            return Mathf.Pow(w / refRes.x, 1f - match) * Mathf.Pow(h / refRes.y, match);
        }

        [Test]
        public void MainMenuScene_MeetsMinPixelSizes_At800x450And907x510_AndNoOverlap()
        {
            LayoutConfig layoutCfg = Resources.Load<LayoutConfig>(LayoutConfig.RESOURCE_PATH) ?? LayoutConfig.CreateRuntimeDefault();
            float scale800 = ComputeScaleFactor(LayoutMode.Landscape, 800f, 450f, layoutCfg);
            float scale907 = ComputeScaleFactor(LayoutMode.Landscape, 907f, 510f, layoutCfg);

            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                MainMenuUI menu = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    menu ??= root.GetComponentInChildren<MainMenuUI>(true);
                }
                Assert.IsNotNull(menu, "MainMenuUI missing");
                Transform safe = menu.transform.Find("SafeAreaRoot");
                Transform hub = safe.Find("HubRoot");
                Assert.IsNotNull(hub, "SafeAreaRoot/HubRoot");

                // Apply Landscape layout for 1920x1080 canvas evaluation.
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (mb is ILayoutModeConsumer c) c.ApplyLayoutMode(LayoutMode.Landscape);
                    }
                }

                var canvasRt = (RectTransform)menu.transform;
                canvasRt.sizeDelta = new Vector2(1920f, 1080f);
                LayoutRebuilder.ForceRebuildLayoutImmediate(canvasRt);

                // Check all active Hub TMP_Text sizes against 14px primary / 12px caption floors at 800x450 & 907x510.
                foreach (TMP_Text tmp in hub.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (tmp == null) continue;
                    string path = GetRelPath(hub, tmp.transform);
                    bool isCaptionOrBadge = path.Contains("CanBuyPill") || path.Contains("Badge") || path.Contains("GoalCard");
                    float minCanvasSize = isCaptionOrBadge ? 30f : 34f;
                    Assert.GreaterOrEqual(tmp.fontSize, minCanvasSize,
                        $"Hub text '{path}' fontSize={tmp.fontSize} below minimum {minCanvasSize} ({tmp.fontSize * scale800:F1}px @800x450)");
                    float px800 = tmp.fontSize * scale800;
                    float px907 = tmp.fontSize * scale907;
                    float floorPx = isCaptionOrBadge ? 12.0f : 14.0f;
                    Assert.GreaterOrEqual(px800, floorPx, $"Hub text '{path}' rendered {px800:F2}px < {floorPx}px @800x450");
                    Assert.GreaterOrEqual(px907, floorPx, $"Hub text '{path}' rendered {px907:F2}px < {floorPx}px @907x510");
                }

                // Check all interactive Hub buttons shortest side >= 40 px @ 800x450.
                foreach (Button btn in hub.GetComponentsInChildren<Button>(true))
                {
                    if (btn == null || btn.name == "GoalCard") continue; // GoalCard spans bottom of HeroCard cleanly
                    var rt = (RectTransform)btn.transform;
                    Vector2 size = rt.rect.size;
                    if (size.x <= 0.1f || size.y <= 0.1f)
                    {
                        if (rt.TryGetComponent<LayoutElement>(out var le) && le.preferredWidth > 0f && le.preferredHeight > 0f)
                            size = new Vector2(le.preferredWidth, le.preferredHeight);
                        else
                            size = rt.sizeDelta;
                    }
                    float shortest = Mathf.Min(Mathf.Abs(size.x), Mathf.Abs(size.y));
                    Assert.GreaterOrEqual(shortest * scale800, 39.8f,
                        $"Button '{btn.name}' shortest side={shortest} ({shortest * scale800:F1}px @800x450 < 40px)");
                }

                // Verify top-level Hub widgets do not overlap each other in Landscape and Portrait.
                string[] hubBlocks = { "LogoBlock", "PlayButton", "ConstellationButton", "IconRow", "RetentionRow", "CurrencyPill", "HeroCard" };
                foreach (LayoutMode mode in new[] { LayoutMode.Landscape, LayoutMode.Portrait })
                {
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                        {
                            if (mb is ILayoutModeConsumer c) c.ApplyLayoutMode(mode);
                        }
                    }
                    canvasRt.sizeDelta = mode == LayoutMode.Landscape ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(canvasRt);

                    var rects = new List<(string name, Rect rect)>();
                    foreach (string name in hubBlocks)
                    {
                        var rt = (RectTransform)hub.Find(name);
                        Assert.IsNotNull(rt, $"Missing Hub block {name}");
                        rects.Add((name, GetCanvasSpaceRect(canvasRt, rt)));
                    }

                    for (int i = 0; i < rects.Count; i++)
                    for (int j = i + 1; j < rects.Count; j++)
                    {
                        Assert.IsFalse(rects[i].rect.Overlaps(rects[j].rect),
                            $"{mode}: Hub blocks '{rects[i].name}' {rects[i].rect} and '{rects[j].name}' {rects[j].rect} overlap!");
                    }
                }

                // Item prefabs meet the pixel floor.
                foreach (string prefabPath in new[]
                {
                    "Assets/_Prefabs/UI/AbilityCollectionItem.prefab",
                    "Assets/_Prefabs/UI/AchievementItem.prefab"
                })
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    Assert.IsNotNull(prefab, prefabPath);
                    foreach (TMP_Text tmp in prefab.GetComponentsInChildren<TMP_Text>(true))
                    {
                        float floor = tmp.fontSize >= 34f ? 14.0f : 12.0f;
                        Assert.GreaterOrEqual(tmp.fontSize * scale800, floor,
                            $"{Path.GetFileName(prefabPath)} text '{tmp.name}'={tmp.fontSize} -> {tmp.fontSize * scale800:F1}px @800x450");
                    }
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Rect GetCanvasSpaceRect(RectTransform canvasRt, RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Vector2 min = canvasRt.InverseTransformPoint(corners[0]);
            Vector2 max = canvasRt.InverseTransformPoint(corners[2]);
            return new Rect(min.x, min.y, max.x - min.x, max.y - min.y);
        }

        private static string GetRelPath(Transform root, Transform leaf)
        {
            var stack = new Stack<string>();
            Transform cur = leaf;
            while (cur != null && cur != root)
            {
                stack.Push(cur.name);
                cur = cur.parent;
            }
            return string.Join("/", stack);
        }
    }
}
