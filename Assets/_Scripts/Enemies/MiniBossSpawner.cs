using System;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Events;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Spawns a mini-boss at each mini-boss moment of the run schedule (plan 22.1d1), instead of every fifth wave.
    /// A due mini-boss waits in the map's boss fight (<see cref="MapBossDirector"/>), while the wave flow is frozen (DEV, staged scenes), during the
    /// first run's FTUE windows and while the arena is at the enemy cap; due ones are kept, so a run gets every
    /// scheduled mini-boss and its shard. A clock jump (DEV menu, staged scenes, a new run) drops the ones still
    /// waiting: like the moments the jump skipped (<see cref="RunTimeline"/>), they belong to the time the clock left.
    /// Zero-GC per tick.
    /// </summary>
    public sealed class MiniBossSpawner : IInitializable, ITickable, IDisposable
    {
        private readonly EnemySpawner enemySpawner;
        private readonly GameEventBus eventBus;
        private readonly EnemyScaling injectedScaling;
        private readonly MapBossDirector bossDirector;
        private readonly Action<RunBeatEvent> cachedOnBeat;
        private readonly RunClock clock;
        private int seenJumpCount;
        private bool isSubscribed;
        private EnemyBase lastMiniBoss;

        [Inject]
        public MiniBossSpawner(EnemySpawner enemySpawner, GameEventBus eventBus, EnemyScaling scaling = null,
            MapBossDirector bossDirector = null, RunClock clock = null)
        {
            this.clock = clock;
            seenJumpCount = clock != null ? clock.JumpCount : 0;
            this.bossDirector = bossDirector;
            this.enemySpawner = enemySpawner;
            this.eventBus = eventBus;
            injectedScaling = scaling;
            cachedOnBeat = OnBeat;
        }

        /// <summary>Mini-bosses whose moment has come and that still wait to spawn.</summary>
        public int PendingCount { get; private set; }

        /// <summary>Mini-bosses this spawner has put on the arena this run.</summary>
        public int SpawnedCount { get; private set; }

        public EnemyBase LastMiniBoss => lastMiniBoss;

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
            DropPendingOnClockJump();
            if (PendingCount > 0) TrySpawnPending();
        }

        private void OnBeat(RunBeatEvent evt)
        {
            if (evt.Kind != RunBeatKind.MiniBoss) return;
            DropPendingOnClockJump();
            PendingCount++;
            TrySpawnPending();
        }

        private void DropPendingOnClockJump()
        {
            if (clock == null || clock.JumpCount == seenJumpCount) return;
            seenJumpCount = clock.JumpCount;
            PendingCount = 0;
        }

        private void TrySpawnPending()
        {
            if (!CanSpawnNow()) return;
            EnemyBase miniBoss = enemySpawner.SpawnMiniBoss();
            if (miniBoss == null) return;
            lastMiniBoss = miniBoss;
            PendingCount--;
            SpawnedCount++;
        }

        private bool CanSpawnNow()
        {
            if (enemySpawner == null || enemySpawner.IsHeroDead || !enemySpawner.HasHeroTarget) return false;
            if (enemySpawner.IsAttractMode || enemySpawner.IsSpawnFrozen) return false;
            // No mini-boss starts in the boss fight or after the victory.
            if (bossDirector != null && bossDirector.HoldsRunMoments) return false;
            if (!enemySpawner.CanSpawnMoreEnemies) return false;
            EnemyScaling scaling = injectedScaling ?? enemySpawner.Scaling;
            return !scaling.IsFtueWindow(enemySpawner.IsFtueRun);
        }
    }
}
