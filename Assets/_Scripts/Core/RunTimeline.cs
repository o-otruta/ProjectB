using System;
using VContainer;
using VContainer.Unity;
using UnityEngine;
using ProjectB.Arena;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.Core
{
    /// <summary>One scheduled moment of the run: its kind, its index in the schedule block and its run second.</summary>
    public struct RunBeat
    {
        public RunBeatKind Kind;
        public int Index;
        public float Seconds;
    }

    /// <summary>
    /// The run's scheduled moments by run time (plan 22.1d1): the mini-bosses of <see cref="RunScheduleConfig"/> and
    /// one event slot in each window between two bosses (22.13, <see cref="RunScheduleConfig.BuildEventWindows"/>).
    /// The moments are sorted once into an array of structs; each tick compares the run clock only with the next one and
    /// publishes <see cref="RunBeatEvent"/> for every moment the played seconds crossed, in order, once. The action is
    /// done by the subscriber of that kind (<see cref="MiniBossSpawner"/>, <see cref="RunEventScheduler"/>).
    /// A clock jump (<see cref="RunClock.JumpCount"/>: DEV menu, staged scenes, a new run) does not fire the moments it
    /// skipped: they count as passed.
    /// An event slot's second is drawn inside its window and the event stream's picks are drawn from
    /// <see cref="Random"/>, a <see cref="SpawnRandom"/> seeded from the run seed apart from the spawn stream.
    /// Zero-GC per tick.
    /// </summary>
    public sealed class RunTimeline : IInitializable, ITickable
    {
        /// <summary>Mixed into the run seed so the timeline stream differs from the spawn stream of the same seed.</summary>
        public const int TimelineSalt = 0x22D1_7153;

        private readonly RunScheduleProvider provider;
        private readonly RunClock clock;
        private readonly GameEventBus eventBus;
        private readonly ArenaGenerator arenaGenerator;
        private readonly SpawnRandom random = new SpawnRandom();

        private RunBeat[] beats = Array.Empty<RunBeat>();
        private Vector2[] eventWindows = Array.Empty<Vector2>();
        private int beatCount;
        private int nextIndex;
        private bool isInitialized;
        private bool isSeeded;
        private int seenJumpCount;
        private float lastSeconds;

        [Inject]
        public RunTimeline(RunScheduleProvider provider, RunClock clock, GameEventBus eventBus, ArenaGenerator arenaGenerator = null)
        {
            this.provider = provider ?? new RunScheduleProvider();
            this.clock = clock ?? new RunClock();
            this.eventBus = eventBus;
            this.arenaGenerator = arenaGenerator;
        }

        public RunScheduleConfig Schedule => provider.Schedule;
        public RunClock Clock => clock;

        /// <summary>The timeline's seeded stream: event slot seconds and the event stream's picks.</summary>
        public SpawnRandom Random => random;

        public int BeatCount => beatCount;

        /// <summary>Index of the next moment to fire (== <see cref="BeatCount"/> when all have passed).</summary>
        public int NextIndex => nextIndex;

        public RunBeat GetBeat(int index) => beats[index];

        public void Initialize()
        {
            if (isInitialized) return;
            isInitialized = true;

            RunScheduleConfig schedule = provider.Schedule;
            int miniBosses = schedule.miniBossSeconds != null ? schedule.miniBossSeconds.Length : 0;
            eventWindows = schedule.BuildEventWindows();
            beats = new RunBeat[miniBosses + eventWindows.Length];
            beatCount = 0;
            for (int i = 0; i < miniBosses; i++) Add(RunBeatKind.MiniBoss, i, schedule.miniBossSeconds[i]);
            // Until the run is seeded a slot stands at the start of its window.
            for (int i = 0; i < eventWindows.Length; i++) Add(RunBeatKind.EventSlot, i, eventWindows[i].x);
            Sort();
        }

        /// <summary>The window of event slot <paramref name="index"/> (x = from, y = to, run seconds).</summary>
        public Vector2 GetEventWindow(int index) => eventWindows[index];

        public int EventWindowCount
        {
            get
            {
                if (!isInitialized) Initialize();
                return eventWindows.Length;
            }
        }

        /// <summary>
        /// Seeds the stream and draws each event slot's second inside its window (tests; the game seeds from the arena on
        /// the first played tick).
        /// </summary>
        public void Reseed(int runSeed)
        {
            Initialize();
            random.Reseed(SpawnRandom.DeriveSeed(runSeed) ^ TimelineSalt);
            isSeeded = true;

            for (int i = 0; i < beatCount; i++)
            {
                if (beats[i].Kind != RunBeatKind.EventSlot) continue;
                Vector2 window = eventWindows[beats[i].Index];
                beats[i].Seconds = window.y > window.x ? random.Range(window.x, window.y) : window.x;
            }
            Sort();
            // Moments up to the last processed second stay passed; the rest fire as the clock crosses them.
            RewindTo(lastSeconds);
        }

        public void Tick()
        {
            Advance();
        }

        /// <summary>Fires every moment the played run seconds crossed since the last call. Zero-GC.</summary>
        public void Advance()
        {
            if (!isInitialized) Initialize();

            float now = clock.Seconds;
            if (!isSeeded)
            {
                // The run seed is known once the arena is built, long before the clock runs.
                if (now <= 0f) return;
                Reseed(arenaGenerator != null ? arenaGenerator.CurrentSeed : 0);
            }

            if (clock.JumpCount != seenJumpCount || now < lastSeconds)
            {
                seenJumpCount = clock.JumpCount;
                RewindTo(now);
                lastSeconds = now;
                return;
            }

            while (nextIndex < beatCount && beats[nextIndex].Seconds <= now)
            {
                RunBeat beat = beats[nextIndex];
                nextIndex++;
                eventBus?.Publish(new RunBeatEvent(beat.Kind, beat.Index, beat.Seconds));
            }
            lastSeconds = now;
        }

        /// <summary>Run second of the next moment of <paramref name="kind"/> still to come, or -1.</summary>
        public float GetNextSeconds(RunBeatKind kind)
        {
            for (int i = nextIndex; i < beatCount; i++)
            {
                if (beats[i].Kind == kind) return beats[i].Seconds;
            }
            return -1f;
        }

        /// <summary>True when a moment of <paramref name="kind"/> lies in [<paramref name="from"/>, <paramref name="to"/>).</summary>
        public bool HasBeatBetween(RunBeatKind kind, float from, float to)
        {
            if (!isInitialized) Initialize();
            for (int i = 0; i < beatCount; i++)
            {
                RunBeat beat = beats[i];
                if (beat.Kind == kind && beat.Seconds >= from && beat.Seconds < to) return true;
            }
            return false;
        }

        /// <summary>Moments at or before <paramref name="seconds"/> count as passed; the next one is the first after it.</summary>
        private void RewindTo(float seconds)
        {
            nextIndex = 0;
            while (nextIndex < beatCount && beats[nextIndex].Seconds <= seconds)
            {
                nextIndex++;
            }
        }

        private void Add(RunBeatKind kind, int index, float seconds)
        {
            beats[beatCount++] = new RunBeat { Kind = kind, Index = index, Seconds = Math.Max(0f, seconds) };
        }

        /// <summary>Stable insertion sort by time (no allocation; a dozen moments).</summary>
        private void Sort()
        {
            for (int i = 1; i < beatCount; i++)
            {
                RunBeat key = beats[i];
                int j = i - 1;
                while (j >= 0 && beats[j].Seconds > key.Seconds)
                {
                    beats[j + 1] = beats[j];
                    j--;
                }
                beats[j + 1] = key;
            }
        }
    }
}
