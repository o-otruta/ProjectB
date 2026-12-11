using System;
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
    /// Plan 22.1a: <see cref="RunClock"/> is the one source of a run's combat seconds. It runs only in Playing after the
    /// first step, <see cref="RunStatistics.PlayTime"/> reads it, and a wave jump moves it (and the director's density).
    /// </summary>
    public class RunClockTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<UnityEngine.Object> tracked = new List<UnityEngine.Object>();
        private float savedTimeScale;

        [SetUp]
        public void SetUp()
        {
            savedTimeScale = Time.timeScale;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) UnityEngine.Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();
            Physics.SyncTransforms();
            Time.timeScale = savedTimeScale;
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        [Test]
        public void Clock_RunsOnlyInPlaying()
        {
            var clock = new RunClock();
            Assert.IsTrue(clock.Tick(1.5f, GameState.Playing));
            Assert.AreEqual(1.5f, clock.Seconds, 1e-5f);

            Assert.IsFalse(clock.Tick(1f, GameState.LevelUp), "LevelUp stops the clock");
            Assert.IsFalse(clock.Tick(1f, GameState.Paused), "Pause stops the clock");
            Assert.IsFalse(clock.Tick(1f, GameState.GameOver), "The ended run stops the clock");
            Assert.AreEqual(1.5f, clock.Seconds, 1e-5f);

            clock.Tick(0.5f, GameState.Playing);
            Assert.AreEqual(2f, clock.Seconds, 1e-5f);
            Assert.AreEqual(2f / 60f, clock.Minutes, 1e-6f);
        }

        [Test]
        public void Clock_StandsUntilTheFirstStepOfTheFirstRun()
        {
            var moveInput = new MoveInputService();
            moveInput.SetOverride(Vector2.zero);
            var gate = new RunStartGate(true, moveInput);
            var clock = new RunClock(gate);

            for (int i = 0; i < 10; i++)
            {
                gate.Tick();
                Assert.IsFalse(clock.Tick(0.1f, GameState.Playing));
            }
            Assert.AreEqual(0f, clock.Seconds, "No run time before the first step");

            moveInput.SetOverride(new Vector2(1f, 0f));
            gate.Tick();
            Assert.IsFalse(gate.IsHolding);
            Assert.IsTrue(clock.Tick(0.1f, GameState.Playing));
            Assert.AreEqual(0.1f, clock.Seconds, 1e-5f);
        }

        [Test]
        public void GameManager_TicksTheClock_OnlyWhileTheRunIsPlaying()
        {
            var clock = new RunClock();
            var stats = new RunStatistics(clock);
            var gm = Track(new GameObject("RunClockGameManager")).AddComponent<GameManager>();
            gm.Construct(null, null, null, stats, null, new GameEventBus(), runClock: clock);
            var update = (Action)Delegate.CreateDelegate(typeof(Action), gm,
                typeof(GameManager).GetMethod("Update", PrivateInstance));

            Assert.AreEqual(GameState.Playing, gm.CurrentState);
            float before = clock.Seconds;
            update();
            Assert.AreEqual(before + Mathf.Max(0f, Time.deltaTime), clock.Seconds, 1e-6f, "Playing runs the clock");

            clock.JumpTo(10f);
            Assert.IsTrue(gm.PauseForLevelUp());
            update();
            Assert.AreEqual(10f, clock.Seconds, "LevelUp");
            gm.ResumeFromLevelUp();

            Assert.IsTrue(gm.PauseGame());
            update();
            Assert.AreEqual(10f, clock.Seconds, "Pause");
            gm.ResumeGame();

            typeof(GameManager).GetMethod("HandleHeroDeath", PrivateInstance).Invoke(gm, null);
            Assert.IsTrue(gm.IsGameOver);
            update();
            Assert.AreEqual(10f, clock.Seconds, "After the end of the run");
            Assert.AreEqual(clock.Seconds, stats.PlayTime);
        }

        [Test]
        public void PlayTime_ReadsTheClock()
        {
            var clock = new RunClock();
            var stats = new RunStatistics(clock);
            Assert.AreSame(clock, stats.Clock);

            clock.Tick(12.5f, GameState.Playing);
            Assert.AreEqual(clock.Seconds, stats.PlayTime);
            clock.JumpTo(300f);
            Assert.AreEqual(300f, stats.PlayTime);

            stats.Reset();
            Assert.AreEqual(0f, clock.Seconds, "A reset run starts its clock at 0:00");

            var standalone = new RunStatistics();
            Assert.IsNotNull(standalone.Clock, "Statistics without a game scope still have a clock");
            standalone.Clock.Tick(3f, GameState.Playing);
            Assert.AreEqual(3f, standalone.PlayTime);
        }

        [Test]
        public void Jump_MovesTheClockAndTheDirectorDensity()
        {
            DensityCurveConfig density = CreateRisingDensity();
            var (wm, _) = CreateWaveManager(density);
            var clock = new RunClock();
            var director = new SpawnDirector(wm, density, runClock: clock);
            director.Initialize();

            director.TickWithDeltaTime(0.1f);
            Assert.AreEqual(density.EvaluateTargetAlive(0f), director.CurrentTargetAlive, 0.01f,
                "The director does not run the shared clock itself");

            clock.JumpTo(300f);
            director.TickWithDeltaTime(0.1f);
            Assert.AreEqual(density.EvaluateTargetAlive(5f), director.CurrentTargetAlive, 0.01f);

            // A wave jump sets the clock to the wave's start on the wave clock (22.1c: the scaling follows it).
            clock.Reset();
            director.OnJumpToWave(11);
            float waveStart = density.EvaluateWaveStartSeconds(11);
            Assert.AreEqual(waveStart, clock.Seconds, 1e-3f);
            director.TickWithDeltaTime(0.1f);
            Assert.AreEqual(density.EvaluateTargetAlive(waveStart / 60f), director.CurrentTargetAlive, 0.01f);

            // It never runs the clock backwards.
            director.OnJumpToWave(2);
            Assert.AreEqual(waveStart, clock.Seconds, 1e-3f);
        }

        [Test]
        public void StandaloneDirector_WithoutAGameScope_RunsItsOwnClock()
        {
            DensityCurveConfig density = CreateRisingDensity();
            var (wm, _) = CreateWaveManager(density);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            for (int i = 0; i < 60; i++) director.TickWithDeltaTime(1f);
            Assert.AreEqual(density.EvaluateTargetAlive(1f), director.CurrentTargetAlive, 0.5f,
                "A bare WaveManager's director keeps the density growing over its own ticks");
        }

        [Test]
        public void Tick_ZeroGcAllocations()
        {
            var clock = new RunClock();
            var stats = new RunStatistics(clock);
            var gm = Track(new GameObject("RunClockZeroGc")).AddComponent<GameManager>();
            gm.Construct(null, null, null, stats, null, new GameEventBus(), runClock: clock);
            var update = (Action)Delegate.CreateDelegate(typeof(Action), gm,
                typeof(GameManager).GetMethod("Update", PrivateInstance));
            update();
            clock.Tick(0.016f, GameState.Playing);

            float sink = 0f;
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 600; i++)
            {
                update();
                clock.Tick(1f / 60f, GameState.Playing);
                clock.Tick(1f / 60f, GameState.LevelUp);
                sink += stats.PlayTime + clock.Minutes;
            }
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(0, allocations, $"RunClock tick allocated {allocations} times over 600 frames");
            Assert.Greater(sink, 0f);
        }

        private DensityCurveConfig CreateRisingDensity()
        {
            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 10f, 0f, 19f), new Keyframe(10f, 200f, 19f, 0f));
            density.wavePhaseDurationByWave = new AnimationCurve(new Keyframe(1f, 18f), new Keyframe(50f, 18f));
            density.fodderPackMin = 1;
            density.fodderPackMax = 1;
            density.patterns = new List<SpawnPatternData>();
            return density;
        }

        private (WaveManager wm, GameEventBus bus) CreateWaveManager(DensityCurveConfig density)
        {
            var enemy = Track(ScriptableObject.CreateInstance<EnemyData>());
            enemy.name = "RunClockSlime";
            enemy.tier = EnemyTier.Fodder;
            enemy.hp = 20;
            enemy.speed = 4f;
            enemy.contactDamage = 5;
            enemy.xpDrop = 2;

            WaveConfig asset = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            Assert.IsNotNull(asset);
            WaveConfig cfg = Track(UnityEngine.Object.Instantiate(asset));
            cfg.maxActiveEnemies = 300;
            cfg.waveDelay = 0f;
            cfg.maxWaveDuration = 0f;
            cfg.eliteChancePerWave = 0f;
            cfg.maxEliteChance = 0f;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry>
            {
                new EnemyWaveEntry { enemy = enemy, minWave = 1, maxWave = 0, spawnWeight = 1f, packSize = 1 }
            };

            var bus = new GameEventBus();
            var hh = Track(new GameObject("RunClockHero")).AddComponent<HeroHealth>();
            hh.Construct(new HeroRuntimeStats(), bus, null);

            var wm = Track(new GameObject("RunClockWaveMgr", typeof(WaveManager))).GetComponent<WaveManager>();
            FieldInfo cfgField = typeof(WaveManager).GetField("waveConfig", PrivateInstance);
            Assert.IsNotNull(cfgField);
            cfgField.SetValue(wm, cfg);
            wm.Construct(hh, null, bus, null, null, null, null, null, null, null, null, null, density);
            wm.SetRunSchedule(TestRunSchedules.FromWaveConfig(cfg, density));
            wm.EnsurePoolsInitialized();
            wm.BeginCurrentWavePhase();
            return (wm, bus);
        }
    }
}
