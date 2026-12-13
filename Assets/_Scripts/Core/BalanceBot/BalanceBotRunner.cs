#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Core.Telemetry;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Core.BalanceBot
{
    public struct BotRunJob
    {
        public string HeroId;
        public BalanceBotStrategyKind StrategyKind;
        public BalanceBotMetaProfile MetaProfile;
        public int RunIndex;
        public int Seed;
    }

    public sealed class BalanceBotRunner : MonoBehaviour
    {
        private static BalanceBotRunner activeInstance;

        private readonly List<BotRunJob> jobs = new List<BotRunJob>(64);
        private BalanceBotConfig config;
        private BalanceBotSaveIsolationScope saveIsolation;
        private SaveManager saveManager;
        private TalentTreeData cachedTalentTree;
        private HeroCatalog cachedHeroCatalog;

        private Coroutine batchCoroutine;
        private GameManager currentGameManager;
        private BalanceBotBrain currentBrain;
        private float activeTimeScale = 1f;
        private bool useFixedStep;
        private float fixedStepDelta = 1f / 60f;
        private bool originalRunInBackground;
        private bool hasCapturedRunInBackground;
        private bool originalKeepRunningInBackground;
        private bool hasCapturedKeepRunningInBackground;
        private int originalVSyncCount;
        private bool hasCapturedVSync;
        private double totalGameSeconds;
        private double totalRealSeconds;

        /// <summary>Средняя скорость симуляции за пакет: игровые секунды / реальные секунды.</summary>
        public float EffectiveSpeed => totalRealSeconds > 0.001 ? (float)(totalGameSeconds / totalRealSeconds) : 0f;

        public static BalanceBotRunner ActiveInstance => activeInstance;
        public static bool IsBatchRunning => activeInstance != null && activeInstance.IsRunning;

        public bool IsRunning { get; private set; }
        public int CompletedJobs { get; private set; }
        public int TotalJobs => jobs.Count;
        public string CurrentJobLabel { get; private set; } = string.Empty;
        public string LastOutputDirectory { get; private set; }
        public string LastSummaryPath { get; private set; }
        public string LastError { get; private set; }
        /// <summary>0-based index of the job being executed, −1 before the first run.</summary>
        public int CurrentJobIndex { get; private set; } = -1;
        /// <summary>True from scene load until the current run ends; the run's GameManager/brain are live.</summary>
        public bool IsRunLive { get; private set; }

        private string pendingEndRunReason;

        /// <summary>
        /// Ends the current run at the next frame (telemetry row with <paramref name="reason"/> as death cause),
        /// then the batch moves on to the next job. Used by Visual Benchmark to finish a staged pass.
        /// </summary>
        public void EndCurrentRun(string reason)
        {
            if (!IsRunning || !IsRunLive) return;
            pendingEndRunReason = string.IsNullOrEmpty(reason) ? "EndedByRequest" : reason;
        }

        public event Action OnBatchCompleted;

        public static BalanceBotRunner StartBatch(BalanceBotConfig runConfig, string customOutputDirectory = null)
        {
            if (activeInstance != null)
            {
                if (activeInstance.IsRunning)
                {
                    Debug.LogWarning("[BalanceBotRunner] Batch already running.");
                    return activeInstance;
                }
                Destroy(activeInstance.gameObject);
                activeInstance = null;
            }

            var go = new GameObject("BalanceBotRunner");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<BalanceBotRunner>();
            activeInstance = runner;
            runner.BeginBatch(runConfig, customOutputDirectory);
            return runner;
        }

        public static void StopActiveBatch()
        {
            if (activeInstance != null)
            {
                activeInstance.StopBatch();
            }
        }

        public void BeginBatch(BalanceBotConfig runConfig, string customOutputDirectory = null)
        {
            if (IsRunning) return;

            config = runConfig != null ? runConfig : BalanceBotConfig.CreateRuntimeDefault();
            useFixedStep = config.useFixedStepSimulation;
            fixedStepDelta = 1f / Mathf.Clamp(config.simulationFps, 30, 120);
            // В режиме фиксированного шага ускорение даёт не timeScale, а скорость кадров:
            // timeScale > 1 снова укрупнил бы шаг и исказил симуляцию.
            activeTimeScale = useFixedStep ? 1f : Mathf.Clamp(config.timeScale, 1f, 12f);
            totalGameSeconds = 0;
            totalRealSeconds = 0;
            LastError = null;
            LastSummaryPath = null;

            MapData map = config.map;
            if (map != null && map.runSchedule == null)
            {
                LastError = $"Map '{map.id}' has no run schedule.";
                Debug.LogError($"[BalanceBotRunner] {LastError}");
                OnBatchCompleted?.Invoke();
                return;
            }

            BuildJobQueue();
            if (jobs.Count == 0)
            {
                Debug.LogWarning("[BalanceBotRunner] No jobs to execute.");
                OnBatchCompleted?.Invoke();
                return;
            }

            IsRunning = true;
            CompletedJobs = 0;
            LastOutputDirectory = RunTelemetrySession.BeginBatchSession(customOutputDirectory);

            originalRunInBackground = Application.runInBackground;
            hasCapturedRunInBackground = true;
            Application.runInBackground = true;

            // A batch must not stop when the editor window loses focus: GameManager pauses a run on focus loss,
            // and nothing resumes a bot's run (a batch stalled at 8 runs of 14 this way).
            originalKeepRunningInBackground = GameManager.DebugKeepRunningInBackground;
            hasCapturedKeepRunningInBackground = true;
            GameManager.DebugKeepRunningInBackground = true;

            originalVSyncCount = QualitySettings.vSyncCount;
            hasCapturedVSync = true;
            if (useFixedStep)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }

            batchCoroutine = StartCoroutine(RunBatchCoroutine(map));
        }

        public void StopBatch()
        {
            if (!IsRunning) return;

            if (batchCoroutine != null)
            {
                StopCoroutine(batchCoroutine);
                batchCoroutine = null;
            }

            FinalizeCleanup();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(activeInstance, this))
            {
                activeInstance = null;
            }
            if (IsRunning)
            {
                FinalizeCleanup();
            }
        }

        private void Update()
        {
            if (!IsRunning) return;

            if (useFixedStep)
            {
                // Каждый кадр = ровно fixedStepDelta игровых секунд (× timeScale игры: пауза/hit-stop работают как обычно).
                if (!Mathf.Approximately(Time.captureDeltaTime, fixedStepDelta)) Time.captureDeltaTime = fixedStepDelta;
                if (Application.targetFrameRate != -1) Application.targetFrameRate = -1;
            }

            if (currentGameManager == null) return;

            if (currentGameManager.CurrentState == GameState.Playing)
            {
                if (activeTimeScale > 1.01f && Application.targetFrameRate != -1)
                {
                    Application.targetFrameRate = -1;
                }

            }
        }

        private void BuildJobQueue()
        {
            jobs.Clear();
            var heroIds = config.heroIds != null && config.heroIds.Count > 0
                ? config.heroIds
                : new List<string> { "knight" };
            var strategies = config.strategies != null && config.strategies.Count > 0
                ? config.strategies
                : new List<BalanceBotStrategyKind> { BalanceBotStrategyKind.GreedyDamage };

            List<BalanceBotMetaProfile> profiles = new List<BalanceBotMetaProfile>();
            if (config.metaProfiles != null)
            {
                for (int i = 0; i < config.metaProfiles.Count; i++)
                {
                    if (config.metaProfiles[i] != null) profiles.Add(config.metaProfiles[i]);
                }
            }
            if (profiles.Count == 0)
            {
                var fallbackProfile = ScriptableObject.CreateInstance<BalanceBotMetaProfile>();
                fallbackProfile.hideFlags = HideFlags.DontSave;
                fallbackProfile.profileId = "Fresh";
                fallbackProfile.tier = BalanceBotMetaTier.Fresh;
                profiles.Add(fallbackProfile);
            }

            int runs = Mathf.Max(1, config.runsPerCombination);
            for (int m = 0; m < profiles.Count; m++)
            {
                for (int s = 0; s < strategies.Count; s++)
                {
                    for (int h = 0; h < heroIds.Count; h++)
                    {
                        for (int r = 0; r < runs; r++)
                        {
                            jobs.Add(new BotRunJob
                            {
                                HeroId = heroIds[h],
                                StrategyKind = strategies[s],
                                MetaProfile = profiles[m],
                                RunIndex = r,
                                Seed = config.sameSeedForAllRuns ? config.baseSeed : config.baseSeed + r
                            });
                        }
                    }
                }
            }
        }

        private IEnumerator RunBatchCoroutine(MapData map)
        {
            yield return EnsureRootServicesInitialized();

            if (!RootServices.TryResolve(out saveManager) || saveManager == null)
            {
                LastError = "Could not resolve SaveManager from RootLifetimeScope.";
                Debug.LogError($"[BalanceBotRunner] {LastError}");
                FinalizeCleanup();
                yield break;
            }

            saveIsolation = new BalanceBotSaveIsolationScope(saveManager);
            if (RootServices.TryResolve<AudioManager>(out var audioManager))
            {
                audioManager.SetRequiresUserGestureForTesting(true);
            }
            cachedTalentTree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            cachedHeroCatalog = Resources.Load<HeroCatalog>(SelectedHeroService.CATALOG_RESOURCE_PATH);

            for (int i = 0; i < jobs.Count; i++)
            {
                BotRunJob job = jobs[i];
                CurrentJobLabel = $"{job.HeroId} | {job.StrategyKind} | {job.MetaProfile.ResolvedProfileId} (#{job.RunIndex + 1})";
                CurrentJobIndex = i;
                yield return ExecuteSingleRunCoroutine(job, i + 1, map);
                CompletedJobs = i + 1;
            }

            string simulationLabel = useFixedStep
                ? $"fixed step 1/{Mathf.RoundToInt(1f / fixedStepDelta)} s per frame, effective speed {EffectiveSpeed.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}x"
                : null;
            RootServices.TryResolve(out MapSelectionService maps);
            LastSummaryPath = BalanceBotReportGenerator.WriteSummaryReport(
                LastOutputDirectory,
                RunTelemetrySession.CompletedRuns,
                RunTelemetrySession.CardStats,
                activeTimeScale,
                simulationLabel,
                (map != null ? map : maps?.DefaultMap)?.id);

            DevLog.Log($"[BalanceBotRunner] Batch complete ({CompletedJobs}/{jobs.Count} runs, effective speed {EffectiveSpeed:F1}x). Summary: {LastSummaryPath}");
            FinalizeCleanup();
        }

        private IEnumerator EnsureRootServicesInitialized()
        {
            if (RootServices.TryResolve<SaveManager>(out _))
            {
                yield break;
            }

            if (FindAnyObjectByType<RootLifetimeScope>() == null)
            {
                AsyncOperation loadOp = SceneManager.LoadSceneAsync("MainMenu");
                while (loadOp != null && !loadOp.isDone)
                {
                    yield return null;
                }
                yield return null;
            }
        }

        private IEnumerator ExecuteSingleRunCoroutine(BotRunJob job, int sequenceNumber, MapData map)
        {
            SaveData profileData = job.MetaProfile.BuildSaveData(
                job.HeroId,
                cachedTalentTree,
                null,
                cachedHeroCatalog);
            profileData.autoPickCards = job.StrategyKind == BalanceBotStrategyKind.AutoPick;
            saveManager.ReplaceDataInMemory(profileData, saveToActiveStorage: true);

            // Re-evaluate TalentTreeManager & AbilitySlotService after replacing SaveData
            if (RootServices.TryResolve<SelectedHeroService>(out var heroSvc))
            {
                heroSvc.TrySelectHero(job.HeroId, saveImmediately: false);
            }

            UnityEngine.Random.InitState(job.Seed);
            ArenaGenerator.SetNextRunSeedOverride(job.Seed);

            string stratLabel = job.StrategyKind == BalanceBotStrategyKind.FixedBuild && config.fixedBuildPreset != null
                ? $"FixedBuild_{config.fixedBuildPreset.presetId}"
                : job.StrategyKind.ToString();

            RunTelemetrySession.ActiveRunIdOverride = $"{job.HeroId}_{stratLabel}_{job.MetaProfile.ResolvedProfileId}_s{job.Seed}_{sequenceNumber:D3}";
            RunTelemetrySession.ActiveStrategyLabel = stratLabel;
            RunTelemetrySession.ActiveMetaProfileLabel = job.MetaProfile.ResolvedProfileId;
            RunTelemetrySession.ActiveSeedOverride = job.Seed;

            // Started from Boot: its start scene is still loading asynchronously (21.17) and would land after the
            // bot's Gameplay and replace it. Let it land first; the menu below is then handled like the Play button.
            while (BootRouter.IsRouting) yield return null;

            // The main menu's live background is Gameplay in attract mode (21.4). Switch to a real run the way the
            // Play button does, or the bot's run would be built as an attract fight without level-up cards.
            var attractHost = FindAnyObjectByType<ProjectB.UI.MenuAttractHost>();
            if (attractHost != null) attractHost.PrepareForRunTransition();
            RootServices.TryResolve(out RunLaunchContext launch);
            if (map == null)
            {
                launch?.SetNormal();
            }
            else if (launch == null || !launch.TrySetDevelopmentMap(map))
            {
                LastError = $"Could not launch map '{map.id}'.";
                Debug.LogError($"[BalanceBotRunner] {LastError}");
                yield break;
            }

            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Gameplay");
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            // Wait one frame for VContainer Start() across scene objects
            yield return null;

            GameLifetimeScope gameScope = FindAnyObjectByType<GameLifetimeScope>();
            if (gameScope == null || gameScope.Container == null)
            {
                LastError = "GameLifetimeScope not found in Gameplay scene.";
                Debug.LogError($"[BalanceBotRunner] {LastError}");
                yield break;
            }

            var container = gameScope.Container;
            currentGameManager = container.Resolve(typeof(GameManager)) as GameManager;
            var heroHealth = container.Resolve(typeof(HeroHealth)) as HeroHealth;
            var heroCombat = container.Resolve(typeof(HeroCombat)) as HeroCombat;
            var heroAbilities = container.Resolve(typeof(HeroAbilities)) as HeroAbilities;
            var heroUltimate = container.Resolve(typeof(HeroUltimate)) as HeroUltimate;
            var runStatistics = container.Resolve(typeof(RunStatistics)) as RunStatistics;
            var runClock = container.Resolve(typeof(RunClock)) as RunClock;
            var enemySpawner = container.Resolve(typeof(EnemySpawner)) as EnemySpawner;
            var arenaGenerator = container.Resolve(typeof(ArenaGenerator)) as ArenaGenerator;
            var enemyProjectilePool = container.Resolve(typeof(EnemyProjectilePool)) as EnemyProjectilePool;
            var cardSelectionUI = container.Resolve(typeof(CardSelectionUI)) as CardSelectionUI;
            var moveInput = container.Resolve(typeof(MoveInputService)) as MoveInputService;
            var eventBus = container.Resolve(typeof(GameEventBus)) as GameEventBus;
            var runTelemetry = container.Resolve(typeof(RunTelemetry)) as RunTelemetry;
            runTelemetry?.MarkBatchJobRun();

            // Ensure FTUE is disabled even if EnemySpawner checked before profile replacement
            enemySpawner?.SetFtueRun(false);
            // 22.4h comparison runs: own puddles harmless for the whole run, as the DEV menu switch does by hand.
            if (config.ownSurfacesHarmless && enemySpawner != null && enemySpawner.Elemental != null)
            {
                enemySpawner.Elemental.OwnSurfacesHurtHero = false;
            }

            if (useFixedStep)
            {
                Time.captureDeltaTime = fixedStepDelta;
                Application.targetFrameRate = -1;
            }
            else if (activeTimeScale > 1.01f)
            {
                Application.targetFrameRate = -1;
            }
            currentGameManager?.SetGameplaySpeed(activeTimeScale);

            ICardPickStrategy strategy = CreateStrategy(job.StrategyKind, job.Seed);
            var brainGo = new GameObject("BalanceBotBrain");
            currentBrain = brainGo.AddComponent<BalanceBotBrain>();
            currentBrain.Initialize(
                config,
                strategy,
                moveInput,
                currentGameManager,
                heroHealth,
                heroCombat,
                heroAbilities,
                heroUltimate,
                runStatistics,
                enemySpawner,
                arenaGenerator,
                enemyProjectilePool,
                cardSelectionUI,
                eventBus,
                job.Seed);

            pendingEndRunReason = null;
            IsRunLive = true;
            float maxRunSec = Mathf.Max(30f, config.maxRunMinutes * 60f);
            float unscaledStart = Time.realtimeSinceStartup;
            // Фиксированный шаг может идти и медленнее реального времени, если ПК не тянет 60 FPS на поздних волнах.
            float maxUnscaledTimeout = useFixedStep
                ? Mathf.Max(180f, maxRunSec * 2f + 120f)
                : Mathf.Max(180f, maxRunSec / Mathf.Max(1f, activeTimeScale) + 120f);

            while (IsRunning)
            {
                if (currentGameManager == null || currentGameManager.IsGameOver || (heroHealth != null && heroHealth.IsDead))
                {
                    break;
                }

                if (pendingEndRunReason != null)
                {
                    runTelemetry?.FinalizeRun(pendingEndRunReason);
                    break;
                }

                // The run's limit is run time (plan 22.1b): combat seconds of the run clock, as the game counts them.
                if (runClock != null && runClock.Seconds >= maxRunSec)
                {
                    runTelemetry?.FinalizeRun(RunTelemetrySession.TIME_LIMIT_REASON);
                    break;
                }

                if (Time.realtimeSinceStartup - unscaledStart > maxUnscaledTimeout)
                {
                    runTelemetry?.FinalizeRun("WatchdogTimeout");
                    break;
                }

                yield return null;
            }

            IsRunLive = false;
            pendingEndRunReason = null;
            float realElapsed = Time.realtimeSinceStartup - unscaledStart;
            float gameElapsed = runClock != null ? runClock.Seconds : 0f;
            totalRealSeconds += realElapsed;
            totalGameSeconds += gameElapsed;
            DevLog.Log($"[BalanceBotRunner] {CurrentJobLabel}: run time {(int)gameElapsed / 60}:{(int)gameElapsed % 60:00}, " +
                       $"real {realElapsed:F0}s ({(realElapsed > 0.01f ? gameElapsed / realElapsed : 0f):F1}x)");

            if (currentBrain != null)
            {
                currentBrain.Unbind();
                Destroy(currentBrain.gameObject);
                currentBrain = null;
            }

            currentGameManager?.SetGameplaySpeed(1f);
            currentGameManager = null;

            // Give one frame for GameOver telemetry flush
            yield return null;
        }

        private ICardPickStrategy CreateStrategy(BalanceBotStrategyKind kind, int seed)
        {
            return kind switch
            {
                BalanceBotStrategyKind.Random or BalanceBotStrategyKind.AutoPick => new RandomCardPickStrategy(seed),
                BalanceBotStrategyKind.FixedBuild => new FixedBuildCardPickStrategy(config.fixedBuildPreset),
                BalanceBotStrategyKind.Elemental => new ElementalCardPickStrategy(seed),
                _ => new GreedyDamageCardPickStrategy()
            };
        }

        private void FinalizeCleanup()
        {
            if (currentBrain != null)
            {
                currentBrain.Unbind();
                Destroy(currentBrain.gameObject);
                currentBrain = null;
            }

            if (currentGameManager != null) currentGameManager.SetGameplaySpeed(1f);
            else Time.timeScale = 1f;
            currentGameManager = null;
            IsRunLive = false;
            pendingEndRunReason = null;
            ArenaGenerator.SetNextRunSeedOverride(null);
            RunTelemetrySession.EndBatchSession();

            Time.captureDeltaTime = 0f;
            Application.targetFrameRate = FrameRatePolicy.DefaultTargetFrameRate;
            if (hasCapturedVSync)
            {
                QualitySettings.vSyncCount = originalVSyncCount;
                hasCapturedVSync = false;
            }
            if (hasCapturedRunInBackground)
            {
                Application.runInBackground = originalRunInBackground;
                hasCapturedRunInBackground = false;
            }
            if (hasCapturedKeepRunningInBackground)
            {
                GameManager.DebugKeepRunningInBackground = originalKeepRunningInBackground;
                hasCapturedKeepRunningInBackground = false;
            }

            if (saveIsolation != null)
            {
                saveIsolation.Dispose();
                saveIsolation = null;
            }
            if (RootServices.TryResolve<AudioManager>(out var audioManager))
            {
                audioManager.SetRequiresUserGestureForTesting(false);
            }

            IsRunning = false;
            OnBatchCompleted?.Invoke();
        }
    }
}
#endif
