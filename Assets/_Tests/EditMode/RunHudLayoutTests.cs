using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.U2D;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.EditorScripts.UiKit;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// System layout, overlap (bugs 17 &amp; 18), bookmark sprite and Zero-GC checks for the 22.9 Run HUD.
    /// </summary>
    public class RunHudLayoutTests
    {
        private const string GameplayPath = "Assets/_Scenes/Gameplay.unity";
        private readonly List<Object> created = new List<Object>();

        private static readonly (LayoutMode mode, Vector2 screen, Vector2 canvasSize)[] TargetSizes =
        {
            (LayoutMode.Landscape, new Vector2(800f, 450f), new Vector2(1920f, 1080f)),
            (LayoutMode.Landscape, new Vector2(907f, 510f), new Vector2(1920f, 1080f)),
            (LayoutMode.Portrait, new Vector2(1080f, 1920f), new Vector2(1080f, 1920f)),
            (LayoutMode.Portrait, new Vector2(1080f, 2340f), new Vector2(1080f, 2340f)),
            (LayoutMode.Portrait, new Vector2(1080f, 2520f), new Vector2(1080f, 2520f))
        };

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

        private GameObject InstantiateGameplayCanvas(Vector2 canvasSize, LayoutMode mode)
        {
            Scene loaded = SceneManager.GetSceneByPath(GameplayPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive) : loaded;
            GameObject sourceCanvas = null;
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.GetComponent<Canvas>() != null && root.transform.Find("SafeAreaHUD") != null)
                    {
                        sourceCanvas = root;
                        break;
                    }
                }
                Assert.IsNotNull(sourceCanvas, "Gameplay.unity must have root HUD Canvas");

                GameObject copy = Track(Object.Instantiate(sourceCanvas));
                if (copy.TryGetComponent(out AdaptiveCanvasScaler adaptiveScaler)) Object.DestroyImmediate(adaptiveScaler);
                if (copy.TryGetComponent(out CanvasScaler scaler)) Object.DestroyImmediate(scaler);

                var canvas = copy.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var rt = (RectTransform)copy.transform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.localScale = Vector3.one;
                rt.sizeDelta = canvasSize;

                ApplyModeToCanvas(copy, canvasSize, mode);
                return copy;
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void ApplyModeToCanvas(GameObject canvasRoot, Vector2 canvasSize, LayoutMode mode)
        {
            var rootRt = (RectTransform)canvasRoot.transform;
            rootRt.sizeDelta = canvasSize;

            foreach (string areaName in new[] { "SafeAreaHUD", "SafeAreaOverlay" })
            {
                Transform area = canvasRoot.transform.Find(areaName);
                if (area is RectTransform areaRt)
                {
                    areaRt.anchorMin = Vector2.zero;
                    areaRt.anchorMax = Vector2.one;
                    areaRt.offsetMin = Vector2.zero;
                    areaRt.offsetMax = Vector2.zero;
                }
            }

            foreach (MonoBehaviour mb in canvasRoot.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb is ILayoutModeConsumer consumer) consumer.ApplyLayoutMode(mode);
            }

            Transform hud = canvasRoot.transform.Find("SafeAreaHUD");
            Transform counters = hud.Find("Counters");
            if (counters != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)counters);
            }
            Canvas.ForceUpdateCanvases();
            if (hud.TryGetComponent(out HudTopStack stack))
            {
                stack.Relayout(snap: true);
            }
            Canvas.ForceUpdateCanvases();
        }

        private static Rect LocalRectInHud(RectTransform hud, Transform target)
        {
            var corners = new Vector3[4];
            ((RectTransform)target).GetWorldCorners(corners);
            Vector3 min = hud.InverseTransformPoint(corners[0]);
            Vector3 max = hud.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void AssertNoOverlap(Rect a, Rect b, string nameA, string nameB, string context, float tolerance = 0.5f)
        {
            float overlapX = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float overlapY = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            bool overlaps = overlapX > tolerance && overlapY > tolerance;
            Assert.IsFalse(overlaps, $"{context}: {nameA} {a} overlaps {nameB} {b} (dx={overlapX:0.##}, dy={overlapY:0.##})");
        }

        [Test]
        public void TopHud_MatchesSketchLayout_AndNeverOverlaps_AcrossAllResolutions()
        {
            UiTheme theme = UiTheme.Current;
            foreach (var (mode, screen, canvasSize) in TargetSizes)
            {
                GameObject canvas = InstantiateGameplayCanvas(canvasSize, mode);
                var hud = (RectTransform)canvas.transform.Find("SafeAreaHUD");
                string ctx = $"{mode} {screen.x:0}x{screen.y:0}";

                // Populate counters and level ribbon to test realistic widths.
                Transform coinVal = hud.Find("Counters/CoinHud/Value");
                Transform killVal = hud.Find("Counters/KillsHud/Value");
                if (coinVal != null && coinVal.TryGetComponent(out TMP_Text coinTmp)) coinTmp.text = "999 999";
                if (killVal != null && killVal.TryGetComponent(out TMP_Text killTmp)) killTmp.text = "22 194";
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)hud.Find("Counters"));

                Transform xpBar = hud.Find("XpBar");
                Transform levelTag = xpBar.Find("LevelTag");
                Transform levelTxt = levelTag.Find("Text");
                if (levelTxt.TryGetComponent(out TMP_Text lvlTmp)) lvlTmp.text = "99";

                Transform pause = hud.Find("PauseButton");
                Transform timerHud = hud.Find("RunTimerHud");
                Transform timerText = timerHud.Find("TimerText");
                Transform bossTrack = timerHud.Find("BossTrack");
                Transform bossContent = bossTrack.Find("Content");
                Transform counters = hud.Find("Counters");
                Transform bossBar = hud.Find("BossHealthBar");
                Transform bossPanel = bossBar.Find("BarPanel");
                Transform comboHud = hud.Find("ComboHud");
                Transform comboContent = comboHud.Find("Content");
                Transform abilityHud = hud.Find("AbilityHud");

                // Horde phase: BossTrack visible, BossHealthBar hidden.
                bossContent.gameObject.SetActive(true);
                bossPanel.gameObject.SetActive(false);
                comboContent.gameObject.SetActive(true);
                hud.GetComponent<HudTopStack>().Relayout(snap: true);
                Canvas.ForceUpdateCanvases();

                Rect hudBounds = hud.rect;
                Rect xpRect = LocalRectInHud(hud, xpBar);
                Rect tagRect = LocalRectInHud(hud, levelTag);
                Rect pauseRect = LocalRectInHud(hud, pause);
                Rect timerRect = LocalRectInHud(hud, timerText);
                Rect trackRect = LocalRectInHud(hud, bossTrack);
                Rect countersRect = LocalRectInHud(hud, counters);
                Rect comboRect = LocalRectInHud(hud, comboHud);

                // Full-width thin XP bar at the very top.
                Assert.AreEqual(hudBounds.xMin, xpRect.xMin, 0.5f, $"{ctx}: XP bar starts at left edge");
                Assert.AreEqual(hudBounds.xMax, xpRect.xMax, 0.5f, $"{ctx}: XP bar ends at right edge");
                Assert.AreEqual(hudBounds.yMax, xpRect.yMax, 0.5f, $"{ctx}: XP bar sits at top edge");
                Assert.That(xpRect.height, Is.InRange(12f, 16f), $"{ctx}: XP bar is thin");

                // Level bookmark ribbon sits flush at the top edge over the XP bar right of Pause, number-only flat dark text >= minTextSize.
                Assert.AreSame(theme.levelRibbonSprite, levelTag.GetComponent<Image>().sprite, $"{ctx}: LevelTag sprite");
                Assert.AreEqual(hudBounds.yMax, tagRect.yMax, 0.5f, $"{ctx}: LevelTag sits flush with top edge");
                Assert.AreEqual(xpBar.childCount - 1, levelTag.GetSiblingIndex(), $"{ctx}: LevelTag renders above XP bar");
                Assert.LessOrEqual(tagRect.width, 80f, $"{ctx}: LevelTag is compact for number-only display");
                Assert.Greater(tagRect.xMin, pauseRect.xMax, $"{ctx}: LevelTag is right of PauseButton");
                float lvlSmallest = lvlTmp.enableAutoSizing ? lvlTmp.fontSizeMin : lvlTmp.fontSize;
                Assert.GreaterOrEqual(lvlSmallest, theme.minTextSize - 0.01f, $"{ctx}: ribbon text meets minTextSize");
                Assert.AreSame(theme.heavyFlatMaterial, lvlTmp.fontSharedMaterial, $"{ctx}: ribbon text uses flat material");

                // Timer centered under XP bar; BossTrack centered below Timer and wider than Timer.
                Assert.AreEqual(hudBounds.center.x, timerRect.center.x, 1f, $"{ctx}: TimerText centered");
                Assert.LessOrEqual(timerRect.yMax, xpRect.yMin, $"{ctx}: TimerText below XP bar");
                Assert.AreEqual(hudBounds.center.x, trackRect.center.x, 1f, $"{ctx}: BossTrack centered");
                Assert.LessOrEqual(trackRect.yMax, timerRect.yMin + 2f, $"{ctx}: BossTrack below TimerText");
                Assert.GreaterOrEqual(trackRect.width, timerRect.width * 1.5f, $"{ctx}: BossTrack wider than timer");
                Assert.LessOrEqual(countersRect.yMax, xpRect.yMin, $"{ctx}: Counters below XP bar");

                Rect[] hordeTopRects = { xpRect, pauseRect, tagRect, timerRect, trackRect, countersRect };
                string[] hordeNames = { "XpBar", "PauseButton", "LevelTag", "TimerText", "BossTrack", "Counters" };
                for (int i = 0; i < hordeTopRects.Length; i++)
                for (int j = i + 1; j < hordeTopRects.Length; j++)
                {
                    // LevelTag sits flush at the top edge intentionally overlapping the XP bar.
                    if (hordeNames[i] == "XpBar" && hordeNames[j] == "LevelTag") continue;
                    AssertNoOverlap(hordeTopRects[i], hordeTopRects[j], hordeNames[i], hordeNames[j], ctx + " [Horde]");
                }
                AssertNoOverlap(countersRect, comboRect, "Counters", "ComboHud", ctx + " [Horde]");

                if (mode == LayoutMode.Landscape)
                {
                    Rect abilityRect = LocalRectInHud(hud, abilityHud);
                    Assert.Less(abilityRect.yMax, pauseRect.yMin, $"{ctx}: Landscape AbilityHud sits below PauseButton");
                    AssertNoOverlap(abilityRect, tagRect, "AbilityHud", "LevelTag", ctx + " [Landscape]");
                }

                // Boss fight: BossTrack hides, BossHealthBar sits under TimerText without overlapping Pause, Ribbon, Counters, Combo.
                bossContent.gameObject.SetActive(false);
                bossPanel.gameObject.SetActive(true);
                hud.GetComponent<HudTopStack>().Relayout(snap: true);
                Canvas.ForceUpdateCanvases();

                Rect bossRect = LocalRectInHud(hud, bossBar);
                comboRect = LocalRectInHud(hud, comboHud);
                Assert.LessOrEqual(bossRect.yMax, timerRect.yMin + 0.5f, $"{ctx}: BossHealthBar sits below TimerText");
                AssertNoOverlap(bossRect, tagRect, "BossHealthBar", "LevelTag", ctx + " [Boss]");
                AssertNoOverlap(bossRect, pauseRect, "BossHealthBar", "PauseButton", ctx + " [Boss]");
                AssertNoOverlap(bossRect, countersRect, "BossHealthBar", "Counters", ctx + " [Boss]");
                AssertNoOverlap(bossRect, comboRect, "BossHealthBar", "ComboHud", ctx + " [Boss]");
            }
        }

        [Test]
        public void Bug17_PortraitStackBanners_NeverOverlapComboHud_AcrossPortraitSizes()
        {
            foreach (var (mode, screen, canvasSize) in TargetSizes)
            {
                if (mode != LayoutMode.Portrait) continue;

                GameObject canvas = InstantiateGameplayCanvas(canvasSize, LayoutMode.Portrait);
                var hud = (RectTransform)canvas.transform.Find("SafeAreaHUD");
                var overlay = (RectTransform)canvas.transform.Find("SafeAreaOverlay");
                var stack = hud.GetComponent<HudTopStack>();
                string ctx = $"Portrait {screen.x:0}x{screen.y:0}";

                Transform combo = hud.Find("ComboHud");
                Transform comboContent = combo.Find("Content");
                Transform banner = hud.Find("WaveEventBanner");
                Transform bannerContent = banner.Find("Content");
                Transform boss = hud.Find("BossHealthBar");
                Transform bossPanel = boss.Find("BarPanel");
                Transform ach = overlay.Find("AchievementPopup");
                Transform achPanel = ach != null ? ach.Find("PopupPanel") : null;

                MethodInfo createInStack = typeof(ReactionToastUI).GetMethod(
                    "Create",
                    BindingFlags.Static | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(HudTopStack) },
                    null);
                Assert.IsNotNull(createInStack, "ReactionToastUI.Create(HudTopStack) missing");
                ReactionToastUI toast = (ReactionToastUI)createInStack.Invoke(null, new object[] { stack });
                toast.Enqueue(ReactionId.ThermalShock);

                comboContent.gameObject.SetActive(true);
                bannerContent.gameObject.SetActive(true);
                if (achPanel != null) achPanel.gameObject.SetActive(true);

                foreach (bool bossActive in new[] { false, true })
                {
                    bossPanel.gameObject.SetActive(bossActive);
                    stack.Relayout(snap: true);
                    Canvas.ForceUpdateCanvases();

                    Rect comboRect = LocalRectInHud(hud, combo);
                    Rect toastRect = LocalRectInHud(hud, toast.transform);
                    Rect bannerRect = LocalRectInHud(hud, banner);
                    string stateCtx = $"{ctx} boss={bossActive}";

                    AssertNoOverlap(comboRect, toastRect, "ComboHud", "ReactionToast", stateCtx);
                    AssertNoOverlap(comboRect, bannerRect, "ComboHud", "WaveEventBanner", stateCtx);
                    AssertNoOverlap(bannerRect, toastRect, "WaveEventBanner", "ReactionToast", stateCtx);
                    if (achPanel != null)
                    {
                        Rect achRect = LocalRectInHud(hud, ach);
                        AssertNoOverlap(comboRect, achRect, "ComboHud", "AchievementPopup", stateCtx);
                        AssertNoOverlap(achRect, toastRect, "AchievementPopup", "ReactionToast", stateCtx);
                    }
                    if (bossActive)
                    {
                        Rect bossRect = LocalRectInHud(hud, boss);
                        AssertNoOverlap(bossRect, comboRect, "BossHealthBar", "ComboHud", stateCtx);
                        AssertNoOverlap(bossRect, toastRect, "BossHealthBar", "ReactionToast", stateCtx);
                    }
                }
            }
        }

        [Test]
        public void Bug18_CompassTopArrow_StaysStrictlyBelowTopHud_InNormalAndBossFight_AcrossAllSizes()
        {
            var camCfg = Resources.Load<CameraConfig>(CameraConfig.RESOURCE_PATH);
            Assert.IsNotNull(camCfg, "Resources/CameraConfig.asset expected");
            var layoutConfig = Track(LayoutConfig.CreateRuntimeDefault());
            var layoutService = new LayoutModeService(layoutConfig);

            var camGo = Track(new GameObject("TestCompassCam", typeof(Camera), typeof(CameraController)));
            var cam = camGo.GetComponent<Camera>();
            var camCtrl = camGo.GetComponent<CameraController>();
            camCtrl.offset = new Vector3(0f, 20f, -12f);
            camGo.transform.position = camCtrl.offset;
            camGo.transform.rotation = Quaternion.LookRotation(-camCtrl.offset);

            foreach (var (mode, screen, canvasSize) in TargetSizes)
            {
                layoutService.UpdateMetrics((int)screen.x, (int)screen.y, new Rect(0f, 0f, screen.x, screen.y));
                cam.aspect = screen.x / screen.y;
                camCtrl.BindServices(layoutService, camCfg);
                camCtrl.RefreshForAspect(cam.aspect, force: true);

                GameObject canvas = InstantiateGameplayCanvas(canvasSize, mode);
                var hud = (RectTransform)canvas.transform.Find("SafeAreaHUD");
                var compass = hud.Find("SecretCompassIndicator").GetComponent<SecretCompassIndicatorUI>();
                compass.BindLayout(layoutService, camCfg);

                Transform xpBar = hud.Find("XpBar");
                Transform pause = hud.Find("PauseButton");
                Transform levelTag = xpBar.Find("LevelTag");
                Transform timerText = hud.Find("RunTimerHud/TimerText");
                Transform bossTrack = hud.Find("RunTimerHud/BossTrack");
                Transform bossContent = bossTrack.Find("Content");
                Transform counters = hud.Find("Counters");
                Transform bossBar = hud.Find("BossHealthBar");
                Transform bossPanel = bossBar.Find("BarPanel");

                string ctx = $"{mode} {screen.x:0}x{screen.y:0}";
                float arrowTopExtent = compass.GetTopIndicatorHalfExtent();

                // Horde phase: arrow top must clear BossTrack + top row + XP bar.
                bossContent.gameObject.SetActive(true);
                bossPanel.gameObject.SetActive(false);
                Canvas.ForceUpdateCanvases();
                Assert.IsTrue(compass.EvaluateIndicatorState(Vector3.zero, new Vector3(0f, 0f, 40f), cam, canvasSize, 80f,
                    out Vector2 posHorde, out _, out _), $"{ctx}: north POI expected offscreen");
                float arrowTopInHudHorde = (canvasSize.y * 0.5f + posHorde.y + arrowTopExtent) - canvasSize.y;

                foreach (Transform obstruction in new[] { xpBar, pause, levelTag, timerText, bossTrack, counters })
                {
                    float bottomInHud = LocalRectInHud(hud, obstruction).yMin;
                    Assert.Less(arrowTopInHudHorde, bottomInHud,
                        $"{ctx} [Horde]: compass top ({arrowTopInHudHorde:0.##}) must be strictly below {obstruction.name} ({bottomInHud:0.##})");
                }

                // Boss fight: arrow top must clear BossHealthBar too.
                bossContent.gameObject.SetActive(false);
                bossPanel.gameObject.SetActive(true);
                hud.GetComponent<HudTopStack>().Relayout(snap: true);
                Canvas.ForceUpdateCanvases();
                Assert.IsTrue(compass.EvaluateIndicatorState(Vector3.zero, new Vector3(0f, 0f, 40f), cam, canvasSize, 80f,
                    out Vector2 posBoss, out _, out _));
                float arrowTopInHudBoss = (canvasSize.y * 0.5f + posBoss.y + arrowTopExtent) - canvasSize.y;
                float bossBottom = LocalRectInHud(hud, bossBar).yMin;
                Assert.Less(arrowTopInHudBoss, bossBottom,
                    $"{ctx} [Boss]: compass top ({arrowTopInHudBoss:0.##}) must be strictly below BossHealthBar ({bossBottom:0.##})");
            }
        }

        [Test]
        public void XpBar_Updates_AreZeroGc_AndWriteLevelTextOnlyOnLevelChange()
        {
            LocalizationService prevLoc = LocalizationService.Current;
            var loc = new LocalizationService();
            LocalizationService.SetCurrent(loc);
            SystemLanguage previousLang = loc.CurrentLanguage;
            try
            {
                loc.SetLanguage(SystemLanguage.English, persist: false);

                var canvasGo = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
                var xpGo = Track(new GameObject("XpBar", typeof(RectTransform), typeof(ProgressBarUI), typeof(XpBarUI)));
                xpGo.transform.SetParent(canvasGo.transform, false);

                var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                fill.transform.SetParent(xpGo.transform, false);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;

                var badgeTmp = new GameObject("LevelText", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
                badgeTmp.transform.SetParent(xpGo.transform, false);
                badgeTmp.font = UiTheme.Current.GetFont(UiTextStyle.Button);
                badgeTmp.text = "1";
                badgeTmp.ForceMeshUpdate();

                var progress = xpGo.GetComponent<ProgressBarUI>();
                progress.EditorSetup(fill, null, null, ProgressLabelFormat.None, UiColor.XpFill);

                var xpUi = xpGo.GetComponent<XpBarUI>();
                var so = new SerializedObject(xpUi);
                so.FindProperty("progressBar").objectReferenceValue = progress;
                so.FindProperty("levelBadgeText").objectReferenceValue = badgeTmp;
                so.ApplyModifiedPropertiesWithoutUndo();

                var heroExpGo = Track(new GameObject("HeroExp", typeof(HeroExperience)));
                var heroExp = heroExpGo.GetComponent<HeroExperience>();

                MethodInfo onEnable = typeof(XpBarUI).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(onEnable);

                // Simulate Unity PlayMode lifecycle where Construct runs before OnEnable (language = Russian).
                loc.SetLanguage(SystemLanguage.Russian, persist: false);
                xpGo.SetActive(false);
                xpUi.Construct(heroExp);
                xpGo.SetActive(true);
                onEnable.Invoke(xpUi, null);
                Assert.AreEqual("1", badgeTmp.text);

                // Verify switching language refreshes text immediately, then switch back to EN.
                loc.SetLanguage(SystemLanguage.English, persist: false);
                Assert.AreEqual("1", badgeTmp.text);

                MethodInfo updateXp = typeof(XpBarUI).GetMethod("UpdateXpBar", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo updateLv = typeof(XpBarUI).GetMethod("UpdateLevelText", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(updateXp);
                Assert.IsNotNull(updateLv);

                // Warm up TMP text buffers and cached delegates.
                updateLv.Invoke(xpUi, new object[] { 2 });
                updateXp.Invoke(xpUi, new object[] { 50, 100 });
                Assert.AreEqual("2", badgeTmp.text);

                // Test Zero-GC when XP changes and same level re-fires.
                Action<int, int> xpCall = (Action<int, int>)Delegate.CreateDelegate(typeof(Action<int, int>), xpUi, updateXp);
                Action<int> lvCall = (Action<int>)Delegate.CreateDelegate(typeof(Action<int>), xpUi, updateLv);
                Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");

                GcAllocs.Begin();
                for (int i = 0; i < 500; i++)
                {
                    xpCall(i % 100, 100);
                    lvCall(2);
                }
                int allocs = GcAllocs.End();
                Assert.AreEqual(0, allocs, $"XpBar XP + unchanged-level updates must be Zero-GC (got {allocs})");

                // Changing level reads from CachedUpperLevelLabels (Zero-GC even in Editor).
                GcAllocs.Begin();
                for (int lv = 3; lv <= 50; lv++)
                {
                    lvCall(lv);
                }
                int lvAllocs = GcAllocs.End();
                Assert.AreEqual(0, lvAllocs,
                    $"Level-up label rewrite must be Zero-GC via cached strings (got {lvAllocs})");
                Assert.AreEqual("50", badgeTmp.text);
            }
            finally
            {
                loc.SetLanguage(previousLang, persist: false);
                LocalizationService.SetCurrent(prevLoc);
            }
        }

        [Test]
        public void BookmarkRibbon_Sprite_HasSwallowtailNotch_AndFlatTop()
        {
            UiTheme theme = UiTheme.Current;
            Assert.IsNotNull(theme.levelRibbonSprite, "UiTheme.levelRibbonSprite must be assigned");
            Assert.AreSame(theme.surfaceMaterial, theme.GetSurfaceMaterial(UiSprite.LevelRibbon), "Ribbon shares UiToySurface.mat with XP fill");

            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(UiKitGenerator.ATLAS_PATH);
            Assert.IsNotNull(atlas, "UiKit sprite atlas missing");
            Assert.IsTrue(atlas.CanBindTo(theme.levelRibbonSprite), "kit_level_ribbon must be packed in UiKit.spriteatlasv2");

            byte[] png = File.ReadAllBytes("Assets/_UI/Kit/Frames/kit_level_ribbon.png");
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(tex.LoadImage(png));
                int w = tex.width;
                int h = tex.height;
                Assert.AreEqual(UiKitGenerator.BookmarkRibbonSpec.Width, w);
                Assert.AreEqual(UiKitGenerator.BookmarkRibbonSpec.Height, h);

                // Top row center & sides inside PadX are opaque (flat join to XP bar).
                Assert.Greater(tex.GetPixel(w / 2, h - 1).a, 0.9f, "Ribbon top center must be opaque");
                Assert.Greater(tex.GetPixel(10, h - 1).a, 0.9f, "Ribbon top-left must be opaque");
                Assert.Greater(tex.GetPixel(w - 11, h - 1).a, 0.9f, "Ribbon top-right must be opaque");

                // Bottom-center V-notch cutout is transparent above the tip level while left/right tails stay opaque.
                int tipCheckY = Mathf.RoundToInt(UiKitGenerator.BookmarkRibbonSpec.ShadowSpace + 6f);
                Assert.Less(tex.GetPixel(w / 2, tipCheckY).a, 0.4f, "Center swallowtail notch must be cut out");
                Assert.Greater(tex.GetPixel(10, tipCheckY).a, 0.9f, "Left bookmark tail tip must be opaque");
                Assert.Greater(tex.GetPixel(w - 11, tipCheckY).a, 0.9f, "Right bookmark tail tip must be opaque");
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void RunHudLayoutTool_IsIdempotent()
        {
            Scene loaded = SceneManager.GetSceneByPath(GameplayPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive) : loaded;
            try
            {
                UiRedesignHudTool.ApplyRunHudLayout(scene);
                Transform hud = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == "SafeAreaHUD") { hud = t; break; }
                    if (hud != null) break;
                }
                Assert.IsNotNull(hud);

                string[] paths = { "XpBar", "XpBar/LevelTag", "PauseButton", "RunTimerHud", "RunTimerHud/TimerText", "RunTimerHud/BossTrack", "Counters", "BossHealthBar", "ComboHud" };
                var beforeCounts = new int[paths.Length];
                var beforePresets = new (RectPreset p, RectPreset l)[paths.Length];
                for (int i = 0; i < paths.Length; i++)
                {
                    Transform t = hud.Find(paths[i]);
                    Assert.IsNotNull(t, paths[i]);
                    beforeCounts[i] = t.childCount;
                    var rr = t.GetComponent<ResponsiveRect>();
                    beforePresets[i] = (rr.GetPreset(LayoutMode.Portrait), rr.GetPreset(LayoutMode.Landscape));
                }

                UiRedesignHudTool.ApplyRunHudLayout(scene);
                for (int i = 0; i < paths.Length; i++)
                {
                    Transform t = hud.Find(paths[i]);
                    Assert.AreEqual(beforeCounts[i], t.childCount, $"{paths[i]} childCount changed");
                    var rr = t.GetComponent<ResponsiveRect>();
                    Assert.AreEqual(beforePresets[i].p.anchoredPosition, rr.GetPreset(LayoutMode.Portrait).anchoredPosition, $"{paths[i]} portrait pos");
                    Assert.AreEqual(beforePresets[i].p.sizeDelta, rr.GetPreset(LayoutMode.Portrait).sizeDelta, $"{paths[i]} portrait size");
                    Assert.AreEqual(beforePresets[i].l.anchoredPosition, rr.GetPreset(LayoutMode.Landscape).anchoredPosition, $"{paths[i]} landscape pos");
                    Assert.AreEqual(beforePresets[i].l.sizeDelta, rr.GetPreset(LayoutMode.Landscape).sizeDelta, $"{paths[i]} landscape size");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
