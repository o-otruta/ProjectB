using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.7d: the endless quests. Three quests on the board, progress from run events that carries over between runs
    /// (one-run quests start over), a done quest waits for the player's claim, and the claim pays it — coins from the best
    /// run with a floor, a wheel ticket every third quest while the wheel is shown — and only then brings a quest of
    /// another kind whose target grows by 5 % with that kind's completions.
    /// </summary>
    public class QuestTests
    {
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly List<Object> created = new List<Object>();
        private InMemorySaveStorage storage;
        private SaveManager save;
        private RetentionConfig config;
        private QuestCatalog catalog;

        [SetUp]
        public void SetUp()
        {
            storage = new InMemorySaveStorage();
            save = new SaveManager(storage);
            disposables.Add(save);
            config = RetentionConfig.CreateRuntimeDefault();
            created.Add(config);
            catalog = QuestCatalog.CreateRuntimeDefault();
            created.Add(catalog);
            created.AddRange(catalog.quests);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        private QuestService Service(int seed = 11)
        {
            var service = new QuestService(save, config, catalog, new System.Random(seed));
            service.Initialize();
            return service;
        }

        /// <summary>Puts these quests on the board with their start targets (or <paramref name="target"/>).</summary>
        private void Board(int target, params string[] ids)
        {
            save.Data.quests.Clear();
            foreach (string id in ids)
            {
                QuestDefinition quest = catalog.Find(id);
                save.Data.quests.Add(new QuestSlotData { id = id, target = target > 0 ? target : quest.TargetFor(0) });
            }
        }

        private int ProgressOf(QuestService service, string id)
        {
            for (int i = 0; i < service.ActiveCount; i++)
            {
                if (service.GetSlot(i).id == id) return service.GetSlot(i).progress;
            }
            Assert.Fail($"Quest {id} is not on the board");
            return -1;
        }

        // --- Data ---

        [Test]
        public void CatalogAsset_MatchesTheSpecs_WithIconsAndStringsInEveryLanguage()
        {
            var asset = Resources.Load<QuestCatalog>(QuestCatalog.RESOURCE_PATH);
            Assert.IsNotNull(asset, "Resources/QuestCatalog.asset exists (ProjectB/Meta/Rebuild Quests)");
            QuestSpec[] specs = QuestCatalog.DefaultSpecs();
            Assert.AreEqual(specs.Length, asset.Count, "One quest per spec");
            Assert.AreEqual(9, specs.Length, "The brief's nine kinds");

            var kinds = new HashSet<QuestKind>();
            int starters = 0;
            string[] languages = { "en", "uk", "ru" };
            var tables = new string[languages.Length];
            for (int l = 0; l < languages.Length; l++) tables[l] = Resources.Load<TextAsset>("Localization/" + languages[l]).text;
            for (int i = 0; i < specs.Length; i++)
            {
                QuestDefinition quest = asset.Get(i);
                Assert.AreEqual(specs[i].id, quest.id);
                Assert.AreEqual(specs[i].kind, quest.kind);
                Assert.AreEqual(specs[i].startTarget, quest.startTarget);
                Assert.AreEqual(specs[i].maxTarget, quest.maxTarget);
                Assert.AreEqual(specs[i].oneRun, quest.oneRun);
                Assert.AreEqual(specs[i].starter, quest.starter);
                Assert.IsNotNull(quest.icon, $"{quest.id} has its icon");
                Assert.IsTrue(kinds.Add(quest.kind), $"{quest.id}: one quest per kind");
                if (quest.starter) starters++;
                for (int l = 0; l < languages.Length; l++)
                {
                    StringAssert.Contains("\"" + quest.titleKey + "\"", tables[l], $"{quest.titleKey} in {languages[l]}");
                }
            }
            Assert.AreEqual(3, starters, "A new player starts with three quests");
        }

        [Test]
        public void Targets_GrowByFivePercent_ToRoundNumbers_AndOneRunQuestsStopAtTheirCap()
        {
            int[] Sequence(string id, int count)
            {
                var values = new int[count];
                for (int n = 0; n < count; n++) values[n] = catalog.Find(id).ShownTargetFor(n);
                return values;
            }

            CollectionAssert.AreEqual(new[] { 300, 315, 330, 345, 365, 385, 400, 420, 445, 465 }, Sequence("kill_enemies", 10));
            CollectionAssert.AreEqual(new[] { 30, 32, 33, 35, 36, 38, 40, 42 }, Sequence("reactions", 8));
            CollectionAssert.AreEqual(new[] { 5, 5, 6, 6, 6, 6, 7, 7, 7, 8 }, Sequence("kill_elites", 10),
                "A small target may stay the same for a few completions");
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 2 }, Sequence("kill_mini_bosses", 10));
            CollectionAssert.AreEqual(new[] { 10, 11, 11, 12, 12, 13, 13, 14 }, Sequence("survive_minutes", 8));
            CollectionAssert.AreEqual(new[] { 10, 11, 11, 12, 12, 13 }, Sequence("hero_level", 6), "The hero level grows by 5 % too");
            Assert.AreEqual(30, catalog.Find("hero_level").ShownTargetFor(60), "Hero level stops at 30");
            Assert.AreEqual(150, catalog.Find("combo").ShownTargetFor(60), "Combo stops at x150");
            Assert.AreEqual(600, catalog.Find("survive_minutes").TargetFor(0), "Minutes count in seconds");
            Assert.AreEqual(1200, QuestTargets.Round(1216), "Steps of 50 from 1 000");

            foreach (QuestDefinition quest in catalog.quests)
            {
                int previous = 0;
                for (int n = 0; n < 60; n++)
                {
                    int target = quest.ShownTargetFor(n);
                    Assert.GreaterOrEqual(target, previous, $"{quest.id}: the target never drops ({n})");
                    previous = target;
                }
                Assert.Greater(quest.ShownTargetFor(20), quest.ShownTargetFor(0), $"{quest.id}: the target does grow");
            }
        }

        // --- Board ---

        [Test]
        public void NewPlayer_GetsTheThreeStarterQuests()
        {
            QuestService quests = Service();
            Assert.AreEqual(3, quests.ActiveCount);
            Assert.AreEqual("kill_enemies", quests.GetSlot(0).id);
            Assert.AreEqual("survive_minutes", quests.GetSlot(1).id);
            Assert.AreEqual("barrels", quests.GetSlot(2).id);
            Assert.AreEqual(300, quests.ShownTarget(0));
            Assert.AreEqual(10, quests.ShownTarget(1));
            Assert.AreEqual(600, quests.GetSlot(1).target, "Ten minutes in seconds");
            Assert.AreEqual(0, quests.CompletedTotal);
            Assert.AreEqual(3, quests.QuestsToTicket);
        }

        [Test]
        public void UnknownQuests_AreDropped_AndTheBoardIsRefilled()
        {
            save.Data.quests.Add(new QuestSlotData { id = "removed_quest", target = 10, progress = 3 });
            save.Data.quests.Add(new QuestSlotData { id = "barrels", target = 5, progress = 4 });
            QuestService quests = Service();
            Assert.AreEqual(3, quests.ActiveCount);
            Assert.AreEqual("barrels", quests.GetSlot(0).id, "A known quest keeps its place and progress");
            Assert.AreEqual(4, quests.GetSlot(0).progress);
            var kinds = new HashSet<QuestKind>();
            for (int i = 0; i < quests.ActiveCount; i++)
            {
                Assert.IsNotNull(quests.GetQuest(i));
                Assert.IsTrue(kinds.Add(quests.GetQuest(i).kind), "Three different kinds");
            }
        }

        [Test]
        public void Progress_CarriesOver_AndADoneQuestWaitsForTheClaim_ThenPaysAndSaves()
        {
            QuestService quests = Service();
            save.Data.bestRunCoins = 3000;
            int completions = 0;
            QuestCompletion last = default;
            quests.Completed += c => { completions++; last = c; };

            quests.AddProgress(QuestKind.KillEnemies, 299);
            Assert.AreEqual(0, completions);
            Assert.AreEqual(299, quests.ShownProgress(0));
            Assert.IsFalse(quests.IsReady(0));
            Assert.IsFalse(quests.Claim(0), "Not done yet: nothing to claim");

            quests.AddProgress(QuestKind.KillEnemies, 5);
            Assert.AreEqual(1, completions, "The toast hears of it at once");
            Assert.AreEqual("kill_enemies", last.quest.id);
            Assert.AreEqual(300, last.shownTarget);
            Assert.AreEqual(300, last.coins, "10 % of the best run");
            Assert.IsTrue(quests.IsReady(0));
            Assert.AreEqual(1, quests.ReadyCount);
            Assert.AreEqual(0, save.Data.coins, "Nothing is paid by itself");
            Assert.AreEqual(0, save.Data.questsCompleted);
            Assert.AreEqual("kill_enemies", quests.GetSlot(0).id, "The done quest stays until the claim");

            quests.AddProgress(QuestKind.KillEnemies, 50);
            Assert.AreEqual(300, quests.ShownProgress(0), "A done quest no longer moves");
            Assert.AreEqual(1, completions, "And is not done twice");

            var waiting = new SaveManager(storage);
            disposables.Add(waiting);
            Assert.AreEqual("kill_enemies", waiting.Data.quests[0].id, "The done quest is saved at once");
            Assert.GreaterOrEqual(waiting.Data.quests[0].progress, waiting.Data.quests[0].target);

            Assert.IsTrue(quests.Claim(0));
            Assert.AreEqual(300, save.Data.coins);
            Assert.AreEqual(1, save.Data.questsCompleted);
            Assert.AreEqual(1, save.Data.questCompletions["kill_enemies"]);
            Assert.AreEqual(0, quests.ReadyCount);
            Assert.AreNotEqual("kill_enemies", quests.GetSlot(0).id, "The claim brings the next quest");
            Assert.IsFalse(quests.Claim(0), "Claimed once");

            var reloaded = new SaveManager(storage);
            disposables.Add(reloaded);
            Assert.AreEqual(300, reloaded.Data.coins, "The reward is saved with the claim");
            Assert.AreEqual(1, reloaded.Data.questsCompleted);
            Assert.AreEqual(3, reloaded.Data.quests.Count, "The board is saved too");
            Assert.AreNotEqual("kill_enemies", reloaded.Data.quests[0].id);
        }

        [Test]
        public void Coins_HaveAFloor_BeforeTheFirstGoodRun()
        {
            QuestService quests = Service();
            Assert.AreEqual(60, quests.CoinsPerQuest, "No best run: the floor");
            save.Data.bestRunCoins = 100;
            Assert.AreEqual(60, quests.CoinsPerQuest, "10 % of 100 is below the floor");
            save.Data.bestRunCoins = 5000;
            Assert.AreEqual(500, quests.CoinsPerQuest, "10 % of 5 000");
        }

        // ---------------------------------------------------------------- Star "Coins for Quests"

        private const string TREE_PATH = "Assets/Resources/TalentTree.asset";

        private QuestService ServiceWithStar(int starLevel)
        {
            var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<TalentTreeData>(TREE_PATH);
            Assert.IsNotNull(tree, TREE_PATH);
            save.SetTalentLevel("loot_quests", starLevel, saveImmediately: false);
            var talents = new TalentTreeManager(save, tree, null);
            disposables.Add(talents);
            var service = new QuestService(save, config, catalog, new System.Random(11), talents);
            service.Initialize();
            return service;
        }

        [Test]
        public void Star_AddsHalfOfTheBaseShare_PerLevel_AndTheClaimPaysIt()
        {
            save.Data.bestRunCoins = 3000;
            Assert.AreEqual(300, ServiceWithStar(0).CoinsPerQuest, "10 % of 3 000 without the star");
            Assert.AreEqual(450, ServiceWithStar(1).CoinsPerQuest, "15 %: +50 % of the base 10 %");
            Assert.AreEqual(750, ServiceWithStar(3).CoinsPerQuest, "25 %");

            QuestService quests = ServiceWithStar(5);
            Assert.AreEqual(250f, quests.StarBonusPercent, 1e-4f, "5 × 50 %");
            Assert.AreEqual(1050, quests.CoinsPerQuest, "35 % at level 5");
            Board(0, "kill_enemies", "survive_minutes", "barrels");
            quests.AddProgress(QuestKind.KillEnemies, 300);
            Assert.IsTrue(quests.Claim(0));
            Assert.AreEqual(1050, save.Data.coins, "The claim pays the raised share");

            save.Data.bestRunCoins = 100;
            Assert.AreEqual(60, quests.CoinsPerQuest, "The floor stays: 35 % of 100 is below it");
        }

        [Test]
        public void ShippedStar_IsARoundLootStarUnderOfflineIncome_FiveLevelsOfFiftyPercent()
        {
            var tree = UnityEditor.AssetDatabase.LoadAssetAtPath<TalentTreeData>(TREE_PATH);
            TalentNodeData star = tree.GetById("loot_quests");
            Assert.IsNotNull(star, "loot_quests is in the tree");
            Assert.IsTrue(star.IsLeveled, "Round star bought with coins");
            Assert.AreEqual(TalentBranch.Loot, star.branch);
            CollectionAssert.AreEqual(new[] { "loot_offline" }, star.prerequisiteIds);
            Assert.AreEqual(5, star.MaxLevel);
            Assert.AreEqual(50f, star.GetEffectValue(TalentEffectType.QuestCoinsPercent), 1e-5f, "+50 % of the base share a level");
            Assert.AreEqual(32, (int)TalentEffectType.QuestCoinsPercent, "Enum values are never reused");
            int[] prices = new int[star.MaxLevel];
            for (int l = 0; l < prices.Length; l++) prices[l] = star.GetCostForLevel(l);
            CollectionAssert.AreEqual(new[] { 200, 270, 365, 490, 665 }, prices, "Priced like Offline Income");
            Assert.AreEqual("quest_income", star.icon.name);
        }

        [Test]
        public void CompletedQuest_IsReplacedByAnotherKind_NotOnTheBoard_AtItsStartTarget()
        {
            for (int seed = 0; seed < 30; seed++)
            {
                save.Data.quests.Clear();
                save.Data.questCompletions.Clear();
                QuestService quests = Service(seed);
                quests.AddProgress(QuestKind.KillEnemies, 300);
                Assert.IsTrue(quests.Claim(0), $"seed {seed}: claimed");
                QuestDefinition next = quests.GetQuest(0);
                Assert.AreNotEqual(QuestKind.KillEnemies, next.kind, $"seed {seed}: another kind");
                Assert.AreNotEqual(QuestKind.SurviveMinutes, next.kind, $"seed {seed}: not one already on the board");
                Assert.AreNotEqual(QuestKind.ExplodeBarrels, next.kind, $"seed {seed}: not one already on the board");
                Assert.AreEqual(next.TargetFor(0), quests.GetSlot(0).target, $"seed {seed}: first time of its kind");
                Assert.AreEqual(0, quests.GetSlot(0).progress, $"seed {seed}: starts from zero");
            }
        }

        [Test]
        public void TargetOfAKind_GrowsWithItsCompletions()
        {
            save.Data.questCompletions["kill_enemies"] = 2;
            save.Data.questCompletions["barrels"] = 3;
            QuestService quests = Service();
            Assert.AreEqual(330, quests.ShownTarget(0), "Kill enemies, done twice before: +5 % twice");
            Assert.AreEqual(6, quests.ShownTarget(2), "Barrels, done three times before");
        }

        [Test]
        public void WheelHidden_QuestsGiveNoTickets_AndTheWindowShowsOnlyTheCount()
        {
            config.luckyWheelEnabled = false;
            QuestService quests = Service();
            for (int i = 0; i < 3; i++)
            {
                quests.DevCompleteFirst();
                Assert.IsTrue(quests.Claim(0));
            }
            Assert.IsFalse(quests.GivesTickets);
            Assert.AreEqual(0, save.Data.wheelTickets, "The third quest gives no ticket");
            Assert.AreEqual(3 * 60, save.Data.coins, "The coins stay");

            QuestsPopupUI popup = BuildWindow(quests, out QuestRowUI[] _);
            popup.Show();
            StringAssert.Contains("3", popup.HeaderShown, "Completed: 3");
            StringAssert.DoesNotContain("ticket", popup.HeaderShown.ToLowerInvariant(), "No ticket countdown");
            popup.Hide();
        }

        [Test]
        public void EveryThirdQuest_AlsoGivesATicket()
        {
            QuestService quests = Service();
            var tickets = new List<int>();
            var toTicket = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                toTicket.Add(quests.QuestsToTicket);
                quests.DevCompleteFirst();
                Assert.AreEqual(tickets.Count == 0 ? 0 : tickets[tickets.Count - 1], save.Data.wheelTickets,
                    "Done is not paid: the ticket comes with the claim");
                Assert.IsTrue(quests.Claim(0));
                tickets.Add(save.Data.wheelTickets);
            }
            CollectionAssert.AreEqual(new[] { 0, 0, 1, 1, 1, 2 }, tickets);
            CollectionAssert.AreEqual(new[] { 3, 2, 1, 3, 2, 1 }, toTicket);
            Assert.AreEqual(2, save.Data.wheelTickets);
            Assert.AreEqual(6 * 60, save.Data.coins);
            Assert.AreEqual(6, quests.CompletedTotal);
        }

        [Test]
        public void OneRunQuests_KeepTheHighestValue_AndStartOverWithEveryRun()
        {
            QuestService quests = Service();
            Board(0, "hero_level", "combo", "kill_enemies");
            quests.ReportRunValue(QuestKind.ReachHeroLevel, 6);
            quests.ReportRunValue(QuestKind.ReachHeroLevel, 4);
            Assert.AreEqual(6, quests.ShownProgress(0), "Keeps the highest level of the run");
            quests.AddProgress(QuestKind.ReachHeroLevel, 3);
            Assert.AreEqual(6, quests.ShownProgress(0), "One-run quests do not add up");
            quests.ReportRunValue(QuestKind.KillEnemies, 500);
            Assert.AreEqual(0, quests.ShownProgress(2), "Across-run quests ignore one-run values");

            quests.AddProgress(QuestKind.KillEnemies, 120);
            quests.BeginRun();
            Assert.AreEqual(0, quests.ShownProgress(0), "A new run starts the one-run quest over");
            Assert.AreEqual(120, quests.ShownProgress(2), "Across-run progress stays");

            quests.ReportRunValue(QuestKind.ReachCombo, 30);
            Assert.IsTrue(quests.IsReady(1), "Combo x30 in one run completes it");
            quests.BeginRun();
            Assert.IsTrue(quests.IsReady(1), "A new run does not take back a done one-run quest");
            Assert.AreEqual(30, quests.ShownProgress(1));
            Assert.IsTrue(quests.Claim(1));
            Assert.AreEqual(1, quests.CompletedTotal);
            Assert.AreEqual("hero_level", quests.GetSlot(0).id);
            Assert.AreNotEqual("combo", quests.GetSlot(1).id);
        }

        [Test]
        public void HubBadge_CountsTheQuestsWaitingForTheClaim()
        {
            QuestService quests = Service();
            int changed = 0;
            quests.Changed += () => changed++;
            quests.DevCompleteFirst();
            quests.DevCompleteFirst();
            Assert.AreEqual(2, quests.ReadyCount);
            Assert.IsTrue(quests.IsReady(0) && quests.IsReady(1), "DEV completes the first quest not done yet");
            Assert.AreEqual(2, changed);
            Assert.IsTrue(quests.Claim(0));
            Assert.AreEqual(1, quests.ReadyCount);
            Assert.AreEqual(3, changed);
            Assert.IsTrue(quests.Claim(1));
            Assert.AreEqual(0, quests.ReadyCount);
        }

        // --- Run tracker ---

        private sealed class TrackerRig : IDisposable
        {
            public GameEventBus bus;
            public RunClock clock;
            public RunStatistics stats;
            public QuestRunTracker tracker;

            public void Dispose()
            {
                tracker?.Dispose();
                bus?.Dispose();
            }
        }

        private TrackerRig Tracker(QuestService quests, RunRulesConfig rules = null)
        {
            var rig = new TrackerRig { bus = new GameEventBus(), clock = new RunClock() };
            rig.stats = new RunStatistics(rig.clock);
            rig.tracker = new QuestRunTracker(rig.bus, quests, rig.clock, rig.stats, null, rules);
            rig.tracker.Start();
            disposables.Add(rig);
            return rig;
        }

        /// <summary>All nine kinds on the board, with targets far away.</summary>
        private QuestService FullBoard()
        {
            config.activeQuests = 9;
            QuestService quests = Service();
            Board(100000, "kill_enemies", "reactions", "kill_elites", "kill_mini_bosses", "survive_minutes", "collect_coins",
                "hero_level", "combo", "barrels");
            return quests;
        }

        [Test]
        public void RunTracker_MovesQuestsFromRunEvents()
        {
            QuestService quests = FullBoard();
            TrackerRig rig = Tracker(quests);

            rig.bus.Publish(new EnemyDiedEvent { });
            rig.bus.Publish(new EnemyDiedEvent { WasElite = true });
            rig.bus.Publish(new EnemyDiedEvent { WasMiniBoss = true });
            rig.bus.Publish(new EnemyDiedEvent { WasSummoned = true });
            rig.bus.Publish(new ReactionTriggeredEvent { });
            rig.bus.Publish(new BarrelExplodedEvent(Vector3.zero, 3f, 2));
            rig.bus.Publish(new CoinCollectedEvent(7));
            rig.bus.Publish(new HeroLeveledUpEvent(4));

            Assert.AreEqual(4, ProgressOf(quests, "kill_enemies"), "Summoned kills count, as for achievements");
            Assert.AreEqual(1, ProgressOf(quests, "kill_elites"));
            Assert.AreEqual(1, ProgressOf(quests, "kill_mini_bosses"));
            Assert.AreEqual(1, ProgressOf(quests, "reactions"));
            Assert.AreEqual(1, ProgressOf(quests, "barrels"));
            Assert.AreEqual(7, ProgressOf(quests, "collect_coins"));
            Assert.AreEqual(4, ProgressOf(quests, "hero_level"));
        }

        [Test]
        public void RunTracker_SummonedKills_FollowTheRunRule()
        {
            var rules = ScriptableObject.CreateInstance<RunRulesConfig>();
            created.Add(rules);
            rules.summonedCountsAsKill = false;
            QuestService quests = FullBoard();
            TrackerRig rig = Tracker(quests, rules);
            rig.bus.Publish(new EnemyDiedEvent { WasSummoned = true });
            rig.bus.Publish(new EnemyDiedEvent { });
            Assert.AreEqual(1, ProgressOf(quests, "kill_enemies"));
        }

        [Test]
        public void RunTracker_CountsRunTime_ButNotClockJumps_AndReportsTheBestCombo()
        {
            QuestService quests = FullBoard();
            TrackerRig rig = Tracker(quests);
            for (int i = 0; i < 90; i++)
            {
                rig.clock.Tick(1f, GameState.Playing);
                rig.tracker.Tick();
            }
            Assert.AreEqual(90, ProgressOf(quests, "survive_minutes"), "Minutes count in seconds of run time");

            rig.clock.Tick(5f, GameState.Paused);
            rig.tracker.Tick();
            Assert.AreEqual(90, ProgressOf(quests, "survive_minutes"), "Paused time is not run time");

            rig.clock.JumpTo(600f);
            rig.tracker.Tick();
            rig.clock.Tick(1f, GameState.Playing);
            rig.tracker.Tick();
            Assert.AreEqual(91, ProgressOf(quests, "survive_minutes"), "A DEV jump is not play");

            rig.stats.UpdateBestCombo(25);
            rig.clock.Tick(1f, GameState.Playing);
            rig.tracker.Tick();
            Assert.AreEqual(25, ProgressOf(quests, "combo"));
        }

        [Test]
        public void RunTracker_StartsOneRunQuestsOver()
        {
            QuestService quests = FullBoard();
            quests.ReportRunValue(QuestKind.ReachHeroLevel, 9);
            quests.AddProgress(QuestKind.KillEnemies, 40);
            Tracker(quests);
            Assert.AreEqual(0, ProgressOf(quests, "hero_level"));
            Assert.AreEqual(40, ProgressOf(quests, "kill_enemies"));
        }

        [Test]
        public void RunTracker_AllocatesNothing_PerEventOrTick()
        {
            QuestService quests = FullBoard();
            TrackerRig rig = Tracker(quests);
            // Warm up every path once outside the measured window (first publish of each type, a mini-boss, minute 1).
            RunTrackerLoop(rig, 0, 130);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see a known allocation");
            // Counted per call, so a failure names the call: kill, reaction, barrel, coin, level, combo, clock, tick.
            var parts = new int[8];
            for (int i = 130; i < 330; i++)
            {
                GcAllocs.Begin(); rig.bus.Publish(new EnemyDiedEvent { WasElite = (i & 7) == 0, WasMiniBoss = i % 50 == 0 }); parts[0] += GcAllocs.End();
                GcAllocs.Begin(); rig.bus.Publish(new ReactionTriggeredEvent { }); parts[1] += GcAllocs.End();
                GcAllocs.Begin(); rig.bus.Publish(new BarrelExplodedEvent(Vector3.zero, 3f, 2)); parts[2] += GcAllocs.End();
                GcAllocs.Begin(); rig.bus.Publish(new CoinCollectedEvent(3)); parts[3] += GcAllocs.End();
                GcAllocs.Begin(); rig.bus.Publish(new HeroLeveledUpEvent(3 + i)); parts[4] += GcAllocs.End();
                GcAllocs.Begin(); rig.stats.UpdateBestCombo(i); parts[5] += GcAllocs.End();
                GcAllocs.Begin(); rig.clock.Tick(0.5f, GameState.Playing); parts[6] += GcAllocs.End();
                GcAllocs.Begin(); rig.tracker.Tick(); parts[7] += GcAllocs.End();
            }
            Assert.AreEqual(0, parts[0] + parts[1] + parts[2] + parts[3] + parts[4] + parts[5] + parts[6] + parts[7],
                "Quest progress allocates nothing: " + string.Join(",", parts));
            Assert.Greater(ProgressOf(quests, "kill_enemies"), 300);
        }

        private static void RunTrackerLoop(TrackerRig rig, int from, int count)
        {
            for (int i = from; i < from + count; i++)
            {
                rig.bus.Publish(new EnemyDiedEvent { WasElite = (i & 7) == 0, WasMiniBoss = i % 50 == 0 });
                rig.bus.Publish(new ReactionTriggeredEvent { });
                rig.bus.Publish(new BarrelExplodedEvent(Vector3.zero, 3f, 2));
                rig.bus.Publish(new CoinCollectedEvent(3));
                rig.bus.Publish(new HeroLeveledUpEvent(3 + i));
                rig.stats.UpdateBestCombo(i);
                rig.clock.Tick(0.5f, GameState.Playing);
                rig.tracker.Tick();
            }
        }

        // --- Window and toast ---

        private QuestsPopupUI BuildWindow(QuestService quests, out QuestRowUI[] rows)
        {
            var root = new GameObject("QuestsPopup", typeof(RectTransform));
            created.Add(root);
            var panel = new GameObject("PopupPanel", typeof(RectTransform));
            panel.transform.SetParent(root.transform, false);
            rows = new QuestRowUI[3];
            for (int i = 0; i < rows.Length; i++)
            {
                var rowGo = new GameObject("Quest_" + i, typeof(RectTransform));
                rowGo.transform.SetParent(panel.transform, false);
                rows[i] = rowGo.AddComponent<QuestRowUI>();
                var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                icon.transform.SetParent(rowGo.transform, false);
                var fill = new GameObject("Fill", typeof(RectTransform));
                fill.transform.SetParent(rowGo.transform, false);
                SetField(rows[i], "icon", icon.GetComponent<Image>());
                SetField(rows[i], "titleText", Text(rowGo.transform, "Title"));
                SetField(rows[i], "captionText", Text(rowGo.transform, "Caption"));
                SetField(rows[i], "progressText", Text(rowGo.transform, "Progress"));
                SetField(rows[i], "rewardText", Text(rowGo.transform, "Reward"));
                SetField(rows[i], "progressFill", (RectTransform)fill.transform);
                var claimGo = new GameObject("ClaimButton", typeof(RectTransform), typeof(Image), typeof(Button));
                claimGo.transform.SetParent(rowGo.transform, false);
                claimGo.SetActive(false);
                SetField(rows[i], "claimButton", claimGo.GetComponent<Button>());
                var ready = new GameObject("Ready", typeof(RectTransform));
                ready.transform.SetParent(rowGo.transform, false);
                ready.SetActive(false);
                SetField(rows[i], "readyMark", ready);
            }
            var popup = root.AddComponent<QuestsPopupUI>();
            SetField(popup, "popupPanel", panel);
            SetField(popup, "rows", rows);
            SetField(popup, "headerText", Text(panel.transform, "Header"));
            popup.Construct(quests);
            return popup;
        }

        private static TMP_Text Text(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            return go.GetComponent<TextMeshProUGUI>();
        }

        [Test]
        public void Window_ShowsTheBoard_AndADoneQuestIsClaimedByItsButton()
        {
            QuestService quests = Service();
            save.Data.bestRunCoins = 3000;
            quests.DevCompleteFirst();
            quests.AddProgress(QuestKind.SurviveMinutes, 4 * 60 + 30);
            QuestsPopupUI popup = BuildWindow(quests, out QuestRowUI[] rows);

            popup.Show();
            Assert.IsTrue(rows[0].ClaimShown, "A done quest shows its Claim button");
            Assert.IsFalse(rows[1].ClaimShown, "A quest on the way does not");
            Assert.AreEqual(1, quests.ReadyCount, "Opening the window claims nothing");
            Assert.AreEqual("4 / 10 min", rows[1].ProgressShown, "Whole minutes");
            Assert.AreEqual(0.4f, rows[1].FillShown, 0.001f);
            StringAssert.Contains("+300", rows[0].RewardShown, "The row shows the coins");

            rows[0].ClaimButton.onClick.Invoke();
            Assert.AreEqual(300, save.Data.coins, "The button pays the quest");
            Assert.IsFalse(rows[0].ClaimShown, "The next quest takes the row");
            Assert.AreNotEqual("kill_enemies", quests.GetSlot(0).id);
            StringAssert.Contains("1", popup.HeaderShown, "Completed: 1");
            StringAssert.Contains("2", popup.HeaderShown, "Two more quests to the ticket");

            Board(0, "combo", "hero_level", "barrels");
            quests.ReportRunValue(QuestKind.ReachCombo, 12);
            popup.Hide();
            popup.Show();
            Assert.AreEqual("x12 / x30", rows[0].ProgressShown);
            Assert.IsTrue(rows[0].CaptionShown, "One-run quests say so");
            Assert.IsFalse(rows[2].CaptionShown);
        }

        [Test]
        public void Toast_ShowsEachCompletedQuest_InTurn()
        {
            var canvas = new GameObject("Hud", typeof(RectTransform), typeof(Canvas));
            created.Add(canvas);
            QuestToastUI toast = QuestToastUI.Create(canvas.transform);
            QuestService quests = Service();
            var presenter = new QuestToastPresenter(quests, null, null);
            presenter.UseToast(toast);
            presenter.Start();
            disposables.Add(presenter);

            quests.DevCompleteFirst();
            quests.DevCompleteFirst();
            Assert.IsTrue(toast.IsShowing);
            StringAssert.Contains("300", toast.NameText, "Title · target");
            StringAssert.Contains("+60", toast.RewardText);
            Assert.AreEqual(1, toast.PendingCount, "The second quest waits");

            toast.Advance(QuestToastUI.DURATION + 0.01f);
            Assert.IsTrue(toast.IsShowing);
            Assert.AreEqual(0, toast.PendingCount);
            toast.Advance(QuestToastUI.DURATION + 0.01f);
            Assert.IsFalse(toast.IsShowing);
            Assert.IsFalse(toast.gameObject.activeSelf);
        }

        private static void SetField(object target, string name, object value)
        {
            for (Type t = target.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null) continue;
                f.SetValue(target, value);
                return;
            }
            Assert.Fail($"Field {name} not found on {target.GetType().Name}");
        }
    }
}
