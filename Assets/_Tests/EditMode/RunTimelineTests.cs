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
    /// 22.1d1: the run's moments by run time — <see cref="RunTimeline"/> fires mini-bosses, event slots and the living
    /// arena once and in order, a clock jump skips them, <see cref="RunEventScheduler"/> runs one stream of events and
    /// mutators, <see cref="MiniBossSpawner"/> spawns the scheduled mini-bosses.
    /// </summary>
    public class RunTimelineTests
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

            // EditMode does not run EnemySpawner.OnDestroy: the root containers of each rig's pooled enemies and zones
            // would stay in the scene and be found by the next suite's overlap queries.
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

        private RunScheduleConfig CreateSchedule(float jitter = 0f)
        {
            var schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            schedule.miniBossSeconds = new[] { 240f, 480f, 720f };
            schedule.eventSlots = new[]
            {
                new RunEventSlot { seconds = 70f, kind = RunEventSlotKind.Event },
                new RunEventSlot { seconds = 150f, kind = RunEventSlotKind.Event },
                new RunEventSlot { seconds = 555f, kind = RunEventSlotKind.Mutator },
                new RunEventSlot { seconds = 635f, kind = RunEventSlotKind.Event },
            };
            schedule.eventSlotJitterSeconds = jitter;
            schedule.livingArenaSeconds = new[] { 300f, 600f };
            schedule.eventPool = new[]
            {
                new RunEventPoolEntry { type = RunEventType.GoldGoblin, fromSeconds = 0f },
                new RunEventPoolEntry { type = RunEventType.BloodMoon, fromSeconds = 0f },
                // Elite Ambush lasts until its elites die: only the last event slot may pick it.
                new RunEventPoolEntry { type = RunEventType.EliteAmbush, fromSeconds = 330f },
            };
            return schedule;
        }

        private static List<RunBeatEvent> Record(GameEventBus bus)
        {
            var beats = new List<RunBeatEvent>();
            bus.Subscribe<RunBeatEvent>(e => beats.Add(e));
            return beats;
        }

        // ---- Timeline ----

        [TestCase(0.016f)]
        [TestCase(0.5f)]
        [TestCase(100f)]
        [TestCase(1000f)]
        public void Moments_FireOnceAndInOrder_AtAnyStep(float dt)
        {
            var bus = new GameEventBus();
            var clock = new RunClock();
            var timeline = new RunTimeline(new RunScheduleProvider(CreateSchedule()), clock, bus);
            timeline.Initialize();
            timeline.Reseed(1234);
            List<RunBeatEvent> beats = Record(bus);

            while (clock.Seconds < 900f)
            {
                clock.Tick(dt, GameState.Playing);
                timeline.Advance();
            }

            Assert.AreEqual(9, beats.Count, "3 mini-bosses + 4 slots + 2 living-arena moments, each once");
            float[] expected = { 70f, 150f, 240f, 300f, 480f, 555f, 600f, 635f, 720f };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], beats[i].Seconds, 1e-3f, $"beat {i} out of order");
            }
            Assert.AreEqual(RunBeatKind.MiniBoss, beats[2].Kind);
            Assert.AreEqual(RunBeatKind.LivingArena, beats[3].Kind);
            Assert.AreEqual(RunBeatKind.EventSlot, beats[5].Kind);
            Assert.AreEqual(2, beats[5].Index, "the mutator slot keeps its schedule index");
        }

        [Test]
        public void ClockJump_DoesNotFireTheSkippedMoments()
        {
            var bus = new GameEventBus();
            var clock = new RunClock();
            var timeline = new RunTimeline(new RunScheduleProvider(CreateSchedule()), clock, bus);
            timeline.Reseed(7);
            List<RunBeatEvent> beats = Record(bus);

            clock.Tick(10f, GameState.Playing);
            timeline.Advance();
            clock.JumpTo(500f); // DEV +1 min / wave jump / staged scene
            timeline.Advance();
            Assert.AreEqual(0, beats.Count, "moments before the jump target count as passed");

            clock.Tick(60f, GameState.Playing);
            timeline.Advance();
            Assert.AreEqual(1, beats.Count);
            Assert.AreEqual(555f, beats[0].Seconds, 1e-3f, "only the moments after the jump fire");

            // A new run on the same clock (Reset) starts the moments again.
            clock.Reset();
            timeline.Advance();
            clock.Tick(80f, GameState.Playing);
            timeline.Advance();
            Assert.AreEqual(2, beats.Count);
            Assert.AreEqual(70f, beats[1].Seconds, 1e-3f);
        }

        [Test]
        public void SlotJitter_IsSeeded_AndStaysWithinTheSchedule()
        {
            RunScheduleConfig schedule = CreateSchedule(jitter: 10f);
            float[] SlotTimes(int seed)
            {
                var timeline = new RunTimeline(new RunScheduleProvider(schedule), new RunClock(), new GameEventBus());
                timeline.Reseed(seed);
                var times = new float[schedule.eventSlots.Length];
                for (int i = 0; i < timeline.BeatCount; i++)
                {
                    RunBeat beat = timeline.GetBeat(i);
                    if (beat.Kind == RunBeatKind.EventSlot) times[beat.Index] = beat.Seconds;
                    else Assert.AreEqual(beat.Kind == RunBeatKind.MiniBoss ? schedule.miniBossSeconds[beat.Index] : schedule.livingArenaSeconds[beat.Index], beat.Seconds, 1e-4f, "only slots jitter");
                    if (i > 0) Assert.LessOrEqual(timeline.GetBeat(i - 1).Seconds, beat.Seconds, "sorted after the jitter");
                }
                return times;
            }

            float[] a = SlotTimes(1000);
            float[] b = SlotTimes(1000);
            float[] c = SlotTimes(1001);
            CollectionAssert.AreEqual(a, b, "one seed — one set of slot moments");
            CollectionAssert.AreNotEqual(a, c, "another seed moves the slots");
            for (int i = 0; i < a.Length; i++)
            {
                Assert.LessOrEqual(Mathf.Abs(a[i] - schedule.eventSlots[i].seconds), 10f + 1e-4f);
            }
        }

        [Test]
        public void Tick_IsZeroGc()
        {
            var bus = new GameEventBus();
            var clock = new RunClock();
            var timeline = new RunTimeline(new RunScheduleProvider(CreateSchedule(jitter: 10f)), clock, bus);
            timeline.Initialize();
            int fired = 0;
            System.Action<RunBeatEvent> onBeat = _ => fired++;
            bus.Subscribe(onBeat);

            clock.Tick(0.01f, GameState.Playing);
            timeline.Advance(); // first played tick seeds and jitters (once)
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 2000; i++)
            {
                clock.Tick(0.5f, GameState.Playing);
                timeline.Advance();
            }
            int allocated = GcAllocs.End();
            Assert.AreEqual(9, fired, "every moment fired inside the measured loop");
            Assert.AreEqual(0, allocated, $"RunTimeline tick must be Zero-GC (allocated {allocated} times)");
        }

        // ---- Event stream, mini-bosses ----

        private sealed class Rig
        {
            public GameEventBus Bus;
            public HeroHealth Hero;
            public EnemySpawner Waves;
            public RunEventService Events;
            public RunTimeline Timeline;
            public MiniBossSpawner MiniBosses;
            public RunEventScheduler Scheduler;
            public MapBossDirector Boss;
            public RunClock Clock => Timeline.Clock;

            /// <summary>One combat step: clock, timeline, boss, the stream and the event manager, like a frame of the run.</summary>
            public void Step(float dt)
            {
                Clock.Tick(dt, GameState.Playing);
                Timeline.Advance();
                Boss.Advance();
                MiniBosses.Tick();
                Scheduler.Tick();
                Events.TickEvent(dt);
            }
        }

        private Rig CreateRig(RunScheduleConfig schedule, int seed, bool ftueRun = false)
        {
            var rig = new Rig { Bus = new GameEventBus() };
            var runtimeStats = new HeroRuntimeStats();
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = 100000;
            heroData.moveSpeed = 6f;
            var heroGo = Track(new GameObject("TimelineHero"));
            rig.Hero = heroGo.AddComponent<HeroHealth>();
            typeof(HeroHealth).GetField("heroData", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Hero, heroData);
            rig.Hero.Construct(runtimeStats, rig.Bus, null);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(rig.Hero, null);

            var mob = Track(ScriptableObject.CreateInstance<EnemyData>());
            mob.hp = 50;
            mob.speed = 2f;
            mob.contactDamage = 1;
            var cfg = Track(ScriptableObject.CreateInstance<EnemyRulesConfig>());
            cfg.maxActiveEnemies = 300;
            cfg.spawnRadiusMax = 15f;
            cfg.goldGoblinData = AssetDatabase.LoadAssetAtPath<FleeingLootEnemyData>("Assets/_ScriptableObjects/Enemies/GoldGoblinData.asset");
            Assert.IsNotNull(cfg.goldGoblinData);
            var fog = Track(ScriptableObject.CreateInstance<RunMutatorData>());
            fog.mutatorType = RunMutatorType.Fog;
            fog.durationSeconds = 18f;
            fog.minSeconds = 0f;
            var glass = Track(ScriptableObject.CreateInstance<RunMutatorData>());
            glass.mutatorType = RunMutatorType.GlassHorde;
            glass.durationSeconds = 18f;
            glass.minSeconds = 0f;
            cfg.mutators = new List<RunMutatorData> { fog, glass };
            if (schedule.enemies == null || schedule.enemies.Length == 0)
            {
                schedule.enemies = new[] { new RunEnemyEntry { enemy = mob, debutSeconds = 0f, spawnWeight = 1f } };
            }

            var wavesGo = Track(new GameObject("TimelineWaves", typeof(EnemySpawner)));
            rig.Waves = wavesGo.GetComponent<EnemySpawner>();
            typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig.Waves, cfg);
            rig.Waves.Construct(rig.Hero, null, rig.Bus, null);
            rig.Waves.SetFtueRun(ftueRun);
            rig.Waves.SetRunSchedule(schedule);
            rig.Waves.EnsurePoolsInitialized();

            var eventsGo = Track(new GameObject("TimelineEvents", typeof(RunEventService)));
            rig.Events = eventsGo.GetComponent<RunEventService>();
            rig.Events.Construct(rig.Waves, rig.Hero, null, null, null, rig.Bus, null, rig.Waves.RuntimeModifiers);

            // The wave manager's standalone scaling runs on its director's clock: the timeline shares it.
            rig.Timeline = new RunTimeline(new RunScheduleProvider(schedule), rig.Waves.Director.Clock, rig.Bus);
            rig.Timeline.Reseed(seed);
            rig.Boss = new MapBossDirector(rig.Waves, new RunScheduleProvider(schedule), rig.Clock, rig.Bus);
            rig.MiniBosses = new MiniBossSpawner(rig.Waves, rig.Bus, bossDirector: rig.Boss, clock: rig.Clock);
            rig.MiniBosses.Initialize();
            rig.Scheduler = new RunEventScheduler(rig.Events, rig.Waves, rig.Timeline, rig.Bus, bossDirector: rig.Boss);
            rig.Scheduler.Initialize();
            return rig;
        }

        /// <summary>Brings the forest's map boss now (22.1d2): the run enters the boss phase.</summary>
        private static void StartBossFight(Rig rig, RunScheduleConfig schedule)
        {
            schedule.boss = RunScheduleProvider.LoadDefault().boss;
            schedule.bossTimeSeconds = rig.Clock.Seconds;
            rig.Boss.Advance();
            Assert.IsTrue(rig.Boss.IsBossPhase, "the map boss is on the arena");
        }

        private static void EndBossFight(Rig rig)
        {
            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Boss.Advance();
            Assert.IsFalse(rig.Boss.IsBossPhase, "the boss is gone: back to the horde");
        }

        [Test]
        public void ClockJump_DropsTheWaitingMiniBossAndSlot_AndTheyComeAgainAtTheirMoments()
        {
            RunScheduleConfig schedule = CreateSchedule();
            Rig rig = CreateRig(schedule, seed: 7);
            var started = new List<RunEventType>();
            rig.Bus.Subscribe<RunEventStartedEvent>(e => started.Add(e.EventType));

            // The boss fight from 1:00 holds the stream and the mini-boss: the 150 s slot and the 240 s mini-boss wait.
            while (rig.Clock.Seconds < 60f) rig.Step(0.5f);
            StartBossFight(rig, schedule);
            while (rig.Clock.Seconds < 245f) rig.Step(0.5f);
            Assert.AreEqual(1, rig.Scheduler.PendingSlot, "the 150 s slot waits");
            Assert.AreEqual(1, rig.MiniBosses.PendingCount, "the 240 s mini-boss waits");
            Assert.AreEqual(0, started.Count);

            // DEV "time 0:30" (EnemySpawner.JumpToTime): the arena is cleared, the clock goes back.
            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Clock.JumpTo(30f);
            schedule.boss = null; // no second fight in this run
            rig.Step(0.1f);
            Assert.AreEqual(-1, rig.Scheduler.PendingSlot, "the waiting slot stays with the time the clock left");
            Assert.AreEqual(0, rig.MiniBosses.PendingCount, "so does the waiting mini-boss");
            while (rig.Clock.Seconds < 60f) rig.Step(0.5f);
            Assert.AreEqual(0, rig.MiniBosses.SpawnedCount, "no mini-boss at 0:30");
            Assert.AreEqual(0, started.Count, "no event at 0:30");

            // The moments come again as the clock crosses them, once.
            while (rig.Clock.Seconds < 75f) rig.Step(0.5f);
            Assert.AreEqual(1, started.Count, "the 70 s slot starts its event");
            while (rig.Clock.Seconds < 250f) rig.Step(0.5f);
            Assert.AreEqual(1, rig.MiniBosses.SpawnedCount, "the 240 s mini-boss comes once");
        }

        [Test]
        public void Slot_WaitsForTheRunningEventMutatorAndBoss_AndTheQueueDoesNotGrow()
        {
            RunScheduleConfig schedule = CreateSchedule();
            Rig rig = CreateRig(schedule, seed: 5);
            var started = new List<RunEventType>();
            rig.Bus.Subscribe<RunEventStartedEvent>(e => started.Add(e.EventType));

            // A DEV mutator runs when the 70 s slot comes: the slot waits, no event joins the mutator.
            rig.Clock.JumpTo(60f);
            rig.Timeline.Advance();
            Assert.IsTrue(rig.Events.StartMutator(RunMutatorType.Fog));
            rig.Step(10.5f);
            Assert.AreEqual(0, rig.Scheduler.PendingSlot, "the 70 s slot waits");
            Assert.AreEqual(0, started.Count, "an event never runs with a mutator");
            Assert.IsTrue(rig.Events.IsMutatorActive);

            // The mutator ends after its 18 s: the waiting slot starts its event on the next step.
            rig.Step(8f);
            rig.Step(0.1f);
            Assert.IsFalse(rig.Events.IsMutatorActive);
            Assert.AreEqual(1, started.Count);
            Assert.AreEqual(-1, rig.Scheduler.PendingSlot);

            // While the boss is alive the next slot waits, and a newer slot drops it instead of queueing.
            rig.Events.EndCurrentEvent(false, Vector3.zero);
            StartBossFight(rig, schedule);
            while (rig.Clock.Seconds < 640f) rig.Step(0.5f);
            Assert.AreEqual(3, rig.Scheduler.PendingSlot, "only the newest slot (635 s) waits");
            Assert.AreEqual(2, rig.Scheduler.DroppedCount, "150 s and 555 s were dropped, not queued");
            Assert.AreEqual(1, started.Count, "nothing starts during the boss fight");
            Assert.IsFalse(rig.Events.IsMutatorActive);

            EndBossFight(rig);
            rig.Step(0.5f);
            Assert.AreEqual(2, started.Count, "the boss is dead: the waiting slot starts");
            Assert.AreEqual(2, rig.Scheduler.StartedCount);
        }

        [Test]
        public void FtueWindow_HoldsSlotsAndMiniBosses_UntilItEnds()
        {
            RunScheduleConfig schedule = CreateSchedule();
            schedule.ftueWindows = new[] { new RunFtueWindow { endSeconds = 32.5f, hpMultiplier = 1f, damageMultiplier = 1f, targetAlive = 6 } };
            schedule.eventSlots = new[] { new RunEventSlot { seconds = 10f, kind = RunEventSlotKind.Event } };
            schedule.miniBossSeconds = new[] { 20f };
            Rig rig = CreateRig(schedule, seed: 3, ftueRun: true);

            while (rig.Clock.Seconds < 30f) rig.Step(0.5f);
            Assert.IsFalse(rig.Events.IsEventActive, "no event in the first run's FTUE window");
            Assert.AreEqual(0, rig.MiniBosses.SpawnedCount, "no mini-boss in the FTUE window");

            while (rig.Clock.Seconds < 34f) rig.Step(0.5f);
            Assert.IsTrue(rig.Events.IsEventActive, "the slot starts once the window is over");
            Assert.AreEqual(1, rig.MiniBosses.SpawnedCount);
        }

        private static List<string> PlayStream(RunTimelineTests owner, int seed)
        {
            Rig rig = owner.CreateRig(owner.CreateSchedule(jitter: 10f), seed);
            var log = new List<string>();
            rig.Bus.Subscribe<RunEventStartedEvent>(e => log.Add($"{e.EventType}@{rig.Clock.Seconds:F1}"));
            rig.Bus.Subscribe<RunMutatorStartedEvent>(e => log.Add($"{e.MutatorType}@{rig.Clock.Seconds:F1}"));
            while (rig.Clock.Seconds < 900f)
            {
                rig.Step(0.25f);
                Assert.IsFalse(rig.Events.IsEventActive && rig.Events.IsMutatorActive, "event and mutator never run together");
            }
            return log;
        }

        [Test]
        public void OneSeed_GivesTheSameEventsAndMutatorsAtTheSameMoments()
        {
            List<string> a = PlayStream(this, 1000);
            List<string> b = PlayStream(this, 1000);
            List<string> c = PlayStream(this, 4242);
            Assert.AreEqual(4, a.Count, $"every slot started: {string.Join(", ", a)}");
            CollectionAssert.AreEqual(a, b, "one seed — the same stream");
            CollectionAssert.AreNotEqual(a, c, "another seed — another stream");
            Assert.IsTrue(a[2].StartsWith("Fog") || a[2].StartsWith("GlassHorde"), $"slot 3 starts a mutator: {a[2]}");
            for (int i = 0; i < a.Count; i++)
            {
                if (i != 2) Assert.IsFalse(a[i].StartsWith("Fog") || a[i].StartsWith("GlassHorde"), $"slot {i} starts an event: {a[i]}");
                if (i > 0) Assert.AreNotEqual(a[i - 1].Split('@')[0], a[i].Split('@')[0], "never the same event twice in a row");
            }
        }

        [Test]
        public void ForestSchedule_SpawnsExactlyThreeMiniBosses_AtTheirMoments()
        {
            RunScheduleConfig forest = RunScheduleProvider.LoadDefault();
            Assert.IsNotNull(forest);
            CollectionAssert.AreEqual(new[] { 240f, 480f, 720f }, forest.miniBossSeconds, "3 mini-bosses: 4:00, 8:00, 12:00");
            Assert.AreEqual(6, forest.eventSlots.Length);
            int mutatorSlots = 0;
            for (int i = 0; i < forest.eventSlots.Length; i++)
            {
                if (forest.eventSlots[i].kind == RunEventSlotKind.Mutator) mutatorSlots++;
            }
            Assert.AreEqual(2, mutatorSlots, "4 events and 2 mutators in one stream");
            Assert.AreEqual(3, forest.eventPool.Length, "Gold Goblin, Blood Moon and Elite Ambush (22.3b)");
            CollectionAssert.AreEqual(new[] { 300f, 600f }, forest.livingArenaSeconds);

            Rig rig = CreateRig(forest, seed: 11);
            var spawnTimes = new List<float>();
            int seen = 0;
            while (rig.Clock.Seconds < 900f)
            {
                rig.Step(0.5f);
                rig.Events.EndCurrentEvent(false, Vector3.zero); // keep the arena light; mini-bosses do not care
                if (rig.MiniBosses.SpawnedCount != seen)
                {
                    seen = rig.MiniBosses.SpawnedCount;
                    spawnTimes.Add(rig.Clock.Seconds);
                }
            }

            Assert.AreEqual(3, spawnTimes.Count, "exactly three mini-bosses in 15 minutes");
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(forest.miniBossSeconds[i], spawnTimes[i], 0.51f, $"mini-boss {i + 1} at its moment");
            }
        }
    }
}
