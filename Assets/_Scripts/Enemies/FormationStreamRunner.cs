using System;
using Unity.Profiling;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Feeds stream formations (22.3b): one enemy type pours in along one corridor in small batches for a few
    /// seconds — the goblin corridor. <see cref="SpawnDirector"/> decides when a stream starts; this service only
    /// keeps it going. One stream at a time. It stops in the boss fight, when the hero dies, when the waves freeze and
    /// on a clock jump. No banner and no slot in the event stream. Zero allocations per frame.
    /// </summary>
    public sealed class FormationStreamRunner : IInitializable, ITickable, IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("FormationStreamRunner.Tick");

        private readonly SpawnDirector director;
        private readonly EnemySpawner enemySpawner;
        private readonly GameManager gameManager;

        private SpawnPatternData pattern;
        private EnemyData enemy;
        private Vector3 direction = Vector3.forward;
        private float remainingSeconds;
        private float batchTimer;

        public bool IsActive => pattern != null;
        public SpawnPatternData ActivePattern => pattern;
        public EnemyData ActiveEnemy => enemy;
        /// <summary>Where the corridor comes from, seen from the hero (XZ, unit length).</summary>
        public Vector3 Direction => direction;
        public float RemainingSeconds => remainingSeconds;
        /// <summary>Enemies the current (or the last) stream has spawned.</summary>
        public int SpawnedInStream { get; private set; }
        public int StreamsStarted { get; private set; }

        [Inject]
        public FormationStreamRunner(SpawnDirector director, EnemySpawner enemySpawner, GameManager gameManager)
        {
            this.director = director;
            this.enemySpawner = enemySpawner;
            this.gameManager = gameManager;
        }

        public void Initialize()
        {
            director?.SetStreamRunner(this);
        }

        public void Dispose()
        {
            Stop();
        }

        /// <summary>
        /// Starts a stream of <paramref name="streamPattern"/> made of <paramref name="streamEnemy"/> and spawns its
        /// first batch at once. A running stream is replaced. Returns the enemies of the first batch, -1 when the
        /// stream cannot start.
        /// </summary>
        public int Begin(SpawnPatternData streamPattern, EnemyData streamEnemy)
        {
            if (streamPattern == null || streamEnemy == null || director == null || enemySpawner == null) return -1;

            pattern = streamPattern;
            enemy = streamEnemy;
            float angle = enemySpawner.SpawnRng.Range(0f, Mathf.PI * 2f);
            direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            remainingSeconds = Mathf.Max(0.1f, streamPattern.streamDuration);
            batchTimer = BatchInterval;
            SpawnedInStream = 0;
            StreamsStarted++;
            return SpawnBatch();
        }

        public void Stop()
        {
            pattern = null;
            enemy = null;
            remainingSeconds = 0f;
            batchTimer = 0f;
        }

        public void Tick()
        {
            if (pattern == null) return;
            using (TickMarker.Auto())
            {
                if (gameManager != null && gameManager.CurrentState != GameState.Playing) return;
                TickWithDeltaTime(Time.deltaTime);
            }
        }

        /// <summary>Deterministic step; EditMode tests call it with a synthetic dt.</summary>
        public void TickWithDeltaTime(float dt)
        {
            if (pattern == null || dt <= 0f) return;

            // A freeze stops the stream when it starts (SpawnDirector.OnFreezeChanged); a stream started by hand in
            // test mode keeps going.
            if (enemySpawner == null || enemySpawner.IsHeroDead || director.IsBossPhase)
            {
                Stop();
                return;
            }

            // A long frame does not pour batches past the stream's end.
            float interval = BatchInterval;
            batchTimer -= Mathf.Min(dt, remainingSeconds);
            while (batchTimer <= 0f && pattern != null)
            {
                batchTimer += interval;
                SpawnBatch();
            }

            remainingSeconds -= dt;
            if (remainingSeconds <= 0f)
            {
                Stop();
            }
        }

        private float BatchInterval => pattern != null ? Mathf.Max(0.05f, pattern.streamBatchInterval) : 1f;

        private int SpawnBatch()
        {
            if (!enemySpawner.CanSpawnMoreEnemies) return 0;

            int spawned = director.SpawnFormation(
                SpawnFormationType.Corridor,
                enemy,
                Mathf.Max(1, pattern.streamBatchSize),
                directionOverride: direction,
                arcAngleDeg: pattern.arcAngleDegrees,
                spreadRadius: pattern.spreadRadius,
                // The corridor's width keeps the batch off-screen at its sides.
                extraMargin: Mathf.Max(0f, pattern.corridorHalfWidth) + pattern.extraOffscreenMargin,
                hpScaleOverride: pattern.hpScale,
                allowElite: pattern.allowElite,
                minRadiusOverride: pattern.minRadius,
                ignoreTierMultipliers: pattern.ignoreTierMultipliers,
                closingSpeedMultiplier: pattern.closingSpeedMultiplier);
            SpawnedInStream += spawned;
            return spawned;
        }
    }
}
