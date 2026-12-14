using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Visuals;
using UnityEngine.Pool;
using UnityEngine.Serialization;
using VContainer;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.Player;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.LevelUp;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Puts enemies on the map (22.1h3b, the former WaveManager): pools, spawn points, every kind of spawn (horde,
    /// events, summons, splits, mini-bosses, the map boss, shrine elites), the leash that brings stragglers back, the
    /// boss rubble and frost zones. Who is alive lives in <see cref="Registry"/>; when and what to spawn is decided by
    /// <see cref="SpawnDirector"/>, <see cref="EnemyScaling"/> and the run's directors.
    /// </summary>
    public class EnemySpawner : MonoBehaviour
    {
        [FormerlySerializedAs("waveConfig")]
        [SerializeField] private EnemyRulesConfig enemyRules;

        private HeroHealth heroHealth;
        private Transform heroTarget;
        private Rigidbody heroBody;
        private GameEventBus eventBus;
        private ArenaGenerator arenaGenerator;
        private CanalFlowField canalFlow;
        private EnemyProjectilePool enemyProjectilePool;
        private CoinManager coinManager;
        private VacuumMagnetSpawner vacuumMagnetSpawner;
        private IObjectResolver objectResolver;
        private EnemyRuntimeModifiers enemyRuntimeModifiers;
        private EnemyScaling enemyScaling;
        private bool hasInjectedScaling;
        private RunScheduleProvider fallbackScheduleProvider;
        private RunRulesConfig runRulesConfig;
        private DensityCurveConfig densityConfig;
        private ProjectB.Meta.SaveManager saveManager;
        private CameraController cameraController;
        private CameraConfig cameraConfig;

        private Transform enemyContainer;
        private Dictionary<EnemyData, IObjectPool<EnemyBase>> enemyPools;
        private Dictionary<BossData, IObjectPool<EnemyBase>> bossPools;
        // The run's enemy types (22.3a1): collected once per schedule, density and enemy rules; pools built before the first spawn.
        private readonly List<EnemyData> runEnemyTypes = new List<EnemyData>(24);
        private RunScheduleConfig runEnemyTypesSchedule;
        private DensityCurveConfig runEnemyTypesDensity;
        private EnemyRulesConfig runEnemyTypesRules;
        private bool runEnemyTypesCollected;
        private EnemyRegistry registry = new EnemyRegistry();
        private bool hasScopedEnemyTick;
        private EnemyTickSystem fallbackEnemyTick;
        private bool hasScopedSpawnDirector;
        private SpawnDirector spawnDirector;
        private readonly SpawnRandom spawnRandom = new SpawnRandom();
        private readonly List<EnemyBase> enemyIterationBuffer = new List<EnemyBase>(256);
        private readonly EnemySeparationSystem separationSystem = new EnemySeparationSystem();
        private System.Action<EnemyBase> cachedEnemyDiedHandler;
        private System.Action<EnemyData, Vector3> cachedSummonMinionCallback;
        private System.Func<Vector3, float, float, float, Vector3?> cachedSafePositionProvider;
        private System.Action<Vector3, int> cachedSpawnCoinCallback;
        private System.Action<Vector3> cachedSpawnVacuumCallback;
        private System.Action<EnemyData, Vector3, float, float> cachedSplitChildCallback;
        private System.Action<Vector3, FrostWispEnemyData> cachedFrostZoneCallback;
        private System.Action<FrostSlowZone> cachedFrostZoneReleasedCallback;

        private const int MAX_ACTIVE_FROST_ZONES = 24;
        private readonly List<FrostSlowZone> activeFrostZones = new List<FrostSlowZone>(MAX_ACTIVE_FROST_ZONES);
        private Transform frostZoneContainer;
        private GroundFxSystem groundFx;
        private ProjectB.Elements.ElementalSystem elemental;
        private HitFeelConfig hitFeel;
        private HitFeelOptions hitFeelOptions;
        private AttackMotionConfig attackMotion;

        // Зоны обломков боссов (Golem): отдельный пул — у зоны свой визуал, созданный один раз на объект.
        private ObjectPool<FrostSlowZone> rubbleZonePool;
        private System.Action<Vector3, float, float, float> cachedHeroSlowZoneCallback;

        private int separationFrameCounter;

        private bool isFtueRun;

        public bool IsFtueRun => isFtueRun;
        public void SetFtueRun(bool value) { isFtueRun = value; }
        /// <summary>The run's living enemies; this spawner adds and removes them, everyone else reads.</summary>
        public EnemyRegistry Registry => registry;
        public int MaxActiveEnemies => enemyRules != null && enemyRules.maxActiveEnemies > 0 ? enemyRules.maxActiveEnemies : 300;
        public int AvailableEnemySlots => Mathf.Max(0, MaxActiveEnemies - registry.Count);
        public bool CanSpawnMoreEnemies => registry.Count < MaxActiveEnemies;
        public IReadOnlyList<FrostSlowZone> ActiveFrostZones => activeFrostZones;
        /// <summary>Sprint 21.7c: the run's element system (surfaces, clouds, reactions); null in bare tests.</summary>
        public ProjectB.Elements.ElementalSystem Elemental => elemental;
        public EnemyRulesConfig Config => enemyRules;
        public DensityCurveConfig DensityConfig => densityConfig;
        public SpawnDirector Director => spawnDirector ??= new SpawnDirector(this, densityConfig);
        /// <summary>Seconds of combat in this run (the run clock the director follows).</summary>
        public float RunSeconds => Director.Clock.Seconds;
        /// <summary>21.10: the run's seeded spawn stream (enemy picks, packs, formations, spawn points, elites, summons).</summary>
        public SpawnRandom SpawnRng => spawnRandom;
        public bool IsHeroDead => heroHealth != null && heroHealth.IsDead;
        public bool HasHeroTarget => heroTarget != null;
        public Vector3 HeroPosition => heroTarget != null ? heroTarget.position : Vector3.zero;
        public EnemyRuntimeModifiers RuntimeModifiers => ResolveEnemyModifiers();

        /// <summary>
        /// Roster and enemy multipliers at the run's moment (22.1c). Without a game scope (tests) it reads the forest
        /// schedule (or the one given to <see cref="SetRunSchedule"/>) on the director's clock.
        /// </summary>
        public EnemyScaling Scaling => enemyScaling ??= new EnemyScaling(
            fallbackScheduleProvider ??= new RunScheduleProvider(), Director.Clock, ResolveEnemyModifiers());

        /// <summary>Runs this manager on <paramref name="schedule"/> (tests and standalone setups without a game scope).</summary>
        public void SetRunSchedule(RunScheduleConfig schedule)
        {
            fallbackScheduleProvider = new RunScheduleProvider(schedule);
            enemyScaling = null;
            hasInjectedScaling = false;
        }
        private Coroutine leashCoroutine;
        private RunLaunchContext launchContext;
        private AttractModeConfig attractConfig;
        public bool IsAttractMode => launchContext != null && launchContext.IsAttract;

        public void SetDensityCurveConfig(DensityCurveConfig cfg)
        {
            densityConfig = cfg;
        }

        public static EliteArchetype PickEliteArchetype(float normalizedRoll)
        {
            float clamped = Mathf.Clamp01(normalizedRoll);
            if (clamped < 1f / 3f) return EliteArchetype.Berserker;
            if (clamped < 2f / 3f) return EliteArchetype.Juggernaut;
            return EliteArchetype.HasteAura;
        }

        [Inject]
        public void Construct(
            HeroHealth heroHealth, 
            ProjectB.Meta.AchievementManager achievementManager, 
            GameEventBus eventBus,
            EnemyProjectilePool enemyProjectilePool,
            ArenaGenerator arenaGenerator = null,
            CoinManager coinManager = null,
            IObjectResolver resolver = null,
            EnemyRuntimeModifiers enemyRuntimeModifiers = null,
            RunRulesConfig runRulesConfig = null,
            ProjectB.Meta.SaveManager saveManager = null,
            CameraController cameraController = null,
            CameraConfig cameraConfig = null,
            DensityCurveConfig densityCurveConfig = null,
            GroundFxSystem groundFx = null,
            HitFeelConfig hitFeel = null,
            HitFeelOptions hitFeelOptions = null,
            RunLaunchContext launchContext = null,
            AttractModeConfig attractConfig = null,
            ProjectB.Elements.ElementalSystem elemental = null,
            EnemyScaling enemyScaling = null,
            AttackMotionConfig attackMotion = null,
            CanalFlowField canalFlow = null,
            EnemyRegistry enemyRegistry = null)
        {
            if (enemyRegistry != null) this.registry = enemyRegistry;
            this.canalFlow = canalFlow;
            if (enemyScaling != null)
            {
                this.enemyScaling = enemyScaling;
                hasInjectedScaling = true;
            }
            this.heroHealth = heroHealth;
            this.groundFx = groundFx;
            this.elemental = elemental;
            this.hitFeel = hitFeel;
            this.hitFeelOptions = hitFeelOptions;
            this.attackMotion = attackMotion;
            if (heroHealth != null)
            {
                heroTarget = heroHealth.transform;
                heroTarget.TryGetComponent(out heroBody);
            }
            this.eventBus = eventBus;
            this.enemyProjectilePool = enemyProjectilePool;
            this.arenaGenerator = arenaGenerator;
            this.coinManager = coinManager;
            this.objectResolver = resolver;
            this.enemyRuntimeModifiers = enemyRuntimeModifiers;
            if (runRulesConfig != null) this.runRulesConfig = runRulesConfig;
            this.saveManager = saveManager;
            if (cameraController != null) this.cameraController = cameraController;
            if (cameraConfig != null) this.cameraConfig = cameraConfig;
            if (densityCurveConfig != null) this.densityConfig = densityCurveConfig;
            this.launchContext = launchContext;
            this.attractConfig = attractConfig;
            isFtueRun = !IsAttractMode && saveManager != null && saveManager.IsFirstRun;
        }

        public void SetCameraController(CameraController controller, CameraConfig config = null)
        {
            cameraController = controller;
            if (config != null) cameraConfig = config;
        }

        public bool HasCameraSpawnBounds => cameraController != null;

        public void SetRunRulesConfig(RunRulesConfig rules)
        {
            runRulesConfig = rules;
        }

        private EnemyRuntimeModifiers ResolveEnemyModifiers()
        {
            if (enemyRuntimeModifiers == null)
            {
                enemyRuntimeModifiers = new EnemyRuntimeModifiers();
            }
            return enemyRuntimeModifiers;
        }

        public void SetVacuumMagnetSpawner(VacuumMagnetSpawner spawner)
        {
            if (spawner != null)
            {
                vacuumMagnetSpawner = spawner;
            }
        }

        private void Start()
        {
            if (enemyRules == null || heroTarget == null)
            {
                Debug.LogError("EnemySpawner missing EnemyRulesConfig or heroTarget!");
                return;
            }

            if (IsAttractMode)
            {
                isFtueRun = false;
            }
            else if (saveManager != null)
            {
                isFtueRun = saveManager.IsFirstRun;
            }

            ResolveDensityConfig();
            // Read after the density config: the fallback scaling builds the spawn director on first use.
            if (Scaling.Roster.Count == 0)
            {
                Debug.LogError("EnemySpawner: the run schedule has no enemies!");
                return;
            }

            EnsurePoolsInitialized();
            WarmEnemyPools();

            if (IsAttractMode)
            {
                // The attract fight keeps the roster and scaling of its staged moment for the session (22.1c, 22.1h).
                Scaling.PinSeconds(attractConfig != null ? attractConfig.AttractSeconds : AttractModeConfig.DefaultAttractMinute * 60f);
            }

            eventBus?.Subscribe<RunEndedEvent>(OnRunEnded);
            leashCoroutine = StartCoroutine(LeashCheckCoroutine());
        }

        internal void UseScopedEnemyTick() => hasScopedEnemyTick = true;
        internal void UseScopedSpawnDirector() => hasScopedSpawnDirector = true;
        internal void SetSpawnDirector(SpawnDirector director)
        {
            spawnDirector = director;
            // A fallback scaling follows the clock of the director that runs this manager.
            if (!hasInjectedScaling) enemyScaling = null;
        }

        private void Update()
        {
            // Standalone managers (including tests) can run without a game lifetime scope.
            if (!hasScopedSpawnDirector && Application.isPlaying && enemyRules != null && heroTarget != null && !IsHeroDead)
            {
                Director.TickWithDeltaTime(Time.deltaTime);
            }

            if (hasScopedEnemyTick || registry.Count == 0) return;
            fallbackEnemyTick ??= new EnemyTickSystem(this);
            fallbackEnemyTick.Tick();
        }

        internal void TickSeparation(float deltaTime)
        {
            if (deltaTime <= 0f || registry.Count < 2) return;

            separationFrameCounter++;
            if ((separationFrameCounter & 1) != 0) return;

            RunSeparationStep();
        }

        public int RunSeparationStep()
        {
            if (registry.Count < 2) return 0;

            float maxCoord = 0f;
            if (arenaGenerator != null)
            {
                float halfArena = arenaGenerator.ArenaSize * 0.5f;
                float padding = enemyRules != null ? enemyRules.arenaPadding : 3f;
                maxCoord = Mathf.Max(5f, halfArena - padding);
            }

            if (heroTarget != null)
            {
                separationSystem.SetHeroBody(heroTarget.position);
            }
            else
            {
                separationSystem.ClearHeroBody();
            }

            return separationSystem.Step(registry.Set, ArenaLayers.Solid, maxCoord, obstacleGrid: arenaGenerator != null ? arenaGenerator.ObstacleGrid : null);
        }

        public void EnsurePoolsInitialized()
        {
            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            if (cachedSummonMinionCallback == null) cachedSummonMinionCallback = SpawnSummonedMinion;
            if (cachedSafePositionProvider == null) cachedSafePositionProvider = GetBossLandingNear;
            if (cachedSpawnCoinCallback == null) cachedSpawnCoinCallback = SpawnLootCoin;
            if (cachedSpawnVacuumCallback == null) cachedSpawnVacuumCallback = SpawnLootVacuum;
            if (cachedSplitChildCallback == null) cachedSplitChildCallback = SpawnSplitChild;
            if (cachedFrostZoneCallback == null) cachedFrostZoneCallback = SpawnFrostSlowZone;
            if (cachedFrostZoneReleasedCallback == null) cachedFrostZoneReleasedCallback = HandleFrostZoneReleased;
            if (cachedHeroSlowZoneCallback == null) cachedHeroSlowZoneCallback = SpawnBossRubbleZone;

            if (enemyContainer == null)
            {
                enemyContainer = new GameObject("EnemyContainer").transform;
            }
            enemyPools ??= new Dictionary<EnemyData, IObjectPool<EnemyBase>>();
            bossPools ??= new Dictionary<BossData, IObjectPool<EnemyBase>>();

            CollectRunEnemyTypes();
            for (int i = 0; i < runEnemyTypes.Count; i++)
            {
                EnsureEnemyPool(runEnemyTypes[i]);
            }

            EnsureBossPoolWithMinions(Scaling.Schedule.boss);
            if (enemyRules?.bosses != null)
            {
                for (int i = 0; i < enemyRules.bosses.Count; i++)
                {
                    EnsureBossPoolWithMinions(enemyRules.bosses[i]);
                }
            }
        }

        /// <summary>
        /// The run's enemy types come from the map's schedule (22.3a1): its roster, the formations' own enemies, the
        /// event enemies and what they make in the fight (<see cref="EnemyPoolRoster"/>). Collected once per schedule,
        /// density and enemy rules, so the check on every spawn stays a few reference compares.
        /// </summary>
        private void CollectRunEnemyTypes()
        {
            RunScheduleConfig schedule = Scaling.Schedule;
            if (runEnemyTypesCollected && ReferenceEquals(schedule, runEnemyTypesSchedule) &&
                ReferenceEquals(densityConfig, runEnemyTypesDensity) && ReferenceEquals(enemyRules, runEnemyTypesRules)) return;

            runEnemyTypesCollected = true;
            runEnemyTypesSchedule = schedule;
            runEnemyTypesDensity = densityConfig;
            runEnemyTypesRules = enemyRules;
            EnemyPoolRoster.Collect(schedule, densityConfig, enemyRules, runEnemyTypes);
        }

        /// <summary>True when <paramref name="enemyData"/> already has its pool (tests, diagnostics).</summary>
        public bool HasEnemyPool(EnemyData enemyData) =>
            enemyData != null && enemyPools != null && enemyPools.ContainsKey(enemyData);

        /// <summary>
        /// Makes one instance of every pooled enemy type that has none (22.3a1), before the fight: the first enemy of a
        /// type then comes from its pool instead of an Instantiate in the middle of the fight. Bosses are not warmed.
        /// Shooters get their projectiles too (22.3a4, <see cref="EnemyShotWarmup"/>): the shaman's six elements included.
        /// </summary>
        public void WarmEnemyPools()
        {
            EnsurePoolsInitialized();
            EnemyShotWarmup.WarmMapBoss(enemyProjectilePool, Scaling.Schedule.boss);
            foreach (KeyValuePair<EnemyData, IObjectPool<EnemyBase>> pair in enemyPools)
            {
                EnemyShotWarmup.Warm(enemyProjectilePool, pair.Key);
                IObjectPool<EnemyBase> pool = pair.Value;
                if (pool == null || pool.CountInactive > 0) continue;
                pool.Release(pool.Get());
            }
        }

        private void EnsureBossPoolWithMinions(BossData bossData)
        {
            if (bossData == null) return;
            EnsureBossPool(bossData);
            if (bossData.minionData != null)
            {
                EnsureEnemyPool(bossData.minionData);
            }
        }

        public void PrewarmPools(int countPerEnemyType = 24)
        {
            EnsurePoolsInitialized();
            if (enemyPools == null || countPerEnemyType <= 0) return;

            var temp = new List<EnemyBase>(countPerEnemyType);
            foreach (var kvp in enemyPools)
            {
                var pool = kvp.Value;
                if (pool == null) continue;
                temp.Clear();
                for (int i = 0; i < countPerEnemyType; i++)
                {
                    var instance = pool.Get();
                    if (instance != null)
                    {
                        instance.Initialize(kvp.Key, heroTarget, pool, eventBus, 1f);
                        temp.Add(instance);
                    }
                }
                for (int i = 0; i < temp.Count; i++)
                {
                    pool.Release(temp[i]);
                }
            }
            temp.Clear();
        }

        // Every spawn passes through these checks. The pool is built in a separate method on purpose: a lambda that
        // captures a parameter makes the compiler allocate its closure at method entry, before the early return.
        private void EnsureEnemyPool(EnemyData enemyData)
        {
            if (enemyData == null) return;
            enemyPools ??= new Dictionary<EnemyData, IObjectPool<EnemyBase>>();
            if (enemyPools.ContainsKey(enemyData)) return;
            enemyPools.Add(enemyData, CreatePool(enemyData, defaultCapacity: 30, maxSize: 300));
        }

        private void EnsureBossPool(BossData bossData)
        {
            if (bossData == null) return;
            bossPools ??= new Dictionary<BossData, IObjectPool<EnemyBase>>();
            if (bossPools.ContainsKey(bossData)) return;
            bossPools.Add(bossData, CreatePool(bossData, defaultCapacity: 1, maxSize: 4));
        }

        private IObjectPool<EnemyBase> CreatePool(EnemyData data, int defaultCapacity, int maxSize)
        {
            return new ObjectPool<EnemyBase>(
                createFunc: () => CreateEnemyInstance(data),
                actionOnGet: e => e.gameObject.SetActive(true),
                actionOnRelease: e => e.gameObject.SetActive(false),
                actionOnDestroy: e =>
                {
                    if (e != null)
                    {
                        if (Application.isPlaying) Destroy(e.gameObject);
                        else DestroyImmediate(e.gameObject);
                    }
                },
                collectionCheck: false,
                defaultCapacity: defaultCapacity,
                maxSize: maxSize
            );
        }

        private EnemyBase CreateEnemyInstance(EnemyData data)
        {
            GameObject go;
            if (data.modelPrefab != null)
            {
                go = Instantiate(data.modelPrefab, enemyContainer);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                go.transform.SetParent(enemyContainer);
                go.GetComponent<Collider>().isTrigger = false;
                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
            }

            EnemyBase enemy = go.GetComponent<EnemyBase>();
            if (enemy == null)
            {
                if (data.modelPrefab != null)
                {
                    Debug.LogError($"Enemy prefab '{data.name}' is missing EnemyBase component! Adding default EnemyBase.", go);
                }
                enemy = go.AddComponent<EnemyBase>();
            }
            enemy.SetArenaGenerator(arenaGenerator);
            enemy.SetCanalFlow(canalFlow);
            enemy.SetGroundFx(groundFx);
            enemy.SetElementalSystem(elemental);
            enemy.SetHitFeel(hitFeel, hitFeelOptions);
            enemy.SetAttackMotion(attackMotion);
            enemy.CacheVisuals();
            return enemy;
        }

        private void OnDestroy()
        {
            if (eventBus != null)
            {
                eventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
            }
            StopAllCoroutines();
            ClearActiveFrostZones();
            if (frostZoneContainer != null)
            {
                if (Application.isPlaying) Destroy(frostZoneContainer.gameObject);
                else DestroyImmediate(frostZoneContainer.gameObject);
                frostZoneContainer = null;
            }
            if (enemyContainer != null)
            {
                if (Application.isPlaying) Destroy(enemyContainer.gameObject);
                else DestroyImmediate(enemyContainer.gameObject);
                enemyContainer = null;
            }
        }

        private void CopyActiveEnemiesToBuffer() => registry.CopyTo(enemyIterationBuffer);

        private void OnRunEnded(RunEndedEvent evt)
        {
            StopAllCoroutines();
            leashCoroutine = null;

            CopyActiveEnemiesToBuffer();
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                var enemy = enemyIterationBuffer[i];
                if (enemy != null && cachedEnemyDiedHandler != null)
                {
                    enemy.OnDied -= cachedEnemyDiedHandler;
                }
            }
            enemyIterationBuffer.Clear();
            ClearActiveFrostZones();
        }

        /// <summary>Seeds the spawn stream from the run (arena) seed once, before the first spawn of the run.</summary>
        public void EnsureSpawnRandomSeeded()
        {
            if (spawnRandom.IsSeeded) return;
            int runSeed = arenaGenerator != null ? arenaGenerator.CurrentSeed : 0;
            if (runSeed != 0)
            {
                spawnRandom.Reseed(SpawnRandom.DeriveSeed(runSeed));
            }
        }

        /// <summary>
        /// Spawns the map's boss now (its moment comes from <see cref="MapBossDirector"/> since 22.1d2) with the run
        /// schedule's own multipliers; at the enemy cap the farthest regular enemy makes room.
        /// </summary>
        public EnemyBase SpawnMapBoss(BossData bossData, float hpMultiplier, float damageMultiplier)
        {
            if (bossData == null) return null;
            if (!CanSpawnMoreEnemies && !TryFreeOneSlotForBoss()) return null;
            EnsureSpawnRandomSeeded();
            DevLog.Log($"[EnemySpawner] Map boss: {bossData.bossDisplayName}.");
            return SpawnBossAt(bossData, GetValidSpawnPosition(), hasOwnMultipliers: true, hpMultiplier, damageMultiplier);
        }

        private bool TryFreeOneSlotForBoss()
        {
            EnemyBase farthest = null;
            float maxDistSq = -1f;
            Vector3 heroPos = HeroPosition;
            foreach (EnemyBase e in registry)
            {
                if (e == null || e.IsBoss || e.IsMiniBoss) continue;
                Vector3 d = e.transform.position - heroPos;
                float sq = d.x * d.x + d.z * d.z;
                if (sq > maxDistSq)
                {
                    maxDistSq = sq;
                    farthest = e;
                }
            }

            if (farthest == null) return false;
            DespawnTrackedEnemy(farthest);
            return CanSpawnMoreEnemies;
        }

        private IEnumerator LeashCheckCoroutine()
        {
            float interval = enemyRules != null && enemyRules.leashCheckInterval > 0.1f 
                ? enemyRules.leashCheckInterval 
                : 2f;
            var wait = new WaitForSeconds(interval);

            while (true)
            {
                yield return wait;

                if (heroTarget == null || (heroHealth != null && heroHealth.IsDead)) continue;
                if (registry.Count == 0) continue;

                float configLeash = enemyRules != null ? enemyRules.leashDistance : 35f;
                float minSafeLeash = cameraController != null
                    ? cameraController.CachedLeashSpawnRadiusMax + (cameraConfig != null ? cameraConfig.leashMargin : cameraController.Config.leashMargin)
                    : 0f;
                float leashDist = Mathf.Max(configLeash, minSafeLeash);
                float leashDistSq = leashDist * leashDist;
                Vector3 heroPos = heroTarget.position;

                // Анти-кайт: враги за экраном ПОЗАДИ бегущего героя переносятся вперёд по ходу движения.
                bool relocateTrailing = enemyRules != null && enemyRules.relocateTrailingEnemies
                                        && TryGetHeroMoveDirection(out _);
                Vector3 heroDir = Vector3.zero;
                if (relocateTrailing) TryGetHeroMoveDirection(out heroDir);
                float trailingDist = (cameraController != null ? cameraController.CachedLeashSpawnRadiusMax : GetMaxOffscreenSpawnRadius()) +
                    (enemyRules != null ? enemyRules.trailingRelocateMargin : 3f);
                float trailingDistSq = trailingDist * trailingDist;
                float behindDot = enemyRules != null ? enemyRules.trailingBehindDot : -0.2f;

                CopyActiveEnemiesToBuffer();

                for (int i = 0; i < enemyIterationBuffer.Count; i++)
                {
                    var enemy = enemyIterationBuffer[i];
                    if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy || !enemy.CanBeLeashed) continue;

                    Vector3 diff = enemy.transform.position - heroPos;
                    diff.y = 0f;
                    float distSq = diff.sqrMagnitude;
                    if (distSq > leashDistSq)
                    {
                        enemy.Teleport(GetOffscreenSpawnPosition());
                    }
                    else if (relocateTrailing && distSq > trailingDistSq && !enemy.IsBoss && !enemy.IsMiniBoss
                             && Vector3.Dot(heroDir, diff / Mathf.Sqrt(distSq)) < behindDot)
                    {
                        enemy.Teleport(GetForwardSpawnPosition(heroDir));
                    }
                }
                enemyIterationBuffer.Clear();
            }
        }

        private Vector3 ClampToArena(Vector3 pos)
        {
            float halfArena = arenaGenerator != null ? arenaGenerator.ArenaSize / 2f : 250f;
            float padding = enemyRules != null ? enemyRules.arenaPadding : 3f;
            float maxCoord = Mathf.Max(5f, halfArena - padding);

            pos.y = 0f;
            pos.x = Mathf.Clamp(pos.x, -maxCoord, maxCoord);
            pos.z = Mathf.Clamp(pos.z, -maxCoord, maxCoord);
            return pos;
        }

        public bool IsPositionBlocked(Vector3 candidate)
        {
            ObstacleGrid grid = arenaGenerator != null ? arenaGenerator.ObstacleGrid : null;
            if (grid != null && grid.IsBlocked(candidate))
            {
                return true;
            }
            int placementMask = ArenaLayers.Placement;
            return placementMask != 0 && Physics.CheckSphere(candidate + Vector3.up * 0.5f, 0.6f, placementMask, QueryTriggerInteraction.Ignore);
        }

        public bool IsPositionInsideFrustum(Vector3 worldPos, float margin = 0f)
        {
            if (cameraController == null || heroTarget == null) return false;
            return cameraController.IsWorldOffsetInsideFrustum(worldPos - heroTarget.position, margin);
        }

        public Vector3 GetValidPositionNear(Vector3 center, float minRad, float maxRad)
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = spawnRandom.Range(0f, Mathf.PI * 2f);
                float radius = spawnRandom.Range(minRad, maxRad);
                Vector3 candidate = ClampToArena(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);

                if (!IsPositionBlocked(candidate))
                {
                    return candidate;
                }
            }

            float fallbackAngle = spawnRandom.Range(0f, Mathf.PI * 2f);
            float safeMinRad = Mathf.Max(0f, minRad);
            Vector3 ringOffset = new Vector3(Mathf.Cos(fallbackAngle), 0f, Mathf.Sin(fallbackAngle)) * safeMinRad;
            return ClampToArena(center + ringOffset);
        }

        public const float BOSS_LANDING_CANAL_MARGIN = 1f;

        /// <summary>
        /// Picks a boss landing or teleport point near <paramref name="center"/> (22.12 / 22.5a6): decorative props on
        /// <c>Props</c> do not block bosses, while <c>ArenaLayers.Solid</c> (arena walls, bridge rails) and poison
        /// canals within <see cref="BOSS_LANDING_CANAL_MARGIN"/> m do.
        /// </summary>
        public Vector3? GetBossLandingNear(Vector3 center, float minRadius, float maxRadius, float bodyRadius)
        {
            center.y = 0f;
            float minDistanceSq = minRadius * minRadius;
            int solidMask = ArenaLayers.Solid;
            CanalLayout canals = arenaGenerator != null ? arenaGenerator.Canals : null;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = attempt == 0 && minRadius == 0f ? 0f : Random.Range(minRadius, maxRadius);
                var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                Vector3 candidate = ClampToArena(center + offset);
                if ((candidate - center).sqrMagnitude + 0.0001f >= minDistanceSq &&
                    !IsBossLandingBlocked(candidate, bodyRadius, solidMask, canals)) return candidate;
            }
            return null;
        }

        public static bool IsBossLandingBlocked(Vector3 position, float bodyRadius, int mask, CanalLayout canals = null)
        {
            if (canals != null && !canals.IsEmpty && canals.NearCanal(position.x, position.z, BOSS_LANDING_CANAL_MARGIN))
            {
                return true;
            }
            return mask != 0 && Physics.CheckSphere(position + Vector3.up * 0.5f, bodyRadius, mask, QueryTriggerInteraction.Ignore);
        }

        public float GetOffscreenSpawnDistance(Vector3 dirXZ, float extraMargin = 0f)
        {
            if (cameraController != null)
            {
                return cameraController.GetOffscreenSpawnDistance(dirXZ, extraMargin);
            }
            float baseMin = enemyRules != null ? enemyRules.spawnRadiusMin : 10f;
            return baseMin + Mathf.Max(0f, extraMargin);
        }

        public float GetMaxOffscreenSpawnRadius()
        {
            if (cameraController != null)
            {
                return cameraController.CachedSpawnRadiusMax;
            }
            return enemyRules != null ? enemyRules.spawnRadiusMax : 15f;
        }

        public Vector3 GetValidOffscreenPositionAlongDirection(
            Vector3 center,
            Vector3 dirXZ,
            float extraMargin = 0f,
            float bandWidthOverride = -1f)
        {
            Vector3 dir = new Vector3(dirXZ.x, 0f, dirXZ.z);
            if (dir.sqrMagnitude <= 1e-5f) dir = Vector3.forward;
            else dir.Normalize();

            float baseAngle = Mathf.Atan2(dir.z, dir.x);
            float minRad = GetOffscreenSpawnDistance(dir, extraMargin);
            float bandWidth = bandWidthOverride >= 0f
                ? bandWidthOverride
                : (cameraController != null
                    ? cameraController.Config.spawnBandWidth
                    : Mathf.Max(1f, (enemyRules != null ? enemyRules.spawnRadiusMax - enemyRules.spawnRadiusMin : 5f)));
            float maxRad = minRad + Mathf.Max(0f, bandWidth);

            for (int attempt = 0; attempt < 10; attempt++)
            {
                float jitter = attempt == 0 ? 0f : spawnRandom.Range(-0.15f, 0.15f);
                float angle = baseAngle + jitter;
                Vector3 attemptDir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float attemptMin = attempt == 0 ? minRad : GetOffscreenSpawnDistance(attemptDir, extraMargin);
                float attemptMax = attemptMin + Mathf.Max(0f, bandWidth);
                float radius = spawnRandom.Range(attemptMin, attemptMax);
                Vector3 candidate = ClampToArena(center + attemptDir * radius);

                if (!IsPositionBlocked(candidate))
                {
                    return candidate;
                }
            }

            return ClampToArena(center + dir * Mathf.Max(0f, minRad));
        }

        /// <summary>Направление движения героя по XZ, если он бежит быстрее forwardSpawnMinHeroSpeed.</summary>
        public bool TryGetHeroMoveDirection(out Vector3 dir)
        {
            dir = Vector3.zero;
            if (heroBody == null) return false;
            Vector3 v = heroBody.linearVelocity;
            v.y = 0f;
            float minSpeed = enemyRules != null ? enemyRules.forwardSpawnMinHeroSpeed : 1.5f;
            float sq = v.sqrMagnitude;
            if (sq < minSpeed * minSpeed || sq < 1e-4f) return false;
            dir = v / Mathf.Sqrt(sq);
            return true;
        }

        /// <summary>A spawn point past the edge of the frame; with forwardSpawnChance it lies in a cone ahead of the hero.</summary>
        public Vector3 GetOffscreenSpawnPosition(float extraMargin = 0f)
        {
            float chance = enemyRules != null ? enemyRules.forwardSpawnChance : 0f;
            if (chance > 0f && spawnRandom.Value < chance && TryGetHeroMoveDirection(out Vector3 heroDir))
            {
                return GetForwardSpawnPosition(heroDir, extraMargin);
            }
            return GetValidSpawnPosition(extraMargin);
        }

        /// <summary>Внеэкранная точка в конусе ±forwardSpawnConeHalfAngle вокруг направления героя.</summary>
        public Vector3 GetForwardSpawnPosition(Vector3 heroDir, float extraMargin = 0f)
        {
            Vector3 center = heroTarget != null ? heroTarget.position : Vector3.zero;
            float halfAngle = (enemyRules != null ? enemyRules.forwardSpawnConeHalfAngle : 60f) * Mathf.Deg2Rad;
            float baseAngle = Mathf.Atan2(heroDir.z, heroDir.x);
            float angle = baseAngle + spawnRandom.Range(-halfAngle, halfAngle);
            Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            return GetValidOffscreenPositionAlongDirection(center, dir, extraMargin);
        }

        public Vector3 GetValidSpawnPosition(float extraMargin = 0f)
        {
            Vector3 center = heroTarget != null ? heroTarget.position : Vector3.zero;
            if (cameraController != null)
            {
                float bandWidth = cameraController.Config.spawnBandWidth;
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    float angle = spawnRandom.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    float minRad = cameraController.GetOffscreenSpawnDistance(dir, extraMargin);
                    float radius = spawnRandom.Range(minRad, minRad + bandWidth);
                    Vector3 candidate = ClampToArena(center + dir * radius);

                    if (!IsPositionBlocked(candidate))
                    {
                        return candidate;
                    }
                }

                float fallbackAngle = spawnRandom.Range(0f, Mathf.PI * 2f);
                Vector3 fallbackDir = new Vector3(Mathf.Cos(fallbackAngle), 0f, Mathf.Sin(fallbackAngle));
                float safeMinRad = cameraController.GetOffscreenSpawnDistance(fallbackDir, extraMargin);
                return ClampToArena(center + fallbackDir * safeMinRad);
            }

            float legacyMin = (enemyRules != null ? enemyRules.spawnRadiusMin : 10f) + Mathf.Max(0f, extraMargin);
            float legacyMax = (enemyRules != null ? enemyRules.spawnRadiusMax : 15f) + Mathf.Max(0f, extraMargin);
            return GetValidPositionNear(center, legacyMin, legacyMax);
        }

        // Enemy HP and damage by run time (22.1c): the run schedule's curves, FTUE windows and the mutator.
        private void GetDifficultyMultipliers(out float hpMult, out float dmgMult, bool applyMutatorHp = true)
        {
            Scaling.GetDifficulty(isFtueRun, out hpMult, out dmgMult, applyMutatorHp);
        }

        private DensityCurveConfig ResolveDensityConfig()
        {
            if (densityConfig == null)
            {
                densityConfig = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            }
            return densityConfig;
        }

        public EnemyBase SpawnDirectedEnemy(
            EnemyData selectedType,
            Vector3 spawnPos,
            bool allowElite = true,
            float hpScaleOverride = 1f,
            float flankAngleDeg = 0f,
            float flankDirectRadius = 4f,
            float formationSpeedMultiplier = 1f,
            bool ignoreTierHpMultiplier = false)
        {
            if (selectedType == null || !CanSpawnMoreEnemies) return null;
            EnsurePoolsInitialized();
            GetDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            if (!ignoreTierHpMultiplier && densityConfig != null && !selectedType.bypassTierScaling)
            {
                hpMultiplier *= densityConfig.GetHpMultiplier(selectedType.tier);
                damageMultiplier *= densityConfig.GetDamageMultiplier(selectedType.tier);
            }
            hpMultiplier *= Mathf.Max(0.05f, hpScaleOverride);

            EnemyBase enemy = SpawnEnemyInstance(selectedType, spawnPos, hpMultiplier, damageMultiplier);
            if (enemy == null) return null;

            enemy.SetFlankApproach(flankAngleDeg, flankDirectRadius);
            if (Mathf.Abs(formationSpeedMultiplier - 1f) > 0.001f)
            {
                enemy.SetFormationSpeedMultiplier(formationSpeedMultiplier);
            }

            if (allowElite && enemyRules != null)
            {
                float chance = Scaling.GetEliteChance(isFtueRun);
                if (chance > 0f && spawnRandom.Value < chance)
                {
                    enemy.MakeElite(PickEliteArchetype(spawnRandom.Value), enemyRules);
                }
            }

            return enemy;
        }

        public EnemyBase SpawnEventEnemy(
            EnemyData selectedType,
            Vector3 spawnPos,
            bool makeElite = false,
            EliteArchetype eliteArchetype = EliteArchetype.Berserker,
            float hpScaleOverride = 1f)
        {
            if (selectedType == null) return null;
            EnsurePoolsInitialized();
            GetDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            hpMultiplier *= Mathf.Max(0.05f, hpScaleOverride);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, spawnPos, hpMultiplier, damageMultiplier);
            if (makeElite && enemy != null)
            {
                enemy.MakeElite(eliteArchetype, enemyRules);
            }
            return enemy;
        }

        public void DespawnTrackedEnemy(EnemyBase enemy)
        {
            if (enemy == null) return;
            if (cachedEnemyDiedHandler != null)
            {
                enemy.OnDied -= cachedEnemyDiedHandler;
            }
            registry.Remove(enemy);
            enemy.Despawn();
            PurgeInactiveEnemies();
        }

        private EnemyBase SpawnEnemyInstance(EnemyData selectedType, Vector3 spawnPos, float hpMultiplier, float damageMultiplier)
        {
            if (!CanSpawnMoreEnemies) return null;
            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            EnsureEnemyPool(selectedType);
            IObjectPool<EnemyBase> pool = enemyPools[selectedType];

            EnemyBase enemy = pool.Get();
            enemy.PlaceAt(ClampToArena(spawnPos));

            ConfigureSpecializedEnemy(enemy);
            enemy.SetRuntimeModifiers(ResolveEnemyModifiers());

            enemy.Initialize(selectedType, heroTarget, pool, eventBus, hpMultiplier, damageMultiplier);
            enemy.OnDied += cachedEnemyDiedHandler;
            registry.Add(enemy);
            return enemy;
        }

        private void ConfigureSpecializedEnemy(EnemyBase enemy)
        {
            if (enemy is ShootingEnemy shootingEnemy)
            {
                shootingEnemy.SetProjectilePool(enemyProjectilePool);
            }
            else if (enemy is SummonerEnemy summonerEnemy)
            {
                summonerEnemy.SetSummonCallback(cachedSummonMinionCallback);
            }
            else if (enemy is FleeingLootEnemy fleeingEnemy)
            {
                float halfArena = arenaGenerator != null ? arenaGenerator.ArenaSize * 0.5f : 250f;
                float padding = enemyRules != null ? enemyRules.arenaPadding : 3f;
                float maxCoord = Mathf.Max(8f, halfArena - padding);
                fleeingEnemy.ConfigureLootCallbacks(cachedSpawnCoinCallback, cachedSpawnVacuumCallback, maxCoord);
            }
            else if (enemy is SplitterEnemy splitterEnemy)
            {
                splitterEnemy.SetSplitSpawnCallback(cachedSplitChildCallback);
            }
            else if (enemy is FrostWispEnemy frostWispEnemy)
            {
                frostWispEnemy.SetFrostZoneCallback(cachedFrostZoneCallback);
            }
        }

        private void SpawnSplitChild(EnemyData childData, Vector3 position, float hpScale, float dmgScale)
        {
            if (childData == null || !CanSpawnMoreEnemies) return;
            if (heroHealth != null && heroHealth.IsDead) return;

            EnsurePoolsInitialized();
            GetDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            hpMultiplier *= Mathf.Max(0.1f, hpScale);
            damageMultiplier *= Mathf.Max(0.1f, dmgScale);

            SpawnEnemyInstance(childData, position, hpMultiplier, damageMultiplier);
        }

        /// <summary>
        /// A dying Frost Wisp leaves enemy ice (Sprint 21.7c): it chills the hero (22.4c: the Chilled status), fire
        /// melts it into water, and enemies standing on it can slip like on any ice.
        /// </summary>
        private void SpawnFrostSlowZone(Vector3 position, FrostWispEnemyData wispData)
        {
            if (wispData == null || elemental == null || (heroHealth != null && heroHealth.IsDead)) return;
            elemental.Surfaces.Create(ProjectB.Elements.SurfaceType.Ice, ClampToArena(position),
                wispData.frostZoneRadius, wispData.frostZoneDuration, ProjectB.Elements.ElementOwner.Enemy);
        }

        /// <summary>Зона обломков, замедляющая героя (удар и приземление Golem). Попадает в ActiveFrostZones — бот её обходит.</summary>
        private void SpawnBossRubbleZone(Vector3 position, float radius, float duration, float slowFactor)
        {
            if (radius <= 0f || duration <= 0f || (heroHealth != null && heroHealth.IsDead)) return;

            if (rubbleZonePool == null)
            {
                if (frostZoneContainer == null) frostZoneContainer = new GameObject("FrostZoneContainer").transform;
                rubbleZonePool = new ObjectPool<FrostSlowZone>(
                    createFunc: () =>
                    {
                        var go = new GameObject("BossRubbleZone");
                        go.transform.SetParent(frostZoneContainer, false);
                        return go.AddComponent<FrostSlowZone>();
                    },
                    actionOnGet: z => z.gameObject.SetActive(true),
                    actionOnRelease: z => z.gameObject.SetActive(false),
                    actionOnDestroy: z =>
                    {
                        if (z != null)
                        {
                            if (Application.isPlaying) Destroy(z.gameObject);
                            else DestroyImmediate(z.gameObject);
                        }
                    },
                    collectionCheck: false,
                    defaultCapacity: 4,
                    maxSize: MAX_ACTIVE_FROST_ZONES);
            }

            if (activeFrostZones.Count >= MAX_ACTIVE_FROST_ZONES && activeFrostZones[0] != null)
            {
                activeFrostZones[0].ForceExpire();
            }

            FrostSlowZone zone = rubbleZonePool.Get();
            ISlowable heroSlowable = heroTarget != null ? heroTarget.GetComponent<ISlowable>() : null;
            zone.Initialize(
                ClampToArena(position),
                radius,
                duration,
                slowFactor,
                0.35f,
                0.15f,
                heroTarget,
                heroSlowable,
                rubbleZonePool,
                groundFx,
                GroundFxPalette.Danger,
                cachedFrostZoneReleasedCallback);
            activeFrostZones.Add(zone);
        }

        private void HandleFrostZoneReleased(FrostSlowZone zone)
        {
            activeFrostZones.Remove(zone);
        }

        private void ClearActiveFrostZones()
        {
            for (int i = activeFrostZones.Count - 1; i >= 0; i--)
            {
                if (activeFrostZones[i] != null)
                {
                    activeFrostZones[i].ForceExpire();
                }
            }
            activeFrostZones.Clear();
            // Enemy surfaces (Frost Wisp ice, later boss fire) go with the other enemy hazards.
            elemental?.Surfaces.ClearOwner(ProjectB.Elements.ElementOwner.Enemy);
        }

        private void SpawnLootCoin(Vector3 pos, int amount)
        {
            if (coinManager == null || amount <= 0) return;
            coinManager.EnsureInitialized();
            coinManager.SpawnCoin(ClampToArena(pos), amount);
        }

        private void SpawnLootVacuum(Vector3 pos)
        {
            if (vacuumMagnetSpawner == null && objectResolver != null)
            {
                objectResolver.TryResolve(out vacuumMagnetSpawner);
            }
            if (vacuumMagnetSpawner == null) return;
            vacuumMagnetSpawner.SpawnVacuumMagnet(ClampToArena(pos));
        }

        /// <summary>Spawns one mini-boss now (its moment comes from <see cref="MiniBossSpawner"/> since 22.1d1).</summary>
        public EnemyBase SpawnMiniBoss()
        {
            if (enemyRules == null || !CanSpawnMoreEnemies) return null;
            EnsureSpawnRandomSeeded();

            EnemyData selectedType = Scaling.Roster.SelectMiniBossEnemy(Scaling.Seconds, spawnRandom.Value);
            if (selectedType == null) return null;

            GetDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, GetValidSpawnPosition(), hpMultiplier, damageMultiplier);
            if (enemy == null) return null;

            enemy.MakeMiniBoss(
                enemyRules.miniBossHpMultiplier,
                enemyRules.miniBossDamageMultiplier,
                enemyRules.miniBossScale);
            enemy.SetShardRewardMultiplier(ResolveEnemyModifiers().MutatorMiniBossShardMultiplier);
            return enemy;
        }

        public EnemyBase SpawnChallengeElite(Vector3 position, EliteArchetype? overrideArchetype = null)
        {
            if (enemyRules == null) return null;

            EnemyData selectedType = Scaling.Roster.SelectMiniBossEnemy(Scaling.Seconds, spawnRandom.Value);
            if (selectedType == null) return null;

            GetDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, position, hpMultiplier, damageMultiplier);
            if (enemy != null)
            {
                EliteArchetype archetype = overrideArchetype ?? PickEliteArchetype(spawnRandom.Value);
                enemy.MakeElite(archetype, enemyRules);
            }
            return enemy;
        }

        /// <param name="hasOwnMultipliers">The map's boss brings its own multipliers; DEV and staged bosses use the horde's.</param>
        private EnemyBase SpawnBossAt(BossData bossData, Vector3 position, bool hasOwnMultipliers = false,
            float ownHpMultiplier = 1f, float ownDamageMultiplier = 1f)
        {
            if (bossData == null || !CanSpawnMoreEnemies) return null;
            EnsurePoolsInitialized();
            EnsureBossPool(bossData);

            IObjectPool<EnemyBase> pool = bossPools[bossData];
            EnemyBase enemy = pool.Get();
            enemy.PlaceAt(ClampToArena(position));

            float hpMultiplier;
            float damageMultiplier;
            if (hasOwnMultipliers)
            {
                hpMultiplier = Mathf.Max(0.1f, ownHpMultiplier);
                damageMultiplier = Mathf.Max(0.1f, ownDamageMultiplier);
            }
            else
            {
                GetDifficultyMultipliers(out hpMultiplier, out damageMultiplier, applyMutatorHp: false);
            }
            enemy.SetRuntimeModifiers(ResolveEnemyModifiers());

            if (enemy is BossBase boss)
            {
                boss.InitializeBoss(
                    bossData,
                    heroTarget,
                    pool,
                    eventBus,
                    enemyProjectilePool,
                    cachedSummonMinionCallback,
                    cachedSafePositionProvider,
                    hpMultiplier,
                    damageMultiplier);
                boss.SetHeroSlowZoneSpawner(cachedHeroSlowZoneCallback);
            }
            else
            {
                enemy.Initialize(bossData, heroTarget, pool, eventBus, hpMultiplier, damageMultiplier);
            }

            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            enemy.OnDied += cachedEnemyDiedHandler;
            registry.Add(enemy);
            return enemy;
        }

        private void SpawnSummonedMinion(EnemyData minionData, Vector3 nearPosition)
        {
            if (heroHealth != null && heroHealth.IsDead) return;
            if (!CanSpawnMoreEnemies) return;

            int configuredSummonCap = runRulesConfig != null && runRulesConfig.maxActiveEnemiesForSummon > 0
                ? runRulesConfig.maxActiveEnemiesForSummon
                : RunRulesConfig.DEFAULT_MAX_ACTIVE_ENEMIES_FOR_SUMMON;
            int summonCap = Mathf.Min(configuredSummonCap, MaxActiveEnemies);
            if (registry.SummonedCount >= summonCap) return;

            EnemyData dataToSpawn = minionData != null
                ? minionData
                : Scaling.Roster.Select(Scaling.Seconds, 0f)?.enemy;
            if (dataToSpawn == null) return;

            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            EnsureEnemyPool(dataToSpawn);
            IObjectPool<EnemyBase> pool = enemyPools[dataToSpawn];

            EnemyBase minion = pool.Get();
            Vector3 resolvedPos = ClampToArena(nearPosition);
            CameraConfig cfg = cameraConfig ?? (cameraController != null ? cameraController.Config : null);
            if (cameraController != null && heroTarget != null && cfg != null && cfg.spawnSummonsOffscreen)
            {
                Vector3 heroPos = heroTarget.position;
                Vector3 dir = nearPosition - heroPos;
                dir.y = 0f;
                if (dir.sqrMagnitude <= 0.01f)
                {
                    float a = spawnRandom.Range(0f, Mathf.PI * 2f);
                    dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                }
                resolvedPos = GetValidOffscreenPositionAlongDirection(heroPos, dir, extraMargin: 0f, bandWidthOverride: 2.0f);
            }
            minion.PlaceAt(resolvedPos);

            ConfigureSpecializedEnemy(minion);
            minion.SetRuntimeModifiers(ResolveEnemyModifiers());

            GetDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            minion.Initialize(dataToSpawn, heroTarget, pool, eventBus, hpMultiplier, damageMultiplier);
            minion.MarkSummoned();

            minion.OnDied += cachedEnemyDiedHandler;
            registry.Add(minion);
        }

        private void HandleEnemyDied(EnemyBase enemy)
        {
            if (cachedEnemyDiedHandler != null)
            {
                enemy.OnDied -= cachedEnemyDiedHandler;
            }
            registry.Remove(enemy);
            PurgeInactiveEnemies();
        }

        private void PurgeInactiveEnemies()
        {
            if (heroHealth != null && heroHealth.IsDead) return;
            registry.RemoveInactive();
        }

        /// <summary>
        /// Moves the run clock to <paramref name="seconds"/> (DEV menu, staged scenes, benchmarks; also backwards) and
        /// clears the map. The density, roster, enemy scaling and the run's moments follow the clock.
        /// </summary>
        public void JumpToTime(float seconds)
        {
            if (!Application.isPlaying) return;

            CopyActiveEnemiesToBuffer();
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                var e = enemyIterationBuffer[i];
                if (e != null)
                {
                    if (cachedEnemyDiedHandler != null) e.OnDied -= cachedEnemyDiedHandler;
                    e.Despawn();
                }
            }
            registry.Clear();
            enemyIterationBuffer.Clear();
            ClearActiveFrostZones();

            Director.OnJumpTo(Mathf.Max(0f, seconds));
            EnsureSpawnRandomSeeded();
        }

        // ---- Debug / test mode (used by DebugCheatMenu) ----

        /// <summary>True while spawning is suspended for testing (<see cref="SetSpawnFrozen"/>); the run clock keeps its
        /// own course.</summary>
        public bool IsSpawnFrozen { get; private set; }

        /// <summary>
        /// Freezes or unfreezes the spawn flow. While frozen no horde, mini-boss, map boss or event spawns; enemies
        /// already on the map (and their summons) keep acting. The run clock keeps its own course.
        /// </summary>
        public void SetSpawnFrozen(bool frozen)
        {
            if (!Application.isPlaying || IsSpawnFrozen == frozen) return;
            IsSpawnFrozen = frozen;
            spawnDirector?.OnFreezeChanged(frozen);
        }

        /// <summary>Removes every active enemy without XP, coin or kill rewards.</summary>
        public int DespawnAllActiveEnemies()
        {
            if (!Application.isPlaying) return 0;
            CopyActiveEnemiesToBuffer();
            int removed = 0;
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                var e = enemyIterationBuffer[i];
                if (e == null) continue;
                if (cachedEnemyDiedHandler != null) e.OnDied -= cachedEnemyDiedHandler;
                e.Despawn();
                removed++;
            }
            registry.Clear();
            enemyIterationBuffer.Clear();
            ClearActiveFrostZones();
            return removed;
        }

        /// <summary>
        /// Spawns one enemy (or boss) near the hero with the HP/damage scaling of the run's moment.
        /// Bosses use the full boss initialization (patterns, summons, HP bar).
        /// </summary>
        public EnemyBase DebugSpawnEnemyNearHero(EnemyData data, float distance = 7f, bool makeElite = false, float hpScale = 1f)
        {
            if (!Application.isPlaying || data == null || heroTarget == null || !CanSpawnMoreEnemies) return null;
            EnsurePoolsInitialized();

            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Mathf.Max(1f, distance);
            Vector3 pos = GetValidPositionNear(heroTarget.position + offset, 0f, 2f);

            if (data is BossData bossData)
            {
                return SpawnBossAt(bossData, pos);
            }

            return SpawnEventEnemy(data, pos, makeElite, PickEliteArchetype(Random.value), hpScale);
        }

        public void KillAllActiveEnemies()
        {
            if (!Application.isPlaying) return;
            CopyActiveEnemiesToBuffer();
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                var e = enemyIterationBuffer[i];
                if (e != null && !e.IsDead)
                {
                    e.TakeDamageFrom(Mathf.Max(999999, e.CurrentHp + 1), false, e.transform.position, isAoE: true);
                }
            }
            enemyIterationBuffer.Clear();
            ClearActiveFrostZones();
        }

        public void ResumeAfterRevive()
        {
            if (heroHealth != null && heroHealth.IsDead) return;

            registry.RemoveInactive();

            Vector3 heroPos = heroTarget != null ? heroTarget.position : Vector3.zero;
            float safeRadius = runRulesConfig != null ? runRulesConfig.reviveSafeRadius : RunRulesConfig.DEFAULT_REVIVE_SAFE_RADIUS;
            float pushDistance = runRulesConfig != null ? runRulesConfig.revivePushDistance : RunRulesConfig.DEFAULT_REVIVE_PUSH_DISTANCE;
            float safeRadiusSq = safeRadius * safeRadius;

            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            CopyActiveEnemiesToBuffer();
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                var enemy = enemyIterationBuffer[i];
                if (enemy == null) continue;

                enemy.OnDied -= cachedEnemyDiedHandler;
                enemy.OnDied += cachedEnemyDiedHandler;

                if (heroTarget != null)
                {
                    Vector3 diff = enemy.transform.position - heroPos;
                    diff.y = 0f;
                    if (diff.sqrMagnitude < safeRadiusSq)
                    {
                        Vector3 pushDir = diff.sqrMagnitude > 0.001f ? diff.normalized : Vector3.forward;
                        enemy.Teleport(ClampToArena(heroPos + pushDir * pushDistance));
                    }
                }
            }
            enemyIterationBuffer.Clear();

            if (leashCoroutine != null)
            {
                StopCoroutine(leashCoroutine);
            }
            leashCoroutine = StartCoroutine(LeashCheckCoroutine());

            PurgeInactiveEnemies();
        }
    }
}
