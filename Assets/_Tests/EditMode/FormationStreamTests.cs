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
    /// <summary>
    /// Stream formations (22.3b): the goblin corridor pours in along one side in batches for its seconds, through
    /// <see cref="FormationStreamRunner"/>; no banner, no event slot, never in the boss fight, no allocations per frame.
    /// </summary>
    public class FormationStreamTests
    {
        private readonly List<Object> tracked = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();
            for (GameObject root = GameObject.Find("EnemyContainer"); root != null; root = GameObject.Find("EnemyContainer"))
            {
                Object.DestroyImmediate(root);
            }
            Physics.SyncTransforms();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        [Test]
        public void Stream_RunsItsSeconds_InBatchesByInterval_FromOneSide()
        {
            var rig = CreateRig(hp: 100);
            SpawnPatternData corridor = CreateCorridor(rig.Mob, duration: 3f, interval: 0.5f, batch: 2, hpScale: 0.5f);
            rig.Density.patterns.Add(corridor);

            Assert.AreEqual(2, rig.Director.SpawnPattern(corridor), "The first batch comes at once");
            Assert.IsTrue(rig.Runner.IsActive);
            Assert.AreEqual(SpawnFormationType.Corridor, rig.Director.LastFormationType);
            Assert.AreEqual(1, rig.Runner.StreamsStarted);

            // 3 s in quarter-second frames: a batch every 0.5 s, the last one at 3.0 s.
            for (int i = 0; i < 12; i++) rig.Runner.TickWithDeltaTime(0.25f);
            Assert.IsFalse(rig.Runner.IsActive, "The stream ends after its seconds");
            Assert.AreEqual(14, rig.Runner.SpawnedInStream, "7 batches of 2");
            Assert.AreEqual(14, rig.Waves.EnemiesAlive);

            for (int i = 0; i < 8; i++) rig.Runner.TickWithDeltaTime(0.25f);
            Assert.AreEqual(14, rig.Waves.EnemiesAlive, "Nothing comes after the stream");

            Vector3 side = rig.Runner.Direction;
            foreach (EnemyBase e in rig.Waves.ActiveEnemies)
            {
                Assert.AreEqual(50, e.MaxHp, "hpScale 0.5 on the enemy's own 100 HP (tier multipliers skipped)");
                Assert.IsFalse(e.IsElite, "No elites in a corridor");
                Vector3 offset = e.transform.position - rig.Waves.HeroPosition;
                offset.y = 0f;
                Assert.GreaterOrEqual(offset.magnitude, 14.9f, "Not closer than the corridor's minimum radius");
                Assert.Greater(Vector3.Dot(offset.normalized, side), Mathf.Cos(30f * Mathf.Deg2Rad), "From the corridor's side");
            }
        }

        [Test]
        public void Stream_LongFrame_DoesNotPourBatchesPastItsEnd()
        {
            var rig = CreateRig(hp: 20);
            SpawnPatternData corridor = CreateCorridor(rig.Mob, duration: 1f, interval: 0.25f, batch: 1, hpScale: 1f);
            rig.Density.patterns.Add(corridor);

            rig.Director.SpawnPattern(corridor);
            rig.Runner.TickWithDeltaTime(5f);
            Assert.IsFalse(rig.Runner.IsActive);
            Assert.AreEqual(5, rig.Runner.SpawnedInStream, "Batches at 0, 0.25, 0.5, 0.75 and 1.0 s only");
        }

        [Test]
        public void Stream_StopsInTheBossFight_AndNoneStartsThere()
        {
            var rig = CreateRig(hp: 20, withBoss: true);
            SpawnPatternData corridor = CreateCorridor(rig.Mob, duration: 12f, interval: 0.3f, batch: 2, hpScale: 0.55f);
            rig.Density.patterns.Add(corridor);

            rig.Director.SpawnPattern(corridor);
            rig.Runner.TickWithDeltaTime(0.5f);
            Assert.IsTrue(rig.Runner.IsActive);
            rig.Clock.JumpTo(rig.Schedule.bossTimeSeconds);
            rig.BossDirector.Advance();
            Assert.IsTrue(rig.Director.IsBossPhase);
            int before = CountMobs(rig);
            rig.Runner.TickWithDeltaTime(1f);
            Assert.IsFalse(rig.Runner.IsActive, "The boss fight stops the stream");
            Assert.AreEqual(before, CountMobs(rig), "No batch in the boss fight");

            // The scheduler starts no stream in the boss fight either: 50 s would hold one at any other moment.
            for (int i = 0; i < 200; i++)
            {
                rig.Clock.Tick(0.25f, GameState.Playing);
                rig.Director.TickWithDeltaTime(0.25f);
            }
            Assert.AreEqual(1, rig.Runner.StreamsStarted, "No stream starts in the boss fight");
        }

        [Test]
        public void Stream_StopsOnFreeze_OnClockJump_AndWhenTheHeroDies()
        {
            var rig = CreateRig(hp: 20);
            SpawnPatternData corridor = CreateCorridor(rig.Mob, duration: 12f, interval: 0.3f, batch: 2, hpScale: 0.55f);
            rig.Density.patterns.Add(corridor);

            rig.Director.SpawnPattern(corridor);
            rig.Director.OnFreezeChanged(true);
            Assert.IsFalse(rig.Runner.IsActive, "Test mode stops the stream");
            rig.Director.OnFreezeChanged(false);

            rig.Director.SpawnPattern(corridor);
            rig.Director.OnJumpToWave(10);
            Assert.IsFalse(rig.Runner.IsActive, "A clock jump stops the stream");

            rig.Director.SpawnPattern(corridor);
            rig.Hero.DebugKill();
            rig.Runner.TickWithDeltaTime(0.5f);
            Assert.IsFalse(rig.Runner.IsActive, "The hero's death stops the stream");
        }

        [Test]
        public void Stream_WithoutARunner_DoesNotStart()
        {
            var rig = CreateRig(hp: 20, withRunner: false);
            SpawnPatternData corridor = CreateCorridor(rig.Mob, duration: 2f, interval: 0.3f, batch: 2, hpScale: 1f);
            rig.Density.patterns.Add(corridor);
            Assert.AreEqual(0, rig.Director.SpawnPattern(corridor));
            Assert.AreEqual(0, rig.Waves.EnemiesAlive);
        }

        [Test]
        public void Stream_Tick_ZeroGcAllocations()
        {
            var rig = CreateRig(hp: 20);
            rig.Waves.PrewarmPools(60);
            SpawnPatternData corridor = CreateCorridor(rig.Mob, duration: 1.5f, interval: 0.3f, batch: 2, hpScale: 0.55f);
            rig.Density.patterns.Add(corridor);

            // Warm-up: one whole stream, then the pooled enemies go back.
            rig.Director.SpawnPattern(corridor);
            for (int i = 0; i < 100; i++) rig.Runner.TickWithDeltaTime(1f / 60f);
            var buffer = new List<EnemyBase>(rig.Waves.ActiveEnemies);
            for (int i = 0; i < buffer.Count; i++) rig.Waves.DespawnTrackedEnemy(buffer[i]);

            rig.Director.SpawnPattern(corridor);
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int f = 0; f < 60; f++) rig.Runner.TickWithDeltaTime(1f / 60f);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.Greater(rig.Runner.SpawnedInStream, 4, "Batches spawned while measured");
            Assert.AreEqual(0, allocations, $"FormationStreamRunner allocated {allocations} times over 60 frames");
        }

        private sealed class Rig
        {
            public WaveManager Waves;
            public HeroHealth Hero;
            public SpawnDirector Director;
            public FormationStreamRunner Runner;
            public DensityCurveConfig Density;
            public RunScheduleConfig Schedule;
            public RunClock Clock;
            public MapBossDirector BossDirector;
            public EnemyData Mob;
        }

        private Rig CreateRig(int hp, bool withBoss = false, bool withRunner = true)
        {
            var mob = Track(ScriptableObject.CreateInstance<EnemyData>());
            mob.name = "StreamGoblin";
            mob.tier = EnemyTier.Fodder;
            mob.hp = hp;
            mob.speed = 3f;
            mob.contactDamage = 5;

            WaveConfig asset = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            WaveConfig cfg = Track(Object.Instantiate(asset));
            cfg.maxActiveEnemies = 300;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry> { new EnemyWaveEntry { enemy = mob, minWave = 1, spawnWeight = 1f } };

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            // No horde: only the stream spawns.
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(20f, 0f));
            density.patterns = new List<SpawnPatternData>();
            density.initialStartDelay = 0f;

            var bus = new GameEventBus();
            var hero = Track(new GameObject("StreamHero")).AddComponent<HeroHealth>();
            hero.Construct(new HeroRuntimeStats(), bus, null);
            var waves = Track(new GameObject("StreamWaves", typeof(WaveManager))).GetComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(waves, cfg);
            waves.Construct(hero, null, bus, null, null, null, null, null, null, null, null, null, density);
            RunScheduleConfig schedule = Track(TestRunSchedules.FromWaveConfig(cfg, density));
            var clock = new RunClock();
            MapBossDirector bossDirector = null;
            if (withBoss)
            {
                schedule.boss = RunScheduleProvider.LoadDefault().boss;
                schedule.bossTimeSeconds = 600f;
                schedule.bossFodderShare = 0.5f;
            }
            waves.SetRunSchedule(schedule);
            waves.EnsurePoolsInitialized();
            if (withBoss) bossDirector = new MapBossDirector(waves, new RunScheduleProvider(schedule), clock, bus);

            var director = new SpawnDirector(waves, density, runClock: clock, bossDirector: bossDirector);
            director.Initialize();
            FormationStreamRunner runner = null;
            if (withRunner)
            {
                runner = new FormationStreamRunner(director, waves, null);
                runner.Initialize();
            }

            return new Rig
            {
                Waves = waves, Hero = hero, Director = director, Runner = runner, Density = density,
                Schedule = schedule, Clock = clock, BossDirector = bossDirector, Mob = mob
            };
        }

        private SpawnPatternData CreateCorridor(EnemyData enemy, float duration, float interval, int batch, float hpScale)
        {
            var p = Track(ScriptableObject.CreateInstance<SpawnPatternData>());
            p.patternId = "test_corridor";
            p.formationType = SpawnFormationType.Corridor;
            p.overrideEnemy = enemy;
            p.weight = 1f;
            p.streamDuration = duration;
            p.streamBatchInterval = interval;
            p.streamBatchSize = batch;
            p.corridorHalfWidth = 3.5f;
            p.arcAngleDegrees = 28f;
            p.spreadRadius = 1.2f;
            p.extraOffscreenMargin = 1.2f;
            p.minRadius = 15f;
            p.hpScale = hpScale;
            p.ignoreTierMultipliers = true;
            p.allowElite = false;
            return p;
        }

        private static int CountMobs(Rig rig)
        {
            int count = 0;
            foreach (EnemyBase e in rig.Waves.ActiveEnemies)
            {
                if (e.EnemyData == rig.Mob) count++;
            }
            return count;
        }
    }
}
