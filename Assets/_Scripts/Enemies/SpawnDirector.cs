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
    /// </summary>
    public sealed class SpawnDirector : IInitializable, ITickable, IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("SpawnDirector.Tick");

        private readonly WaveManager waveManager;
        private readonly DensityCurveConfig densityConfig;
        private readonly GameManager gameManager;
        private readonly GameEventBus eventBus;
        private readonly RunLaunchContext launchContext;
        private readonly AttractModeConfig attractConfig;
        private readonly RunStartGate startGate;
        private readonly RunClock runClock;
        // A standalone director (bare WaveManager without a game scope, tests) has no GameManager to run the clock.
        private readonly bool ownsRunClock;

        private readonly Vector3[] formationPointsBuffer = new Vector3[300];
        private readonly List<EnemyWaveEntry> eligibleEntriesBuffer = new List<EnemyWaveEntry>(32);
        private readonly List<EnemyWaveEntry> tierEntriesBuffer = new List<EnemyWaveEntry>(16);
        private readonly List<SpawnPatternData> eligiblePatternsBuffer = new List<SpawnPatternData>(16);
        private readonly List<EnemyBase> stampedeTracked = new List<EnemyBase>(128);

        private readonly Func<Vector3, float, float> cachedOffscreenResolver;
        private readonly Action<WaveCompletedEvent> cachedOnWaveCompleted;

        private bool isInitialized;
        private float spawnAccumulator;
        private float nextFormationTimer = 18f;

        private EnemyWaveEntry pendingPackEntry;
        private int pendingPackSize;
        private int trackedWaveNumber = -1;
        private EnemyWaveEntry activeIntroEntry;
        private int waveTotalPicks;
        private int waveIntroPicks;
        private int totalFormationSpawns;
        private int lastFormationCount;
        private SpawnFormationType lastFormationType;

        public float SpawnAccumulator => spawnAccumulator;
        public float CurrentTargetAlive { get; private set; }

        /// <summary>Share of the attract plateau kept alive; the calm menu fight on slow devices lowers it.</summary>
        public float AttractPopulationScale { get; set; } = 1f;
        public int ActiveStampedeCount => stampedeTracked.Count;
        public int TotalFormationSpawns => totalFormationSpawns;
        public int LastFormationCount => lastFormationCount;
        public SpawnFormationType LastFormationType => lastFormationType;

        [Inject]
        public SpawnDirector(
            WaveManager waveManager,
            DensityCurveConfig densityConfig = null,
            RunStatistics runStatistics = null,
            GameManager gameManager = null,
            GameEventBus eventBus = null,
            RunLaunchContext launchContext = null,
            AttractModeConfig attractConfig = null,
            RunStartGate startGate = null,
            RunClock runClock = null)
        {
            this.runClock = runClock ?? runStatistics?.Clock;
            if (this.runClock == null)
            {
                this.runClock = new RunClock();
                ownsRunClock = true;
            }
            this.waveManager = waveManager;
            this.densityConfig = densityConfig;
            this.gameManager = gameManager;
            this.eventBus = eventBus;
            this.launchContext = launchContext;
            this.attractConfig = attractConfig;
            this.startGate = startGate;

            cachedOffscreenResolver = ResolveOffscreenDistance;
            cachedOnWaveCompleted = OnWaveCompleted;

            float firstDelay = this.densityConfig != null ? Mathf.Max(1f, this.densityConfig.firstFormationDelay) : 18f;
            nextFormationTimer = firstDelay;
        }

        public void Initialize()
        {
            if (isInitialized) return;
            isInitialized = true;

            if (waveManager != null)
            {
                waveManager.UseScopedSpawnDirector();
                waveManager.SetSpawnDirector(this);
                RefreshWaveContext(waveManager.CurrentWave);
            }

            eventBus?.Subscribe(cachedOnWaveCompleted);
        }

        public void Dispose()
        {
            eventBus?.Unsubscribe(cachedOnWaveCompleted);
            stampedeTracked.Clear();
            eligibleEntriesBuffer.Clear();
            tierEntriesBuffer.Clear();
            eligiblePatternsBuffer.Clear();
        }

        public void Tick()
        {
            using (TickMarker.Auto())
            {
                if (waveManager == null || waveManager.IsHeroDead || !waveManager.HasHeroTarget)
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
            if (dt <= 0f || waveManager == null || waveManager.IsHeroDead || !waveManager.HasHeroTarget)
            {
                return;
            }

            UpdateStampedeEnemies();

            if (waveManager.IsWaveFrozen)
            {
                return;
            }

            // First run: no spawn and no wave clock until the player moves (21.16).
            if (startGate != null && startGate.IsHolding)
            {
                return;
            }

            waveManager.TickWavePhase(dt);
            if (!waveManager.HasWavePhaseStarted)
            {
                return;
            }

            int wave = Mathf.Max(1, waveManager.CurrentWave);
            if (wave != trackedWaveNumber)
            {
                RefreshWaveContext(wave);
            }

            if (ownsRunClock)
            {
                runClock.Tick(dt, GameState.Playing);
            }

            float targetAlive = EvaluateTargetAliveForState(runClock.Minutes, wave);
            CurrentTargetAlive = targetAlive;

            float k = densityConfig != null ? densityConfig.spawnRateGainK : 1.0f;
            float minRate = densityConfig != null ? densityConfig.minSpawnRate : 0.5f;
            float maxRate = densityConfig != null ? densityConfig.maxSpawnRate : 55f;

            float rate = DensityCurveConfig.ComputeSpawnRate(targetAlive, waveManager.EnemiesAlive, k, minRate, maxRate);
            if (rate > 0f)
            {
                float maxAcc = Mathf.Max(16f, maxRate * 0.5f);
                spawnAccumulator = Mathf.Min(maxAcc, spawnAccumulator + rate * dt);
            }

            bool isAttract = launchContext != null && launchContext.IsAttract;
            bool isFtueWave = !isAttract && waveManager.Config != null && waveManager.Config.IsFtueProtectedWave(wave, waveManager.IsFtueRun);
            if (!isAttract && !isFtueWave && !waveManager.IsCurrentWaveBoss)
            {
                TickFormationScheduler(dt, wave, targetAlive);
            }

            DrainPackSpawner(wave, targetAlive);
        }

        public float EvaluateTargetAliveForState(float playTimeMinutes, int wave)
        {
            int maxActive = waveManager != null ? waveManager.MaxActiveEnemies : 300;
            if (launchContext != null && launchContext.IsAttract)
            {
                float plateau = attractConfig != null ? attractConfig.targetAlivePlateau : 85f;
                return Mathf.Clamp(plateau * AttractPopulationScale, 10f, Mathf.Max(1, maxActive));
            }

            WaveConfig cfg = waveManager != null ? waveManager.Config : null;
            bool isFtueWave = cfg != null && cfg.IsFtueProtectedWave(wave, waveManager.IsFtueRun);
            bool isBossWave = waveManager != null && waveManager.IsCurrentWaveBoss;
            float mutatorMult = waveManager != null && waveManager.RuntimeModifiers != null
                ? waveManager.RuntimeModifiers.MutatorEnemyCountMultiplier
                : 1f;

            if (densityConfig != null)
            {
                return densityConfig.EvaluateEffectiveTargetAlive(
                    playTimeMinutes,
                    wave,
                    isFtueWave,
                    isBossWave,
                    mutatorMult,
                    maxActive);
            }

            float fallbackTarget = isFtueWave ? (wave <= 1 ? 6f : 10f) : Mathf.Clamp(12f + playTimeMinutes * 24f, 12f, 230f);
            if (isBossWave) fallbackTarget *= 0.5f;
            fallbackTarget *= Mathf.Max(0.1f, mutatorMult);
            return Mathf.Clamp(fallbackTarget, 0f, Mathf.Max(1, maxActive));
        }

        public void OnJumpToWave(int targetWave)
        {
            // The density after a wave jump follows the wave's start time: the jump moves the run clock there
            // (never backwards), as the old density floor did.
            float estWaveSec = densityConfig != null ? densityConfig.EvaluateWavePhaseDuration(targetWave, false) : 18f;
            float waveStartSeconds = Mathf.Max(0f, (targetWave - 1) * estWaveSec);
            if (waveStartSeconds > runClock.Seconds)
            {
                runClock.JumpTo(waveStartSeconds);
            }
            spawnAccumulator = 0f;
            pendingPackEntry = null;
            pendingPackSize = 0;
            stampedeTracked.Clear();
            nextFormationTimer = 6f;
            RefreshWaveContext(Mathf.Max(1, targetWave));
        }

        public void OnFreezeChanged(bool frozen)
        {
            spawnAccumulator = 0f;
            pendingPackEntry = null;
            pendingPackSize = 0;
            if (frozen)
            {
                stampedeTracked.Clear();
            }
        }

        public int SpawnPattern(SpawnPatternData pattern)
        {
            if (pattern == null || waveManager == null || !waveManager.CanSpawnMoreEnemies)
            {
                return 0;
            }

            int wave = Mathf.Max(1, waveManager.CurrentWave);
            EnemyData enemyData = pattern.overrideEnemy != null
                ? pattern.overrideEnemy
                : SelectEnemyForTier(wave, pattern.enemyTier);
            if (enemyData == null)
            {
                return 0;
            }

            int requestedCount = pattern.EvaluateCount(wave);
            return SpawnFormation(
                pattern.formationType,
                enemyData,
                requestedCount,
                directionOverride: null,
                arcAngleDeg: pattern.arcAngleDegrees,
                spreadRadius: pattern.spreadRadius,
                extraMargin: pattern.extraOffscreenMargin,
                hpScaleOverride: 1f,
                allowElite: true,
                minRadiusOverride: 0f,
                ignoreTierHpMultiplier: false,
                closingSpeedMultiplier: pattern.closingSpeedMultiplier,
                stampedeDuration: pattern.stampedeDuration);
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
            bool ignoreTierHpMultiplier = false,
            float closingSpeedMultiplier = 1f,
            float stampedeDuration = 9f)
        {
            if (enemyData == null || waveManager == null || requestedCount <= 0)
            {
                return 0;
            }

            int slots = waveManager.AvailableEnemySlots;
            int count = Mathf.Min(requestedCount, slots);
            if (count <= 0)
            {
                return 0;
            }

            waveManager.EnsurePoolsInitialized();
            Vector3 heroPos = waveManager.HeroPosition;
            Vector3 fwdDir;
            if (directionOverride.HasValue && directionOverride.Value.sqrMagnitude > 1e-4f)
            {
                fwdDir = new Vector3(directionOverride.Value.x, 0f, directionOverride.Value.z).normalized;
            }
            else if (waveManager.TryGetHeroMoveDirection(out Vector3 moveDir))
            {
                fwdDir = moveDir;
            }
            else
            {
                float randA = waveManager.SpawnRng.Range(0f, Mathf.PI * 2f);
                fwdDir = new Vector3(Mathf.Cos(randA), 0f, Mathf.Sin(randA));
            }

            float baseAngle = waveManager.SpawnRng.Range(0f, Mathf.PI * 2f);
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
                if (!waveManager.CanSpawnMoreEnemies) break;

                Vector3 pos = EnsureUnblockedOffscreenPosition(heroPos, formationPointsBuffer[i], extraMargin);
                float flankDeg = formationType == SpawnFormationType.Stampede ? 0f : PickRandomFlankAngle(flankMin, flankMax);

                EnemyBase enemy = waveManager.SpawnDirectedEnemy(
                    enemyData,
                    pos,
                    allowElite: allowElite && !spawnedElite,
                    hpScaleOverride: hpScaleOverride,
                    flankAngleDeg: flankDeg,
                    flankDirectRadius: flankDirect,
                    formationSpeedMultiplier: closingSpeedMultiplier,
                    ignoreTierHpMultiplier: ignoreTierHpMultiplier);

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

        private void TickFormationScheduler(float dt, int wave, float targetAlive)
        {
            if (densityConfig == null || densityConfig.patterns == null || densityConfig.patterns.Count == 0)
            {
                return;
            }

            nextFormationTimer -= dt;
            if (nextFormationTimer > 0f)
            {
                return;
            }

            float minInterval = Mathf.Max(5f, densityConfig.formationIntervalMin);
            float maxInterval = Mathf.Max(minInterval, densityConfig.formationIntervalMax);
            nextFormationTimer = waveManager.SpawnRng.Range(minInterval, maxInterval);

            float overshootCap = Mathf.Min(waveManager.MaxActiveEnemies, targetAlive + densityConfig.formationMaxOvershoot);
            if (waveManager.EnemiesAlive >= overshootCap || !waveManager.CanSpawnMoreEnemies)
            {
                return;
            }

            SpawnPatternData chosen = SelectPatternForWave(wave);
            if (chosen != null)
            {
                SpawnPattern(chosen);
            }
        }

        private void DrainPackSpawner(int wave, float targetAlive)
        {
            int targetCap = Mathf.Min(waveManager.MaxActiveEnemies, Mathf.CeilToInt(targetAlive));
            if (waveManager.EnemiesAlive >= targetCap || !waveManager.CanSpawnMoreEnemies || spawnAccumulator < 1f)
            {
                return;
            }

            int safetyIterations = 0;
            while (spawnAccumulator >= 1f && waveManager.CanSpawnMoreEnemies && waveManager.EnemiesAlive < targetCap && safetyIterations++ < 16)
            {
                if (pendingPackEntry == null || !IsEntryValidForCurrentState(pendingPackEntry, wave))
                {
                    pendingPackEntry = SelectPackEntry(wave, out pendingPackSize);
                    if (pendingPackEntry == null || pendingPackEntry.enemy == null)
                    {
                        break;
                    }
                }

                int deficit = Mathf.Max(1, targetCap - waveManager.EnemiesAlive);
                int slots = waveManager.AvailableEnemySlots;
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
                waveTotalPicks++;
                if (ReferenceEquals(pendingPackEntry, activeIntroEntry))
                {
                    waveIntroPicks++;
                }

                pendingPackEntry = null;
                pendingPackSize = 0;
            }
        }

        private int SpawnPack(EnemyWaveEntry entry, int count)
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
            Vector3 heroPos = waveManager.HeroPosition;
            for (int i = 0; i < count; i++)
            {
                if (!waveManager.CanSpawnMoreEnemies) break;

                Vector3 desired = i == 0
                    ? anchor
                    : waveManager.GetValidPositionNear(anchor, spreadMin, spreadMax);

                // Ensure follower points of an offscreen pack don't step inside frustum when hero is stationary.
                if (i > 0 && waveManager.HasCameraSpawnBounds && waveManager.IsPositionInsideFrustum(desired, 0.5f))
                {
                    Vector3 pushDir = new Vector3(anchor.x - heroPos.x, 0f, anchor.z - heroPos.z);
                    if (pushDir.sqrMagnitude > 1e-4f)
                    {
                        pushDir.Normalize();
                        float minR = waveManager.GetOffscreenSpawnDistance(pushDir, 0.8f);
                        desired = heroPos + pushDir * (minR + spreadMin);
                    }
                }

                float flankDeg = PickRandomFlankAngle(flankMin, flankMax);
                EnemyBase enemy = waveManager.SpawnDirectedEnemy(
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
            Vector3 heroPos = waveManager.HeroPosition;
            if (waveManager.TryGetHeroMoveDirection(out Vector3 moveDir))
            {
                float fwdChance = densityConfig != null ? densityConfig.forwardPackChance : 0.35f;
                float flankChance = densityConfig != null ? densityConfig.flankPackChance : 0.35f;
                float roll = waveManager.SpawnRng.Value;

                if (roll < fwdChance)
                {
                    float baseA = Mathf.Atan2(moveDir.z, moveDir.x);
                    float coneHalf = (waveManager.Config != null ? waveManager.Config.forwardSpawnConeHalfAngle : 55f) * Mathf.Deg2Rad;
                    float a = baseA + waveManager.SpawnRng.Range(-coneHalf, coneHalf);
                    return waveManager.GetValidOffscreenPositionAlongDirection(heroPos, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), extraMargin);
                }
                if (roll < fwdChance + flankChance)
                {
                    float baseA = Mathf.Atan2(moveDir.z, moveDir.x);
                    float side = waveManager.SpawnRng.Value < 0.5f ? -1f : 1f;
                    float a = baseA + side * waveManager.SpawnRng.Range(60f, 120f) * Mathf.Deg2Rad;
                    return waveManager.GetValidOffscreenPositionAlongDirection(heroPos, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), extraMargin);
                }
            }

            return waveManager.GetValidSpawnPosition(extraMargin);
        }

        private EnemyWaveEntry SelectPackEntry(int wave, out int packSize)
        {
            packSize = 1;
            WaveConfig cfg = waveManager.Config;
            if (cfg == null || cfg.GetEligibleEntriesForWave(wave, eligibleEntriesBuffer) == 0)
            {
                return null;
            }

            bool bossWave = waveManager.IsCurrentWaveBoss;
            if (bossWave)
            {
                // M5: on boss waves spawn Fodder only.
                tierEntriesBuffer.Clear();
                for (int i = 0; i < eligibleEntriesBuffer.Count; i++)
                {
                    var e = eligibleEntriesBuffer[i];
                    if (e.enemy != null && e.enemy.tier == EnemyTier.Fodder)
                    {
                        tierEntriesBuffer.Add(e);
                    }
                }
                List<EnemyWaveEntry> source = tierEntriesBuffer.Count > 0 ? tierEntriesBuffer : eligibleEntriesBuffer;
                EnemyWaveEntry selectedBossFodder = PickWeightedEntry(source, excludeEntry: null, applyTierWeights: false);
                packSize = EvaluatePackSize(selectedBossFodder, wave, bossWave);
                return selectedBossFodder;
            }

            // Intro wave rule (Decision #3): ~introSpawnShare of pack picks go to newly unlocked enemy.
            if (activeIntroEntry != null && activeIntroEntry.enemy != null)
            {
                float targetShare = Mathf.Clamp01(activeIntroEntry.introSpawnShare);
                int denom = Mathf.Max(1, waveTotalPicks + 1);
                float currentShare = waveIntroPicks / (float)denom;
                if (currentShare < targetShare && waveManager.SpawnRng.Value < Mathf.Clamp01(targetShare + 0.15f))
                {
                    packSize = EvaluatePackSize(activeIntroEntry, wave, false);
                    return activeIntroEntry;
                }
            }

            EnemyWaveEntry selected = PickWeightedEntry(eligibleEntriesBuffer, excludeEntry: null, applyTierWeights: true);
            packSize = EvaluatePackSize(selected, wave, false);
            return selected;
        }

        private int EvaluatePackSize(EnemyWaveEntry entry, int wave, bool bossWave)
        {
            if (entry == null || entry.enemy == null) return 1;
            if (waveManager.Config != null && waveManager.Config.IsFtueProtectedWave(wave, waveManager.IsFtueRun))
            {
                return 1;
            }

            if (densityConfig != null)
            {
                densityConfig.GetPackSizeRange(entry.enemy.tier, out int min, out int max);
                return waveManager.SpawnRng.Range(min, max + 1);
            }

            return waveManager.Config != null ? waveManager.Config.GetEffectivePackSize(entry, wave) : 1;
        }

        private EnemyData SelectEnemyForTier(int wave, EnemyTier tier)
        {
            WaveConfig cfg = waveManager.Config;
            if (cfg == null || cfg.GetEligibleEntriesForWave(wave, eligibleEntriesBuffer) == 0)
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

            List<EnemyWaveEntry> source = tierEntriesBuffer.Count > 0 ? tierEntriesBuffer : eligibleEntriesBuffer;
            return PickWeightedEntry(source, excludeEntry: null, applyTierWeights: false)?.enemy;
        }

        private SpawnPatternData SelectPatternForWave(int wave)
        {
            eligiblePatternsBuffer.Clear();
            float totalWeight = 0f;
            var list = densityConfig.patterns;
            for (int i = 0; i < list.Count; i++)
            {
                SpawnPatternData p = list[i];
                if (p == null || p.weight <= 0f || !p.IsActiveOnWave(wave)) continue;
                eligiblePatternsBuffer.Add(p);
                totalWeight += p.weight;
            }

            if (eligiblePatternsBuffer.Count == 0 || totalWeight <= 0f)
            {
                return null;
            }

            float target = waveManager.SpawnRng.Value * totalWeight;
            float acc = 0f;
            for (int i = 0; i < eligiblePatternsBuffer.Count; i++)
            {
                SpawnPatternData p = eligiblePatternsBuffer[i];
                acc += p.weight;
                if (acc >= target) return p;
            }

            return eligiblePatternsBuffer[eligiblePatternsBuffer.Count - 1];
        }

        private EnemyWaveEntry PickWeightedEntry(List<EnemyWaveEntry> entries, EnemyWaveEntry excludeEntry, bool applyTierWeights)
        {
            if (entries == null || entries.Count == 0) return null;

            float totalWeight = 0f;
            for (int i = 0; i < entries.Count; i++)
            {
                EnemyWaveEntry e = entries[i];
                if (e == null || e.enemy == null) continue;
                if (excludeEntry != null && ReferenceEquals(e, excludeEntry)) continue;
                float tierMult = applyTierWeights && densityConfig != null ? densityConfig.GetSpawnWeightMultiplier(e.enemy.tier) : 1f;
                totalWeight += Mathf.Max(0f, e.spawnWeight) * tierMult;
            }

            if (totalWeight <= 0f)
            {
                return entries[0];
            }

            float target = waveManager.SpawnRng.Value * totalWeight;
            float acc = 0f;
            EnemyWaveEntry last = null;
            for (int i = 0; i < entries.Count; i++)
            {
                EnemyWaveEntry e = entries[i];
                if (e == null || e.enemy == null) continue;
                if (excludeEntry != null && ReferenceEquals(e, excludeEntry)) continue;
                last = e;
                float tierMult = applyTierWeights && densityConfig != null ? densityConfig.GetSpawnWeightMultiplier(e.enemy.tier) : 1f;
                acc += Mathf.Max(0f, e.spawnWeight) * tierMult;
                if (acc >= target) return e;
            }

            return last ?? entries[0];
        }

        private bool IsEntryValidForCurrentState(EnemyWaveEntry entry, int wave)
        {
            if (entry == null || entry.enemy == null || !entry.IsEligibleForWave(wave))
            {
                return false;
            }
            if (waveManager.IsCurrentWaveBoss && entry.enemy.tier != EnemyTier.Fodder)
            {
                return false;
            }
            return true;
        }

        private Vector3 EnsureUnblockedOffscreenPosition(Vector3 heroPos, Vector3 desiredPos, float extraMargin)
        {
            if (!waveManager.IsPositionBlocked(desiredPos))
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
                    if (!waveManager.IsPositionBlocked(pushed))
                    {
                        return pushed;
                    }
                }
            }

            Vector3 fallback = waveManager.GetValidPositionNear(desiredPos, 0f, 1.5f);
            if (waveManager.HasCameraSpawnBounds && waveManager.IsPositionInsideFrustum(fallback, 0.25f) && dir.sqrMagnitude > 1e-4f)
            {
                float minDist = waveManager.GetOffscreenSpawnDistance(dir, extraMargin);
                return heroPos + dir * minDist;
            }

            return fallback;
        }

        private void UpdateStampedeEnemies()
        {
            if (stampedeTracked.Count == 0) return;

            float maxOffscreen = waveManager.GetMaxOffscreenSpawnRadius() + 2f;
            float maxOffscreenSq = maxOffscreen * maxOffscreen;
            Vector3 heroPos = waveManager.HeroPosition;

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
                bool offscreen = waveManager.HasCameraSpawnBounds
                    ? !waveManager.IsPositionInsideFrustum(pos, 1.5f)
                    : (pos - heroPos).sqrMagnitude > maxOffscreenSq;

                if (offscreen)
                {
                    RemoveStampedeAt(i);
                    waveManager.DespawnTrackedEnemy(enemy);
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
            float mag = waveManager.SpawnRng.Range(safeMin, safeMax);
            return waveManager.SpawnRng.Value < 0.5f ? mag : -mag;
        }

        private float ResolveOffscreenDistance(Vector3 dirXZ, float extraMargin)
        {
            return waveManager.GetOffscreenSpawnDistance(dirXZ, extraMargin);
        }

        private void OnWaveCompleted(WaveCompletedEvent evt)
        {
            RefreshWaveContext(evt.NextWave);
        }

        private void RefreshWaveContext(int wave)
        {
            trackedWaveNumber = wave;
            waveTotalPicks = 0;
            waveIntroPicks = 0;
            pendingPackEntry = null;
            pendingPackSize = 0;
            activeIntroEntry = waveManager != null && waveManager.Config != null
                ? waveManager.Config.GetIntroEntryForWave(wave)
                : null;
        }
    }
}
