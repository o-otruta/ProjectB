using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Visuals;
using UnityEngine.Pool;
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
    public class WaveManager : MonoBehaviour
    {
        [SerializeField] private WaveConfig waveConfig;

        private HeroHealth heroHealth;
        private Transform heroTarget;
        private Rigidbody heroBody;
        private ProjectB.Meta.AchievementManager achievementManager;
        private GameEventBus eventBus;
        private ArenaGenerator arenaGenerator;
        private EnemyProjectilePool enemyProjectilePool;
        private CoinManager coinManager;
        private VacuumMagnetSpawner vacuumMagnetSpawner;
        private IObjectResolver objectResolver;
        private EnemyRuntimeModifiers enemyRuntimeModifiers;
        private RunRulesConfig runRulesConfig;
        private DensityCurveConfig densityConfig;
        private ProjectB.Meta.SaveManager saveManager;
        private CameraController cameraController;
        private CameraConfig cameraConfig;

        private Transform enemyContainer;
        private Dictionary<EnemyData, IObjectPool<EnemyBase>> enemyPools;
        private Dictionary<BossData, IObjectPool<EnemyBase>> bossPools;
        private readonly HashSet<EnemyBase> activeEnemies = new HashSet<EnemyBase>(300);
        private bool hasScopedEnemyTick;
        private EnemyTickSystem fallbackEnemyTick;
        private bool hasScopedSpawnDirector;
        private SpawnDirector spawnDirector;
        private int activeSummonedCount;
        private int totalEnemiesSpawned;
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
        private ObjectPool<FrostSlowZone> frostZonePool;
        private readonly List<FrostSlowZone> activeFrostZones = new List<FrostSlowZone>(MAX_ACTIVE_FROST_ZONES);
        private Transform frostZoneContainer;
        private GroundFxSystem groundFx;
        private ProjectB.Elements.ElementalSystem elemental;
        private HitFeelConfig hitFeel;
        private HitFeelOptions hitFeelOptions;

        // Зоны обломков боссов (Golem): отдельный пул — у зоны свой визуал, созданный один раз на объект.
        private ObjectPool<FrostSlowZone> rubbleZonePool;
        private System.Action<Vector3, float, float, float> cachedHeroSlowZoneCallback;

        private int obstacleMask;
        private bool obstacleMaskInitialized;
        private int separationFrameCounter;

        private int currentWave = 1;
        private bool isFtueRun;
        private int currentWaveSpawnedCount;
        private bool currentWaveIsBoss;
        private bool wavePhaseStarted;
        private float waveStartDelayRemaining;
        private float wavePhaseElapsed;
        private bool bossSpawnedForCurrentWave;
        private bool miniBossSpawnedForCurrentWave;
        private EnemyBase activeBossEnemy;

        public int CurrentWave => currentWave;
        public bool IsFtueRun => isFtueRun;
        public void SetFtueRun(bool value) { isFtueRun = value; }
        public int EnemiesAlive => activeEnemies.Count;
        public int MaxActiveEnemies => waveConfig != null && waveConfig.maxActiveEnemies > 0 ? waveConfig.maxActiveEnemies : 300;
        public int AvailableEnemySlots => Mathf.Max(0, MaxActiveEnemies - activeEnemies.Count);
        public bool CanSpawnMoreEnemies => activeEnemies.Count < MaxActiveEnemies;
        public int PendingWaveEnemies { get; private set; }
        public int CurrentWaveSpawnedCount => currentWaveSpawnedCount;
        public int CurrentWaveOverlapThreshold => waveConfig != null
            ? waveConfig.GetOverlapAliveThreshold(currentWave, currentWaveSpawnedCount, isFtueRun, currentWaveIsBoss)
            : 0;
        public IReadOnlyCollection<EnemyBase> ActiveEnemies => activeEnemies;
        public IReadOnlyList<FrostSlowZone> ActiveFrostZones => activeFrostZones;
        public WaveConfig Config => waveConfig;
        public DensityCurveConfig DensityConfig => densityConfig;
        public SpawnDirector Director => spawnDirector ??= new SpawnDirector(this, densityConfig);
        public bool IsCurrentWaveBoss => currentWaveIsBoss;
        public bool HasWavePhaseStarted => wavePhaseStarted;
        public bool IsHeroDead => heroHealth != null && heroHealth.IsDead;
        public bool HasHeroTarget => heroTarget != null;
        public Vector3 HeroPosition => heroTarget != null ? heroTarget.position : Vector3.zero;
        public int TotalEnemiesSpawned => totalEnemiesSpawned;
        public int ActiveSummonedCount => activeSummonedCount;
        public EnemyRuntimeModifiers RuntimeModifiers => ResolveEnemyModifiers();
        private bool tookDamageInCurrentWave = false;
        private int consecutiveNoDamageWaves = 0;
        private Coroutine leashCoroutine;
        private RunLaunchContext launchContext;
        private AttractModeConfig attractConfig;
        public bool IsAttractMode => launchContext != null && launchContext.IsAttract;

        public void SetDensityCurveConfig(DensityCurveConfig cfg)
        {
            densityConfig = cfg;
        }

        public static bool IsBossWave(int wave, int bossInterval)
        {
            return bossInterval > 0 && wave > 0 && wave % bossInterval == 0;
        }

        public static bool IsMiniBossWave(int wave, int miniBossInterval, int bossInterval)
        {
            if (miniBossInterval <= 0 || wave <= 0) return false;
            if (IsBossWave(wave, bossInterval)) return false;
            return wave % miniBossInterval == 0;
        }

        public static int GetBossIndexForWave(int wave, int bossInterval, int bossCount)
        {
            if (bossInterval <= 0 || bossCount <= 0 || wave <= 0) return 0;
            int bossEncounterIndex = Mathf.Max(0, (wave / bossInterval) - 1);
            return bossEncounterIndex % bossCount;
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
            ProjectB.Elements.ElementalSystem elemental = null)
        {
            this.heroHealth = heroHealth;
            this.groundFx = groundFx;
            this.elemental = elemental;
            this.hitFeel = hitFeel;
            this.hitFeelOptions = hitFeelOptions;
            if (heroHealth != null)
            {
                heroTarget = heroHealth.transform;
                heroTarget.TryGetComponent(out heroBody);
            }
            this.achievementManager = achievementManager;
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
            if (waveConfig == null || waveConfig.enemySchedule == null || waveConfig.enemySchedule.Count == 0 || heroTarget == null)
            {
                Debug.LogError("WaveManager missing WaveConfig, enemySchedule, or heroTarget!");
                return;
            }

            if (IsAttractMode)
            {
                isFtueRun = false;
                currentWave = attractConfig != null ? Mathf.Max(1, attractConfig.attractWave) : 8;
            }
            else if (saveManager != null)
            {
                isFtueRun = saveManager.IsFirstRun;
            }

            if (densityConfig == null)
            {
                densityConfig = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            }

            EnsurePoolsInitialized();

            eventBus?.Subscribe<GameOverEvent>(OnGameOver);
            if (heroHealth != null)
            {
                heroHealth.OnDamageTaken += HandleHeroDamageTaken;
            }
            leashCoroutine = StartCoroutine(LeashCheckCoroutine());

            wavePhaseStarted = false;
            waveStartDelayRemaining = IsAttractMode
                ? 0.05f
                : (waveConfig.waveDelay > 10f
                    ? waveConfig.waveDelay
                    : (densityConfig != null ? Mathf.Max(0f, densityConfig.initialStartDelay) : Mathf.Max(0f, waveConfig.waveDelay)));
        }

        internal HashSet<EnemyBase>.Enumerator GetActiveEnemyEnumerator() => activeEnemies.GetEnumerator();

        internal void UseScopedEnemyTick() => hasScopedEnemyTick = true;
        internal void UseScopedSpawnDirector() => hasScopedSpawnDirector = true;
        internal void SetSpawnDirector(SpawnDirector director) => spawnDirector = director;

        private void Update()
        {
            // Standalone managers (including tests) can run without a game lifetime scope.
            if (!hasScopedSpawnDirector && Application.isPlaying && waveConfig != null && heroTarget != null && !IsHeroDead)
            {
                Director.TickWithDeltaTime(Time.deltaTime);
            }

            if (hasScopedEnemyTick || activeEnemies.Count == 0) return;
            fallbackEnemyTick ??= new EnemyTickSystem(this);
            fallbackEnemyTick.Tick();
        }

        internal void TickSeparation(float deltaTime)
        {
            if (deltaTime <= 0f || activeEnemies.Count < 2) return;

            separationFrameCounter++;
            if ((separationFrameCounter & 1) != 0) return;

            RunSeparationStep();
        }

        public int RunSeparationStep()
        {
            if (activeEnemies.Count < 2) return 0;

            float maxCoord = 0f;
            if (arenaGenerator != null)
            {
                float halfArena = arenaGenerator.ArenaSize * 0.5f;
                float padding = waveConfig != null ? waveConfig.arenaPadding : 3f;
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

            return separationSystem.Step(activeEnemies, obstacleMask, maxCoord, obstacleGrid: arenaGenerator != null ? arenaGenerator.ObstacleGrid : null);
        }

        public void EnsurePoolsInitialized()
        {
            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            if (cachedSummonMinionCallback == null) cachedSummonMinionCallback = SpawnSummonedMinion;
            if (cachedSafePositionProvider == null) cachedSafePositionProvider = FindBossLandingNear;
            if (cachedSpawnCoinCallback == null) cachedSpawnCoinCallback = SpawnLootCoin;
            if (cachedSpawnVacuumCallback == null) cachedSpawnVacuumCallback = SpawnLootVacuum;
            if (cachedSplitChildCallback == null) cachedSplitChildCallback = SpawnSplitChild;
            if (cachedFrostZoneCallback == null) cachedFrostZoneCallback = SpawnFrostSlowZone;
            if (cachedFrostZoneReleasedCallback == null) cachedFrostZoneReleasedCallback = HandleFrostZoneReleased;
            if (cachedHeroSlowZoneCallback == null) cachedHeroSlowZoneCallback = SpawnBossRubbleZone;

            if (!obstacleMaskInitialized)
            {
                int obstacleLayer = LayerMask.NameToLayer("Obstacles");
                obstacleMask = obstacleLayer >= 0 ? 1 << obstacleLayer : 0;
                obstacleMaskInitialized = true;
            }

            if (enemyContainer == null)
            {
                enemyContainer = new GameObject("EnemyContainer").transform;
            }
            enemyPools ??= new Dictionary<EnemyData, IObjectPool<EnemyBase>>();
            bossPools ??= new Dictionary<BossData, IObjectPool<EnemyBase>>();

            if (waveConfig?.enemySchedule != null)
            {
                for (int i = 0; i < waveConfig.enemySchedule.Count; i++)
                {
                    var entry = waveConfig.enemySchedule[i];
                    if (entry != null && entry.enemy != null)
                    {
                        EnsureEnemyPool(entry.enemy);
                        if (entry.enemy is SplitterEnemyData splitter && splitter.splitChildData != null)
                        {
                            EnsureEnemyPool(splitter.splitChildData);
                        }
                    }
                }
            }

            if (waveConfig?.bosses != null)
            {
                for (int i = 0; i < waveConfig.bosses.Count; i++)
                {
                    var bossData = waveConfig.bosses[i];
                    if (bossData == null) continue;
                    EnsureBossPool(bossData);
                    if (bossData.minionData != null)
                    {
                        EnsureEnemyPool(bossData.minionData);
                    }
                }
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

        private void EnsureEnemyPool(EnemyData enemyData)
        {
            if (enemyData == null) return;
            enemyPools ??= new Dictionary<EnemyData, IObjectPool<EnemyBase>>();
            if (enemyPools.ContainsKey(enemyData)) return;

            var pool = new ObjectPool<EnemyBase>(
                createFunc: () => CreateEnemyInstance(enemyData),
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
                defaultCapacity: 30,
                maxSize: 300
            );
            enemyPools.Add(enemyData, pool);
        }

        private void EnsureBossPool(BossData bossData)
        {
            if (bossData == null) return;
            bossPools ??= new Dictionary<BossData, IObjectPool<EnemyBase>>();
            if (bossPools.ContainsKey(bossData)) return;

            var pool = new ObjectPool<EnemyBase>(
                createFunc: () => CreateEnemyInstance(bossData),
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
                defaultCapacity: 1,
                maxSize: 4
            );
            bossPools.Add(bossData, pool);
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
            enemy.SetGroundFx(groundFx);
            enemy.SetElementalSystem(elemental);
            enemy.SetHitFeel(hitFeel, hitFeelOptions);
            enemy.CacheVisuals();
            return enemy;
        }

        private void OnDestroy()
        {
            if (eventBus != null)
            {
                eventBus.Unsubscribe<GameOverEvent>(OnGameOver);
            }
            if (heroHealth != null)
            {
                heroHealth.OnDamageTaken -= HandleHeroDamageTaken;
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

        private void HandleHeroDamageTaken(int amount)
        {
            if (amount <= 0) return;
            tookDamageInCurrentWave = true;
            consecutiveNoDamageWaves = 0;
        }

        private void CopyActiveEnemiesToBuffer()
        {
            enemyIterationBuffer.Clear();
            foreach (var enemy in activeEnemies)
            {
                enemyIterationBuffer.Add(enemy);
            }
        }

        private void OnGameOver(GameOverEvent evt)
        {
            StopAllCoroutines();
            PendingWaveEnemies = 0;
            currentWaveSpawnedCount = 0;
            currentWaveIsBoss = false;
            wavePhaseStarted = false;
            bossSpawnedForCurrentWave = false;
            miniBossSpawnedForCurrentWave = false;
            activeBossEnemy = null;
            activeSummonedCount = 0;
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

        /// <summary>
        /// Advances the wave phase timer (or waits for initial waveDelay on game start).
        /// Called once per gameplay tick by <see cref="SpawnDirector"/> (or standalone fallback in Update).
        /// </summary>
        public void TickWavePhase(float dt)
        {
            if (IsWaveFrozen || waveConfig == null || IsHeroDead || !HasHeroTarget || dt <= 0f)
            {
                return;
            }

            if (!wavePhaseStarted)
            {
                waveStartDelayRemaining -= dt;
                if (waveStartDelayRemaining <= 0f)
                {
                    waveStartDelayRemaining = 0f;
                    BeginCurrentWavePhase();
                }
                return;
            }

            if (currentWaveIsBoss)
            {
                if (!bossSpawnedForCurrentWave)
                {
                    TrySpawnCurrentWaveBoss();
                }
                else if (activeBossEnemy == null || activeBossEnemy.IsDead || !activeBossEnemy.gameObject.activeInHierarchy)
                {
                    AdvanceWave();
                }
                return;
            }

            if (IsAttractMode)
            {
                wavePhaseElapsed += dt;
                return;
            }

            if (miniBossSpawnedForCurrentWave == false
                && IsMiniBossWaveForWave(currentWave)
                && CanSpawnMoreEnemies)
            {
                SpawnMiniBoss();
                miniBossSpawnedForCurrentWave = true;
            }

            wavePhaseElapsed += dt;
            float targetDuration = GetCurrentWavePhaseDuration();
            if (wavePhaseElapsed >= targetDuration)
            {
                AdvanceWave();
            }
        }

        public void BeginCurrentWavePhase()
        {
            if (waveConfig == null) return;

            wavePhaseStarted = true;
            waveStartDelayRemaining = 0f;
            wavePhaseElapsed = 0f;
            currentWaveSpawnedCount = 0;
            PendingWaveEnemies = 0;
            bossSpawnedForCurrentWave = false;
            miniBossSpawnedForCurrentWave = false;
            activeBossEnemy = null;

            if (IsAttractMode)
            {
                currentWaveIsBoss = false;
                return;
            }

            int waveNumber = currentWave;
            bool isFtueWave = waveConfig.IsFtueProtectedWave(waveNumber, isFtueRun);
            bool hasBossesConfigured = waveConfig.bosses != null && waveConfig.bosses.Count > 0;
            currentWaveIsBoss = !isFtueWave && hasBossesConfigured && IsBossWave(waveNumber, waveConfig.bossInterval);

            if (currentWaveIsBoss)
            {
                TrySpawnCurrentWaveBoss();
                return;
            }

            if (!isFtueWave && IsMiniBossWave(waveNumber, waveConfig.miniBossInterval, waveConfig.bossInterval))
            {
                if (CanSpawnMoreEnemies)
                {
                    SpawnMiniBoss();
                    miniBossSpawnedForCurrentWave = true;
                }
            }
        }

        private bool IsMiniBossWaveForWave(int waveNumber)
        {
            if (waveConfig == null) return false;
            bool isFtueWave = waveConfig.IsFtueProtectedWave(waveNumber, isFtueRun);
            return !isFtueWave && IsMiniBossWave(waveNumber, waveConfig.miniBossInterval, waveConfig.bossInterval);
        }

        private void TrySpawnCurrentWaveBoss()
        {
            if (waveConfig == null || waveConfig.bosses == null || waveConfig.bosses.Count == 0)
            {
                return;
            }

            if (!CanSpawnMoreEnemies && !TryFreeOneSlotForBoss())
            {
                return;
            }

            int bossIndex = GetBossIndexForWave(currentWave, waveConfig.bossInterval, waveConfig.bosses.Count);
            BossData bossData = waveConfig.bosses[bossIndex];
            DevLog.Log($"[WaveManager] Boss Wave {currentWave}! Spawning {bossData.bossDisplayName}.");

            activeBossEnemy = SpawnBoss(bossData);
            if (activeBossEnemy != null)
            {
                bossSpawnedForCurrentWave = true;
                currentWaveSpawnedCount++;
            }
        }

        private bool TryFreeOneSlotForBoss()
        {
            EnemyBase farthest = null;
            float maxDistSq = -1f;
            Vector3 heroPos = HeroPosition;
            foreach (var e in activeEnemies)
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

        private float GetCurrentWavePhaseDuration()
        {
            bool isFtueWave = waveConfig != null && waveConfig.IsFtueProtectedWave(currentWave, isFtueRun);
            if (densityConfig != null)
            {
                return densityConfig.EvaluateWavePhaseDuration(currentWave, isFtueWave);
            }

            if (waveConfig != null && waveConfig.maxWaveDuration > 0f)
            {
                return waveConfig.maxWaveDuration;
            }

            return 18f;
        }

        private IEnumerator LeashCheckCoroutine()
        {
            float interval = waveConfig != null && waveConfig.leashCheckInterval > 0.1f 
                ? waveConfig.leashCheckInterval 
                : 2f;
            var wait = new WaitForSeconds(interval);

            while (true)
            {
                yield return wait;

                if (heroTarget == null || (heroHealth != null && heroHealth.IsDead)) continue;
                if (activeEnemies.Count == 0) continue;

                float configLeash = waveConfig != null ? waveConfig.leashDistance : 35f;
                float minSafeLeash = cameraController != null
                    ? cameraController.CachedLeashSpawnRadiusMax + (cameraConfig != null ? cameraConfig.leashMargin : cameraController.Config.leashMargin)
                    : 0f;
                float leashDist = Mathf.Max(configLeash, minSafeLeash);
                float leashDistSq = leashDist * leashDist;
                Vector3 heroPos = heroTarget.position;

                // Анти-кайт: враги за экраном ПОЗАДИ бегущего героя переносятся вперёд по ходу движения.
                bool relocateTrailing = waveConfig != null && waveConfig.relocateTrailingEnemies
                                        && TryGetHeroMoveDirection(out _);
                Vector3 heroDir = Vector3.zero;
                if (relocateTrailing) TryGetHeroMoveDirection(out heroDir);
                float trailingDist = (cameraController != null ? cameraController.CachedLeashSpawnRadiusMax : GetMaxOffscreenSpawnRadius()) +
                    (waveConfig != null ? waveConfig.trailingRelocateMargin : 3f);
                float trailingDistSq = trailingDist * trailingDist;
                float behindDot = waveConfig != null ? waveConfig.trailingBehindDot : -0.2f;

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
                        enemy.Teleport(GetWaveSpawnPosition());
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
            float padding = waveConfig != null ? waveConfig.arenaPadding : 3f;
            float maxCoord = Mathf.Max(5f, halfArena - padding);

            pos.y = 0f;
            pos.x = Mathf.Clamp(pos.x, -maxCoord, maxCoord);
            pos.z = Mathf.Clamp(pos.z, -maxCoord, maxCoord);
            return pos;
        }

        public bool IsPositionBlocked(Vector3 candidate)
        {
            ObstacleGrid grid = arenaGenerator != null ? arenaGenerator.ObstacleGrid : null;
            if (grid != null)
            {
                return grid.IsBlocked(candidate);
            }
            return obstacleMask != 0 && Physics.CheckSphere(candidate + Vector3.up * 0.5f, 0.6f, obstacleMask);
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
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(minRad, maxRad);
                Vector3 candidate = ClampToArena(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);

                if (!IsPositionBlocked(candidate))
                {
                    return candidate;
                }
            }

            float fallbackAngle = Random.Range(0f, Mathf.PI * 2f);
            float safeMinRad = Mathf.Max(0f, minRad);
            Vector3 ringOffset = new Vector3(Mathf.Cos(fallbackAngle), 0f, Mathf.Sin(fallbackAngle)) * safeMinRad;
            return ClampToArena(center + ringOffset);
        }

        internal Vector3? FindBossLandingNear(Vector3 center, float minRadius, float maxRadius, float bodyRadius)
        {
            center.y = 0f;
            float minDistanceSq = minRadius * minRadius;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float distance = attempt == 0 && minRadius == 0f ? 0f : Random.Range(minRadius, maxRadius);
                var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                Vector3 candidate = ClampToArena(center + offset);
                if ((candidate - center).sqrMagnitude + 0.0001f >= minDistanceSq &&
                    !IsBossLandingBlocked(candidate, bodyRadius, obstacleMask)) return candidate;
            }
            return null;
        }

        internal static bool IsBossLandingBlocked(Vector3 position, float bodyRadius, int mask) =>
            mask != 0 && Physics.CheckSphere(position + Vector3.up * 0.5f, bodyRadius, mask, QueryTriggerInteraction.Ignore);

        public float GetOffscreenSpawnDistance(Vector3 dirXZ, float extraMargin = 0f)
        {
            if (cameraController != null)
            {
                return cameraController.GetOffscreenSpawnDistance(dirXZ, extraMargin);
            }
            float baseMin = waveConfig != null ? waveConfig.spawnRadiusMin : 10f;
            return baseMin + Mathf.Max(0f, extraMargin);
        }

        public float GetMaxOffscreenSpawnRadius()
        {
            if (cameraController != null)
            {
                return cameraController.CachedSpawnRadiusMax;
            }
            return waveConfig != null ? waveConfig.spawnRadiusMax : 15f;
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
                    : Mathf.Max(1f, (waveConfig != null ? waveConfig.spawnRadiusMax - waveConfig.spawnRadiusMin : 5f)));
            float maxRad = minRad + Mathf.Max(0f, bandWidth);

            for (int attempt = 0; attempt < 10; attempt++)
            {
                float jitter = attempt == 0 ? 0f : Random.Range(-0.15f, 0.15f);
                float angle = baseAngle + jitter;
                Vector3 attemptDir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float attemptMin = attempt == 0 ? minRad : GetOffscreenSpawnDistance(attemptDir, extraMargin);
                float attemptMax = attemptMin + Mathf.Max(0f, bandWidth);
                float radius = Random.Range(attemptMin, attemptMax);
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
            float minSpeed = waveConfig != null ? waveConfig.forwardSpawnMinHeroSpeed : 1.5f;
            float sq = v.sqrMagnitude;
            if (sq < minSpeed * minSpeed || sq < 1e-4f) return false;
            dir = v / Mathf.Sqrt(sq);
            return true;
        }

        /// <summary>Точка спавна для врагов волны: с шансом forwardSpawnChance — в конусе по ходу движения героя.</summary>
        public Vector3 GetWaveSpawnPosition(float extraMargin = 0f)
        {
            float chance = waveConfig != null ? waveConfig.forwardSpawnChance : 0f;
            if (chance > 0f && Random.value < chance && TryGetHeroMoveDirection(out Vector3 heroDir))
            {
                return GetForwardSpawnPosition(heroDir, extraMargin);
            }
            return GetValidSpawnPosition(extraMargin);
        }

        /// <summary>Внеэкранная точка в конусе ±forwardSpawnConeHalfAngle вокруг направления героя.</summary>
        public Vector3 GetForwardSpawnPosition(Vector3 heroDir, float extraMargin = 0f)
        {
            Vector3 center = heroTarget != null ? heroTarget.position : Vector3.zero;
            float halfAngle = (waveConfig != null ? waveConfig.forwardSpawnConeHalfAngle : 60f) * Mathf.Deg2Rad;
            float baseAngle = Mathf.Atan2(heroDir.z, heroDir.x);
            float angle = baseAngle + Random.Range(-halfAngle, halfAngle);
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
                    float angle = Random.Range(0f, Mathf.PI * 2f);
                    Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    float minRad = cameraController.GetOffscreenSpawnDistance(dir, extraMargin);
                    float radius = Random.Range(minRad, minRad + bandWidth);
                    Vector3 candidate = ClampToArena(center + dir * radius);

                    if (!IsPositionBlocked(candidate))
                    {
                        return candidate;
                    }
                }

                float fallbackAngle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 fallbackDir = new Vector3(Mathf.Cos(fallbackAngle), 0f, Mathf.Sin(fallbackAngle));
                float safeMinRad = cameraController.GetOffscreenSpawnDistance(fallbackDir, extraMargin);
                return ClampToArena(center + fallbackDir * safeMinRad);
            }

            float legacyMin = (waveConfig != null ? waveConfig.spawnRadiusMin : 10f) + Mathf.Max(0f, extraMargin);
            float legacyMax = (waveConfig != null ? waveConfig.spawnRadiusMax : 15f) + Mathf.Max(0f, extraMargin);
            return GetValidPositionNear(center, legacyMin, legacyMax);
        }

        public static EnemyWaveEntry SelectEntryForWaveSpawn(
            WaveConfig config,
            int wave,
            int remainingInWave,
            EnemyWaveEntry introEntry,
            ref int introRemaining,
            float introChoiceRoll,
            float weightedRoll,
            out int packCount)
        {
            if (config == null || remainingInWave <= 0)
            {
                packCount = 1;
                return null;
            }

            if (introEntry != null && introRemaining > 0)
            {
                float introProb = introRemaining >= remainingInWave
                    ? 1f
                    : (float)introRemaining / Mathf.Max(1, remainingInWave);

                if (introChoiceRoll < introProb)
                {
                    int effectiveIntroPack = config.GetEffectivePackSize(introEntry, wave);
                    packCount = Mathf.Clamp(effectiveIntroPack, 1, Mathf.Min(remainingInWave, introRemaining));
                    introRemaining -= packCount;
                    return introEntry;
                }
            }

            EnemyWaveEntry selected = introEntry != null
                ? config.SelectEnemyEntryForWave(wave, weightedRoll, excludeEntry: introEntry)
                : config.SelectEnemyEntryForWave(wave, weightedRoll);

            if (selected == null || selected.enemy == null)
            {
                packCount = 1;
                return null;
            }

            int maxRegularPack = introRemaining > 0
                ? Mathf.Max(1, remainingInWave - introRemaining)
                : Mathf.Max(1, remainingInWave);
            int effectiveSelectedPack = config.GetEffectivePackSize(selected, wave);
            packCount = Mathf.Clamp(effectiveSelectedPack, 1, maxRegularPack);

            if (ReferenceEquals(selected, introEntry) && introRemaining > 0)
            {
                introRemaining = Mathf.Max(0, introRemaining - packCount);
            }

            return selected;
        }

        private void GetWaveDifficultyMultipliers(out float hpMult, out float dmgMult, bool applyMutatorHp = true)
        {
            GetWaveDifficultyMultipliersForWave(currentWave, out hpMult, out dmgMult, applyMutatorHp);
        }

        private void GetWaveDifficultyMultipliersForWave(int wave, out float hpMult, out float dmgMult, bool applyMutatorHp = true)
        {
            int targetWave = Mathf.Max(1, wave);
            if (waveConfig != null)
            {
                hpMult = waveConfig.GetHpDifficultyMultiplier(targetWave, isFtueRun);
                dmgMult = waveConfig.GetDamageDifficultyMultiplier(targetWave, isFtueRun);
            }
            else
            {
                float fallback = 1f + (targetWave - 1) * 0.1f;
                hpMult = fallback;
                dmgMult = fallback;
            }

            if (applyMutatorHp)
            {
                hpMult = Mathf.Max(0.1f, hpMult * ResolveEnemyModifiers().MutatorEnemyHpMultiplier);
            }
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
            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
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

            bool elitesAllowed = waveConfig != null && !waveConfig.IsFtueProtectedWave(currentWave, isFtueRun);
            if (allowElite && elitesAllowed && currentWave >= waveConfig.minWaveForElites)
            {
                float eliteMult = ResolveEnemyModifiers().MutatorEliteChanceMultiplier;
                float chance = Mathf.Clamp01(waveConfig.GetEliteChanceForWave(currentWave) * eliteMult);
                if (Random.value < chance)
                {
                    enemy.MakeElite(PickEliteArchetype(Random.value), waveConfig);
                }
            }

            currentWaveSpawnedCount++;
            return enemy;
        }

        public EnemyBase SpawnEnemyForWave(
            EnemyData selectedType,
            Vector3 spawnPos,
            int waveNumber,
            bool makeElite = false,
            EliteArchetype eliteArchetype = EliteArchetype.Berserker)
        {
            if (selectedType == null) return null;
            EnsurePoolsInitialized();
            GetWaveDifficultyMultipliersForWave(waveNumber, out float hpMultiplier, out float damageMultiplier);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, spawnPos, hpMultiplier, damageMultiplier);
            if (makeElite && enemy != null)
            {
                enemy.MakeElite(eliteArchetype, waveConfig);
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
            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            hpMultiplier *= Mathf.Max(0.05f, hpScaleOverride);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, spawnPos, hpMultiplier, damageMultiplier);
            if (makeElite && enemy != null)
            {
                enemy.MakeElite(eliteArchetype, waveConfig);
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
            if (activeEnemies.Remove(enemy) && enemy.IsSummoned)
            {
                activeSummonedCount = Mathf.Max(0, activeSummonedCount - 1);
            }
            if (ReferenceEquals(enemy, activeBossEnemy))
            {
                activeBossEnemy = null;
            }
            enemy.Despawn();
            CheckWaveEnd();
        }

        private EnemyBase SpawnEnemyInstance(EnemyData selectedType, Vector3 spawnPos, float hpMultiplier, float damageMultiplier)
        {
            if (!CanSpawnMoreEnemies) return null;
            if (cachedEnemyDiedHandler == null) cachedEnemyDiedHandler = HandleEnemyDied;
            EnsureEnemyPool(selectedType);
            IObjectPool<EnemyBase> pool = enemyPools[selectedType];

            EnemyBase enemy = pool.Get();
            enemy.transform.position = ClampToArena(spawnPos);

            ConfigureSpecializedEnemy(enemy);
            enemy.SetRuntimeModifiers(ResolveEnemyModifiers());

            enemy.Initialize(selectedType, heroTarget, pool, eventBus, hpMultiplier, damageMultiplier);
            enemy.OnDied += cachedEnemyDiedHandler;
            activeEnemies.Add(enemy);
            totalEnemiesSpawned++;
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
                float padding = waveConfig != null ? waveConfig.arenaPadding : 3f;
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
            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            hpMultiplier *= Mathf.Max(0.1f, hpScale);
            damageMultiplier *= Mathf.Max(0.1f, dmgScale);

            SpawnEnemyInstance(childData, position, hpMultiplier, damageMultiplier);
        }

        private void EnsureFrostZonePoolInitialized()
        {
            if (frostZonePool != null) return;
            if (frostZoneContainer == null)
            {
                frostZoneContainer = new GameObject("FrostZoneContainer").transform;
            }

            frostZonePool = new ObjectPool<FrostSlowZone>(
                createFunc: () =>
                {
                    var go = new GameObject("FrostSlowZone");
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
                defaultCapacity: 8,
                maxSize: MAX_ACTIVE_FROST_ZONES);
        }

        private void SpawnFrostSlowZone(Vector3 position, FrostWispEnemyData wispData)
        {
            if (wispData == null || (heroHealth != null && heroHealth.IsDead)) return;

            EnsureFrostZonePoolInitialized();

            if (activeFrostZones.Count >= MAX_ACTIVE_FROST_ZONES && activeFrostZones[0] != null)
            {
                activeFrostZones[0].ForceExpire();
            }

            FrostSlowZone zone = frostZonePool.Get();
            ISlowable heroSlowable = heroTarget != null ? heroTarget.GetComponent<ISlowable>() : null;
            Vector3 clampedPos = ClampToArena(position);
            zone.Initialize(
                clampedPos,
                wispData.frostZoneRadius,
                wispData.frostZoneDuration,
                wispData.heroSlowFactor,
                wispData.slowRefreshDuration,
                wispData.zoneTickInterval,
                heroTarget,
                heroSlowable,
                frostZonePool,
                groundFx,
                GroundFxPalette.FrostDanger,
                cachedFrostZoneReleasedCallback);
            activeFrostZones.Add(zone);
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

        private void SpawnMiniBoss()
        {
            if (waveConfig == null || !CanSpawnMoreEnemies) return;

            EnemyData selectedType = waveConfig.SelectMiniBossEnemyForWave(currentWave, Random.value);
            if (selectedType == null) return;

            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, GetValidSpawnPosition(), hpMultiplier, damageMultiplier);
            if (enemy == null) return;

            enemy.MakeMiniBoss(
                waveConfig.miniBossHpMultiplier,
                waveConfig.miniBossDamageMultiplier,
                waveConfig.miniBossScale);
            enemy.SetShardRewardMultiplier(ResolveEnemyModifiers().MutatorMiniBossShardMultiplier);
        }

        public EnemyBase SpawnChallengeElite(Vector3 position, EliteArchetype? overrideArchetype = null)
        {
            if (waveConfig == null) return null;

            EnemyData selectedType = waveConfig.SelectMiniBossEnemyForWave(currentWave, Random.value);
            if (selectedType == null) return null;

            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            EnemyBase enemy = SpawnEnemyInstance(selectedType, position, hpMultiplier, damageMultiplier);
            if (enemy != null)
            {
                EliteArchetype archetype = overrideArchetype ?? PickEliteArchetype(Random.value);
                enemy.MakeElite(archetype, waveConfig);
            }
            return enemy;
        }

        private EnemyBase SpawnBoss(BossData bossData)
        {
            if (bossData == null || !CanSpawnMoreEnemies) return null;
            return SpawnBossAt(bossData, GetValidSpawnPosition());
        }

        private EnemyBase SpawnBossAt(BossData bossData, Vector3 position)
        {
            if (bossData == null || !CanSpawnMoreEnemies) return null;
            EnsurePoolsInitialized();
            EnsureBossPool(bossData);

            IObjectPool<EnemyBase> pool = bossPools[bossData];
            EnemyBase enemy = pool.Get();
            enemy.transform.position = ClampToArena(position);

            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier, applyMutatorHp: false);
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
            activeEnemies.Add(enemy);
            totalEnemiesSpawned++;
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
            if (activeSummonedCount >= summonCap) return;

            EnemyData dataToSpawn = minionData != null
                ? minionData
                : waveConfig?.SelectEnemyEntryForWave(currentWave, 0f)?.enemy;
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
                    float a = Random.Range(0f, Mathf.PI * 2f);
                    dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                }
                resolvedPos = GetValidOffscreenPositionAlongDirection(heroPos, dir, extraMargin: 0f, bandWidthOverride: 2.0f);
            }
            minion.transform.position = resolvedPos;

            ConfigureSpecializedEnemy(minion);
            minion.SetRuntimeModifiers(ResolveEnemyModifiers());

            GetWaveDifficultyMultipliers(out float hpMultiplier, out float damageMultiplier);
            minion.Initialize(dataToSpawn, heroTarget, pool, eventBus, hpMultiplier, damageMultiplier);
            minion.MarkSummoned();

            minion.OnDied += cachedEnemyDiedHandler;
            activeEnemies.Add(minion);
            activeSummonedCount++;
            totalEnemiesSpawned++;
        }

        private void HandleEnemyDied(EnemyBase enemy)
        {
            if (cachedEnemyDiedHandler != null)
            {
                enemy.OnDied -= cachedEnemyDiedHandler;
            }
            if (activeEnemies.Remove(enemy) && enemy.IsSummoned)
            {
                activeSummonedCount = Mathf.Max(0, activeSummonedCount - 1);
            }
            if (ReferenceEquals(enemy, activeBossEnemy))
            {
                activeBossEnemy = null;
            }
            CheckWaveEnd();
        }

        private void CheckWaveEnd()
        {
            if (heroHealth != null && heroHealth.IsDead) return;

            enemyIterationBuffer.Clear();
            foreach (var enemy in activeEnemies)
            {
                if (enemy == null || !enemy.gameObject.activeInHierarchy || enemy.IsDead)
                {
                    enemyIterationBuffer.Add(enemy);
                }
            }
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                EnemyBase dead = enemyIterationBuffer[i];
                if (activeEnemies.Remove(dead) && dead != null && dead.IsSummoned)
                {
                    activeSummonedCount = Mathf.Max(0, activeSummonedCount - 1);
                }
                if (ReferenceEquals(dead, activeBossEnemy))
                {
                    activeBossEnemy = null;
                }
            }
            enemyIterationBuffer.Clear();

            // Non-boss waves advance purely on timer phase in TickWavePhase; boss waves end on boss death.
            if (!IsWaveFrozen && wavePhaseStarted && currentWaveIsBoss && bossSpawnedForCurrentWave
                && (activeBossEnemy == null || activeBossEnemy.IsDead || !activeBossEnemy.gameObject.activeInHierarchy))
            {
                AdvanceWave();
            }
        }

        private void AdvanceWave()
        {
            if (IsWaveFrozen) return;
            StopWaveCoroutines();
            currentWaveSpawnedCount = 0;
            currentWaveIsBoss = false;

            int completedWave = currentWave;
            if (!tookDamageInCurrentWave)
            {
                consecutiveNoDamageWaves++;
                if (!IsAttractMode) achievementManager?.OnNoDamageWaves(consecutiveNoDamageWaves);
            }
            tookDamageInCurrentWave = false;

            currentWave++;
            DevLog.Log($"[WaveManager] Wave {completedWave} completed!");
            // ReachWave-ачивки (с ограничениями забега) обрабатывает AchievementRunTracker по WaveCompletedEvent;
            // без шины событий (изолированные тесты) — прямой вызов без контекста.
            if (eventBus == null && !IsAttractMode) achievementManager?.OnWaveReached(currentWave);
            eventBus?.Publish(new WaveCompletedEvent(completedWave, currentWave));
            BeginCurrentWavePhase();
        }

        private void StopWaveCoroutines()
        {
            PendingWaveEnemies = 0;
        }

        public void JumpToWave(int targetWave)
        {
            if (!Application.isPlaying) return;
            StopWaveCoroutines();
            currentWaveSpawnedCount = 0;
            currentWaveIsBoss = false;
            bossSpawnedForCurrentWave = false;
            miniBossSpawnedForCurrentWave = false;
            activeBossEnemy = null;
            activeSummonedCount = 0;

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
            activeEnemies.Clear();
            enemyIterationBuffer.Clear();
            ClearActiveFrostZones();

            int prev = currentWave;
            currentWave = Mathf.Max(1, targetWave);
            eventBus?.Publish(new WaveCompletedEvent(prev, currentWave));
            spawnDirector?.OnJumpToWave(currentWave);
            if (!IsWaveFrozen)
            {
                BeginCurrentWavePhase();
            }
        }

        // ---- Debug / test mode (used by DebugCheatMenu) ----

        /// <summary>True while wave spawning and wave advancement are suspended for testing.</summary>
        public bool IsWaveFrozen { get; private set; }

        /// <summary>
        /// Freezes or unfreezes the wave flow. While frozen no wave mobs spawn and the wave never advances;
        /// enemies already on the map (and their summons) keep acting. Unfreezing restarts the current wave.
        /// </summary>
        public void SetWavesFrozen(bool frozen)
        {
            if (!Application.isPlaying || IsWaveFrozen == frozen) return;
            IsWaveFrozen = frozen;
            spawnDirector?.OnFreezeChanged(frozen);
            if (frozen)
            {
                StopWaveCoroutines();
                currentWaveSpawnedCount = 0;
                return;
            }

            currentWaveSpawnedCount = 0;
            currentWaveIsBoss = false;
            if (heroHealth == null || !heroHealth.IsDead)
            {
                BeginCurrentWavePhase();
            }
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
            activeEnemies.Clear();
            enemyIterationBuffer.Clear();
            ClearActiveFrostZones();
            CheckWaveEnd();
            return removed;
        }

        /// <summary>
        /// Spawns one enemy (or boss) near the hero with the current wave's HP/damage scaling.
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

            if (Mathf.Approximately(hpScale, 1f))
                return SpawnEnemyForWave(data, pos, currentWave, makeElite, PickEliteArchetype(Random.value));

            return SpawnEventEnemy(data, pos, makeElite, PickEliteArchetype(Random.value), hpScale);
        }

        /// <summary>
        /// Zero-GC surround sample (Sprint 19.0): how many of the 4 screen sectors around <paramref name="center"/>
        /// hold at least <paramref name="minPerSector"/> living enemies within <paramref name="radius"/>.
        /// </summary>
        public int CountOccupiedSurroundSectors(Vector3 center, float radius, int minPerSector, out int enemiesInRadius)
        {
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0;
            float radiusSqr = radius * radius;
            enemiesInRadius = 0;
            foreach (var enemy in activeEnemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                Vector3 p = enemy.transform.position;
                float dx = p.x - center.x;
                float dz = p.z - center.z;
                if (dx * dx + dz * dz > radiusSqr) continue;
                enemiesInRadius++;
                switch (HordeSurroundMath.GetSector(dx, dz))
                {
                    case 0: c0++; break;
                    case 1: c1++; break;
                    case 2: c2++; break;
                    default: c3++; break;
                }
            }
            return HordeSurroundMath.CountOccupied(c0, c1, c2, c3, minPerSector);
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

            enemyIterationBuffer.Clear();
            foreach (var enemy in activeEnemies)
            {
                if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy)
                {
                    enemyIterationBuffer.Add(enemy);
                }
            }
            for (int i = 0; i < enemyIterationBuffer.Count; i++)
            {
                activeEnemies.Remove(enemyIterationBuffer[i]);
            }
            enemyIterationBuffer.Clear();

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

            CheckWaveEnd();
        }

        [ContextMenu("Debug: Jump To Wave 5 (Mini-Boss)")]
        public void DebugJumpToWave5() => JumpToWave(5);

        [ContextMenu("Debug: Jump To Wave 25 (Golem Boss)")]
        public void DebugJumpToWave25() => JumpToWave(25);

        [ContextMenu("Debug: Jump To Wave 50 (Necromancer Boss)")]
        public void DebugJumpToWave50() => JumpToWave(50);

        [ContextMenu("Debug: Jump To Wave 75 (Frost Lich Boss)")]
        public void DebugJumpToWave75() => JumpToWave(75);

        [ContextMenu("Debug: Jump To Wave 100 (Demon Lord Boss)")]
        public void DebugJumpToWave100() => JumpToWave(100);
    }
}
