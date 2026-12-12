using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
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
    /// <summary>
    /// UI redesign (variant A), Play tab: next time goal selection, idle sway of the hero preview, per-mode text
    /// alignment and the MainMenu wiring (podium, goal card, ability tiles + detail panel).
    /// </summary>
    public class PlayScreenTests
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

        private AchievementData Survive(string id, int targetSeconds, string heroConstraint = "")
        {
            var a = ScriptableObject.CreateInstance<AchievementData>();
            created.Add(a);
            a.id = id;
            a.conditionType = AchievementConditionType.SurviveSeconds;
            a.targetValue = targetSeconds;
            a.runConstraint = new AchievementRunConstraint { heroId = heroConstraint };
            return a;
        }

        private static object GetPrivate(object target, string field)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            return f.GetValue(target);
        }

        // ───────────────────────── goal card ─────────────────────────

        [Test]
        public void FindNextTimeGoal_PicksNearestOpenUnconstrainedGoalAboveBestSeconds()
        {
            var t60 = Survive("t60", 60);
            var t180 = Survive("t180", 180);
            var t360 = Survive("t360", 360);
            var hero270 = Survive("hero270", 270, "mage");
            var kills = ScriptableObject.CreateInstance<AchievementData>();
            created.Add(kills);
            kills.id = "kills";
            kills.conditionType = AchievementConditionType.TotalKills;
            kills.targetValue = 8;

            var all = new List<AchievementData> { t360, hero270, kills, t180, t60 };
            var completed = new HashSet<string> { "t60" };

            Assert.AreSame(t180, PlayGoalCardUI.FindNextTimeGoal(all, completed.Contains, 120), "nearest open time goal above the record");
            Assert.AreSame(t360, PlayGoalCardUI.FindNextTimeGoal(all, completed.Contains, 200), "constrained (hero) goals are skipped");

            completed.Add("t180");
            completed.Add("t360");
            Assert.IsNull(PlayGoalCardUI.FindNextTimeGoal(all, completed.Contains, 600), "nothing left → card shows the record only");
            Assert.IsNull(PlayGoalCardUI.FindNextTimeGoal(null, completed.Contains, 60));
        }

        [Test]
        public void FindNextTimeGoal_FallsBackToSmallestOpenGoal_WhenRecordAlreadyPassedIt()
        {
            var t180 = Survive("t180", 180);
            var all = new List<AchievementData> { t180 };
            Assert.AreSame(t180, PlayGoalCardUI.FindNextTimeGoal(all, _ => false, 400), "an unclaimed goal below the record is still shown");
        }

        // ───────────────────────── preview + adaptive text ─────────────────────────

        [Test]
        public void ScrollToCenter_ClampsToContentAndCentresBelowStickyBar()
        {
            var contentGo = new GameObject("Content", typeof(RectTransform));
            created.Add(contentGo);
            var content = (RectTransform)contentGo.transform;
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = new Vector2(1000f, 3000f);

            RectTransform Item(float top)
            {
                var go = new GameObject("Item", typeof(RectTransform));
                go.transform.SetParent(content, false);
                var rt = (RectTransform)go.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(400f, 200f);
                rt.anchoredPosition = new Vector2(0f, -top);
                return rt;
            }

            Assert.AreEqual(0f, AchievementScreenUI.CalculateScrollToCenter(content, Item(0f), 1000f, 100f), 0.01f, "top item: no scroll");
            Assert.AreEqual(2000f, AchievementScreenUI.CalculateScrollToCenter(content, Item(2800f), 1000f, 100f), 0.01f, "bottom item: clamped to the end");
            // Item centre at 1600 from the top; visible area below the 100 px bar is centred at (1000 + 100) / 2 = 550.
            Assert.AreEqual(1050f, AchievementScreenUI.CalculateScrollToCenter(content, Item(1500f), 1000f, 100f), 0.01f);
        }

        // ───────────────────────── scene wiring ─────────────────────────

        [Test]
        public void MainMenu_Hub_HasCompactHeroCardGoalCardCurrencyPillAndAttractHost()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuPath, OpenSceneMode.Additive) : loaded;
            try
            {
                HeroSelectionUI hero = null;
                MenuAttractHost attract = null;
                GameObject podium = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    hero ??= root.GetComponentInChildren<HeroSelectionUI>(true);
                    attract ??= root.GetComponentInChildren<MenuAttractHost>(true);
                    if (root.name == "HeroPodium") podium = root;
                }
                Assert.IsNotNull(hero);
                Assert.IsNotNull(attract, "MainMenu must host live/static attract background");
                Assert.IsNull(podium, "HeroPodium was replaced by live Attract background in Sprint 21.4");

                var goal = hero.GetComponentInChildren<PlayGoalCardUI>(true);
                Assert.IsNotNull(goal, "goal card inside HeroCard");
                foreach (string field in new[] { "bestValueText", "progressFill", "rewardText", "rewardIcon", "cardButton" })
                {
                    Assert.IsNotNull(GetPrivate(goal, field), $"PlayGoalCardUI.{field}");
                }
                Assert.AreEqual(Image.Type.Filled, ((Image)GetPrivate(goal, "progressFill")).type);
                Assert.IsNotNull(((TMP_Text)GetPrivate(goal, "bestValueText")).GetComponent<TextKeepsWidth>(),
                    "the record keeps its width in the labels row");

                Transform hub = hero.transform.parent;
                Transform currencyPill = hub.Find("CurrencyPill");
                Assert.IsNotNull(currencyPill, "HubRoot/CurrencyPill");
                foreach (string pillName in new[] { "CoinsPill", "ShardsPill" })
                {
                    Transform pill = currencyPill.Find(pillName);
                    Assert.IsNotNull(pill, $"CurrencyPill/{pillName}");
                    Assert.IsNull(pill.GetComponent<Button>(), $"{pillName} must not have a Button");
                    Assert.IsNotNull(pill.GetComponent<CurrencyLabel>(), $"{pillName} keeps CurrencyLabel");
                    Assert.IsNotNull(pill.Find("Icon"), $"{pillName}/Icon");
                    Assert.IsNotNull(pill.Find("Amount"), $"{pillName}/Amount");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void GoalCard_ShowsTimeProgress_AndNextTimeGoal()
        {
            using var save = new SaveManager(new InMemorySaveStorage());
            save.Data.bestRunSeconds = 492.8f; // 08:12
            save.Data.bestWave = 1; // ignored by time goals
            save.CompleteAchievement("reach_wave_5", saveImmediately: false);
            save.CompleteAchievement("reach_wave_10", saveImmediately: false);
            save.CompleteAchievement("reach_wave_20", saveImmediately: false);
            var achievements = new AchievementManager(save);

            var root = new GameObject("GoalCard", typeof(RectTransform));
            created.Add(root);
            var best = new GameObject("Best", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            best.transform.SetParent(root.transform, false);
            var reward = new GameObject("Reward", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            reward.transform.SetParent(root.transform, false);
            var card = root.AddComponent<PlayGoalCardUI>();
            card.EditorSetup(best, null, reward, null, null, compactFormat: true);
            card.Construct(save, achievements);
            card.Refresh();

            Assert.AreEqual("reach_wave_35", card.CurrentGoalId, "next goal above 08:12 is 10:00 (reach_wave_35)");
            Assert.AreEqual(Loc.Format("ui.play.time_progress_dim", "08:12", "10:00"), best.text);
            StringAssert.Contains(RewardDisplayFormatter.FormatRewardShort(
                UnityEditor.AssetDatabase.LoadAssetAtPath<AchievementData>("Assets/Resources/Achievements/reach_wave_35.asset")), reward.text);
            Assert.AreEqual(Loc.Format("ui.play.best_time", "00:00"), PlayGoalCardUI.FormatRecord(0f));

            // Non-compact mode uses "Reward at 10:00: ..." and falls back to goals_done when all time rewards are collected.
            card.EditorSetup(best, null, reward, null, null, compactFormat: false);
            card.Refresh();
            StringAssert.Contains("10:00", reward.text);

            save.CompleteAchievement("reach_wave_35", saveImmediately: false);
            save.CompleteAchievement("reach_wave_60", saveImmediately: false);
            save.Data.bestRunSeconds = 920f;
            card.Refresh();
            Assert.IsNull(card.CurrentGoalId);
            Assert.AreEqual(PlayGoalCardUI.FormatRecord(920f), best.text);
            Assert.AreEqual(Loc.Get("ui.play.goals_done", "All time rewards collected"), reward.text);
        }

        [Test]
        public void GoalCard_LongRewardLine_GivesWay_TheRecordKeepsItsWidth()
        {
            // The hub hero card on the tablet drew "Record: 08:" under the reward icon: TMP reports a minimum width
            // of 0, so the labels row squeezed the record as much as the reward line.
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            created.Add(canvasGo);
            var row = new GameObject("LabelsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            row.SetParent(canvasGo.transform, false);
            row.sizeDelta = new Vector2(420f, 38f);
            var rowLayout = row.GetComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 10f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;

            TextMeshProUGUI Label(string name, Transform parent, string text, TextOverflowModes overflow)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
                go.transform.SetParent(parent, false);
                var tmp = go.GetComponent<TextMeshProUGUI>();
                tmp.fontSize = 30f;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.overflowMode = overflow;
                tmp.text = text;
                go.GetComponent<LayoutElement>().flexibleWidth = 0f;
                return tmp;
            }

            TextMeshProUGUI best = Label("BestValue", row, "Record 08:12 / 10:00", TextOverflowModes.Overflow);
            best.gameObject.AddComponent<TextKeepsWidth>();
            var rewardRow = new GameObject("RewardRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement))
                .GetComponent<RectTransform>();
            rewardRow.SetParent(row, false);
            rewardRow.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var rewardLayout = rewardRow.GetComponent<HorizontalLayoutGroup>();
            rewardLayout.spacing = 8f;
            rewardLayout.childControlWidth = true;
            rewardLayout.childControlHeight = true;
            rewardLayout.childForceExpandWidth = false;
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement)).GetComponent<LayoutElement>();
            icon.transform.SetParent(rewardRow, false);
            icon.minWidth = 28f;
            icon.preferredWidth = 28f;
            TextMeshProUGUI reward = Label("Reward", rewardRow, "next: Vampiric Fang Very Long Name", TextOverflowModes.Ellipsis);

            LayoutRebuilder.ForceRebuildLayoutImmediate(row);

            float recordWidth = best.preferredWidth;
            Assert.Greater(recordWidth, 0f, "the record has a width to keep");
            Assert.Greater(recordWidth + 10f + 28f + 8f + reward.preferredWidth, row.rect.width, "the row is too narrow for both lines");
            var bestRect = (RectTransform)best.transform;
            Assert.AreEqual(recordWidth, bestRect.rect.width, 0.5f, "the record is not squeezed");
            float bestRight = bestRect.anchoredPosition.x + bestRect.rect.width * (1f - bestRect.pivot.x);
            float rewardRowLeft = rewardRow.anchoredPosition.x - rewardRow.rect.width * rewardRow.pivot.x;
            Assert.GreaterOrEqual(rewardRowLeft + 0.5f, bestRight, "the reward icon starts after the record");
            Assert.Less(((RectTransform)reward.transform).rect.width, reward.preferredWidth, "the reward line gives way (ellipsis)");
        }

        [Test]
        public void HeroSelectionUI_LockedHero_ShowsBottomUnlockProgress_HidesStart_AndDarkensSilhouette()
        {
            HeroCatalog catalog = Resources.Load<HeroCatalog>("HeroCatalog");
            Assert.IsNotNull(catalog, "Resources/HeroCatalog.asset must exist");

            using var save = new SaveManager(new InMemorySaveStorage());
            save.Data.bestRunSeconds = 216f;
            var ach = new AchievementManager(save);
            ach.AddProgress("clear_3_shrines", 1);
            var heroService = new SelectedHeroService(save, catalog);

            var root = new GameObject("Root", typeof(RectTransform), typeof(Canvas));
            created.Add(root);
            var panel = new GameObject("PlayScreenPanel", typeof(RectTransform), typeof(HeroSelectionUI));
            panel.transform.SetParent(root.transform, false);
            var ui = panel.GetComponent<HeroSelectionUI>();

            var previewRoot = new GameObject("HeroPreview");
            created.Add(previewRoot);
            var previewCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            previewCube.transform.SetParent(previewRoot.transform, false);

            var startGo = new GameObject("StartButton", typeof(RectTransform), typeof(Image), typeof(Button));
            startGo.transform.SetParent(panel.transform, false);
            var lockGo = new GameObject("LockOverlay", typeof(RectTransform), typeof(Image));
            lockGo.transform.SetParent(panel.transform, false);
            var reqText = new GameObject("Requirement", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            reqText.transform.SetParent(lockGo.transform, false);
            var progText = new GameObject("ProgressText", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            progText.transform.SetParent(lockGo.transform, false);
            var barGo = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(lockGo.transform, false);
            var fillImg = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            fillImg.transform.SetParent(barGo.transform, false);
            fillImg.type = Image.Type.Filled;

            void SetField(string name, object val)
            {
                FieldInfo f = typeof(HeroSelectionUI).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(f, name);
                f.SetValue(ui, val);
            }

            SetField("heroPreviewVisualRoot", previewRoot.transform);
            SetField("startRunButton", startGo.GetComponent<Button>());
            SetField("lockOverlay", lockGo);
            SetField("lockRequirementText", reqText);
            SetField("lockProgressText", progText);
            SetField("lockProgressFill", fillImg);
            SetField("lockProgressBar", barGo);

            ui.Construct(heroService, ach, null);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(HeroSelectionUI).GetMethod("Awake", flags).Invoke(ui, null);
            typeof(HeroSelectionUI).GetMethod("OnEnable", flags).Invoke(ui, null);

            // Knight (unlocked default)
            Assert.IsTrue(startGo.activeSelf, "StartButton shown for unlocked hero");
            Assert.IsFalse(lockGo.activeSelf, "LockOverlay hidden for unlocked hero");
            Renderer ActivePreviewRenderer() => previewRoot.GetComponentInChildren<Renderer>(false);
            var block = new MaterialPropertyBlock();
            Assert.IsNotNull(ActivePreviewRenderer(), "Knight preview renderer");
            Assert.IsFalse(ActivePreviewRenderer().HasPropertyBlock(), "Unlocked hero is not silhouetted");

            // Mage (locked: reach_wave_20 = 6:00, bestRunSeconds = 216 = 3:36)
            ui.SelectNext();
            Assert.IsFalse(startGo.activeSelf, "StartButton hidden for locked hero");
            Assert.IsTrue(lockGo.activeSelf, "LockOverlay shown for locked hero");
            StringAssert.Contains("6:00", reqText.text);
            StringAssert.Contains("3:36", progText.text);
            StringAssert.Contains("/ 6:00", progText.text);
            Assert.AreEqual(216f / 360f, fillImg.fillAmount, 0.001f);
            Assert.IsNotNull(ActivePreviewRenderer(), "Mage preview renderer");
            ActivePreviewRenderer().GetPropertyBlock(block);
            Color actualBase = block.GetColor("_BaseColor");
            Color expectedBase = UiTheme.Current.surfaceSunken;
            Assert.AreEqual(expectedBase.r, actualBase.r, 0.005f, "Locked hero remains darkened (R)");
            Assert.AreEqual(expectedBase.g, actualBase.g, 0.005f, "Locked hero remains darkened (G)");
            Assert.AreEqual(expectedBase.b, actualBase.b, 0.005f, "Locked hero remains darkened (B)");
            Assert.AreEqual(expectedBase.a, actualBase.a, 0.005f, "Locked hero remains darkened (A)");

            // Ranger (locked: clear_3_shrines, progress = 1 / 3)
            ui.SelectNext();
            Assert.IsFalse(startGo.activeSelf);
            Assert.IsTrue(lockGo.activeSelf);
            StringAssert.Contains("1", progText.text);
            StringAssert.Contains("/ 3", progText.text);
            Assert.AreEqual(1f / 3f, fillImg.fillAmount, 0.001f);

            // Back to Knight -> restored
            ui.SelectPrevious();
            ui.SelectPrevious();
            Assert.IsTrue(startGo.activeSelf);
            Assert.IsFalse(lockGo.activeSelf);
            Assert.IsFalse(ActivePreviewRenderer().HasPropertyBlock());
        }
    }
}
