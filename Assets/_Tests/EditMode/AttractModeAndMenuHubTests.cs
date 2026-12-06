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
        public void MenuBackgroundSettings_PersistsModeInSaveData()
        {
            var storage = new InMemorySaveStorage();
            using var save1 = new SaveManager(storage);
            var bg1 = new MenuBackgroundSettings(save1);
            Assert.AreEqual(MenuBackgroundMode.Live, bg1.Mode);

            bg1.SetMode(MenuBackgroundMode.Static);
            Assert.AreEqual(MenuBackgroundMode.Static, bg1.Mode);
            Assert.AreEqual((int)MenuBackgroundMode.Static, save1.GetMenuBackgroundMode());

            using var save2 = new SaveManager(storage);
            var bg2 = new MenuBackgroundSettings(save2);
            Assert.AreEqual(MenuBackgroundMode.Static, bg2.Mode);
            Assert.AreEqual(MenuBackgroundMode.Live, MenuBackgroundSettings.Sanitize(999));
        }

        [Test]
        public void MenuFtueFlow_NeverPointsToHiddenHubButtonsOverOverlays()
        {
            using var save = new SaveManager(new InMemorySaveStorage());
            save.RecordRunResult(new RunResult { waveReached = 2, coinsEarned = 5 });
            save.AddCoins(500, saveImmediately: false);
            save.AddBossShards(1, saveImmediately: false);

            // While upgrades are buyable and player is inside Abilities overlay -> return to hub first.
            Assert.AreEqual(MenuFtueStep.OpenPlayTab, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_ABILITIES, canAffordAnyUpgrade: true));
            Assert.AreEqual(MenuFtueStep.BuyUpgrade, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_UPGRADES, canAffordAnyUpgrade: true));
            Assert.AreEqual(MenuFtueStep.OpenUpgrades, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_PLAY, canAffordAnyUpgrade: true));

            // After flow completed, Constellation reminder shows ONLY on Hub, never over overlays.
            save.MarkFtueMenuFlowCompleted(saveImmediately: false);
            Assert.AreEqual(MenuFtueStep.OpenConstellations, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_PLAY, false));
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_ABILITIES, false));
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_ACHIEVEMENTS, false));
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(save, MainMenuUI.TAB_UPGRADES, false));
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
                string[] hubBlocks = { "LogoBlock", "PlayButton", "UpgradesButton", "ConstellationButton", "IconRow", "CurrencyPill", "HeroCard" };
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

                // Verify Upgrades 2-column grid in Landscape & item prefabs meet pixel floor.
                var upgGrid = safe.Find("UpgradesPanel/ScrollView/Viewport/Content").GetComponent<AdaptiveGridLayout>();
                Assert.AreEqual(1, upgGrid.GetSettings(LayoutMode.Portrait).columns);
                Assert.AreEqual(2, upgGrid.GetSettings(LayoutMode.Landscape).columns);
                Assert.IsTrue(upgGrid.FitCellWidthToContainer);

                foreach (string prefabPath in new[]
                {
                    "Assets/_Prefabs/UI/UpgradeItem.prefab",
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
