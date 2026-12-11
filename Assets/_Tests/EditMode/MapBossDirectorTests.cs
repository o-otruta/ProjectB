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
    /// 22.1d2: the map's boss on the run schedule — <see cref="MapBossDirector"/> spawns it once at its moment with its own
    /// multipliers, leads the phase Horde → Boss → Horde, holds mini-bosses back in the fight, and the wave number keeps
    /// counting through it.
    /// </summary>
    public class MapBossDirectorTests
    {
        private const float BossSeconds = 120f;
        private readonly List<Object> tracked = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();

            // EditMode does not run WaveManager.OnDestroy: drop the pooled enemies' and zones' root containers.
            DestroyRoots("EnemyContainer");
            DestroyRoots("FrostZoneContainer");
            Physics.SyncTransforms();
        }

        private static void DestroyRoots(string name)
        {
            for (GameObject root = GameObject.Find(name); root != null; root = GameObject.Find(name))
            {
                Object.DestroyImmediate(root);
            }
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        private sealed class Rig
        {
            public GameEventBus Bus;
            public WaveManager Waves;
            public RunScheduleConfig Schedule;
            public RunClock Clock;
            public MapBossDirector Boss;
            public LegacyWaveCounter Counter;
            public MiniBossSpawner MiniBosses;
            public RunTimeline Timeline;

            public void Step(float dt)
            {
                Clock.Tick(dt, GameState.Playing);
                Timeline.Advance();
                Boss.Advance();
                Counter.Advance();
                MiniBosses.Tick();
            }

            public int CountBosses()
            {
                int count = 0;
                foreach (EnemyBase e in Waves.ActiveEnemies)
                {
                    if (e != null && e.IsBoss) count++;
                }
                return count;
            }
        }

        private Rig CreateRig(float[] miniBossSeconds = null)
        {
            var rig = new Rig { Bus = new GameEventBus() };
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = 100000;
            var heroGo = Track(new GameObject("MapBossHero"));
            var hero = heroGo.AddComponent<HeroHealth>();
            typeof(HeroHealth).GetField("heroData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hero, heroData);
            hero.Construct(new HeroRuntimeStats(), rig.Bus, null);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(hero, null);

            var mob = Track(ScriptableObject.CreateInstance<EnemyData>());
            mob.name = "MapBossMob";
            mob.tier = EnemyTier.Regular;
            mob.hp = 50;
            mob.speed = 2f;
            mob.contactDamage = 1;

            WaveConfig asset = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            WaveConfig cfg = Track(Object.Instantiate(asset));
            cfg.maxActiveEnemies = 300;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry> { new EnemyWaveEntry { enemy = mob, minWave = 1, spawnWeight = 1f } };

            RunScheduleConfig forest = RunScheduleProvider.LoadDefault();
            rig.Schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            rig.Schedule.enemies = new[] { new RunEnemyEntry { enemy = mob, debutSeconds = 0f, spawnWeight = 1f } };
            rig.Schedule.boss = forest.boss;
            rig.Schedule.bossTimeSeconds = BossSeconds;
            rig.Schedule.bossFodderShare = 0.5f;
            rig.Schedule.bossHpMultiplier = 3f;
            rig.Schedule.bossDamageMultiplier = 2f;
            rig.Schedule.miniBossSeconds = miniBossSeconds ?? new float[0];

            var wavesGo = Track(new GameObject("MapBossWaves", typeof(WaveManager)));
            rig.Waves = wavesGo.GetComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Waves, cfg);
            rig.Waves.Construct(hero, null, rig.Bus, null);
            rig.Waves.SetRunSchedule(rig.Schedule);
            rig.Waves.EnsurePoolsInitialized();

            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            rig.Clock = rig.Waves.Director.Clock;
            var provider = new RunScheduleProvider(rig.Schedule);
            rig.Boss = new MapBossDirector(rig.Waves, provider, rig.Clock, rig.Bus);
            rig.Counter = new LegacyWaveCounter(rig.Clock, density, rig.Bus);
            rig.Timeline = new RunTimeline(provider, rig.Clock, rig.Bus);
            rig.Timeline.Reseed(1);
            rig.MiniBosses = new MiniBossSpawner(rig.Waves, rig.Bus, bossDirector: rig.Boss);
            rig.MiniBosses.Initialize();
            return rig;
        }

        private static List<RunPhaseChangedEvent> RecordPhases(GameEventBus bus)
        {
            var phases = new List<RunPhaseChangedEvent>();
            bus.Subscribe<RunPhaseChangedEvent>(e => phases.Add(e));
            return phases;
        }

        [Test]
        public void ForestSchedule_BringsTheGolemAt15_00_WithItsOwnMultipliers()
        {
            RunScheduleConfig forest = RunScheduleProvider.LoadDefault();
            Assert.IsNotNull(forest.boss, "the forest map has its boss");
            StringAssert.Contains("Golem", forest.boss.name);
            Assert.AreEqual(900f, forest.bossTimeSeconds, 1e-3f);
            Assert.AreEqual(0.5f, forest.bossFodderShare, 1e-4f);
            Assert.AreEqual(3.63f, forest.bossHpMultiplier, 1e-4f);
            Assert.AreEqual(2.45f, forest.bossDamageMultiplier, 1e-4f);
        }

        [Test]
        public void Boss_SpawnsOnceAtItsMoment_AndPublishesTheBossPhase()
        {
            Rig rig = CreateRig();
            List<RunPhaseChangedEvent> phases = RecordPhases(rig.Bus);

            while (rig.Clock.Seconds < BossSeconds - 0.5f) rig.Step(0.25f);
            Assert.IsFalse(rig.Boss.HasSpawnedBoss, "no boss before its moment");
            Assert.AreEqual(RunPhase.Horde, rig.Boss.Phase);
            Assert.AreEqual(0, phases.Count);

            while (rig.Clock.Seconds < BossSeconds) rig.Step(0.25f);
            Assert.IsTrue(rig.Boss.HasSpawnedBoss, "the boss comes at its moment");
            Assert.IsTrue(rig.Boss.IsBossPhase);
            Assert.AreEqual(1, rig.CountBosses());
            Assert.AreEqual(1, phases.Count);
            Assert.AreEqual(RunPhase.Horde, phases[0].Previous);
            Assert.AreEqual(RunPhase.Boss, phases[0].Current);
            Assert.AreEqual(BossSeconds, phases[0].Seconds, 0.26f);
            Assert.AreEqual(0.5f, rig.Boss.HordeTargetShare, 1e-4f, "the horde keeps the schedule's share in the fight");

            for (int i = 0; i < 200; i++) rig.Step(0.25f);
            Assert.AreEqual(1, rig.CountBosses(), "one boss per run");

            // The boss dies: back to the horde, and the run goes on without a second boss.
            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Step(0.25f);
            Assert.AreEqual(RunPhase.Horde, rig.Boss.Phase);
            Assert.AreEqual(2, phases.Count);
            Assert.AreEqual(RunPhase.Boss, phases[1].Previous);
            Assert.AreEqual(RunPhase.Horde, phases[1].Current);
            Assert.AreEqual(1f, rig.Boss.HordeTargetShare);
            for (int i = 0; i < 400; i++) rig.Step(0.25f);
            Assert.AreEqual(0, rig.CountBosses(), "no second boss after the first one is gone");
            Assert.AreEqual(2, phases.Count);
        }

        [Test]
        public void Boss_UsesTheSchedulesMultipliers_NotTheHordeCurve()
        {
            Rig rig = CreateRig();
            rig.Clock.JumpTo(BossSeconds);
            rig.Boss.Advance();
            EnemyBase boss = rig.Boss.ActiveBoss;
            Assert.IsNotNull(boss);

            BossData data = rig.Schedule.boss;
            Assert.AreEqual(Mathf.RoundToInt(data.hp * rig.Schedule.bossHpMultiplier), boss.MaxHp, 1f,
                "the boss HP is its own multiplier over its data, not the horde's HP curve");

            // The horde curve at the same moment differs from the boss's own multiplier.
            rig.Waves.Scaling.GetDifficulty(false, out float hordeHp, out _);
            Assert.Greater(Mathf.Abs(rig.Schedule.bossHpMultiplier - hordeHp), 0.1f);
        }

        [Test]
        public void ClockJump_PastTheBossMoment_StartsTheFight_AndAJumpBackLetsItComeAgain()
        {
            Rig rig = CreateRig();
            rig.Step(1f);

            // DEV "to boss" / +1 min across the moment.
            rig.Clock.JumpTo(BossSeconds + 30f);
            rig.Step(0.1f);
            Assert.IsTrue(rig.Boss.IsBossPhase, "a jump past the moment brings the boss");
            Assert.AreEqual(1, rig.CountBosses());

            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Step(0.1f);
            Assert.IsFalse(rig.Boss.IsBossPhase);

            // A jump back before the moment (DEV, a new run) re-arms it.
            rig.Clock.JumpTo(BossSeconds - 1f);
            rig.Step(0.1f);
            Assert.IsFalse(rig.Boss.HasSpawnedBoss);
            while (rig.Clock.Seconds < BossSeconds + 0.5f) rig.Step(0.25f);
            Assert.IsTrue(rig.Boss.IsBossPhase, "the boss comes again after a jump back");
        }

        [Test]
        public void BossPhase_HoldsMiniBossesBack_UntilTheBossIsGone()
        {
            Rig rig = CreateRig(miniBossSeconds: new[] { BossSeconds + 20f });
            while (rig.Clock.Seconds < BossSeconds + 40f) rig.Step(0.5f);
            Assert.IsTrue(rig.Boss.IsBossPhase);
            Assert.AreEqual(0, rig.MiniBosses.SpawnedCount, "no mini-boss starts in the boss fight");

            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Step(0.5f);
            rig.Step(0.5f);
            Assert.AreEqual(1, rig.MiniBosses.SpawnedCount, "the waiting mini-boss comes after the fight");
        }

        [Test]
        public void WaveNumber_KeepsCounting_ThroughTheBossFight()
        {
            Rig rig = CreateRig();
            var waves = new List<int>();
            rig.Bus.Subscribe<WaveCompletedEvent>(e => waves.Add(e.NextWave));
            rig.Clock.JumpTo(BossSeconds);
            rig.Boss.Advance();
            rig.Counter.Advance();
            Assert.IsTrue(rig.Boss.IsBossPhase);
            int atBoss = rig.Counter.CurrentWave;
            waves.Clear();

            for (int i = 0; i < 240; i++) rig.Step(0.25f); // 60 s of boss fight
            Assert.IsTrue(rig.Boss.IsBossPhase);
            Assert.Greater(rig.Counter.CurrentWave, atBoss + 2, "the wave number does not stop on the boss");
            Assert.AreEqual(rig.Counter.CurrentWave - atBoss, waves.Count, "one event per wave in the fight");
        }

        [Test]
        public void Tick_ZeroGcAllocations_InTheHordeAndInTheFight()
        {
            Rig rig = CreateRig();
            rig.Step(0.1f);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 1000; i++)
            {
                rig.Clock.Tick(0.05f, GameState.Playing);
                rig.Boss.Advance();
            }
            int hordeAllocations = GcAllocs.End();

            rig.Clock.JumpTo(BossSeconds);
            rig.Boss.Advance();
            Assert.IsTrue(rig.Boss.IsBossPhase);
            GcAllocs.Begin();
            for (int i = 0; i < 1000; i++)
            {
                rig.Clock.Tick(0.05f, GameState.Playing);
                rig.Boss.Advance();
            }
            int fightAllocations = GcAllocs.End();

            Assert.AreEqual(0, hordeAllocations, $"MapBossDirector tick allocated {hordeAllocations} times before the boss");
            Assert.AreEqual(0, fightAllocations, $"MapBossDirector tick allocated {fightAllocations} times in the fight");
        }
    }
}
