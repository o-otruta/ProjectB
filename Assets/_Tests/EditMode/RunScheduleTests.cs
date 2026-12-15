using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    /// <summary>The run schedule by run time (plan 22.1c): roster, scaling, FTUE windows and formations.</summary>
    public class RunScheduleTests
    {
        private const string EnemyRulesPath = "Assets/_ScriptableObjects/EnemyRulesConfig.asset";
        private readonly List<Object> tracked = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();
            Physics.SyncTransforms();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        private static RunScheduleConfig LoadForest()
        {
            var schedule = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(schedule, "RunSchedule_Forest must live in Resources/RunSchedules");
            return schedule;
        }

        [Test]
        public void IceWasteReservesTheTwoHailSlots_AndTheirTimesDoNotJitter()
        {
            var ice = Resources.Load<RunScheduleConfig>("RunSchedules/RunSchedule_Ice");
            var clock = new RunClock();
            var bus = new GameEventBus();
            var timeline = new RunTimeline(new RunScheduleProvider(ice), clock, bus);
            var times = new List<float>();
            bus.Subscribe<RunBeatEvent>(beat =>
            {
                if (beat.Kind == RunBeatKind.EventSlot && ice.eventSlots[beat.Index].reservedEvent == RunEventType.Hail)
                    times.Add(beat.Seconds);
            });
            timeline.Reseed(424242);
            clock.Tick(850f, GameState.Playing);
            timeline.Advance();
            CollectionAssert.AreEqual(new[] { 330f, 660f }, times);
            Assert.That(System.Array.FindAll(ice.eventPool, entry => entry.type == RunEventType.Hail && entry.reservedOnly),
                Has.Length.EqualTo(1));
            foreach (string other in new[] { "RunSchedule_Forest", "RunSchedule_Swamp" })
                Assert.IsFalse(System.Array.Exists(Resources.Load<RunScheduleConfig>("RunSchedules/" + other).eventPool,
                    entry => entry.type == RunEventType.Hail));
        }

        private static (EnemyRulesConfig wave, DensityCurveConfig density) LoadWaveData()
        {
            var wave = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>(EnemyRulesPath);
            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(wave);
            Assert.IsNotNull(density);
            return (wave, density);
        }

        // The first map's roster (22.3b, decision 23): asset, tier, debut (s), weight — brief 22.3, table 6.1.
        private static readonly (string asset, EnemyTier tier, float debut, float weight)[] ForestRoster =
        {
            ("SlimeData", EnemyTier.Fodder, 0f, 1.4f),
            ("BatData", EnemyTier.Fodder, 35f, 0.6f),
            ("GoblinRaiderData", EnemyTier.Fodder, 70f, 0.8f),
            ("OilSlimeData", EnemyTier.Regular, 105f, 1.6f),
            ("BombSlimeData", EnemyTier.Regular, 140f, 1.0f),
            ("OrcChargerData", EnemyTier.Heavy, 180f, 1.0f),
            ("ShieldOrcData", EnemyTier.Heavy, 300f, 0.9f),
            ("GoblinData", EnemyTier.Regular, 405f, 1.0f),
            ("GoblinShamanData", EnemyTier.Regular, 525f, 0.8f),
            ("SplitterSlimeData", EnemyTier.Regular, 630f, 0.9f),
            ("SiegeGolemiteData", EnemyTier.Heavy, 705f, 0.8f),
        };

        [Test]
        public void ForestRoster_ElevenEnemies_AtTheirMoments_WithTheirTiersAndWeights()
        {
            RunScheduleConfig s = LoadForest();
            Assert.AreEqual(ForestRoster.Length, s.enemies.Length, "Eleven enemies on the first map");
            for (int i = 0; i < ForestRoster.Length; i++)
            {
                var (asset, tier, debut, weight) = ForestRoster[i];
                RunEnemyEntry e = s.enemies[i];
                Assert.IsNotNull(e.enemy, $"entry {i} ({asset})");
                Assert.AreEqual(asset, e.enemy.name, $"entry {i}");
                Assert.AreEqual(tier, e.enemy.tier, asset);
                Assert.AreEqual(debut, e.debutSeconds, 1e-3f, asset);
                Assert.AreEqual(0f, e.endSeconds, asset + " stays to the end of the run");
                Assert.AreEqual(weight, e.spawnWeight, 1e-4f, asset);
            }

            var roster = new EnemyRoster(s);
            var buffer = new List<RunEnemyEntry>();
            Assert.AreEqual(6, roster.Collect(180f, buffer), "Six types by 3:00");
            Assert.AreEqual(11, roster.Collect(705f, buffer), "All eleven by 11:45");
            Assert.AreEqual(5, roster.Collect(179.9f, buffer));
        }

        [Test]
        public void SwampRosterAndPools_UseTheSwampEnemiesAndSkeletonCorridor()
        {
            var forest = LoadForest();
            var swamp = Resources.Load<RunScheduleConfig>("RunSchedules/RunSchedule_Swamp");
            var (_, density) = LoadWaveData();
            var expectedRoster = new[]
            {
                "SkeletonData", "BatData", "ToxicSlimeData", "SwampZombieData", "BloatedCorpseData", "OrcChargerData",
                "ShieldOrcData", "SkeletonArcherData", "VoidSummonerData", "BogWitchData", "BoneGolemData"
            };
            Assert.AreEqual(expectedRoster.Length, swamp.enemies.Length);
            for (int i = 0; i < expectedRoster.Length; i++)
            {
                Assert.AreEqual(expectedRoster[i], swamp.enemies[i].enemy.name);
                Assert.AreEqual(forest.enemies[i].debutSeconds, swamp.enemies[i].debutSeconds);
                Assert.IsNotNull(swamp.enemies[i].enemy.modelPrefab);
            }
            Assert.AreEqual(EnemyTier.Regular, swamp.enemies[3].enemy.tier);
            Assert.Less(swamp.enemies[3].enemy.speed, forest.enemies[2].enemy.speed);
            Assert.Greater(swamp.enemies[3].enemy.hp, forest.enemies[2].enemy.hp);

            IReadOnlyList<SpawnPatternData> forestPatterns = RunScheduleConfig.FormationsFor(forest, density);
            IReadOnlyList<SpawnPatternData> swampPatterns = RunScheduleConfig.FormationsFor(swamp, density);
            Assert.AreEqual(forestPatterns.Count, swampPatterns.Count);
            for (int i = 0; i < forestPatterns.Count; i++)
            {
                var forestPattern = forestPatterns[i];
                var swampPattern = swampPatterns[i];
                if (forestPattern.patternId == "goblin_corridor")
                {
                    Assert.AreEqual("skeleton_corridor", swampPattern.patternId);
                    Assert.AreSame(swamp.enemies[0].enemy, swampPattern.overrideEnemy);
                    Assert.AreEqual(forestPattern.minMinute, swampPattern.minMinute);
                }
                else Assert.AreSame(forestPattern, swampPattern);
            }

            var poolRoster = new List<EnemyData>();
            EnemyPoolRoster.Collect(swamp, density, null, poolRoster);
            CollectionAssert.Contains(poolRoster, swamp.enemies[0].enemy);
            CollectionAssert.DoesNotContain(poolRoster, forest.enemies[2].enemy, "The forest corridor does not warm its goblins on the swamp");
        }

        [Test]
        public void IceWasteSchedule_HasElevenSlots_ScaledCurves_AndFrostLichAtFifteenMinutes()
        {
            var forest = LoadForest();
            var swamp = Resources.Load<RunScheduleConfig>("RunSchedules/RunSchedule_Swamp");
            var ice = Resources.Load<RunScheduleConfig>("RunSchedules/RunSchedule_Ice");
            var (_, density) = LoadWaveData();
            Assert.IsNotNull(swamp, "RunSchedule_Swamp");
            Assert.IsNotNull(ice, "RunSchedule_Ice");

            Assert.IsNotNull(ice.boss);
            Assert.AreEqual("FrostLichBossData", ice.boss.name);
            Assert.AreEqual(900f, ice.bossTimeSeconds, 1e-3f);
            Assert.AreEqual(swamp.bossHpMultiplier, ice.bossHpMultiplier, 1e-4f);
            Assert.AreEqual(swamp.bossDamageMultiplier, ice.bossDamageMultiplier, 1e-4f);
            Assert.AreEqual(swamp.bossFodderShare, ice.bossFodderShare, 1e-4f);
            Assert.AreEqual(swamp.victoryCoinMultiplier, ice.victoryCoinMultiplier, 1e-4f);

            var expectedRoster = new (string asset, float debut, float weight)[]
            {
                ("SnowlingData", 0f, 1.4f),
                ("BatData", 35f, 0.6f),
                ("FrostSlimeData", 70f, 0.8f),
                ("YetiData", 105f, 1.6f),
                ("FrostWispData", 140f, 1.0f),
                ("OrcChargerData", 180f, 1.0f),
                ("ShieldOrcData", 300f, 0.9f),
                ("SnowmanArcherData", 405f, 1.0f),
                ("VoidSummonerData", 525f, 0.8f),
                ("IceMageData", 630f, 0.9f),
                ("IceGolemData", 705f, 0.8f),
            };
            Assert.AreEqual(expectedRoster.Length, ice.enemies.Length);
            for (int i = 0; i < expectedRoster.Length; i++)
            {
                var (asset, debut, weight) = expectedRoster[i];
                RunEnemyEntry e = ice.enemies[i];
                Assert.IsNotNull(e.enemy, asset);
                Assert.AreEqual(asset, e.enemy.name, $"slot {i}");
                Assert.IsNotNull(e.enemy.modelPrefab, asset);
                Assert.AreEqual(debut, e.debutSeconds, 1e-3f, asset);
                Assert.AreEqual(0f, e.endSeconds, 1e-3f, asset);
                Assert.AreEqual(weight, e.spawnWeight, 1e-4f, asset);
            }

            Assert.AreEqual(EnemyTier.Regular, ice.enemies[3].enemy.tier);
            Assert.Less(ice.enemies[3].enemy.speed, ice.enemies[0].enemy.speed);
            Assert.Greater(ice.enemies[3].enemy.hp, ice.enemies[0].enemy.hp);

            Assert.AreEqual(GroundMarkKind.None, ice.enemies[0].enemy.deathMark, "Snowling leaves no death mark");
            Assert.AreEqual(GroundMarkKind.Slime, ice.enemies[2].enemy.deathMark, "Frost Slime leaves a slime mark");
            Assert.AreEqual(GroundMarkKind.None, ice.enemies[3].enemy.deathMark, "Yeti leaves no death mark");
            Assert.AreEqual(GroundMarkKind.None, ice.enemies[7].enemy.deathMark, "Snowman Archer leaves no death mark");
            Assert.AreEqual(GroundMarkKind.None, ice.enemies[9].enemy.deathMark, "Ice Mage leaves no death mark");
            Assert.AreEqual(GroundMarkKind.None, ice.enemies[10].enemy.deathMark, "Ice Golem leaves no death mark");

            IReadOnlyList<SpawnPatternData> forestPatterns = RunScheduleConfig.FormationsFor(forest, density);
            IReadOnlyList<SpawnPatternData> icePatterns = RunScheduleConfig.FormationsFor(ice, density);
            Assert.AreEqual(forestPatterns.Count, icePatterns.Count);
            for (int i = 0; i < forestPatterns.Count; i++)
            {
                var forestPattern = forestPatterns[i];
                var icePattern = icePatterns[i];
                if (forestPattern.patternId == "goblin_corridor")
                {
                    Assert.AreEqual("snowling_corridor", icePattern.patternId);
                    Assert.AreSame(ice.enemies[0].enemy, icePattern.overrideEnemy);
                    Assert.AreEqual(forestPattern.minMinute, icePattern.minMinute);
                    Assert.AreEqual(forestPattern.streamDuration, icePattern.streamDuration);
                    Assert.AreEqual(forestPattern.streamBatchInterval, icePattern.streamBatchInterval);
                    Assert.AreEqual(forestPattern.streamBatchSize, icePattern.streamBatchSize);
                    Assert.AreEqual(forestPattern.hpScale, icePattern.hpScale);
                    Assert.AreEqual(forestPattern.allowElite, icePattern.allowElite);
                }
                else Assert.AreSame(forestPattern, icePattern);
            }

            AssertScaledCurve(swamp.hpByMinute, ice.hpByMinute, 1.2f, "hpByMinute");
            AssertScaledCurve(swamp.damageByMinute, ice.damageByMinute, 1.15f, "damageByMinute");
            foreach (float sec in new[] { 0f, 30f, 120f, 240f, 360f, 480f, 600f, 720f, 840f, 900f })
            {
                AssertRelative(swamp.EvaluateHp(sec) * 1.2f, ice.EvaluateHp(sec), 1e-4f, $"EvaluateHp({sec})");
                AssertRelative(swamp.EvaluateDamage(sec) * 1.15f, ice.EvaluateDamage(sec), 1e-4f, $"EvaluateDamage({sec})");
            }

            var poolRoster = new List<EnemyData>();
            EnemyPoolRoster.Collect(ice, density, null, poolRoster);
            for (int i = 0; i < ice.enemies.Length; i++)
            {
                CollectionAssert.Contains(poolRoster, ice.enemies[i].enemy);
            }
            foreach (string replaced in new[] { "GoblinRaiderData", "ToxicSlimeData", "SwampZombieData", "SkeletonArcherData", "BogWitchData", "BoneGolemData" })
            {
                var gone = AssetDatabase.LoadAssetAtPath<EnemyData>($"Assets/_ScriptableObjects/Enemies/{replaced}.asset");
                CollectionAssert.DoesNotContain(poolRoster, gone, $"{replaced} should not warm on Ice Waste");
            }
        }

        private static void AssertScaledCurve(AnimationCurve expectedBase, AnimationCurve actual, float factor, string label)
        {
            Assert.AreEqual(expectedBase.length, actual.length, label + " key count");
            Keyframe[] baseKeys = expectedBase.keys;
            Keyframe[] actualKeys = actual.keys;
            for (int i = 0; i < baseKeys.Length; i++)
            {
                Assert.AreEqual(baseKeys[i].time, actualKeys[i].time, 1e-4f, $"{label}[{i}].time");
                AssertRelative(baseKeys[i].value * factor, actualKeys[i].value, 1e-4f, $"{label}[{i}].value");
                AssertRelative(baseKeys[i].inTangent * factor, actualKeys[i].inTangent, 1e-4f, $"{label}[{i}].inTangent");
                AssertRelative(baseKeys[i].outTangent * factor, actualKeys[i].outTangent, 1e-4f, $"{label}[{i}].outTangent");
            }
        }

        [Test]
        public void ForestRoster_SkeletonVoidSummonerAndFrostWisp_LeftTheMap_ButStayInTheProject()
        {
            RunScheduleConfig s = LoadForest();
            foreach (string gone in new[] { "SkeletonData", "VoidSummonerData", "FrostWispData" })
            {
                var data = AssetDatabase.LoadAssetAtPath<EnemyData>($"Assets/_ScriptableObjects/Enemies/{gone}.asset");
                Assert.IsNotNull(data, $"{gone} stays for maps 2-4");
                Assert.IsNotNull(data.modelPrefab, $"{gone} keeps its prefab");
                foreach (RunEnemyEntry e in s.enemies)
                {
                    Assert.AreNotSame(data, e.enemy, $"{gone} left the forest");
                }
            }
        }

        [Test]
        public void ForestFormations_BatRingAndGoblinCorridor_BringMapEnemies()
        {
            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            RunScheduleConfig s = LoadForest();
            var roster = new EnemyRoster(s);

            SpawnPatternData ring = Find(density, "bat_ring");
            Assert.AreEqual(SpawnFormationType.Ring, ring.formationType);
            Assert.AreEqual("BatData", ring.overrideEnemy != null ? ring.overrideEnemy.name : null);
            Assert.AreEqual(1f, ring.minMinute, 1e-4f);
            Assert.AreEqual(1f, ring.weight, 1e-4f);
            Assert.AreEqual(16, ring.EvaluateCount(1f));
            Assert.AreEqual(32, ring.EvaluateCount(15f));
            Assert.AreEqual(15f, ring.minRadius, 1e-4f);
            Assert.IsTrue(ring.ignoreTierMultipliers);
            Assert.IsFalse(ring.allowElite);
            Assert.AreEqual(90f, ring.cooldownSeconds, 1e-4f);
            Assert.IsTrue(roster.IsAvailable(ring.overrideEnemy, ring.minMinute * 60f), "The bat is on the map before its ring");

            SpawnPatternData corridor = Find(density, "goblin_corridor");
            Assert.AreEqual(SpawnFormationType.Corridor, corridor.formationType);
            Assert.IsTrue(corridor.IsStream);
            Assert.AreEqual("GoblinRaiderData", corridor.overrideEnemy != null ? corridor.overrideEnemy.name : null);
            Assert.AreEqual(5.5f, corridor.minMinute, 1e-4f);
            Assert.AreEqual(0.8f, corridor.weight, 1e-4f);
            Assert.AreEqual(12f, corridor.streamDuration, 1e-4f);
            Assert.AreEqual(0.3f, corridor.streamBatchInterval, 1e-4f);
            Assert.AreEqual(2, corridor.streamBatchSize);
            Assert.AreEqual(3.5f, corridor.corridorHalfWidth, 1e-4f);
            Assert.AreEqual(0.55f, corridor.hpScale, 1e-4f);
            Assert.IsFalse(corridor.allowElite);
            Assert.AreEqual(120f, corridor.cooldownSeconds, 1e-4f);
            Assert.IsTrue(roster.IsAvailable(corridor.overrideEnemy, corridor.minMinute * 60f), "The raider is on the map before its corridor");
        }

        [Test]
        public void ForestEventStream_SixSlots_FourEventsAndTwoMutators_ThreeEventsInThePool()
        {
            RunScheduleConfig s = LoadForest();
            float[] seconds = { 90f, 200f, 350f, 555f, 660f, 800f };
            RunEventSlotKind[] kinds =
            {
                RunEventSlotKind.Event, RunEventSlotKind.Event, RunEventSlotKind.Event,
                RunEventSlotKind.Mutator, RunEventSlotKind.Event, RunEventSlotKind.Mutator
            };
            Assert.AreEqual(seconds.Length, s.eventSlots.Length);
            for (int i = 0; i < seconds.Length; i++)
            {
                Assert.AreEqual(seconds[i], s.eventSlots[i].seconds, 1e-3f, $"slot {i + 1}");
                Assert.AreEqual(kinds[i], s.eventSlots[i].kind, $"slot {i + 1}");
            }
            Assert.AreEqual(10f, s.eventSlotJitterSeconds, 1e-4f);

            Assert.AreEqual(3, s.eventPool.Length, "Gold Goblin, Blood Moon, Elite Ambush");
            AssertPool(s, RunEventType.GoldGoblin, 60f);
            AssertPool(s, RunEventType.BloodMoon, 60f);
            AssertPool(s, RunEventType.EliteAmbush, 300f);
        }

        private static void AssertPool(RunScheduleConfig s, RunEventType type, float fromSeconds)
        {
            foreach (RunEventPoolEntry e in s.eventPool)
            {
                if (e.type != type) continue;
                Assert.AreEqual(fromSeconds, e.fromSeconds, 1e-3f, type.ToString());
                return;
            }
            Assert.Fail($"{type} missing from the event pool");
        }

        [Test]
        public void Formations_UnlockByRunMinute()
        {
            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(density);
            Assert.IsNotEmpty(density.patterns);
            foreach (SpawnPatternData p in density.patterns)
            {
                Assert.IsFalse(p.IsActiveAt(p.minMinute - 0.01f), $"{p.patternId} before its minute");
                Assert.IsTrue(p.IsActiveAt(p.minMinute), $"{p.patternId} at its minute");
                Assert.GreaterOrEqual(p.EvaluateCount(14f), p.EvaluateCount(1f), $"{p.patternId} grows with the run");
            }
            // The earliest formations come at 0:19, the stampede at 1:33 (the starts of the former waves 2 and 6).
            Assert.AreEqual(19f / 60f, Find(density, "arc_wall").minMinute, 0.002f);
            Assert.AreEqual(93.2f / 60f, Find(density, "stampede").minMinute, 0.002f);
        }

        [Test]
        public void Roster_EnemyJoinsAtItsDebut_AndLeavesAfterItsEnd()
        {
            var early = CreateEnemy("RosterEarly");
            var late = CreateEnemy("RosterLate");
            var exploder = Track(ScriptableObject.CreateInstance<ExploderEnemyData>());
            exploder.name = "RosterExploder";
            var schedule = CreateSchedule(
                new RunEnemyEntry { enemy = early, debutSeconds = 0f, endSeconds = 60f, spawnWeight = 1f },
                new RunEnemyEntry { enemy = late, debutSeconds = 30f, spawnWeight = 1f },
                new RunEnemyEntry { enemy = exploder, debutSeconds = 0f, spawnWeight = 5f });
            var roster = new EnemyRoster(schedule);
            var buffer = new List<RunEnemyEntry>();

            Assert.AreEqual(2, roster.Collect(29.9f, buffer));
            Assert.IsFalse(roster.IsAvailable(late, 29.9f));
            Assert.IsTrue(roster.IsAvailable(late, 30f));
            Assert.AreEqual(3, roster.Collect(45f, buffer));
            Assert.IsFalse(roster.IsAvailable(early, 60.1f), "An enemy leaves the mix after its end");
            Assert.AreEqual(2, roster.Collect(61f, buffer));

            // Mini-bosses and shrine elites are never exploders while another enemy is available.
            for (int i = 0; i <= 20; i++)
            {
                Assert.AreNotSame(exploder, roster.SelectMiniBossEnemy(45f, i / 20f));
            }
            Assert.AreSame(early, roster.Select(10f, 0f).enemy, "Roll 0 picks the first available entry");
        }

        [Test]
        public void NewEnemy_AppearsFromItsMoment_ByItsWeight_WithoutAnIntroShare()
        {
            var old = CreateEnemy("MixOldSlime");
            var debut = CreateEnemy("MixDebutSkeleton");
            var schedule = CreateSchedule(
                new RunEnemyEntry { enemy = old, debutSeconds = 0f, spawnWeight = 1f },
                new RunEnemyEntry { enemy = debut, debutSeconds = 60f, spawnWeight = 0.2f });

            int beforeDebut = SpawnMix(schedule, debut, clockSeconds: 30f, out int aliveBefore);
            Assert.GreaterOrEqual(aliveBefore, 150);
            Assert.AreEqual(0, beforeDebut, "No enemy spawns before its debut");

            int afterDebut = SpawnMix(schedule, debut, clockSeconds: 61f, out int aliveAfter);
            Assert.GreaterOrEqual(aliveAfter, 150);
            float share = afterDebut / (float)aliveAfter;
            // Weight 0.2 against 1.0: about 1/6, not the old intro share of ~50 %.
            Assert.AreEqual(0.2f / 1.2f, share, 0.08f, $"Debut share must follow the weight, got {share:P0} of {aliveAfter}");
        }

        [Test]
        public void FtueWindows_ByRunTime_OnlyInTheFirstRun()
        {
            RunScheduleConfig s = LoadForest();
            var modifiers = new EnemyRuntimeModifiers();
            var clock = new RunClock();
            var scaling = new EnemyScaling(new RunScheduleProvider(s), clock, modifiers);

            clock.JumpTo(5f);
            Assert.IsTrue(scaling.IsFtueWindow(isFtueRun: true));
            Assert.IsFalse(scaling.IsFtueWindow(isFtueRun: false), "Outside the first run the windows do nothing");
            Assert.IsTrue(scaling.TryGetFtueWindow(true, out RunFtueWindow first));
            Assert.AreEqual(s.ftueWindows[0].targetAlive, first.targetAlive);

            scaling.GetDifficulty(true, out float ftueHp, out float ftueDmg);
            scaling.GetDifficulty(false, out float hp, out float dmg);
            Assert.AreEqual(hp * s.ftueWindows[0].hpMultiplier, ftueHp, 1e-4f);
            Assert.AreEqual(dmg * s.ftueWindows[0].damageMultiplier, ftueDmg, 1e-4f);

            clock.JumpTo(s.ftueWindows[0].endSeconds + 1f);
            Assert.IsTrue(scaling.TryGetFtueWindow(true, out RunFtueWindow second));
            Assert.AreEqual(s.ftueWindows[1].targetAlive, second.targetAlive);

            clock.JumpTo(s.ftueWindows[s.ftueWindows.Length - 1].endSeconds + 0.01f);
            Assert.IsFalse(scaling.IsFtueWindow(true), "The first run is normal after its last window");
            scaling.GetDifficulty(true, out float laterHp, out _);
            scaling.GetDifficulty(false, out float laterHpNormal, out _);
            Assert.AreEqual(laterHpNormal, laterHp, 1e-5f);

            // Elites come back once the windows are over.
            clock.JumpTo(600f);
            Assert.Greater(scaling.GetEliteChance(true), 0f);
        }

        [Test]
        public void Scaling_AppliesTheMutator_AndThePinnedMoment()
        {
            RunScheduleConfig s = LoadForest();
            var modifiers = new EnemyRuntimeModifiers();
            var clock = new RunClock();
            var scaling = new EnemyScaling(new RunScheduleProvider(s), clock, modifiers);

            clock.JumpTo(400f);
            scaling.GetDifficulty(false, out float hp, out _);
            Assert.AreEqual(s.EvaluateHp(400f), hp, 1e-5f);
            Assert.AreEqual(s.EvaluateCoin(400f), scaling.CoinMultiplier, 1e-5f);
            Assert.AreEqual(s.EvaluateXp(400f), scaling.XpMultiplier, 1e-5f);
            Assert.AreEqual(s.EvaluateCoinChance(400f), scaling.CoinChanceMultiplier, 1e-5f);
            Assert.AreEqual(s.EvaluateEliteChance(400f), scaling.GetEliteChance(false), 1e-5f);

            scaling.PinSeconds(100f);
            Assert.AreEqual(100f, scaling.Seconds, "The attract fight holds its staged moment");
            scaling.PinSeconds(-1f);
            Assert.AreEqual(400f, scaling.Seconds);
        }

        [Test]
        public void TimeJump_MovesTheClock_SoScalingFollows()
        {
            var (wave, density) = LoadWaveData();
            var bus = new GameEventBus();
            var hh = Track(new GameObject("JumpHero")).AddComponent<HeroHealth>();
            hh.Construct(new HeroRuntimeStats(), bus, null);
            var wm = Track(new GameObject("JumpWaveMgr", typeof(EnemySpawner))).GetComponent<EnemySpawner>();
            typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(wm, wave);
            wm.Construct(hh, null, bus, null, null, null, null, null, null, null, null, null, density);
            var clock = new RunClock();
            var director = new SpawnDirector(wm, density, runClock: clock);
            director.Initialize();

            director.OnJumpTo(357f);
            Assert.AreEqual(357f, clock.Seconds, 1e-3f);
            wm.Scaling.GetDifficulty(false, out float hp, out float dmg);
            RunScheduleConfig s = wm.Scaling.Schedule;
            Assert.AreEqual(s.EvaluateHp(clock.Seconds), hp, 1e-5f);
            Assert.AreEqual(s.EvaluateDamage(clock.Seconds), dmg, 1e-5f);
        }

        [Test]
        public void ScalingAndRoster_HotPath_ZeroGcAllocations()
        {
            RunScheduleConfig s = LoadForest();
            var modifiers = new EnemyRuntimeModifiers();
            var clock = new RunClock();
            var scaling = new EnemyScaling(new RunScheduleProvider(s), clock, modifiers);
            EnemyRoster roster = scaling.Roster;
            var buffer = new List<RunEnemyEntry>(32);
            EnemyData probe = s.enemies[0].enemy;

            float sink = 0f;
            void Run()
            {
                for (int i = 0; i < 200; i++)
                {
                    clock.JumpTo(i * 4.5f);
                    scaling.GetDifficulty(i % 2 == 0, out float hp, out float dmg);
                    sink += hp + dmg + scaling.GetEliteChance(false) + scaling.CoinMultiplier + scaling.XpMultiplier + scaling.CoinChanceMultiplier;
                    sink += roster.Collect(scaling.Seconds, buffer);
                    sink += roster.IsAvailable(probe, scaling.Seconds) ? 1f : 0f;
                    sink += roster.SelectMiniBossEnemy(scaling.Seconds, i / 200f) != null ? 1f : 0f;
                    sink += roster.Select(scaling.Seconds, 0.5f) != null ? 1f : 0f;
                    sink += scaling.IsFtueWindow(true) ? 1f : 0f;
                }
            }

            Run();
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            Run();
            int allocations = GcAllocs.End();
            Assert.Greater(sink, 0f);
            Assert.AreEqual(0, allocations, "Scaling and roster queries must not allocate");
        }

        private int SpawnMix(RunScheduleConfig schedule, EnemyData counted, float clockSeconds, out int alive)
        {
            EnemyRulesConfig asset = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>(EnemyRulesPath);
            EnemyRulesConfig cfg = Track(Object.Instantiate(asset));
            cfg.maxActiveEnemies = 300;
            cfg.bosses = new List<BossData>();

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 200f), new Keyframe(10f, 200f));
            density.fodderPackMin = 1;
            density.fodderPackMax = 1;
            density.patterns = new List<SpawnPatternData>();
            density.initialStartDelay = 0f;

            var bus = new GameEventBus();
            var hh = Track(new GameObject("MixHero")).AddComponent<HeroHealth>();
            hh.Construct(new HeroRuntimeStats(), bus, null);
            var wm = Track(new GameObject("MixWaveMgr", typeof(EnemySpawner))).GetComponent<EnemySpawner>();
            typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(wm, cfg);
            wm.Construct(hh, null, bus, null, null, null, null, null, null, null, null, null, density);
            wm.SetRunSchedule(schedule);
            wm.EnsurePoolsInitialized();
            wm.SpawnRng.Reseed(2210);

            var clock = new RunClock();
            clock.JumpTo(clockSeconds);
            var director = new SpawnDirector(wm, density, runClock: clock);
            director.Initialize();
            for (int i = 0; i < 60 && wm.Registry.Count < 200; i++) director.TickWithDeltaTime(0.1f);

            int count = 0;
            foreach (EnemyBase e in wm.Registry.Enemies)
            {
                if (e.EnemyData == counted) count++;
            }
            alive = wm.Registry.Count;

            var buffer = new List<EnemyBase>(wm.Registry.Enemies);
            for (int i = 0; i < buffer.Count; i++) wm.DespawnTrackedEnemy(buffer[i]);
            return count;
        }

        private RunScheduleConfig CreateSchedule(params RunEnemyEntry[] entries)
        {
            var schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            schedule.enemies = entries;
            return schedule;
        }

        private EnemyData CreateEnemy(string name)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.name = name;
            data.tier = EnemyTier.Fodder;
            data.hp = 20;
            data.speed = 4f;
            data.contactDamage = 5;
            data.xpDrop = 2;
            return data;
        }

        private static SpawnPatternData Find(DensityCurveConfig density, string id)
        {
            foreach (SpawnPatternData p in density.patterns)
            {
                if (p != null && p.patternId == id) return p;
            }
            Assert.Fail($"Pattern {id} missing");
            return null;
        }

        private static void AssertRelative(float expected, float actual, float tolerance, string label)
        {
            Assert.AreEqual(expected, actual, Mathf.Abs(expected) * tolerance + 1e-4f, label);
        }
    }
}
