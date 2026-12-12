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
    /// UI redesign (variant A), Play tab: next wave goal selection, idle sway of the hero preview, per-mode text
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

        private AchievementData Wave(string id, int target, string heroConstraint = "")
        {
            var a = ScriptableObject.CreateInstance<AchievementData>();
            created.Add(a);
            a.id = id;
            a.conditionType = AchievementConditionType.ReachWave;
            a.targetValue = target;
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
        public void FindNextWaveGoal_PicksNearestOpenUnconstrainedWaveAboveBest()
        {
            var w5 = Wave("w5", 5);
            var w10 = Wave("w10", 10);
            var w20 = Wave("w20", 20);
            var hero15 = Wave("hero15", 15, "mage");
            var kills = ScriptableObject.CreateInstance<AchievementData>();
            created.Add(kills);
            kills.id = "kills";
            kills.conditionType = AchievementConditionType.TotalKills;
            kills.targetValue = 8;

            var all = new List<AchievementData> { w20, hero15, kills, w10, w5 };
            var completed = new HashSet<string> { "w5" };

            Assert.AreSame(w10, PlayGoalCardUI.FindNextWaveGoal(all, completed.Contains, 7), "nearest open wave goal above the record");
            Assert.AreSame(w20, PlayGoalCardUI.FindNextWaveGoal(all, completed.Contains, 12), "constrained (hero) goals are skipped");

            completed.Add("w10");
            completed.Add("w20");
            Assert.IsNull(PlayGoalCardUI.FindNextWaveGoal(all, completed.Contains, 30), "nothing left → card shows the record only");
            Assert.IsNull(PlayGoalCardUI.FindNextWaveGoal(null, completed.Contains, 3));
        }

        [Test]
        public void FindNextWaveGoal_FallsBackToSmallestOpenGoal_WhenRecordAlreadyPassedIt()
        {
            var w10 = Wave("w10", 10);
            var all = new List<AchievementData> { w10 };
            Assert.AreSame(w10, PlayGoalCardUI.FindNextWaveGoal(all, _ => false, 25), "an unclaimed goal below the record is still shown");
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
        public void GoalCard_ShowsTheTimeRecord_AndKeepsTheWaveGoal()
        {
            using var save = new SaveManager(new InMemorySaveStorage());
            save.Data.bestRunSeconds = 462.8f;
            save.Data.bestWave = 4;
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

            Assert.AreEqual(Loc.Format("ui.play.best_time", "07:42"), best.text, "22.1f: the record is the longest run");
            Assert.AreEqual(PlayGoalCardUI.FormatRecord(462.8f), best.text);
            Assert.AreEqual(Loc.Format("ui.play.best_time", "00:00"), PlayGoalCardUI.FormatRecord(0f));
            Assert.IsNotNull(card.CurrentGoalId, "the next reward is still a wave achievement (22.6 moves it to time)");
            StringAssert.Contains(Loc.Format("ui.play.wave_progress", 4, 5), reward.text);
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

            TextMeshProUGUI best = Label("BestValue", row, "Record: 08:42", TextOverflowModes.Overflow);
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
            TextMeshProUGUI reward = Label("Reward", rewardRow, "Wave 34 / 35 - next: Vampiric Fang", TextOverflowModes.Ellipsis);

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
            save.Data.bestWave = 12;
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

            // Mage (locked: reach_wave_20, bestWave = 12)
            ui.SelectNext();
            Assert.IsFalse(startGo.activeSelf, "StartButton hidden for locked hero");
            Assert.IsTrue(lockGo.activeSelf, "LockOverlay shown for locked hero");
            StringAssert.Contains("12", progText.text);
            StringAssert.Contains("/ 20", progText.text);
            Assert.AreEqual(12f / 20f, fillImg.fillAmount, 0.001f);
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
