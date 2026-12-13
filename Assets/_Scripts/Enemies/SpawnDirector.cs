using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Scoped population director (Sprint 19.2): maintains targetAlive(t) continuously,
    /// spawns cohesive Fodder packs and tactical formations off-screen with zero GC allocations in Tick.
    /// A formation with its own enemy waits for that enemy's debut on the map and rests its pause after it fires;
    /// a stream formation (Corridor) is fed over time by <see cref="FormationStreamRunner"/> (22.3b).
    /// </summary>
    public sealed class SpawnDirector : IInitializable, ITickable, IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("SpawnDirector.Tick");

        private readonly EnemySpawner enemySpawner;
        private readonly DensityCurveConfig densityConfig;
        private readonly GameManager gameManager;
        private readonly RunLaunchContext launchContext;
        private readonly AttractModeConfig attractConfig;
        private readonly RunStartGate startGate;
        private readonly RunClock runClock;
        // A standalone director (bare EnemySpawner without a game scope, tests) has no GameManager to run the clock.
        private readonly bool ownsRunClock;

        private EnemyScaling scaling;

        private readonly Vector3[] formationPointsBuffer = new Vector3[300];
        private readonly List<RunEnemyEntry> eligibleEntriesBuffer = new List<RunEnemyEntry>(32);
        private readonly List<RunEnemyEntry> tierEntriesBuffer = new List<RunEnemyEntry>(16);
        private readonly List<SpawnPatternData> eligiblePatternsBuffer = new List<SpawnPatternData>(16);
        private readonly List<EnemyBase> stampedeTracked = new List<EnemyBase>(128);

        private readonly Func<Vector3, float, float> cachedOffscreenResolver;
        private readonly MapBossDirector bossDirector;

        private bool isInitialized;
        private float spawnAccumulator;
        private float nextFormationTimer = 18f;

        private RunEnemyEntry pendingPackEntry;
        private int pendingPackSize;
        private bool trackedBossPhase;
        private int totalFormationSpawns;
        private int lastFormationCount;
        private SpawnFormationType lastFormationType;
        // Seconds before each pattern of densityConfig.patterns (same index) may be picked again.
        private float[] patternCooldowns = Array.Empty<float>();
        private FormationStreamRunner streamRunner;

        /// <summary>The run clock this director reads (its own when it runs without a game scope).</summary>
        public RunClock Clock => runClock;

        /// <summary>Roster and multipliers at the run's moment (22.1c); the wave manager's when not injected.</summary>
        private EnemyScaling Scaling => scaling ??= enemySpawner.Scaling;

        public float SpawnAccumulator => spawnAccumulator;
        public float CurrentTargetAlive { get; private set; }

        /// <summary>Share of the attract plateau kept alive; the calm menu fight on slow devices lowers it.</summary>
        public float AttractPopulationScale { get; set; } = 1f;
        public int ActiveStampedeCount => stampedeTracked.Count;
        public int TotalFormationSpawns => totalFormationSpawns;
        public int LastFormationCount => lastFormationCount;
        public SpawnFormationType LastFormationType => lastFormationType;

        /// <summary>Feeds stream formations (Corridor); null without a game scope, and then streams do not start.</summary>
        public FormationStreamRunner StreamRunner => streamRunner;

        /// <summary>Called by the runner when the scope builds it: the runner needs this director, not the other way round.</summary>
        public void SetStreamRunner(FormationStreamRunner runner) => streamRunner = runner;

        [Inject]
        public SpawnDirector(
            EnemySpawner enemySpawner,
            DensityCurveConfig densityConfig = null,
            RunStatistics runStatistics = null,
            GameManager gameManager = null,
            GameEventBus eventBus = null,
            RunLaunchContext launchContext = null,
            AttractModeConfig attractConfig = null,
            RunStartGate startGate = null,
            RunClock runClock = null,
            EnemyScaling scaling = null,
            MapBossDirector bossDirector = null)
        {
            this.scaling = scaling;
            this.bossDirector = bossDirector;
            this.runClock = runClock ?? runStatistics?.Clock;
            if (this.runClock == null)
            {
                this.runClock = new RunClock();
                ownsRunClock = true;
            }
            this.enemySpawner = enemySpawner;
            this.densityConfig = densityConfig;
            this.gameManager = gameManager;
            this.launchContext = launchContext;
            this.attractConfig = attractConfig;
            this.startGate = startGate;

            cachedOffscreenResolver = ResolveOffscreenDistance;

            float firstDelay = this.densityConfig != null ? Mathf.Max(1f, this.densityConfig.firstFormationDelay) : 18f;
            nextFormationTimer = firstDelay;
        }

        public void Initialize()
        {
            if (isInitialized) return;
            isInitialized = true;

            if (enemySpawner != null)
            {
                enemySpawner.UseScopedSpawnDirector();
                enemySpawner.SetSpawnDirector(this);
            }
        }

        /// <summary>True in the map boss fight (22.1d2): the horde keeps the schedule's share of fodder, no formations.</summary>
        public bool IsBossPhase => bossDirector != null && bossDirector.IsBossPhase;

        public void Dispose()
        {
            stampedeTracked.Clear();
            eligibleEntriesBuffer.Clear();
            tierEntriesBuffer.Clear();
            eligiblePatternsBuffer.Clear();
        }

        public void Tick()
        {
            using (TickMarker.Auto())
            {
                if (enemySpawner == null || enemySpawner.IsHeroDead || !enemySpawner.HasHeroTarget)
                {
                    return;
                }

                if (gameManager != null && gameManager.CurrentState != GameState.Playing)
                {
                    return;
                }

                TickWithDeltaTime(Time.deltaTime);
            }
        }

        /// <summary>
        /// Deterministic per-frame step; callable directly from EditMode tests with synthetic dt.
        /// </summary>
        public void TickWithDeltaTime(float dt)
        {
            if (dt <= 0f || enemySpawner == null || enemySpawner.IsHeroDead || !enemySpawner.HasHeroTarget)
            {
                return;
            }

            UpdateStampedeEnemies();

            if (enemySpawner.IsSpawnFrozen)
            {
                return;
            }

            // First run: no spawn and no run clock until the player moves (21.16).
            if (startGate != null && startGate.IsHolding)
            {
                return;
            }

            if (ownsRunClock)
            {
                runClock.Tick(dt, GameState.Playing);
            }

            bool isAttract = launchContext != null && launchContext.IsAttract;
            // The horde starts a moment after the run (the attract fight almost at once).
            float startDelay = isAttract ? 0.05f : (densityConfig != null ? Mathf.Max(0f, densityConfig.initialStartDelay) : 0f);
            if (runClock.Seconds < startDelay)
            {
                return;
            }
            enemySpawner.EnsureSpawnRandomSeeded();

            bool bossPhase = IsBossPhase;
            if (bossPhase != trackedBossPhase)
            {
                // A pack picked for the horde does not walk into the boss fight (fodder only there), and back.
                trackedBossPhase = bossPhase;
                ClearPendingPack();
            }

            float targetAlive = EvaluateTargetAliveForState(runClock.Minutes);
            CurrentTargetAlive = targetAlive;

            float k = densityConfig != null ? densityConfig.spawnRateGainK : 1.0f;
            float minRate = densityConfig != null ? densityConfig.minSpawnRate : 0.5f;
            float maxRate = densityConfig != null ? densityConfig.maxSpawnRate : 55f;

            float rate = DensityCurveConfig.ComputeSpawnRate(targetAlive, enemySpawner.Registry.Count, k, minRate, maxRate);
            if (rate > 0f)
            {
                float maxAcc = Mathf.Max(16f, maxRate * 0.5f);
                spawnAccumulator = Mathf.Min(maxAcc, spawnAccumulator + rate * dt);
            }

            float seconds = Scaling.Seconds;
            bool isFtueWindow = !isAttract && Scaling.IsFtueWindow(enemySpawner.IsFtueRun);
            if (!isAttract && !isFtueWindow && !bossPhase)
            {
                TickFormationScheduler(dt, seconds, targetAlive);
            }

            DrainPackSpawner(seconds, isFtueWindow, targetAlive);
        }

        public float EvaluateTargetAliveForState(float playTimeMinutes)
        {
            int maxActive = enemySpawner != null ? enemySpawner.MaxActiveEnemies : 300;
            if (launchContext != null && launchContext.IsAttract)
            {
                float plateau = attractConfig != null ? attractConfig.targetAlivePlateau : 60f;
                return Mathf.Clamp(plateau * AttractPopulationScale, 10f, Mathf.Max(1, maxActive));
            }

            float share = bossDirector != null ? bossDirector.HordeTargetShare : 1f;
            float mutatorMult = enemySpawner != null && enemySpawner.RuntimeModifiers != null
                ? enemySpawner.RuntimeModifiers.MutatorEnemyCountMultiplier
                : 1f;

            // The first run's FTUE windows keep their own small crowd (22.1c: by run time, not by wave).
            if (enemySpawner != null
                && Scaling.TryGetFtueWindowAt(playTimeMinutes * 60f, enemySpawner.IsFtueRun, out RunFtueWindow ftue))
            {
                float ftueTarget = Mathf.Max(1, ftue.targetAlive) * Mathf.Max(0.1f, mutatorMult);
                return Mathf.Clamp(ftueTarget, 0f, Mathf.Max(1, maxActive));
            }

            if (densityConfig != null)
            {
                return densityConfig.EvaluateEffectiveTargetAlive(playTimeMinutes, share, mutatorMult, maxActive);
            }

            float fallbackTarget = Mathf.Clamp(12f + playTimeMinutes * 24f, 12f, 230f);
            fallbackTarget *= share;
            fallbackTarget *= Mathf.Max(0.1f, mutatorMult);
            return Mathf.Clamp(fallbackTarget, 0f, Mathf.Max(1, maxActive));
        }

        /// <summary>
        /// A time jump (DEV menu, staged scenes, benchmarks): moves the run clock to <paramref name="seconds"/>, also
        /// backwards, so the density, the roster, the enemy scaling and the run's moments follow it.
        /// </summary>
        public void OnJumpTo(float seconds)
        {
            runClock.JumpTo(Mathf.Max(0f, seconds));
            spawnAccumulator = 0f;
            ClearPendingPack();
            stampedeTracked.Clear();
            nextFormationTimer = 6f;
            // A stream and the pauses belong to the moment the clock left.
            streamRunner?.Stop();
            ResetPatternCooldowns();
        }

        public void OnFreezeChanged(bool frozen)
        {
            spawnAccumulator = 0f;
            pendingPackEntry = null;
            pendingPackSize = 0;
            if (frozen)
            {
                stampedeTracked.Clear();
                streamRunner?.Stop();
            }
        }

        /// <summary>
        /// Spawns <paramref name="pattern"/> now (the scheduler and the DEV menu); a stream starts in
        /// <see cref="StreamRunner"/>. The debut of its enemy is not checked here — the scheduler does that.
        /// Starts the pattern's pause when it spawns.
        /// </summary>
        public int SpawnPattern(SpawnPatternData pattern)
        {
            if (pattern == null || enemySpawner == null || !enemySpawner.CanSpawnMoreEnemies)
            {
                return 0;
            }

            float seconds = Scaling.Seconds;
            EnemyData enemyData = pattern.overrideEnemy != null
                ? pattern.overrideEnemy
                : SelectEnemyForTier(seconds, pattern.enemyTier);
            if (enemyData == null)
            {
                return 0;
            }

            if (pattern.IsStream)
            {
                int firstBatch = streamRunner != null ? streamRunner.Begin(pattern, enemyData) : -1;
                if (firstBatch < 0) return 0;
                StartCooldown(pattern);
                return firstBatch;
            }

            int spawned = SpawnFormation(
                pattern.formationType,
                enemyData,
                pattern.EvaluateCount(seconds / 60f),
                directionOverride: null,
                arcAngleDeg: pattern.arcAngleDegrees,
                spreadRadius: pattern.spreadRadius,
                extraMargin: pattern.extraOffscreenMargin,
                hpScaleOverride: pattern.hpScale,
                allowElite: pattern.allowElite,
                minRadiusOverride: pattern.minRadius,
                ignoreTierMultipliers: pattern.ignoreTierMultipliers,
                closingSpeedMultiplier: pattern.closingSpeedMultiplier,
                stampedeDuration: pattern.stampedeDuration);
            if (spawned > 0) StartCooldown(pattern);
            return spawned;
        }

        /// <summary>
        /// True when the scheduler may pick <paramref name="pattern"/> at <paramref name="seconds"/> of the run: its
        /// minutes and weight, its pause, and — when it brings its own enemy — that enemy's debut on this map.
        /// </summary>
        public bool IsPatternAvailable(SpawnPatternData pattern, float seconds)
        {
            if (pattern == null || pattern.weight <= 0f || !pattern.IsActiveAt(seconds / 60f)) return false;
            if (CooldownRemaining(pattern) > 0f) return false;
            return pattern.overrideEnemy == null || Scaling.Roster.IsAvailable(pattern.overrideEnemy, seconds);
        }

        /// <summary>Seconds before <paramref name="pattern"/> may be picked again (0 when it is free).</summary>
        public float CooldownRemaining(SpawnPatternData pattern)
        {
            int index = IndexOfPattern(pattern);
            return index >= 0 && index < patternCooldowns.Length ? Mathf.Max(0f, patternCooldowns[index]) : 0f;
        }

        public int SpawnFormation(
            SpawnFormationType formationType,
            EnemyData enemyData,
            int requestedCount,
            Vector3? directionOverride = null,
            float arcAngleDeg = 115f,
            float spreadRadius = 1.5f,
            float extraMargin = 1.5f,
            float hpScaleOverride = 1f,
            bool allowElite = false,
            float minRadiusOverride = 0f,
            bool ignoreTierMultipliers = false,
            float closingSpeedMultiplier = 1f,
            float stampedeDuration = 9f)
        {
            if (enemyData == null || enemySpawner == null || requestedCount <= 0)
            {
                return 0;
            }

            int slots = enemySpawner.AvailableEnemySlots;
            int count = Mathf.Min(requestedCount, slots);
            if (count <= 0)
            {
                return 0;
            }

            enemySpawner.EnsurePoolsInitialized();
            Vector3 heroPos = enemySpawner.HeroPosition;
            Vector3 fwdDir;
            if (directionOverride.HasValue && directionOverride.Value.sqrMagnitude > 1e-4f)
            {
                fwdDir = new Vector3(directionOverride.Value.x, 0f, directionOverride.Value.z).normalized;
            }
            else if (enemySpawner.TryGetHeroMoveDirection(out Vector3 moveDir))
            {
                fwdDir = moveDir;
            }
            else
            {
                float randA = enemySpawner.SpawnRng.Range(0f, Mathf.PI * 2f);
                fwdDir = new Vector3(Mathf.Cos(randA), 0f, Mathf.Sin(randA));
            }

            float baseAngle = enemySpawner.SpawnRng.Range(0f, Mathf.PI * 2f);
            int generated = SpawnFormationMath.ComputePositions(
                formationType,
                heroPos,
                fwdDir,
                count,
                arcAngleDeg,
                spreadRadius,
                extraMargin,
                minRadiusOverride,
                baseAngle,
                cachedOffscreenResolver,
                formationPointsBuffer,
                out Vector3 stampedeDir);

            int spawned = 0;
            bool spawnedElite = false;
            float flankMin = densityConfig != null ? densityConfig.flankMinAngleDeg : DensityCurveConfig.DefaultFlankMinAngleDeg;
            float flankMax = densityConfig != null ? densityConfig.flankMaxAngleDeg : DensityCurveConfig.DefaultFlankMaxAngleDeg;
            float flankDirect = densityConfig != null ? densityConfig.flankDirectRadius : 4f;

            for (int i = 0; i < generated; i++)
            {
                if (!enemySpawner.CanSpawnMoreEnemies) break;

                Vector3 pos = EnsureUnblockedOffscreenPosition(heroPos, formationPointsBuffer[i], extraMargin);
                float flankDeg = formationType == SpawnFormationType.Stampede ? 0f : PickRandomFlankAngle(flankMin, flankMax);

                EnemyBase enemy = enemySpawner.SpawnDirectedEnemy(
                    enemyData,
                    pos,
                    allowElite: allowElite && !spawnedElite,
                    hpScaleOverride: hpScaleOverride,
                    flankAngleDeg: flankDeg,
                    flankDirectRadius: flankDirect,
                    formationSpeedMultiplier: closingSpeedMultiplier,
                    ignoreTierHpMultiplier: ignoreTierMultipliers);

                if (enemy == null) break;

                spawned++;
                if (enemy.IsElite) spawnedElite = true;

                if (formationType == SpawnFormationType.Stampede)
                {
                    enemy.ConfigureStampede(stampedeDir, stampedeDuration, closingSpeedMultiplier);
                    stampedeTracked.Add(enemy);
                }
            }

            if (spawned > 0)
            {
                lastFormationType = formationType;
                lastFormationCount = spawned;
                totalFormationSpawns += spawned;
            }

            return spawned;
        }

        private void TickFormationScheduler(float dt, float seconds, float targetAlive)
        {
            if (densityConfig == null || densityConfig.patterns == null || densityConfig.patterns.Count == 0)
            {
                return;
            }

            EnsurePatternCooldowns();
            for (int i = 0; i < patternCooldowns.Length; i++)
            {
                if (patternCooldowns[i] > 0f) patternCooldowns[i] -= dt;
            }

            nextFormationTimer -= dt;
            if (nextFormationTimer > 0f)
            {
                return;
            }

            float minInterval = Mathf.Max(5f, densityConfig.formationIntervalMin);
            float maxInterval = Mathf.Max(minInterval, densityConfig.formationIntervalMax);
            nextFormationTimer = enemySpawner.SpawnRng.Range(minInterval, maxInterval);

            float overshootCap = Mathf.Min(enemySpawner.MaxActiveEnemies, targetAlive + densityConfig.formationMaxOvershoot);
            if (enemySpawner.Registry.Count >= overshootCap || !enemySpawner.CanSpawnMoreEnemies)
            {
                return;
            }

            SpawnPatternData chosen = SelectPatternAt(seconds);
            if (chosen != null)
            {
                SpawnPattern(chosen);
            }
        }

        private void DrainPackSpawner(float seconds, bool isFtueWindow, float targetAlive)
        {
            int targetCap = Mathf.Min(enemySpawner.MaxActiveEnemies, Mathf.CeilToInt(targetAlive));
            if (enemySpawner.Registry.Count >= targetCap || !enemySpawner.CanSpawnMoreEnemies || spawnAccumulator < 1f)
            {
                return;
            }

            int safetyIterations = 0;
            while (spawnAccumulator >= 1f && enemySpawner.CanSpawnMoreEnemies && enemySpawner.Registry.Count < targetCap && safetyIterations++ < 16)
            {
                if (pendingPackEntry == null || !IsEntryValidForCurrentState(pendingPackEntry, seconds))
                {
                    pendingPackEntry = SelectPackEntry(seconds, isFtueWindow, out pendingPackSize);
                    if (pendingPackEntry == null || pendingPackEntry.enemy == null)
                    {
                        break;
                    }
                }

                int deficit = Mathf.Max(1, targetCap - enemySpawner.Registry.Count);
                int slots = enemySpawner.AvailableEnemySlots;
                int needed = Mathf.Min(pendingPackSize, Mathf.Min(slots, deficit));
                if (needed <= 0 || spawnAccumulator < needed)
                {
                    break;
                }

                int spawned = SpawnPack(pendingPackEntry, needed);
                if (spawned <= 0)
                {
                    break;
                }

                spawnAccumulator -= spawned;
                pendingPackEntry = null;
                pendingPackSize = 0;
            }
        }

        private int SpawnPack(RunEnemyEntry entry, int count)
        {
            if (entry == null || entry.enemy == null || count <= 0) return 0;

            float spreadMin = densityConfig != null ? densityConfig.packSpreadMin : 0.8f;
            float spreadMax = densityConfig != null ? densityConfig.packSpreadMax : 2.0f;
            Vector3 anchor = GetDirectionalPackAnchor(count > 1 ? spreadMax : 0f);

            float flankMin = densityConfig != null ? densityConfig.flankMinAngleDeg : DensityCurveConfig.DefaultFlankMinAngleDeg;
            float flankMax = densityConfig != null ? densityConfig.flankMaxAngleDeg : DensityCurveConfig.DefaultFlankMaxAngleDeg;
            float flankDirect = densityConfig != null ? densityConfig.flankDirectRadius : 4f;

            int spawned = 0;
            bool spawnedElite = false;
            Vector3 heroPos = enemySpawner.HeroPosition;
            for (int i = 0; i < count; i++)
            {
                if (!enemySpawner.CanSpawnMoreEnemies) break;

                Vector3 desired = i == 0
                    ? anchor
                    : enemySpawner.GetValidPositionNear(anchor, spreadMin, spreadMax);

                // Ensure follower points of an offscreen pack don't step inside frustum when hero is stationary.
                if (i > 0 && enemySpawner.HasCameraSpawnBounds && enemySpawner.IsPositionInsideFrustum(desired, 0.5f))
                {
                    Vector3 pushDir = new Vector3(anchor.x - heroPos.x, 0f, anchor.z - heroPos.z);
                    if (pushDir.sqrMagnitude > 1e-4f)
                    {
                        pushDir.Normalize();
                        float minR = enemySpawner.GetOffscreenSpawnDistance(pushDir, 0.8f);
                        desired = heroPos + pushDir * (minR + spreadMin);
                    }
                }

                float flankDeg = PickRandomFlankAngle(flankMin, flankMax);
                EnemyBase enemy = enemySpawner.SpawnDirectedEnemy(
                    entry.enemy,
                    desired,
                    allowElite: !spawnedElite,
                    hpScaleOverride: 1f,
                    flankAngleDeg: flankDeg,
                    flankDirectRadius: flankDirect);

                if (enemy == null) break;
                spawned++;
                if (enemy.IsElite) spawnedElite = true;
            }

            return spawned;
        }

        private Vector3 GetDirectionalPackAnchor(float extraMargin)
        {
            Vector3 heroPos = enemySpawner.HeroPosition;
            if (enemySpawner.TryGetHeroMoveDirection(out Vector3 moveDir))
            {
                float fwdChance = densityConfig != null ? densityConfig.forwardPackChance : 0.35f;
                float flankChance = densityConfig != null ? densityConfig.flankPackChance : 0.35f;
                float roll = enemySpawner.SpawnRng.Value;

                if (roll < fwdChance)
                {
                    float baseA = Mathf.Atan2(moveDir.z, moveDir.x);
                    float coneHalf = (enemySpawner.Config != null ? enemySpawner.Config.forwardSpawnConeHalfAngle : 55f) * Mathf.Deg2Rad;
                    float a = baseA + enemySpawner.SpawnRng.Range(-coneHalf, coneHalf);
                    return enemySpawner.GetValidOffscreenPositionAlongDirection(heroPos, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), extraMargin);
                }
                if (roll < fwdChance + flankChance)
                {
                    float baseA = Mathf.Atan2(moveDir.z, moveDir.x);
                    float side = enemySpawner.SpawnRng.Value < 0.5f ? -1f : 1f;
                    float a = baseA + side * enemySpawner.SpawnRng.Range(60f, 120f) * Mathf.Deg2Rad;
                    return enemySpawner.GetValidOffscreenPositionAlongDirection(heroPos, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), extraMargin);
                }
            }

            return enemySpawner.GetValidSpawnPosition(extraMargin);
        }

        private RunEnemyEntry SelectPackEntry(float seconds, bool isFtueWindow, out int packSize)
        {
            packSize = 1;
            if (Scaling.Roster.Collect(seconds, eligibleEntriesBuffer) == 0)
            {
                return null;
            }

            if (IsBossPhase)
            {
                // M5: in the boss fight spawn Fodder only.
                tierEntriesBuffer.Clear();
                for (int i = 0; i < eligibleEntriesBuffer.Count; i++)
                {
                    var e = eligibleEntriesBuffer[i];
                    if (e.enemy != null && e.enemy.tier == EnemyTier.Fodder)
                    {
                        tierEntriesBuffer.Add(e);
                    }
                }
                List<RunEnemyEntry> source = tierEntriesBuffer.Count > 0 ? tierEntriesBuffer : eligibleEntriesBuffer;
                RunEnemyEntry selectedBossFodder = PickWeightedEntry(source, applyTierWeights: false);
                packSize = EvaluatePackSize(selectedBossFodder, isFtueWindow);
                return selectedBossFodder;
            }

            // No intro share since 22.1c: a new enemy joins the mix by its weight from its debut.
            RunEnemyEntry selected = PickWeightedEntry(eligibleEntriesBuffer, applyTierWeights: true);
            packSize = EvaluatePackSize(selected, isFtueWindow);
            return selected;
        }

        private int EvaluatePackSize(RunEnemyEntry entry, bool isFtueWindow)
        {
            if (entry == null || entry.enemy == null) return 1;
            if (isFtueWindow)
            {
                return 1;
            }

            if (densityConfig != null)
            {
                densityConfig.GetPackSizeRange(entry.enemy.tier, out int min, out int max);
                return enemySpawner.SpawnRng.Range(min, max + 1);
            }

            return 1;
        }

        private EnemyData SelectEnemyForTier(float seconds, EnemyTier tier)
        {
            if (Scaling.Roster.Collect(seconds, eligibleEntriesBuffer) == 0)
            {
                return null;
            }

            tierEntriesBuffer.Clear();
            for (int i = 0; i < eligibleEntriesBuffer.Count; i++)
            {
                var e = eligibleEntriesBuffer[i];
                if (e.enemy != null && e.enemy.tier == tier && !e.enemy.bypassTierScaling)
                {
                    tierEntriesBuffer.Add(e);
                }
            }

            if (tierEntriesBuffer.Count == 0 && tier != EnemyTier.Fodder)
            {
                for (int i = 0; i < eligibleEntriesBuffer.Count; i++)
                {
                    var e = eligibleEntriesBuffer[i];
                    if (e.enemy != null && e.enemy.tier == EnemyTier.Fodder)
                    {
                        tierEntriesBuffer.Add(e);
                    }
                }
            }

            List<RunEnemyEntry> source = tierEntriesBuffer.Count > 0 ? tierEntriesBuffer : eligibleEntriesBuffer;
            return PickWeightedEntry(source, applyTierWeights: false)?.enemy;
        }

        private SpawnPatternData SelectPatternAt(float seconds)
        {
            eligiblePatternsBuffer.Clear();
            float totalWeight = 0f;
            float minutes = seconds / 60f;
            var list = densityConfig.patterns;
            for (int i = 0; i < list.Count; i++)
            {
                SpawnPatternData p = list[i];
                if (p == null || p.weight <= 0f || !p.IsActiveAt(minutes)) continue;
                if (i < patternCooldowns.Length && patternCooldowns[i] > 0f) continue;
                if (p.overrideEnemy != null && !Scaling.Roster.IsAvailable(p.overrideEnemy, seconds)) continue;
                eligiblePatternsBuffer.Add(p);
                totalWeight += p.weight;
            }

            if (eligiblePatternsBuffer.Count == 0 || totalWeight <= 0f)
            {
                return null;
            }

            float target = enemySpawner.SpawnRng.Value * totalWeight;
            float acc = 0f;
            for (int i = 0; i < eligiblePatternsBuffer.Count; i++)
            {
                SpawnPatternData p = eligiblePatternsBuffer[i];
                acc += p.weight;
                if (acc >= target) return p;
            }

            return eligiblePatternsBuffer[eligiblePatternsBuffer.Count - 1];
        }

        private RunEnemyEntry PickWeightedEntry(List<RunEnemyEntry> entries, bool applyTierWeights)
        {
            if (entries == null || entries.Count == 0) return null;

            float totalWeight = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                RunEnemyEntry e = entries[i];
                if (e == null || e.enemy == null) continue;
                float tierMult = applyTierWeights && densityConfig != null ? densityConfig.GetSpawnWeightMultiplier(e.enemy.tier) : 1f;
                totalWeight += Mathf.Max(0f, e.spawnWeight) * tierMult;
            }

            if (totalWeight <= 0f)
            {
                return entries[0];
            }

            float target = enemySpawner.SpawnRng.Value * totalWeight;
            float acc = 0f;
            RunEnemyEntry last = null;
            for (int i = 0; i < entries.Count; i++)
            {
                RunEnemyEntry e = entries[i];
                if (e == null || e.enemy == null) continue;
                last = e;
                float tierMult = applyTierWeights && densityConfig != null ? densityConfig.GetSpawnWeightMultiplier(e.enemy.tier) : 1f;
                acc += Mathf.Max(0f, e.spawnWeight) * tierMult;
                if (acc >= target) return e;
            }

            return last ?? entries[0];
        }

        private bool IsEntryValidForCurrentState(RunEnemyEntry entry, float seconds)
        {
            if (entry == null || entry.enemy == null || !entry.IsAvailableAt(seconds))
            {
                return false;
            }
            if (IsBossPhase && entry.enemy.tier != EnemyTier.Fodder)
            {
                return false;
            }
            return true;
        }

        private Vector3 EnsureUnblockedOffscreenPosition(Vector3 heroPos, Vector3 desiredPos, float extraMargin)
        {
            if (!enemySpawner.IsPositionBlocked(desiredPos))
            {
                return desiredPos;
            }

            Vector3 dir = desiredPos - heroPos;
            dir.y = 0f;
            float mag = dir.magnitude;
            if (mag > 0.01f)
            {
                dir /= mag;
                for (int step = 1; step <= 3; step++)
                {
                    Vector3 pushed = desiredPos + dir * (1.25f * step);
                    if (!enemySpawner.IsPositionBlocked(pushed))
                    {
                        return pushed;
                    }
                }
            }

            Vector3 fallback = enemySpawner.GetValidPositionNear(desiredPos, 0f, 1.5f);
            if (enemySpawner.HasCameraSpawnBounds && enemySpawner.IsPositionInsideFrustum(fallback, 0.25f) && dir.sqrMagnitude > 1e-4f)
            {
                float minDist = enemySpawner.GetOffscreenSpawnDistance(dir, extraMargin);
                return heroPos + dir * minDist;
            }

            return fallback;
        }

        private void UpdateStampedeEnemies()
        {
            if (stampedeTracked.Count == 0) return;

            float maxOffscreen = enemySpawner.GetMaxOffscreenSpawnRadius() + 2f;
            float maxOffscreenSq = maxOffscreen * maxOffscreen;
            Vector3 heroPos = enemySpawner.HeroPosition;

            for (int i = stampedeTracked.Count - 1; i >= 0; i--)
            {
                EnemyBase enemy = stampedeTracked[i];
                if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy || !enemy.IsStampeding)
                {
                    RemoveStampedeAt(i);
                    continue;
                }

                if (!enemy.StampedeExpired) continue;

                Vector3 pos = enemy.transform.position;
                bool offscreen = enemySpawner.HasCameraSpawnBounds
                    ? !enemySpawner.IsPositionInsideFrustum(pos, 1.5f)
                    : (pos - heroPos).sqrMagnitude > maxOffscreenSq;

                if (offscreen)
                {
                    RemoveStampedeAt(i);
                    enemySpawner.DespawnTrackedEnemy(enemy);
                }
            }
        }

        private void RemoveStampedeAt(int index)
        {
            int last = stampedeTracked.Count - 1;
            if (index != last)
            {
                stampedeTracked[index] = stampedeTracked[last];
            }
            stampedeTracked.RemoveAt(last);
        }

        private float PickRandomFlankAngle(float minDeg, float maxDeg)
        {
            if (maxDeg <= 0.01f) return 0f;
            float safeMin = Mathf.Max(0f, minDeg);
            float safeMax = Mathf.Max(safeMin, maxDeg);
            float mag = enemySpawner.SpawnRng.Range(safeMin, safeMax);
            return enemySpawner.SpawnRng.Value < 0.5f ? mag : -mag;
        }

        private float ResolveOffscreenDistance(Vector3 dirXZ, float extraMargin)
        {
            return enemySpawner.GetOffscreenSpawnDistance(dirXZ, extraMargin);
        }

        private void ClearPendingPack()
        {
            pendingPackEntry = null;
            pendingPackSize = 0;
        }

        private void EnsurePatternCooldowns()
        {
            int count = densityConfig != null && densityConfig.patterns != null ? densityConfig.patterns.Count : 0;
            if (patternCooldowns.Length != count)
            {
                patternCooldowns = count > 0 ? new float[count] : Array.Empty<float>();
            }
        }

        private void StartCooldown(SpawnPatternData pattern)
        {
            if (pattern.cooldownSeconds <= 0f) return;
            EnsurePatternCooldowns();
            int index = IndexOfPattern(pattern);
            if (index >= 0) patternCooldowns[index] = pattern.cooldownSeconds;
        }

        private void ResetPatternCooldowns()
        {
            for (int i = 0; i < patternCooldowns.Length; i++) patternCooldowns[i] = 0f;
        }

        private int IndexOfPattern(SpawnPatternData pattern)
        {
            if (pattern == null || densityConfig == null || densityConfig.patterns == null) return -1;
            var list = densityConfig.patterns;
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], pattern)) return i;
            }
            return -1;
        }
    }
}
