using System;
using System.Collections.Generic;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Starts the run's events (plan 22.1d1, one kind since 22.13): at each event slot of <see cref="RunTimeline"/> —
    /// one in each window between two bosses — it picks an event of the map's pool by weight, not the last one when
    /// another fits, and starts it through <see cref="RunEventService"/>. A slot waits while another event runs, in the
    /// map's boss fight, while the spawn flow is frozen and during the first run's FTUE windows; the queue does not grow —
    /// a newer slot drops a waiting one, and so does a clock jump (DEV menu, staged scenes, a new run): the waiting slot
    /// belongs to the time the clock left. The boss fight ends a running event.
    /// Picks draw from the timeline's seeded stream: one run seed with the same play gives the same events at the same
    /// moments. Zero-GC per tick.
    /// </summary>
    public sealed class RunEventScheduler : IInitializable, ITickable, IDisposable
    {
        private readonly RunEventService events;
        private readonly EnemySpawner enemySpawner;
        private readonly RunTimeline timeline;
        private readonly GameEventBus eventBus;
        private readonly EnemyScaling injectedScaling;
        private readonly MapBossDirector bossDirector;
        private readonly Action<RunBeatEvent> cachedOnBeat;
        private readonly List<RunEventData> pickBuffer = new List<RunEventData>(8);
        private readonly List<float> weightBuffer = new List<float>(8);
        private int seenJumpCount;
        private bool isSubscribed;

        [Inject]
        public RunEventScheduler(
            RunEventService events,
            EnemySpawner enemySpawner,
            RunTimeline timeline,
            GameEventBus eventBus,
            EnemyScaling scaling = null,
            MapBossDirector bossDirector = null)
        {
            this.bossDirector = bossDirector;
            this.events = events;
            this.enemySpawner = enemySpawner;
            this.timeline = timeline;
            this.eventBus = eventBus;
            injectedScaling = scaling;
            cachedOnBeat = OnBeat;
            seenJumpCount = timeline != null ? timeline.Clock.JumpCount : 0;
        }

        /// <summary>Index of the slot waiting to start, or -1.</summary>
        public int PendingSlot { get; private set; } = -1;

        /// <summary>Slots that started an event this run.</summary>
        public int StartedCount { get; private set; }

        /// <summary>Slots dropped this run: a newer slot came while they waited, or nothing in the pool fit.</summary>
        public int DroppedCount { get; private set; }

        public void Initialize()
        {
            if (isSubscribed || eventBus == null) return;
            eventBus.Subscribe(cachedOnBeat);
            isSubscribed = true;
        }

        public void Dispose()
        {
            if (!isSubscribed) return;
            eventBus.Unsubscribe(cachedOnBeat);
            isSubscribed = false;
        }

        public void Tick()
        {
            if (events == null) return;
            DropPendingOnClockJump();

            // No event runs into the boss fight.
            if (events.IsEventActive && IsBossPhase)
            {
                events.FinishCurrentEvent();
            }

            if (PendingSlot >= 0) TryStartPending();
        }

        private void OnBeat(RunBeatEvent evt)
        {
            if (evt.Kind != RunBeatKind.EventSlot) return;
            DropPendingOnClockJump();
            if (PendingSlot >= 0) DroppedCount++;
            PendingSlot = evt.Index;
            TryStartPending();
        }

        private void DropPendingOnClockJump()
        {
            if (timeline == null || timeline.Clock.JumpCount == seenJumpCount) return;
            seenJumpCount = timeline.Clock.JumpCount;
            PendingSlot = -1;
        }

        private void TryStartPending()
        {
            if (!IsStreamFree()) return;

            PendingSlot = -1;
            RunEventData picked = PickEvent(timeline.Schedule, timeline.Clock.Seconds);
            if (picked != null && events.StartEvent(picked)) StartedCount++;
            else DroppedCount++;
        }

        private bool IsStreamFree()
        {
            if (events == null || enemySpawner == null || timeline == null) return false;
            if (enemySpawner.IsHeroDead || enemySpawner.IsAttractMode || enemySpawner.IsSpawnFrozen) return false;
            if (events.IsEventActive) return false;
            if (IsBossPhase) return false;
            EnemyScaling scaling = injectedScaling ?? enemySpawner.Scaling;
            return !scaling.IsFtueWindow(enemySpawner.IsFtueRun);
        }

        // In the boss fight and after the victory (22.1e).
        private bool IsBossPhase => bossDirector != null && bossDirector.HoldsRunMoments;

        /// <summary>An event of the pool open at <paramref name="now"/> by weight, not the last one when another fits.</summary>
        private RunEventData PickEvent(RunScheduleConfig schedule, float now)
        {
            if (events.Config == null || !events.Config.eventsEnabled || schedule == null || schedule.eventPool == null)
                return null;

            float total = Collect(schedule.eventPool, now, events.LastTriggeredEventType);
            if (pickBuffer.Count == 0) total = Collect(schedule.eventPool, now, RunEventType.None);
            if (pickBuffer.Count == 0) return null;

            float roll = timeline.Random.Value * total;
            float acc = 0f;
            for (int i = 0; i < pickBuffer.Count; i++)
            {
                acc += weightBuffer[i];
                if (roll < acc) return pickBuffer[i];
            }
            return pickBuffer[pickBuffer.Count - 1];
        }

        private float Collect(RunEventPoolEntry[] pool, float now, RunEventType skip)
        {
            pickBuffer.Clear();
            weightBuffer.Clear();
            float total = 0f;
            for (int i = 0; i < pool.Length; i++)
            {
                RunEventPoolEntry entry = pool[i];
                if (entry == null || !entry.IsOpenAt(now) || entry.data.type == skip) continue;
                if (!events.CanStartEvent(entry.data)) continue;
                pickBuffer.Add(entry.data);
                weightBuffer.Add(entry.weight);
                total += entry.weight;
            }
            return total;
        }
    }
}
