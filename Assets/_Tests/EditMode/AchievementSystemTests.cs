using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Achievement rework: 50+ achievements in categories, run constraints, set conditions, run tracker,
    /// meta sync and the slot schedule (1 early active slot + 1 passive from achievements, 3+3 from the Constellation).
    /// </summary>
    public class AchievementSystemTests
    {
        private SaveManager save;
        private AchievementManager manager;

        [SetUp]
        public void SetUp()
        {
            save = new SaveManager(new InMemorySaveStorage());
            manager = new AchievementManager(save);
        }

        [TearDown]
        public void TearDown()
        {
            save?.Dispose();
        }

        private static AchievementData Find(string id)
        {
            foreach (var a in Resources.LoadAll<AchievementData>("Achievements"))
            {
                if (a != null && a.id == id) return a;
            }
            Assert.Fail($"Achievement {id} not found");
            return null;
        }

        private bool Completed(string id) => save.Data.completedAchievements.Contains(id);

        private int Progress(string id)
        {
            save.Data.achievementProgress.TryGetValue(id, out int p);
            return p;
        }

        // ------------------------------------------------------------ catalog

        [Test]
        public void Catalog_Has50Plus_WithEveryCategory_LocalizationKeysAndIcons()
        {
            var all = manager.GetAllAchievements();
            Assert.AreEqual(56, all.Count);

            var categories = new HashSet<AchievementCategory>();
            var ids = new HashSet<string>();
            foreach (var a in all)
            {
                Assert.IsTrue(ids.Add(a.id), $"Duplicate id {a.id}");
                Assert.Greater(a.targetValue, 0, a.id);
                Assert.AreEqual($"ach.{a.id}.title", a.nameKey, a.id);
                Assert.AreEqual($"ach.{a.id}.desc", a.descriptionKey, a.id);
                Assert.IsNotNull(a.icon, $"{a.id} icon");
                Assert.IsNotNull(a.runConstraint, $"{a.id} runConstraint");
                if (a.runConstraint.HasAny)
                {
                    Assert.AreEqual(AchievementConditionType.SurviveSeconds, a.conditionType, $"{a.id}: constraints only apply to SurviveSeconds");
                }
                categories.Add(a.category);
            }

            Assert.IsFalse(ids.Contains("speedrun_w10"));
            Assert.IsFalse(ids.Contains("marathon_30"));

            foreach (AchievementCategory c in Enum.GetValues(typeof(AchievementCategory)))
            {
                Assert.IsTrue(categories.Contains(c), $"No achievements in category {c}");
            }
        }

        [Test]
        public void Catalog_UnlocksEveryLockedAbilityAndHero_Once()
        {
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<AbilityCatalog>("Assets/_ScriptableObjects/Abilities/AbilityCatalog.asset");
            var heroes = Resources.Load<HeroCatalog>("HeroCatalog");
            var lockedAbilities = new HashSet<string>();
            foreach (var ab in catalog.abilities) if (ab != null && !ab.unlockedByDefault) lockedAbilities.Add(ab.id);
            var lockedHeroes = new HashSet<string>();
            foreach (var h in heroes.heroes) if (h != null && !h.unlockedByDefault) lockedHeroes.Add(h.id);

            var rewardedAbilities = new List<string>();
            var rewardedHeroes = new List<string>();
            AchievementData allAbilities = null;
            foreach (var a in manager.GetAllAchievements())
            {
                if (a.rewardType == AchievementRewardType.UnlockAbility) rewardedAbilities.Add(a.rewardId);
                if (a.rewardType == AchievementRewardType.UnlockHero) rewardedHeroes.Add(a.rewardId);
                if (a.conditionType == AchievementConditionType.AbilitiesUnlocked) allAbilities = a;
            }

            CollectionAssert.AreEquivalent(lockedAbilities, rewardedAbilities);
            CollectionAssert.AreEquivalent(lockedHeroes, rewardedHeroes);
            Assert.IsNotNull(allAbilities);
            Assert.AreEqual(lockedAbilities.Count, allAbilities.targetValue, "'All abilities' must track the locked ability count");
        }

        [Test]
        public void Slots_AchievementsGiveOneEarlyActiveAndOnePassive_ConstellationGivesThreePlusThree()
        {
            int active = 0, passive = 0;
            foreach (var a in manager.GetAllAchievements())
            {
                if (a.rewardType == AchievementRewardType.UnlockActiveSlot) { active += a.rewardValue; Assert.AreEqual("first_mini_boss", a.id); }
                if (a.rewardType == AchievementRewardType.UnlockPassiveSlot) { passive += a.rewardValue; Assert.AreEqual("defeat_golem", a.id); }
            }
            Assert.AreEqual(1, active);
            Assert.AreEqual(1, passive);

            var early = Find("first_mini_boss");
            Assert.AreEqual(AchievementConditionType.DefeatMiniBosses, early.conditionType);
            Assert.AreEqual(1, early.targetValue, "The first active slot must come in the very first runs");

            var tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            float treeActive = 0f, treePassive = 0f;
            foreach (var node in tree.nodes)
            {
                treeActive += node.GetEffectValue(TalentEffectType.BonusActiveSlots);
                treePassive += node.GetEffectValue(TalentEffectType.BonusPassiveSlots);
            }
            Assert.AreEqual(3f, treeActive);
            Assert.AreEqual(3f, treePassive);
            Assert.AreEqual(AbilitySlotService.MAX_ACTIVE_SLOTS, AbilitySlotService.BASE_ACTIVE_SLOTS + active + (int)treeActive);
            Assert.AreEqual(AbilitySlotService.MAX_PASSIVE_SLOTS, AbilitySlotService.BASE_PASSIVE_SLOTS + passive + (int)treePassive);

            foreach (var node in tree.nodes)
            {
                bool slotStar = node.GetEffectValue(TalentEffectType.BonusActiveSlots) > 0f ||
                                node.GetEffectValue(TalentEffectType.BonusPassiveSlots) > 0f;
                if (!slotStar) continue;
                Assert.AreEqual(TalentNodeType.Key, node.nodeType, $"{node.id}: slot stars are key stars");
                Assert.AreEqual(TalentCurrency.Shards, node.Currency, $"{node.id}: shards only");
                Assert.GreaterOrEqual(node.shardCost, 4, $"{node.id}: slot stars must take several runs of shards");
            }
        }

        [Test]
        public void Slots_FirstMiniBossGrantsActive_GolemGrantsPassive()
        {
            using var slots = new AbilitySlotService(save);
            Assert.AreEqual(2, slots.MaxActiveSlots);
            manager.OnMiniBossDefeated();
            Assert.AreEqual(3, slots.MaxActiveSlots);
            Assert.AreEqual(2, slots.MaxPassiveSlots);
            manager.OnBossDefeated("golem");
            Assert.AreEqual(3, slots.MaxPassiveSlots);
        }

        // ------------------------------------------------------------ conditions

        [Test]
        public void SurviveSeconds_Constraints_FilterByAbilitiesHeroAndRerolls()
        {
            // Without a run snapshot constrained achievements never progress.
            manager.OnRunTimeSurvived(540);
            Assert.AreEqual(0, Progress("minimalist_w15"));
            Assert.AreEqual(0, Progress("knight_w30"));
            Assert.IsTrue(Completed("reach_wave_20"));

            manager.OnRunTimeSurvived(270, new AchievementRunContext("mage", 2, 0, false));
            Assert.IsFalse(Completed("minimalist_w15"), "Two active abilities break Minimalist");
            manager.OnRunTimeSurvived(270, new AchievementRunContext("mage", 1, 3, false));
            Assert.IsTrue(Completed("minimalist_w15"));

            manager.OnRunTimeSurvived(450, new AchievementRunContext("knight", 3, 1, true));
            Assert.IsFalse(Completed("fate_w25"), "Rerolls break Trust in Fate");
            Assert.IsFalse(Completed("pure_power_w20"), "A passive breaks Pure Power");
            manager.OnRunTimeSurvived(450, new AchievementRunContext("knight", 3, 0, false));
            Assert.IsTrue(Completed("fate_w25"));
            Assert.IsTrue(Completed("pure_power_w20"));

            manager.OnRunTimeSurvived(540, new AchievementRunContext("ranger", 3, 3, false));
            Assert.IsTrue(Completed("ranger_w30"));
            Assert.IsFalse(Completed("knight_w30"));
        }

        [Test]
        public void SetConditions_CountDistinctMembers_AndPersist()
        {
            var ctx = new AchievementRunContext("knight", 1, 1, false);
            manager.OnRunTimeSurvived(270, ctx);
            manager.OnRunTimeSurvived(360, ctx);
            Assert.AreEqual(1, Progress("all_heroes_w15"), "Same hero counts once");
            manager.OnRunTimeSurvived(269, new AchievementRunContext("mage", 1, 1, false));
            Assert.AreEqual(1, Progress("all_heroes_w15"), "Below the time threshold");
            Assert.IsTrue(manager.HasSetMember("all_heroes_w15", "knight"));

            foreach (string hero in new[] { "mage", "ranger", "necromancer" })
            {
                manager.OnRunTimeSurvived(270, new AchievementRunContext(hero, 1, 1, false));
            }
            Assert.IsTrue(Completed("all_heroes_w15"));

            manager.OnRunEventCompleted(RunEventType.GoldGoblin);
            manager.OnRunEventCompleted(RunEventType.GoldGoblin);
            Assert.AreEqual(1, Progress("all_wave_events"));
            Assert.AreEqual(2, Progress("gold_goblin_5"), "Gold Goblin catches are counted, not deduplicated");
            manager.OnRunEventCompleted(RunEventType.BloodMoon);
            Assert.AreEqual(2, Progress("all_wave_events"));
            Assert.AreEqual(2, Progress("gold_goblin_5"), "Other events don't count as goblins");
            manager.OnRunEventCompleted(RunEventType.Fog);
            Assert.AreEqual(3, Progress("all_wave_events"), "Fog is an event too (22.13)");
            manager.OnRunEventCompleted(RunEventType.EliteSurge);
            Assert.IsTrue(Completed("all_wave_events"), "4 different events complete Eventful");

            manager.OnReactionTriggered("steam", 1);
            manager.OnReactionTriggered("steam", 1);
            Assert.IsTrue(Completed("first_reaction"));
            Assert.AreEqual(1, Progress("unique_reactions_8"), "The same reaction counts once");

            // Set members survive a save round-trip.
            var storage = new InMemorySaveStorage();
            using var saveA = new SaveManager(storage);
            var mgrA = new AchievementManager(saveA);
            mgrA.OnRunEventCompleted(RunEventType.Fog);
            saveA.Save();
            using var saveB = new SaveManager(storage);
            var mgrB = new AchievementManager(saveB);
            mgrB.OnRunEventCompleted(RunEventType.Fog);
            saveB.Data.achievementProgress.TryGetValue("all_wave_events", out int events);
            Assert.AreEqual(1, events);
        }

        [Test]
        public void BossConditions_EnrageAndLowHp_AndShardRewards()
        {
            int shardsBefore = save.Data.bossShards;
            manager.OnBigBossKilled(beforeEnrage: false, heroHpPercent: 50f);
            Assert.IsFalse(Completed("boss_before_enrage"));
            Assert.IsFalse(Completed("boss_low_hp"));

            manager.OnBigBossKilled(beforeEnrage: true, heroHpPercent: 18f);
            Assert.IsTrue(Completed("boss_before_enrage"));
            Assert.IsTrue(save.IsAbilityUnlocked("EarthquakeSlam"));
            Assert.IsTrue(Completed("boss_low_hp"));

            manager.OnBossDefeated("necromancer");
            Assert.AreEqual(shardsBefore + Find("defeat_necromancer").rewardValue, save.Data.bossShards);
        }

        [Test]
        public void CoinRewards_AreDoubled()
        {
            Assert.AreEqual(200, Find("reach_wave_5").rewardValue);
            Assert.AreEqual(6000, Find("defeat_demon_lord").rewardValue);
            Assert.AreEqual(4000, Find("all_abilities").rewardValue);
            foreach (var a in manager.GetAllAchievements())
            {
                if (a.rewardType == AchievementRewardType.GiveCoins)
                {
                    Assert.GreaterOrEqual(a.rewardValue, 200, $"{a.id}: coin rewards were doubled (minimum 200)");
                }
            }
        }

        // ------------------------------------------------------------ run tracker & meta sync

        /// <summary>
        /// Task 6: the first reaction of each kind in a run reached the achievements through a growing HashSet of ids
        /// and a fresh "achievement|reaction" key string. A later run of the same session, with reactions the save
        /// already counted, must allocate nothing.
        /// </summary>
        [Test]
        public void RunTracker_FirstReactionsOfALaterRun_AllocateNothing()
        {
            var kinds = new[] { ProjectB.Elements.ReactionId.Steam, ProjectB.Elements.ReactionId.Explosion, ProjectB.Elements.ReactionId.Freeze };

            // Run 1: the save meets these reactions for the first time (progress entries, "first reaction" unlock).
            using (var bus = new GameEventBus())
            {
                var tracker = new AchievementRunTracker(bus, manager, new RunStatistics(), save);
                tracker.Start();
                foreach (var kind in kinds) bus.Publish(new ReactionTriggeredEvent(kind, Vector3.zero, false));
                tracker.Dispose();
            }
            Assert.AreEqual(kinds.Length, Progress("unique_reactions_8"));
            Assert.IsFalse(Completed("unique_reactions_8"), "The set achievement stays open, so a later run still checks it");

            // Run 2: a fresh tracker, as every GameLifetimeScope builds one.
            using (var bus = new GameEventBus())
            {
                var tracker = new AchievementRunTracker(bus, manager, new RunStatistics(), save);
                tracker.Start();
                var events = new ReactionTriggeredEvent[kinds.Length];
                for (int i = 0; i < kinds.Length; i++) events[i] = new ReactionTriggeredEvent(kinds[i], Vector3.zero, false);

                Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder must see a known allocation");
                GcAllocs.Begin();
                for (int i = 0; i < events.Length; i++)
                {
                    bus.Publish(events[i]);
                    bus.Publish(events[i]);
                }
                int allocations = GcAllocs.End();
                tracker.Dispose();

                Assert.AreEqual(kinds.Length, tracker.DistinctReactionsThisRun);
                Assert.AreEqual(0, allocations, "First reactions of a run must not allocate once the save knows them");
            }
            Assert.AreEqual(kinds.Length, Progress("unique_reactions_8"), "Known reactions are not counted twice");
            Assert.AreEqual(kinds.Length, Progress("reactions_in_run_5"), "Best distinct reactions in a run");
        }

        [Test]
        public void RunTracker_ForwardsBusEvents_AndTracksRunState()
        {
            using var bus = new GameEventBus();
            var stats = new RunStatistics();
            var tracker = new AchievementRunTracker(bus, manager, stats, save);
            tracker.Start();
            try
            {
                for (int i = 0; i < 500; i++) bus.Publish(new EnemyDiedEvent(Vector3.zero, null, wasElite: i < 30));
                Assert.IsTrue(Completed("kills_in_run_500"));
                Assert.IsTrue(Completed("elite_kills_30"));

                bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false, wasMiniBoss: true));
                Assert.IsTrue(Completed("first_mini_boss"));

                bus.Publish(new BossSpawnedEvent("golem", "Golem", 100, 100, false));
                bus.Publish(new BossEnragedEvent(Vector3.zero, "golem", 1));
                bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false, wasBoss: true, bossId: "golem"));
                Assert.IsFalse(Completed("boss_before_enrage"), "Enraged boss doesn't count");

                bus.Publish(new BarrelExplodedEvent(Vector3.zero, 3f, 12));
                Assert.IsTrue(Completed("barrel_strike"));

                bus.Publish(new UltimateActivatedEvent(HeroUltimateType.Shield));
                Assert.AreEqual(1, Progress("ultimates_50"));

                bus.Publish(new CardOfferShownEvent(2, null, null, null, 2, 2, isReroll: true));
                Assert.IsTrue(tracker.UsedReroll);
                save.Data.selectedHeroId = "knight";
                stats.Clock.Tick(450f, GameState.Playing);
                tracker.Tick();
                Assert.IsTrue(Completed("reach_wave_20"));
                Assert.IsFalse(Completed("fate_w25"), "A rerolled run cannot complete Trust in Fate");

                bus.Publish(new RunEndedEvent(10));
            }
            finally
            {
                tracker.Dispose();
            }
        }

        [Test]
        public void RunTracker_SurviveSeconds_TriggersFromRunClock()
        {
            using var bus = new GameEventBus();
            var clock = new RunClock();
            var stats = new RunStatistics(clock);
            var tracker = new AchievementRunTracker(bus, manager, stats, save, runClock: clock);
            tracker.Start();
            try
            {
                Assert.IsFalse(Completed("reach_wave_5"));
                Assert.IsFalse(Completed("reach_wave_10"));
                Assert.IsFalse(Completed("reach_wave_20"));
                Assert.IsFalse(Completed("reach_wave_35"));
                Assert.AreEqual(0, Progress("reach_wave_5"));

                clock.Tick(59.9f, GameState.Playing);
                tracker.Tick();
                Assert.IsFalse(Completed("reach_wave_5"));
                Assert.AreEqual(59, Progress("reach_wave_5"));

                clock.Tick(5f, GameState.Paused);
                clock.Tick(5f, GameState.LevelUp);
                tracker.Tick();
                Assert.AreEqual(59, Progress("reach_wave_5"), "Paused / LevelUp time must not advance survival progress");

                clock.Tick(0.2f, GameState.Playing);
                tracker.Tick();
                Assert.IsTrue(Completed("reach_wave_5"));

                clock.Tick(120f, GameState.Playing);
                tracker.Tick();
                Assert.IsTrue(Completed("reach_wave_10"));
                Assert.IsTrue(save.IsAbilityUnlocked("LaserTurret"));

                clock.Tick(180f, GameState.Playing);
                tracker.Tick();
                Assert.IsTrue(Completed("reach_wave_20"));
                Assert.IsTrue(save.IsHeroUnlocked("mage"));

                clock.Tick(240f, GameState.Playing);
                tracker.Tick();
                Assert.IsTrue(Completed("reach_wave_35"));
                Assert.IsTrue(save.IsAbilityUnlocked("VampiricFang"));

                clock.Tick(300f, GameState.Playing);
                tracker.Tick();
                Assert.IsTrue(Completed("reach_wave_60"));
            }
            finally
            {
                tracker.Dispose();
            }
        }

        [Test]
        public void RunTracker_NoDamageSeconds_ResetsOnHit_QuietStatusDamage_AndClockJump()
        {
            using var bus = new GameEventBus();
            var clock = new RunClock();
            var stats = new RunStatistics(clock);
            var heroGo = new GameObject("TestHeroHealth");
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(heroHealth, null);

            var tracker = new AchievementRunTracker(bus, manager, stats, save, heroHealth: heroHealth, runClock: clock);
            tracker.Start();
            try
            {
                clock.Tick(80f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(80, Progress("no_damage_5_waves"));
                Assert.IsFalse(Completed("no_damage_5_waves"));

                heroHealth.TakeDamage(5, "test_enemy");
                Assert.AreEqual(0, tracker.NoDamageSeconds);

                clock.Tick(20f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(20, tracker.NoDamageSeconds);
                Assert.IsFalse(Completed("no_damage_5_waves"));

                heroHealth.TakeStatusDamage(3, "test_burn", HeroDamageKind.Status);
                Assert.AreEqual(0, tracker.NoDamageSeconds, "Quiet status damage also resets the no-damage stretch");

                clock.Tick(80f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(80, tracker.NoDamageSeconds);

                clock.JumpTo(500f);
                tracker.Tick();
                Assert.AreEqual(0, tracker.NoDamageSeconds, "A clock jump resets the no-damage stretch instead of crediting skipped time");
                Assert.IsFalse(Completed("no_damage_5_waves"));

                clock.Tick(20f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(20, tracker.NoDamageSeconds);
                Assert.IsFalse(Completed("no_damage_5_waves"));

                clock.Tick(70f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(90, tracker.NoDamageSeconds);
                Assert.IsTrue(Completed("no_damage_5_waves"));
                Assert.IsTrue(save.IsAbilityUnlocked("CriticalLens"));

                clock.Tick(180f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(270, tracker.NoDamageSeconds);
                Assert.IsTrue(Completed("no_damage_15_waves"));
            }
            finally
            {
                tracker.Dispose();
                UnityEngine.Object.DestroyImmediate(heroGo);
            }
        }

        [Test]
        public void RunTracker_HeroesSurvivedSeconds_CountsEachHeroOncePerRun()
        {
            using var bus = new GameEventBus();
            var clock = new RunClock();
            var stats = new RunStatistics(clock);
            save.Data.selectedHeroId = "knight";
            var tracker = new AchievementRunTracker(bus, manager, stats, save, runClock: clock);
            tracker.Start();
            try
            {
                clock.Tick(269f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(0, Progress("all_heroes_w15"));

                clock.Tick(1f, GameState.Playing);
                tracker.Tick();
                Assert.AreEqual(1, Progress("all_heroes_w15"));
                Assert.IsTrue(manager.HasSetMember("all_heroes_w15", "knight"));

                for (int s = 271; s <= 350; s++)
                {
                    clock.Tick(1f, GameState.Playing);
                    tracker.Tick();
                }
                Assert.AreEqual(1, Progress("all_heroes_w15"), "Repeated ticks past threshold count the hero only once");
            }
            finally
            {
                tracker.Dispose();
            }
        }

        [Test]
        public void RunTracker_Ticking60SecondsOfRun_AllocatesNothing()
        {
            // Mark achievements below/inside 240..300s completed so steady-state progress updates don't fire one-off unlocks,
            // while leaving later SurviveSeconds achievements open so every whole second writes progress.
            foreach (string id in new[] { "reach_wave_5", "reach_wave_10", "minimalist_w15", "no_damage_5_waves", "no_damage_15_waves" })
            {
                save.CompleteAchievement(id, saveImmediately: false);
            }
            save.Data.selectedHeroId = "knight";
            save.Data.achievementSetEntries.Add("all_heroes_w15|knight");

            using var bus = new GameEventBus();
            var clock = new RunClock();
            clock.JumpTo(240f);
            var stats = new RunStatistics(clock);
            var tracker = new AchievementRunTracker(bus, manager, stats, save, runClock: clock);
            tracker.Start();
            try
            {
                // Warm up one tick outside the measured window.
                clock.Tick(1f / 60f, GameState.Playing);
                tracker.Tick();

                Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder must see a known allocation");
                GcAllocs.Begin();
                for (int i = 0; i < 60 * 60; i++)
                {
                    clock.Tick(1f / 60f, GameState.Playing);
                    tracker.Tick();
                }
                int allocations = GcAllocs.End();

                Assert.AreEqual(0, allocations, "60 seconds of AchievementRunTracker ticks must allocate nothing");
                Assert.AreEqual(300, Progress("reach_wave_20"));
            }
            finally
            {
                tracker.Dispose();
            }
        }

        [Test]
        public void AchievementItemUI_FormatsTimeProgressAsClock_AndCountsAsIntegers()
        {
            Assert.AreEqual("2:05", AchievementItemUI.FormatProgressValue(AchievementConditionType.SurviveSeconds, 125));
            Assert.AreEqual("1:30", AchievementItemUI.FormatProgressValue(AchievementConditionType.NoDamageSeconds, 90));
            Assert.AreEqual("2", AchievementItemUI.FormatProgressValue(AchievementConditionType.HeroesSurvivedSeconds, 2));
            Assert.AreEqual("3", AchievementItemUI.FormatProgressValue(AchievementConditionType.UniqueRunEvents, 3));
        }

        [Test]
        public void MetaSync_CountsRunsStarsKeyStarsLevelsGiftDaysAndAbilities()
        {
            var tree = new TalentTreeManager(save);
            var sync = new MetaAchievementSync(manager, save, tree);

            save.Data.totalRuns = 25;
            save.SetTalentLevel("def_hp", 10, saveImmediately: false);
            save.SetTalentLevel("atk_damage", 10, saveImmediately: false);
            save.SetTalentLevel("loot_magnet", 5, saveImmediately: false);
            save.SetTalentLevel("abl_ult_cooldown", 1, saveImmediately: false);
            save.SetTalentLevel("abl_active_1", 1, saveImmediately: false);
            save.Data.giftDays = 7;
            int lockedAbilityTarget = Find("all_abilities").targetValue;
            for (int i = 0; i < lockedAbilityTarget; i++) save.Data.unlockedAbilityIds.Add("ability_" + i);

            int shardsBefore = save.Data.bossShards;
            sync.Sync();

            Assert.IsTrue(Completed("play_25_runs"));
            Assert.IsTrue(Completed("first_talent"));
            Assert.AreEqual(5, Progress("talents_15"), "Stars with level ≥ 1, Origin excluded");
            Assert.IsTrue(Completed("first_keystone"));
            Assert.AreEqual(shardsBefore + Find("first_keystone").rewardValue, save.Data.bossShards);
            Assert.IsTrue(Completed("meta_levels_25"));
            Assert.IsTrue(Completed("daily_7"), "Gifts opened on 7 different days");
            Assert.IsTrue(Completed("all_abilities"));

            // Idempotent.
            int completed = save.Data.completedAchievements.Count;
            sync.Sync();
            Assert.AreEqual(completed, save.Data.completedAchievements.Count);
            tree.Dispose();
        }
    }
}
