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
    /// The run's single stream of events and mutators (plan 22.1d1): each event slot of the run schedule starts either
    /// an event from the map's pool or a mutator, never both at once, through <see cref="WaveEventManager"/>.
    /// A slot waits while another event or mutator runs, in the map's boss fight, while the wave flow is frozen and
    /// during the first run's FTUE windows; the queue does not grow — a newer slot drops a waiting one.
    /// Picks draw from the timeline's seeded stream: one run seed with the same play gives the same events at the same
    /// moments. Zero-GC per tick.
    /// </summary>
    public sealed class RunEventScheduler : IInitializable, ITickable, IDisposable
    {
        private readonly WaveEventManager events;
        private readonly WaveManager waveManager;
        private readonly RunTimeline timeline;
        private readonly GameEventBus eventBus;
        private readonly EnemyScaling injectedScaling;
        private readonly MapBossDirector bossDirector;
        private readonly Action<RunBeatEvent> cachedOnBeat;
        private readonly WaveEventType[] eventBuffer = new WaveEventType[8];
        private readonly List<WaveMutatorData> mutatorBuffer = new List<WaveMutatorData>(8);
        private bool isSubscribed;

        [Inject]
        public RunEventScheduler(
            WaveEventManager events,
            WaveManager waveManager,
            RunTimeline timeline,
            GameEventBus eventBus,
            EnemyScaling scaling = null,
            MapBossDirector bossDirector = null)
        {
            this.bossDirector = bossDirector;
            this.events = events;
            this.waveManager = waveManager;
            this.timeline = timeline;
            this.eventBus = eventBus;
            injectedScaling = scaling;
            cachedOnBeat = OnBeat;
        }

        /// <summary>Index of the slot waiting to start, or -1.</summary>
        public int PendingSlot { get; private set; } = -1;

        /// <summary>Slots that started an event or a mutator this run.</summary>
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

            // A mutator does not run into the boss fight.
            if (events.IsMutatorActive && IsBossPhase)
            {
                events.EndCurrentMutator(completed: true);
            }

            if (PendingSlot >= 0) TryStartPending();
        }

        private void OnBeat(RunBeatEvent evt)
        {
            if (evt.Kind != RunBeatKind.EventSlot) return;
            if (PendingSlot >= 0) DroppedCount++;
            PendingSlot = evt.Index;
            TryStartPending();
        }

        private void TryStartPending()
        {
            if (!IsStreamFree()) return;

            int slotIndex = PendingSlot;
            PendingSlot = -1;
            RunScheduleConfig schedule = timeline.Schedule;
            if (schedule.eventSlots == null || slotIndex >= schedule.eventSlots.Length)
            {
                DroppedCount++;
                return;
            }

            float now = timeline.Clock.Seconds;
            bool started;
            if (schedule.eventSlots[slotIndex].kind == RunEventSlotKind.Mutator)
            {
                WaveMutatorData mutator = PickMutator(now);
                started = mutator != null && events.StartMutator(mutator);
            }
            else
            {
                WaveEventType type = PickEvent(schedule, now);
                started = type != WaveEventType.None && events.StartEvent(type);
            }

            if (started) StartedCount++;
            else DroppedCount++;
        }

        private bool IsStreamFree()
        {
            if (events == null || waveManager == null || timeline == null) return false;
            if (waveManager.IsHeroDead || waveManager.IsAttractMode || waveManager.IsWaveFrozen) return false;
            if (events.IsEventActive || events.IsMutatorActive) return false;
            if (IsBossPhase) return false;
            EnemyScaling scaling = injectedScaling ?? waveManager.Scaling;
            return !scaling.IsFtueWindow(waveManager.IsFtueRun);
        }

        // In the boss fight and after the victory (22.1e).
        private bool IsBossPhase => bossDirector != null && bossDirector.HoldsRunMoments;

        /// <summary>An event of the pool open at <paramref name="now"/>, not the last one when another fits.</summary>
        private WaveEventType PickEvent(RunScheduleConfig schedule, float now)
        {
            WaveConfig cfg = events.Config;
            if (cfg == null || schedule.eventPool == null) return WaveEventType.None;

            int count = CollectEvents(schedule, cfg, now, events.LastTriggeredEventType);
            if (count == 0) count = CollectEvents(schedule, cfg, now, WaveEventType.None);
            return count > 0 ? eventBuffer[timeline.Random.Range(0, count)] : WaveEventType.None;
        }

        private int CollectEvents(RunScheduleConfig schedule, WaveConfig cfg, float now, WaveEventType skip)
        {
            int count = 0;
            for (int i = 0; i < schedule.eventPool.Length && count < eventBuffer.Length; i++)
            {
                RunEventPoolEntry entry = schedule.eventPool[i];
                if (entry.type == WaveEventType.None || entry.type == skip || now < entry.fromSeconds) continue;
                bool enabled = entry.type == WaveEventType.CorridorHorde ? cfg.corridorHordeEnabled : cfg.waveEventsEnabled;
                if (!enabled || !events.CanStartEvent(entry.type)) continue;
                eventBuffer[count++] = entry.type;
            }
            return count;
        }

        /// <summary>A mutator open at <paramref name="now"/> by weight, not the last one when another fits.</summary>
        private WaveMutatorData PickMutator(float now)
        {
            WaveConfig cfg = events.Config;
            if (cfg == null || !cfg.waveMutatorsEnabled || cfg.waveMutators == null) return null;

            CollectMutators(cfg, now, events.LastTriggeredMutatorType);
            if (mutatorBuffer.Count == 0) CollectMutators(cfg, now, WaveMutatorType.None);
            if (mutatorBuffer.Count == 0) return null;

            float totalWeight = 0f;
            for (int i = 0; i < mutatorBuffer.Count; i++)
            {
                totalWeight += Math.Max(0.01f, mutatorBuffer[i].selectionWeight);
            }

            float roll = timeline.Random.Value * totalWeight;
            float acc = 0f;
            for (int i = 0; i < mutatorBuffer.Count; i++)
            {
                acc += Math.Max(0.01f, mutatorBuffer[i].selectionWeight);
                if (roll < acc) return mutatorBuffer[i];
            }
            return mutatorBuffer[mutatorBuffer.Count - 1];
        }

        private void CollectMutators(WaveConfig cfg, float now, WaveMutatorType skip)
        {
            mutatorBuffer.Clear();
            for (int i = 0; i < cfg.waveMutators.Count; i++)
            {
                WaveMutatorData candidate = cfg.waveMutators[i];
                if (candidate == null || !candidate.IsEligibleAt(now) || candidate.mutatorType == skip) continue;
                mutatorBuffer.Add(candidate);
            }
        }
    }
}
