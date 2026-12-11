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
        private const string WaveConfigPath = "Assets/_ScriptableObjects/WaveConfig.asset";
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

        private static (WaveConfig wave, DensityCurveConfig density) LoadWaveData()
        {
            var wave = AssetDatabase.LoadAssetAtPath<WaveConfig>(WaveConfigPath);
            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(wave);
            Assert.IsNotNull(density);
            return (wave, density);
        }

        // Parity of the forest schedule with the wave formulas it was converted from, 1:1 by run time.
        // Removed when the schedule leaves the wave formulas (22.1d).
        [Test]
        public void ForestSchedule_MatchesTheWaveFormulas_AtEveryWaveStart()
        {
            RunScheduleConfig s = LoadForest();
            var (wave, density) = LoadWaveData();

            for (int w = 1; w <= 60; w++)
            {
                float t = density.EvaluateWaveStartSeconds(w);
                // Keys sit on every wave start to W30 and every fifth wave after it; between keys the curve is linear.
                AssertRelative(wave.GetHpDifficultyMultiplier(w), s.EvaluateHp(t), 0.005f, $"HP W{w}");
                AssertRelative(wave.GetDamageDifficultyMultiplier(w), s.EvaluateDamage(t), 0.005f, $"Damage W{w}");
                AssertRelative(wave.GetCoinMultiplier(w), s.EvaluateCoin(t), 0.005f, $"Coins W{w}");
                AssertRelative(Mathf.Max(0.05f, density.waveXpMultiplierByWave.Evaluate(w)), s.EvaluateXp(t), 0.015f, $"XP W{w}");
                AssertRelative(Mathf.Max(0.05f, density.waveCoinChanceMultiplierByWave.Evaluate(w)), s.EvaluateCoinChance(t), 0.015f, $"Coin chance W{w}");
                Assert.AreEqual(wave.GetEliteChanceForWave(w), s.EvaluateEliteChance(t), 0.002f, $"Elite chance W{w}");
            }

            Assert.AreEqual(wave.ftueWaves.Count, s.ftueWindows.Length);
            for (int i = 0; i < s.ftueWindows.Length; i++)
            {
                Assert.AreEqual(density.initialStartDelay + density.ftueWavePhaseDuration * (i + 1), s.ftueWindows[i].endSeconds, 0.01f);
                Assert.AreEqual(wave.ftueWaves[i].hpMultiplier, s.ftueWindows[i].hpMultiplier, 1e-4f);
                Assert.AreEqual(wave.ftueWaves[i].damageMultiplier, s.ftueWindows[i].damageMultiplier, 1e-4f);
            }
            Assert.AreEqual(density.ftueWave1TargetAlive, s.ftueWindows[0].targetAlive);
            Assert.AreEqual(density.ftueWave2TargetAlive, s.ftueWindows[1].targetAlive);
        }

        // Debuts 1:1 by run time, except the three late enemies the author pulled before the boss (22.1c).
        // Removed when the schedule leaves the wave formulas (22.1d).
        [Test]
        public void ForestRoster_DebutsAtTheirWaveStart_ExceptTheThreeCompressedLateEnemies()
        {
            RunScheduleConfig s = LoadForest();
            var (wave, density) = LoadWaveData();
            var roster = new EnemyRoster(s);
            Assert.AreEqual(wave.enemySchedule.Count, roster.Count);

            foreach (EnemyWaveEntry e in wave.enemySchedule)
            {
                float expected = e.minWave <= 1 ? 0f : density.EvaluateWaveStartSeconds(e.minWave);
                if (e.enemy is SplitterEnemyData) expected = 570f;
                else if (e.enemy is FrostWispEnemyData) expected = 630f;
                else if (e.enemy is SiegeGolemiteEnemyData) expected = 720f;

                Assert.IsTrue(roster.IsAvailable(e.enemy, expected + 0.01f), $"{e.enemy.name} must be in the mix from {expected:F1}s");
                if (expected > 0f)
                {
                    Assert.IsFalse(roster.IsAvailable(e.enemy, expected - 0.5f), $"{e.enemy.name} must not spawn before {expected:F1}s");
                }
            }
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
            // The earliest formations come at the old W2 (0:19), the stampede at the old W6 (1:33).
            Assert.AreEqual(density.EvaluateWaveStartSeconds(2) / 60f, Find(density, "arc_wall").minMinute, 0.002f);
            Assert.AreEqual(density.EvaluateWaveStartSeconds(6) / 60f, Find(density, "stampede").minMinute, 0.002f);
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
        public void WaveJump_MovesTheClock_SoScalingAndRosterMatchThatWave()
        {
            var (wave, density) = LoadWaveData();
            var bus = new GameEventBus();
            var hh = Track(new GameObject("JumpHero")).AddComponent<HeroHealth>();
            hh.Construct(new HeroRuntimeStats(), bus, null);
            var wm = Track(new GameObject("JumpWaveMgr", typeof(WaveManager))).GetComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(wm, wave);
            wm.Construct(hh, null, bus, null, null, null, null, null, null, null, null, null, density);
            var clock = new RunClock();
            var director = new SpawnDirector(wm, density, runClock: clock);
            director.Initialize();

            director.OnJumpToWave(20);
            Assert.AreEqual(density.EvaluateWaveStartSeconds(20), clock.Seconds, 1e-3f);
            wm.Scaling.GetDifficulty(false, out float hp, out float dmg);
            Assert.AreEqual(wave.GetHpDifficultyMultiplier(20), hp, wave.GetHpDifficultyMultiplier(20) * 0.005f);
            Assert.AreEqual(wave.GetDamageDifficultyMultiplier(20), dmg, wave.GetDamageDifficultyMultiplier(20) * 0.005f);

            var buffer = new List<RunEnemyEntry>();
            var eligible = new List<EnemyWaveEntry>();
            Assert.AreEqual(wave.GetEligibleEntriesForWave(20, eligible), wm.Scaling.Roster.Collect(wm.Scaling.Seconds, buffer));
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
            WaveConfig asset = AssetDatabase.LoadAssetAtPath<WaveConfig>(WaveConfigPath);
            WaveConfig cfg = Track(Object.Instantiate(asset));
            cfg.maxActiveEnemies = 300;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry> { new EnemyWaveEntry { enemy = schedule.enemies[0].enemy, minWave = 1, spawnWeight = 1f } };

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 200f), new Keyframe(10f, 200f));
            density.fodderPackMin = 1;
            density.fodderPackMax = 1;
            density.patterns = new List<SpawnPatternData>();

            var bus = new GameEventBus();
            var hh = Track(new GameObject("MixHero")).AddComponent<HeroHealth>();
            hh.Construct(new HeroRuntimeStats(), bus, null);
            var wm = Track(new GameObject("MixWaveMgr", typeof(WaveManager))).GetComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(wm, cfg);
            wm.Construct(hh, null, bus, null, null, null, null, null, null, null, null, null, density);
            wm.SetRunSchedule(schedule);
            wm.EnsurePoolsInitialized();
            wm.BeginCurrentWavePhase();
            wm.SpawnRng.Reseed(2210);

            var clock = new RunClock();
            clock.JumpTo(clockSeconds);
            var director = new SpawnDirector(wm, density, runClock: clock);
            director.Initialize();
            for (int i = 0; i < 60 && wm.EnemiesAlive < 200; i++) director.TickWithDeltaTime(0.1f);

            int count = 0;
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                if (e.EnemyData == counted) count++;
            }
            alive = wm.EnemiesAlive;

            var buffer = new List<EnemyBase>(wm.ActiveEnemies);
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
