using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.Enemies;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Top HUD "notification shade": boss HP first, events/toasts stack below, hidden entries take no space.</summary>
    public class HudTopStackTests
    {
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

        private (RectTransform slot, GameObject content) MakeEntry(Transform parent, string name, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(800f, height);
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(go.transform, false);
            content.SetActive(false);
            return (rt, content);
        }

        [Test]
        public void Stack_PlacesBossFirst_AndEventsTakeBossSlotWhenNoBoss()
        {
            var root = new GameObject("Root", typeof(RectTransform));
            created.Add(root);
            var boss = MakeEntry(root.transform, "Boss", 120f);
            var banner = MakeEntry(root.transform, "Banner", 190f);
            var toast = MakeEntry(root.transform, "Toast", 156f);
            var combo = MakeEntry(root.transform, "Combo", 132f);

            var stack = root.AddComponent<HudTopStack>();
            stack.EditorSetup(new[]
            {
                new HudTopStack.Entry { slot = boss.slot, content = boss.content },
                new HudTopStack.Entry { slot = banner.slot, content = banner.content },
                new HudTopStack.Entry { slot = toast.slot, content = toast.content },
            }, new[] { combo.slot }, -250f, 14f);

            // No boss: the event banner takes the top slot, the toast goes right below it.
            banner.content.SetActive(true);
            toast.content.SetActive(true);
            stack.Relayout(snap: true);
            Assert.AreEqual(-250f, banner.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-250f - 190f - 14f, toast.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-250f, combo.slot.anchoredPosition.y, 0.01f, "Followers sit at the top when there is no boss");

            // Boss appears: always first, everything else shifts down below it.
            boss.content.SetActive(true);
            stack.Relayout(snap: true);
            float belowBoss = -250f - 120f - 14f;
            Assert.AreEqual(-250f, boss.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(belowBoss, banner.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(belowBoss - 190f - 14f, toast.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(belowBoss, combo.slot.anchoredPosition.y, 0.01f, "Combo stays right below the boss bar");

            // Event ends: the toast slides up into the freed slot.
            banner.content.SetActive(false);
            stack.Relayout(snap: true);
            Assert.AreEqual(belowBoss, toast.slot.anchoredPosition.y, 0.01f);
        }

        [Test]
        public void Stack_TreatsFadedOutHudGroupAsHidden()
        {
            var root = new GameObject("Root", typeof(RectTransform));
            created.Add(root);
            var group = root.AddComponent<CanvasGroup>();
            var boss = MakeEntry(root.transform, "Boss", 120f);
            var toast = MakeEntry(root.transform, "Toast", 156f);
            boss.content.SetActive(true);
            toast.content.SetActive(true);

            var stack = root.AddComponent<HudTopStack>();
            stack.EditorSetup(new[]
            {
                new HudTopStack.Entry { slot = boss.slot, content = boss.content, visibilityGroup = group },
                new HudTopStack.Entry { slot = toast.slot, content = toast.content },
            }, null, -250f, 14f);

            group.alpha = 0f; // HUD hidden under Game Over
            stack.Relayout(snap: true);
            Assert.AreEqual(-250f, toast.slot.anchoredPosition.y, 0.01f, "Achievement toast must not leave a gap for a hidden boss bar");
        }

        [Test]
        public void GameplayScene_WiresTopStack_BossFirst()
        {
            Scene loaded = SceneManager.GetSceneByPath("Assets/_Scenes/Gameplay.unity");
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene("Assets/_Scenes/Gameplay.unity", OpenSceneMode.Additive) : loaded;
            try
            {
                HudTopStack stack = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    stack = root.GetComponentInChildren<HudTopStack>(true);
                    if (stack != null) break;
                }
                Assert.IsNotNull(stack, "Gameplay.unity must have a HudTopStack");

                var so = new UnityEditor.SerializedObject(stack);
                var entries = so.FindProperty("entries");
                Assert.GreaterOrEqual(entries.arraySize, 4);
                var first = entries.GetArrayElementAtIndex(0).FindPropertyRelative("slot").objectReferenceValue;
                Assert.IsNotNull(first);
                Assert.AreEqual("BossHealthBar", first.name, "Boss HP always has top priority");
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var e = entries.GetArrayElementAtIndex(i);
                    Assert.IsNotNull(e.FindPropertyRelative("slot").objectReferenceValue);
                    Assert.IsNotNull(e.FindPropertyRelative("content").objectReferenceValue);
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void Stack_Landscape_SplitsBossCenterTop_AndComboEventAchievementRightRail()
        {
            var root = new GameObject("Root", typeof(RectTransform));
            created.Add(root);
            var hudGroup = root.AddComponent<CanvasGroup>();
            var boss = MakeEntry(root.transform, "Boss", 82f);
            var combo = MakeEntry(root.transform, "Combo", 106f);
            var banner = MakeEntry(root.transform, "Banner", 128f);
            var toast = MakeEntry(root.transform, "Toast", 94f);

            var stack = root.AddComponent<HudTopStack>();
            stack.EditorSetup(new[]
            {
                new HudTopStack.Entry { slot = boss.slot, content = boss.content, visibilityGroup = hudGroup, landscapeChannel = HudStackChannel.CenterTop },
                new HudTopStack.Entry { slot = combo.slot, content = combo.content, visibilityGroup = hudGroup, landscapeChannel = HudStackChannel.RightRail, landscapeOnly = true },
                new HudTopStack.Entry { slot = banner.slot, content = banner.content, visibilityGroup = hudGroup, landscapeChannel = HudStackChannel.RightRail },
                new HudTopStack.Entry { slot = toast.slot, content = toast.content, visibilityGroup = null, landscapeChannel = HudStackChannel.RightRail },
            }, new[] { combo.slot }, -266f, 14f);
            stack.EditorSetupLandscape(-86f, -78f, 12f);

            boss.content.SetActive(true);
            combo.content.SetActive(true);
            banner.content.SetActive(true);
            toast.content.SetActive(true);

            // Portrait: Boss at -266, Banner below Boss (-266 - 82 - 14 = -362), Toast below Banner (-362 - 128 - 14 = -504), Combo follows Boss (-362).
            stack.ApplyLayoutMode(LayoutMode.Portrait);
            Assert.AreEqual(-266f, boss.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-362f, banner.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-504f, toast.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-362f, combo.slot.anchoredPosition.y, 0.01f);

            // Landscape: Boss stays alone in CenterTop (-86); Combo (-78), Banner (-196), Toast (-336) stack in RightRail.
            stack.ApplyLayoutMode(LayoutMode.Landscape);
            Assert.AreEqual(-86f, boss.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-78f, combo.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-78f - 106f - 12f, banner.slot.anchoredPosition.y, 0.01f);
            Assert.AreEqual(-78f - 106f - 12f - 128f - 12f, toast.slot.anchoredPosition.y, 0.01f);

            // HUD faded out under modal: Achievement toast slides to top of RightRail (-78).
            hudGroup.alpha = 0f;
            stack.Relayout(snap: true);
            Assert.AreEqual(-78f, toast.slot.anchoredPosition.y, 0.01f);
        }

        [Test]
        public void GameplayScene_LandscapeNotifications_NeverOverlapHeroZone()
        {
            Scene loaded = SceneManager.GetSceneByPath("Assets/_Scenes/Gameplay.unity");
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene("Assets/_Scenes/Gameplay.unity", OpenSceneMode.Additive) : loaded;
            GameObject bossPanel = null;
            GameObject comboContent = null;
            GameObject bannerContent = null;
            GameObject achPanel = null;
            GameObject trackContent = null;
            bool trackWasActive = true;
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (mb is ILayoutModeConsumer c) c.ApplyLayoutMode(LayoutMode.Landscape);
                    }
                }

                Transform canvasTf = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.GetComponent<Canvas>() != null) { canvasTf = root.transform; break; }
                }
                Assert.IsNotNull(canvasTf);

                Transform hud = canvasTf.Find("SafeAreaHUD");
                Transform overlay = canvasTf.Find("SafeAreaOverlay");
                var stack = hud.GetComponent<HudTopStack>();
                var bossBar = (RectTransform)hud.Find("BossHealthBar");
                var combo = (RectTransform)hud.Find("ComboHud");
                var banner = (RectTransform)hud.Find("WaveEventBanner");
                var ach = (RectTransform)overlay.Find("AchievementPopup");

                bossPanel = bossBar.Find("BarPanel").gameObject;
                comboContent = combo.Find("Content").gameObject;
                bannerContent = banner.Find("Content").gameObject;
                achPanel = ach.Find("PopupPanel").gameObject;

                bossPanel.SetActive(true);
                comboContent.SetActive(true);
                bannerContent.SetActive(true);
                achPanel.SetActive(true);
                var achCg = achPanel.GetComponent<CanvasGroup>();
                Assert.IsNotNull(achCg);
                Assert.IsFalse(achCg.blocksRaycasts, "Achievement toast must not block input in Landscape");

                // The map boss's fight: the bar to the boss steps aside.
                trackContent = hud.Find("RunTimerHud/BossTrack/Content").gameObject;
                trackWasActive = trackContent.activeSelf;
                trackContent.SetActive(false);
                stack.Relayout(snap: true);

                // Center-top BossHealthBar stays above Y = -180 (hero is at Y = -540).
                float bossBottom = bossBar.anchoredPosition.y - bossBar.sizeDelta.y;
                Assert.GreaterOrEqual(bossBottom, -180f, $"BossHealthBar bottom ({bossBottom}) must stay well above hero (-540)");

                // A mini-boss in the horde phase: its bar goes under the bar to the boss (author 16.12.2026).
                trackContent.SetActive(true);
                stack.Relayout(snap: true);
                var trackRect = (RectTransform)hud.Find("RunTimerHud/BossTrack");
                float trackBottom = HudTopBounds.MeasureBottomFromTop((RectTransform)hud, trackRect);
                Assert.LessOrEqual(bossBar.anchoredPosition.y, -trackBottom, "the mini-boss bar must not cover the bar to the boss");
                bossBottom = bossBar.anchoredPosition.y - bossBar.sizeDelta.y;
                Assert.GreaterOrEqual(bossBottom, -260f, $"mini-boss bar bottom ({bossBottom}) stays in the top band");

                // Right-rail widgets stay on the right edge (X > 1400 in 1920x1080) and above UltimateButton.
                foreach (var rightSlot in new[] { combo, banner, ach })
                {
                    Assert.GreaterOrEqual(rightSlot.anchorMin.x, 0.99f, $"{rightSlot.name} must anchor to right edge in Landscape");
                    Assert.GreaterOrEqual(rightSlot.anchorMax.x, 0.99f, $"{rightSlot.name} must anchor to right edge in Landscape");
                    float leftX = 1920f + rightSlot.anchoredPosition.x - rightSlot.sizeDelta.x;
                    Assert.Greater(leftX, 1400f, $"{rightSlot.name} left edge ({leftX}) must stay clear of center arena");
                    float bottomY = rightSlot.anchoredPosition.y - rightSlot.sizeDelta.y;
                    Assert.GreaterOrEqual(bottomY, -500f, $"{rightSlot.name} bottom ({bottomY}) must stay well above UltimateButton");
                }
            }
            finally
            {
                if (openedHere)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
                else
                {
                    if (bossPanel != null) bossPanel.SetActive(false);
                    if (comboContent != null) comboContent.SetActive(false);
                    if (bannerContent != null) bannerContent.SetActive(false);
                    if (achPanel != null) achPanel.SetActive(false);
                    if (trackContent != null) trackContent.SetActive(trackWasActive);
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                        {
                            if (mb is ILayoutModeConsumer c) c.ApplyLayoutMode(LayoutMode.Portrait);
                        }
                    }
                }
            }
        }

        [Test]
        public void Stack_BossBar_GoesUnderTheBarToTheBoss_WhileItShows()
        {
            var root = new GameObject("Hud", typeof(RectTransform));
            created.Add(root);
            var hud = (RectTransform)root.transform;
            hud.sizeDelta = new Vector2(1080f, 1920f);

            var timer = MakeEntry(root.transform, "Timer", 70f);
            timer.slot.anchoredPosition = new Vector2(0f, -18f);
            var track = MakeEntry(root.transform, "Track", 52f);
            track.slot.anchoredPosition = new Vector2(0f, -88f);
            var boss = MakeEntry(root.transform, "Boss", 94f);

            var stack = root.AddComponent<HudTopStack>();
            stack.EditorSetup(new[] { new HudTopStack.Entry { slot = boss.slot, content = boss.content } }, null, -250f, 14f);
            stack.EditorSetupTopBand(new[] { timer.slot }, timer.slot, track.slot, track.content, null);
            boss.content.SetActive(true);

            // The map boss's fight: no track, the bar sits right under the timer (bottom at 88).
            stack.ApplyLayoutMode(LayoutMode.Portrait);
            Assert.Greater(boss.slot.anchoredPosition.y, -100f);
            stack.ApplyLayoutMode(LayoutMode.Landscape);
            Assert.Greater(boss.slot.anchoredPosition.y, -100f);

            // A mini-boss in the horde phase: the track shows (bottom at 140), the bar goes below it.
            track.content.SetActive(true);
            stack.ApplyLayoutMode(LayoutMode.Portrait);
            Assert.LessOrEqual(boss.slot.anchoredPosition.y, -140f);
            stack.ApplyLayoutMode(LayoutMode.Landscape);
            Assert.LessOrEqual(boss.slot.anchoredPosition.y, -140f);
        }

        [Test]
        public void RunEventBannerUI_CollapsesToCompactChip_InPortraitAndLandscape_ZeroGc()
        {
            var bus = new GameEventBus();
            var bannerGo = new GameObject("WaveEventBanner", typeof(RectTransform));
            created.Add(bannerGo);
            var bannerRt = (RectTransform)bannerGo.transform;
            bannerRt.sizeDelta = new Vector2(820f, 176f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(Image), typeof(Outline));
            contentGo.transform.SetParent(bannerGo.transform, false);
            var titleGo = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(contentGo.transform, false);
            var subGo = new GameObject("SubtitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
            subGo.transform.SetParent(contentGo.transform, false);
            var statusGo = new GameObject("StatusText", typeof(RectTransform), typeof(TextMeshProUGUI));
            statusGo.transform.SetParent(contentGo.transform, false);
            var barBgGo = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBgGo.transform.SetParent(contentGo.transform, false);
            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBgGo.transform, false);

            var banner = bannerGo.AddComponent<RunEventBannerUI>();
            var so = new UnityEditor.SerializedObject(banner);
            so.FindProperty("bannerRoot").objectReferenceValue = contentGo;
            so.FindProperty("backgroundImage").objectReferenceValue = contentGo.GetComponent<Image>();
            so.FindProperty("borderOutline").objectReferenceValue = contentGo.GetComponent<Outline>();
            so.FindProperty("titleText").objectReferenceValue = titleGo.GetComponent<TextMeshProUGUI>();
            so.FindProperty("subtitleText").objectReferenceValue = subGo.GetComponent<TextMeshProUGUI>();
            so.FindProperty("statusText").objectReferenceValue = statusGo.GetComponent<TextMeshProUGUI>();
            so.FindProperty("progressFillImage").objectReferenceValue = fillGo.GetComponent<Image>();
            so.FindProperty("progressBarRoot").objectReferenceValue = barBgGo.GetComponent<RectTransform>();
            so.ApplyModifiedPropertiesWithoutUndo();

            banner.Construct(null, bus);
            banner.ApplyLayoutMode(LayoutMode.Portrait);

            bus.Publish(new RunEventStartedEvent(RunEventType.BloodMoon, "BLOOD MOON!", "x2 XP & COINS", 25f));
            Assert.IsFalse(banner.IsCompact);
            Assert.IsTrue(subGo.activeSelf);
            Assert.AreEqual(176f, bannerRt.sizeDelta.y, 0.01f);

            banner.TickBanner(2.1f, 0.016f);
            banner.TickBanner(0.016f, 0.5f);
            Assert.IsTrue(banner.IsCompact);
            Assert.IsFalse(subGo.activeSelf, "Subtitle hides in compact chip");
            Assert.AreEqual(72f, bannerRt.sizeDelta.y, 0.01f, "Portrait collapses to 72 px height");

            banner.ApplyLayoutMode(LayoutMode.Landscape);
            Assert.AreEqual(380f, bannerRt.sizeDelta.x, 0.01f);
            Assert.AreEqual(64f, bannerRt.sizeDelta.y, 0.01f);
            Assert.IsFalse(subGo.activeSelf);

            bus.Publish(new RunEventStartedEvent(RunEventType.EliteSurge, "ELITE SURGE!", "x2 ELITE CHANCE", 18f));
            Assert.IsFalse(banner.IsCompact);
            Assert.IsTrue(subGo.activeSelf);
            Assert.AreEqual(420f, bannerRt.sizeDelta.x, 0.01f);
            Assert.AreEqual(128f, bannerRt.sizeDelta.y, 0.01f);

            banner.TickBanner(2.1f, 0.016f);
            banner.TickBanner(0.016f, 0.5f);
            Assert.IsTrue(banner.IsCompact);
            Assert.AreEqual(380f, bannerRt.sizeDelta.x, 0.01f);
            Assert.AreEqual(64f, bannerRt.sizeDelta.y, 0.01f);

            banner.TickBanner(0.016f, 0.016f); // warmup
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 64; i++)
            {
                banner.TickBanner(0.016f, 0.016f);
            }
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocations, $"TickBanner must be Zero-GC (allocated {allocations} times)");
        }

        [Test]
        public void BossHealthBarUI_DamageSummary_DocksRightInLandscape_AndBelowInPortrait()
        {
            var bus = new GameEventBus();
            var root = new GameObject("BossBar", typeof(RectTransform));
            created.Add(root);
            root.SetActive(false);
            var barPanel = new GameObject("BarPanel", typeof(RectTransform));
            barPanel.transform.SetParent(root.transform, false);

            var ui = root.AddComponent<BossHealthBarUI>();
            var so = new UnityEditor.SerializedObject(ui);
            so.FindProperty("barRoot").objectReferenceValue = barPanel;
            so.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            typeof(BossHealthBarUI).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(ui, null);
            ui.Construct(bus);

            Assert.IsNotNull(ui.DamageSummaryText);
            RectTransform rt = ui.DamageSummaryText.rectTransform;

            ui.ApplyLayoutMode(LayoutMode.Portrait);
            Assert.AreEqual(new Vector2(0f, 0f), rt.anchorMin);
            Assert.AreEqual(new Vector2(1f, 0f), rt.anchorMax);
            Assert.Less(rt.anchoredPosition.y, 0f);

            ui.ApplyLayoutMode(LayoutMode.Landscape);
            Assert.AreEqual(new Vector2(1f, 0.5f), rt.anchorMin);
            Assert.AreEqual(new Vector2(1f, 0.5f), rt.anchorMax);
            Assert.AreEqual(new Vector2(0f, 0.5f), rt.pivot);
            Assert.Greater(rt.anchoredPosition.x, 0f);
        }
    }
}
