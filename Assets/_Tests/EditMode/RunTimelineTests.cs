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
    /// 22.1d1, 22.13: the run's moments by run time — <see cref="RunTimeline"/> fires the mini-bosses and one event slot in
    /// each window between two bosses once and in order, a clock jump skips them, <see cref="RunEventScheduler"/> starts
    /// one event at a time, <see cref="MiniBossSpawner"/> spawns the scheduled mini-bosses.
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

        private RunEventData CreateEvent(RunEventType type, float duration)
        {
            var data = Track(ScriptableObject.CreateInstance<RunEventData>());
            data.type = type;
            data.eventId = type.ToString();
            data.titleFallback = type.ToString();
            data.durationSeconds = duration;
            return data;
        }

        /// <summary>
        /// Mini-bosses at 100, 300 and 500 s, the map's boss at 700 s. Point windows put the event slots exactly at
        /// 130, 330 and 530 s; wide ones let them move inside [130, 270], [330, 470], [530, 670].
        /// </summary>
        private RunScheduleConfig CreateSchedule(bool wideWindows = false)
        {
            var schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            schedule.miniBossSeconds = new[] { 100f, 300f, 500f };
            schedule.bossTimeSeconds = 700f;
            schedule.eventClearAfterBossSeconds = 30f;
            schedule.eventClearBeforeBossSeconds = wideWindows ? 30f : 170f;
            schedule.eventPool = new[]
            {
                new RunEventPoolEntry { data = CreateEvent(RunEventType.GoldGoblin, 22f), weight = 1f },
                new RunEventPoolEntry { data = CreateEvent(RunEventType.BloodMoon, 25f), weight = 1f },
                new RunEventPoolEntry { data = CreateEvent(RunEventType.Fog, 18f), weight = 1f },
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

        [Test]
        public void EventWindows_LieBetweenBosses_AndEmptyOnesAreSkipped()
        {
            var schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            schedule.miniBossSeconds = new[] { 600f, 60f, 300f };
            schedule.bossTimeSeconds = 900f;
            Vector2[] windows = schedule.BuildEventWindows();
            CollectionAssert.AreEqual(
                new[] { new Vector2(90f, 240f), new Vector2(330f, 540f), new Vector2(630f, 840f) }, windows,
                "one window between each two bosses: 30 s after one, 60 s before the next");

            schedule.miniBossSeconds = new[] { 100f, 150f, 950f };
            windows = schedule.BuildEventWindows();
            Assert.AreEqual(1, windows.Length, "100 → 150 is too short; a mini-boss after the map's boss does not count");
            Assert.AreEqual(new Vector2(180f, 840f), windows[0]);
        }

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

            Assert.AreEqual(6, beats.Count, "3 mini-bosses + 3 event slots, each once");
            float[] expected = { 100f, 130f, 300f, 330f, 500f, 530f };
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i], beats[i].Seconds, 1e-3f, $"beat {i} out of order");
                Assert.AreEqual(i % 2 == 0 ? RunBeatKind.MiniBoss : RunBeatKind.EventSlot, beats[i].Kind);
                Assert.AreEqual(i / 2, beats[i].Index, "a slot carries its window's index");
            }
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
            clock.JumpTo(320f); // DEV +1 min / staged scene
            timeline.Advance();
            Assert.AreEqual(0, beats.Count, "moments before the jump target count as passed");

            clock.Tick(60f, GameState.Playing);
            timeline.Advance();
            Assert.AreEqual(1, beats.Count);
            Assert.AreEqual(330f, beats[0].Seconds, 1e-3f, "only the moments after the jump fire");

            // A new run on the same clock (Reset) starts the moments again.
            clock.Reset();
            timeline.Advance();
            clock.Tick(140f, GameState.Playing);
            timeline.Advance();
            Assert.AreEqual(3, beats.Count);
            Assert.AreEqual(100f, beats[1].Seconds, 1e-3f);
            Assert.AreEqual(130f, beats[2].Seconds, 1e-3f);
        }

        [Test]
        public void EventSlots_AreSeeded_AndStayInTheirWindows()
        {
            RunScheduleConfig schedule = CreateSchedule(wideWindows: true);
            float[] SlotTimes(int seed)
            {
                var timeline = new RunTimeline(new RunScheduleProvider(schedule), new RunClock(), new GameEventBus());
                timeline.Reseed(seed);
                Assert.AreEqual(3, timeline.EventWindowCount);
                var times = new float[timeline.EventWindowCount];
                for (int i = 0; i < timeline.BeatCount; i++)
                {
                    RunBeat beat = timeline.GetBeat(i);
                    if (beat.Kind == RunBeatKind.EventSlot)
                    {
                        times[beat.Index] = beat.Seconds;
                        Vector2 window = timeline.GetEventWindow(beat.Index);
                        Assert.That(beat.Seconds, Is.InRange(window.x, window.y), "a slot stays inside its window");
                    }
                    else Assert.AreEqual(schedule.miniBossSeconds[beat.Index], beat.Seconds, 1e-4f, "mini-bosses keep their moment");
                    if (i > 0) Assert.LessOrEqual(timeline.GetBeat(i - 1).Seconds, beat.Seconds, "sorted after the draw");
                }
                return times;
            }

            float[] a = SlotTimes(1000);
            float[] b = SlotTimes(1000);
            float[] c = SlotTimes(1001);
            CollectionAssert.AreEqual(a, b, "one seed — one set of slot moments");
            CollectionAssert.AreNotEqual(a, c, "another seed moves the slots");
        }

        [Test]
        public void Tick_IsZeroGc()
        {
            var bus = new GameEventBus();
            var clock = new RunClock();
            var timeline = new RunTimeline(new RunScheduleProvider(CreateSchedule(wideWindows: true)), clock, bus);
            timeline.Initialize();
            int fired = 0;
            System.Action<RunBeatEvent> onBeat = _ => fired++;
            bus.Subscribe(onBeat);

            clock.Tick(0.01f, GameState.Playing);
            timeline.Advance(); // first played tick seeds and draws the slots (once)
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 2000; i++)
            {
                clock.Tick(0.5f, GameState.Playing);
                timeline.Advance();
            }
            int allocated = GcAllocs.End();
            Assert.AreEqual(6, fired, "every moment fired inside the measured loop");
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
            rig.Events.Construct(rig.Waves, rig.Hero, eventBus: rig.Bus, enemyRuntimeModifiers: rig.Waves.RuntimeModifiers,
                scheduleProvider: new RunScheduleProvider(schedule));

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

            // The boss fight from 1:50 holds the stream and the mini-boss: the 130 s slot and the 300 s mini-boss wait.
            while (rig.Clock.Seconds < 110f) rig.Step(0.5f);
            Assert.AreEqual(1, rig.MiniBosses.SpawnedCount, "the 100 s mini-boss came");
            StartBossFight(rig, schedule);
            while (rig.Clock.Seconds < 305f) rig.Step(0.5f);
            Assert.AreEqual(0, rig.Scheduler.PendingSlot, "the 130 s slot waits");
            Assert.AreEqual(1, rig.MiniBosses.PendingCount, "the 300 s mini-boss waits");
            Assert.AreEqual(0, started.Count);

            // DEV "time 0:30" (EnemySpawner.JumpToTime): the arena is cleared, the clock goes back.
            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Clock.JumpTo(30f);
            schedule.boss = null; // no second fight in this run
            rig.Step(0.1f);
            Assert.AreEqual(-1, rig.Scheduler.PendingSlot, "the waiting slot stays with the time the clock left");
            Assert.AreEqual(0, rig.MiniBosses.PendingCount, "so does the waiting mini-boss");
            while (rig.Clock.Seconds < 95f) rig.Step(0.5f);
            Assert.AreEqual(1, rig.MiniBosses.SpawnedCount, "no mini-boss at 0:30");
            Assert.AreEqual(0, started.Count, "no event at 0:30");

            // The moments come again as the clock crosses them, once.
            while (rig.Clock.Seconds < 135f) rig.Step(0.5f);
            Assert.AreEqual(2, rig.MiniBosses.SpawnedCount, "the 100 s mini-boss comes again");
            Assert.AreEqual(1, started.Count, "the 130 s slot starts its event");
            while (rig.Clock.Seconds < 310f) rig.Step(0.5f);
            Assert.AreEqual(3, rig.MiniBosses.SpawnedCount, "the 300 s mini-boss comes once");
        }

        [Test]
        public void Slot_WaitsForTheRunningEventAndBoss_AndTheQueueDoesNotGrow()
        {
            RunScheduleConfig schedule = CreateSchedule();
            Rig rig = CreateRig(schedule, seed: 5);
            var started = new List<RunEventType>();
            rig.Bus.Subscribe<RunEventStartedEvent>(e => started.Add(e.EventType));

            // A DEV Fog runs when the 130 s slot comes: the slot waits, no second event joins it.
            rig.Clock.JumpTo(120f);
            rig.Timeline.Advance();
            Assert.IsTrue(rig.Events.StartEvent(RunEventType.Fog));
            rig.Step(10.5f);
            Assert.AreEqual(0, rig.Scheduler.PendingSlot, "the 130 s slot waits");
            Assert.AreEqual(1, started.Count, "one event at a time");
            Assert.AreEqual(RunEventType.Fog, rig.Events.ActiveEventType);

            // Fog ends after its 18 s: the waiting slot starts its event on the next step.
            rig.Step(8f);
            rig.Step(0.1f);
            Assert.AreEqual(2, started.Count);
            Assert.IsTrue(rig.Events.IsEventActive);
            Assert.AreEqual(-1, rig.Scheduler.PendingSlot);

            // The boss fight ends the running event; while the boss is alive the next slot waits, and a newer slot
            // drops it instead of queueing.
            StartBossFight(rig, schedule);
            rig.Step(0.1f);
            Assert.IsFalse(rig.Events.IsEventActive, "no event runs into the boss fight");
            while (rig.Clock.Seconds < 540f) rig.Step(0.5f);
            Assert.AreEqual(2, rig.Scheduler.PendingSlot, "only the newest slot (530 s) waits");
            Assert.AreEqual(1, rig.Scheduler.DroppedCount, "330 s was dropped, not queued");
            Assert.AreEqual(2, started.Count, "nothing starts during the boss fight");

            EndBossFight(rig);
            rig.Step(0.5f);
            Assert.AreEqual(3, started.Count, "the boss is dead: the waiting slot starts");
            Assert.AreEqual(2, rig.Scheduler.StartedCount, "the scheduler started two; the first was the DEV menu's");
        }

        [Test]
        public void FtueWindow_HoldsSlotsAndMiniBosses_UntilItEnds()
        {
            RunScheduleConfig schedule = CreateSchedule();
            schedule.ftueWindows = new[] { new RunFtueWindow { endSeconds = 32.5f, hpMultiplier = 1f, damageMultiplier = 1f, targetAlive = 6 } };
            // Mini-bosses at 5 and 20 s with a slot at 10 s between them.
            schedule.miniBossSeconds = new[] { 5f, 20f };
            schedule.eventClearAfterBossSeconds = 5f;
            schedule.eventClearBeforeBossSeconds = 10f;
            Rig rig = CreateRig(schedule, seed: 3, ftueRun: true);

            while (rig.Clock.Seconds < 30f) rig.Step(0.5f);
            Assert.IsFalse(rig.Events.IsEventActive, "no event in the first run's FTUE window");
            Assert.AreEqual(0, rig.MiniBosses.SpawnedCount, "no mini-boss in the FTUE window");

            while (rig.Clock.Seconds < 34f) rig.Step(0.5f);
            Assert.IsTrue(rig.Events.IsEventActive, "the slot starts once the window is over");
            Assert.AreEqual(2, rig.MiniBosses.SpawnedCount, "both waiting mini-bosses come");
        }

        private static List<string> PlayStream(RunTimelineTests owner, int seed)
        {
            Rig rig = owner.CreateRig(owner.CreateSchedule(wideWindows: true), seed);
            var log = new List<string>();
            rig.Bus.Subscribe<RunEventStartedEvent>(e => log.Add($"{e.EventType}@{rig.Clock.Seconds:F1}"));
            while (rig.Clock.Seconds < 700f) rig.Step(0.25f);
            return log;
        }

        [Test]
        public void OneSeed_GivesTheSameEventsAtTheSameMoments()
        {
            List<string> a = PlayStream(this, 1000);
            List<string> b = PlayStream(this, 1000);
            List<string> c = PlayStream(this, 4242);
            Assert.AreEqual(3, a.Count, $"one event in each window: {string.Join(", ", a)}");
            CollectionAssert.AreEqual(a, b, "one seed — the same stream");
            CollectionAssert.AreNotEqual(a, c, "another seed — another stream");
            for (int i = 1; i < a.Count; i++)
            {
                Assert.AreNotEqual(a[i - 1].Split('@')[0], a[i].Split('@')[0], "never the same event twice in a row");
            }
        }

        [Test]
        public void ForestSchedule_ThreeMiniBossesAndOneEventBetweenEachTwoBosses()
        {
            RunScheduleConfig forest = RunScheduleProvider.LoadDefault();
            Assert.IsNotNull(forest);
            CollectionAssert.AreEqual(new[] { 60f, 300f, 600f }, forest.miniBossSeconds, "3 mini-bosses: 1:00, 5:00, 10:00");
            Assert.AreEqual(3, forest.BuildEventWindows().Length, "one event between each two bosses");
            CollectionAssert.AreEquivalent(
                new[] { RunEventType.GoldGoblin, RunEventType.BloodMoon, RunEventType.Fog, RunEventType.EliteSurge },
                System.Array.ConvertAll(forest.eventPool, e => e.data.type), "the forest's events (22.13)");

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
