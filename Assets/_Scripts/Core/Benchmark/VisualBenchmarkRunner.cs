#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core.BalanceBot;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Visuals;
using VContainer;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// Visual Benchmark (Sprint 19.0, AUDIT 8.6): stages fixed-seed scenes on top of a <see cref="BalanceBotRunner"/> batch
    /// (save isolation, meta profile, bot movement and card picks, fixed 1/60 step), measures frame cost, living enemies,
    /// damage numbers and render counters per scene, and captures each orientation / FOV variant into its own folder.
    /// One bot run per orientation, so each pass starts from the same arena and build.
    /// </summary>
    public sealed partial class VisualBenchmarkRunner : MonoBehaviour
    {
        private const int MAX_FRAMES_PER_WINDOW = 4096;
        private const float REAL_TIMEOUT_SECONDS = 180f;
        // Puddle edge shots: how long to play on (game seconds) for a puddle when the regular shot has none, and how
        // long a new puddle gets to grow in before the shots.
        private const float SURFACE_EDGE_WAIT_SECONDS = 8f;
        private const float SURFACE_EDGE_GROW_SECONDS = 0.6f;

        private static readonly VisualBenchmarkScene[] GroundFxScenes =
        {
            VisualBenchmarkScene.GroundFxBase, VisualBenchmarkScene.GroundFxDanger, VisualBenchmarkScene.GroundFxLv20
        };

        private static readonly string[] GroundFxAbilityIds =
        {
            "BlackHole", "PoisonAlchemist", "IceAura", "EarthquakeSlam", "SkyfallSpire"
        };

        private static VisualBenchmarkRunner activeInstance;

        public static VisualBenchmarkRunner ActiveInstance => activeInstance;
        public static bool IsRunningNow => activeInstance != null && activeInstance.IsRunning;

        public bool IsRunning { get; private set; }
        public string Status { get; private set; } = string.Empty;
        public string LastReportPath { get; private set; }
        public string LastError { get; private set; }
        public float Progress { get; private set; }

        public event Action<VisualBenchmarkRunner> OnFinished;

        private VisualBenchmarkSettings settings;
        private BalanceBotRunner bot;
        private Vector2Int? originalResolution;
        private readonly VisualBenchmarkReport report = new VisualBenchmarkReport();

        // Scene services of the current run
        private GameManager gameManager;
        private WaveManager waveManager;
        private WaveEventManager waveEventManager;
        private ArenaGenerator arena;
        private HeroHealth heroHealth;
        private HeroAbilities heroAbilities;
        private HeroUltimate heroUltimate;
        private CameraController cameraController;
        private BossEncounter bossEncounter;
        private LightingPresetService lighting;
        private DebugCheatMenu cheatMenu;
        private CardSelectionUI cardSelection;
        private VfxFeedbackManager vfx;
        private AchievementPopupUI achievementPopup;
        private WaveEventBannerUI eventBanner;
        private GameObject cheatToggleButton;
        private readonly List<GameObject> hiddenUi = new List<GameObject>();
        private readonly Dictionary<string, AbilityCardData> cardById = new Dictionary<string, AbilityCardData>(StringComparer.Ordinal);
        private readonly List<ExplosiveBarrel> stagedBarrels = new List<ExplosiveBarrel>(32);

        // Density top-up (keeps the staged ring alive while the build kills it)
        private int topUpTarget;
        private float topUpMin;
        private float topUpMax;
        private EnemyData topUpEnemy;
        private float nextTopUpTime;
        private float topUpInterval = 1f;
        private int topUpBurst = 40;
        private int mixCursor;

        // Frame window buffers (preallocated: the measured loop does not allocate)
        private readonly float[] frameMs = new float[MAX_FRAMES_PER_WINDOW];
        private readonly float[] mainThreadMs = new float[MAX_FRAMES_PER_WINDOW];
        private readonly int[] aliveSamples = new int[MAX_FRAMES_PER_WINDOW];
        private readonly int[] damageNumberSamples = new int[MAX_FRAMES_PER_WINDOW];
        private readonly long[] drawCallSamples = new long[MAX_FRAMES_PER_WINDOW];
        private readonly long[] instancedDrawSamples = new long[MAX_FRAMES_PER_WINDOW];
        private readonly long[] submittedDrawSamples = new long[MAX_FRAMES_PER_WINDOW];
        private readonly long[] setPassSamples = new long[MAX_FRAMES_PER_WINDOW];
        private readonly long[] triangleSamples = new long[MAX_FRAMES_PER_WINDOW];
        private readonly long[] shadowCasterSamples = new long[MAX_FRAMES_PER_WINDOW];
        private readonly long[] gcSamples = new long[MAX_FRAMES_PER_WINDOW];
        private int frameCount;
        private int skipFrames;
        private double lastFrameRealTime;

        private ProfilerRecorder mainThreadRecorder;
        private ProfilerRecorder gcRecorder;
        private ProfilerRecorder setPassRecorder;
        private ProfilerRecorder trianglesRecorder;
        private ProfilerRecorder shadowCastersRecorder;
        private ProfilerRecorder[] drawCallRecorders;
        private ProfilerRecorder[] instancedDrawRecorders;
        private ProfilerRecorder[] submittedDrawRecorders;

        // Unity 6.5 splits draw calls per submission path (no single "Draw Calls Count"); the total is their sum.
        private static readonly string[] DrawCallCounters =
        {
            "SRP Batcher Draw Calls Count", "Standard Draw Calls Count", "Standard Instanced Draw Calls Count",
            "Standard Indirect Draw Calls Count", "BRG Draw Calls Count", "BRG Indirect Draw Calls Count",
            "Instanced Batched Draw Calls Count", "Dynamic Batched Draw Calls Count", "Static Batched Draw Calls Count",
            "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count"
        };

        private static readonly string[] InstancedDrawCallCounters =
        {
            "Standard Instanced Draw Calls Count", "Instanced Batched Draw Calls Count", "BRG Draw Calls Count"
        };

        // Calls actually sent to the GPU: the "* Batched *" counters count draws merged into an instanced, dynamic or
        // static batch, so every visible pickup adds to the total above while the batch stays one call.
        private static readonly string[] SubmittedDrawCallCounters =
        {
            "SRP Batcher Draw Calls Count", "Standard Draw Calls Count", "Standard Instanced Draw Calls Count",
            "Standard Indirect Draw Calls Count", "BRG Draw Calls Count", "BRG Indirect Draw Calls Count",
            "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count"
        };

        public static VisualBenchmarkRunner StartBenchmark(VisualBenchmarkSettings benchmarkSettings)
        {
            if (benchmarkSettings == null) throw new ArgumentNullException(nameof(benchmarkSettings));
            if (activeInstance != null)
            {
                if (activeInstance.IsRunning)
                {
                    Debug.LogWarning("[VisualBenchmark] Already running.");
                    return activeInstance;
                }
                Destroy(activeInstance.gameObject);
            }
            if (BalanceBotRunner.IsBatchRunning)
            {
                Debug.LogError("[VisualBenchmark] A BalanceBot batch is already running; stop it first.");
                return null;
            }

            var go = new GameObject("VisualBenchmarkRunner");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<VisualBenchmarkRunner>();
            activeInstance = runner;
            runner.Begin(benchmarkSettings);
            return runner;
        }

        public static void StopActive()
        {
            if (activeInstance != null && activeInstance.IsRunning)
            {
                activeInstance.Abort("Stopped by user.");
            }
        }

        private void Begin(VisualBenchmarkSettings benchmarkSettings)
        {
            settings = benchmarkSettings;
            IsRunning = true;
            LastError = null;
            LastReportPath = null;
            if (string.IsNullOrEmpty(settings.OutputDirectory))
            {
                settings.OutputDirectory = Path.Combine(Application.persistentDataPath, "VisualBenchmark");
            }
            Directory.CreateDirectory(settings.OutputDirectory);

            mainThreadRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            setPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 1);
            trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
            shadowCastersRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count", 1);
            drawCallRecorders = StartRecorders(DrawCallCounters);
            instancedDrawRecorders = StartRecorders(InstancedDrawCallCounters);
            submittedDrawRecorders = StartRecorders(SubmittedDrawCallCounters);

            StartCoroutine(RunCoroutine());
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(activeInstance, this)) activeInstance = null;
            if (IsRunning) Cleanup();
        }

        private IEnumerator RunCoroutine()
        {
            List<VisualBenchmarkPass> passes = settings.BuildPasses();
            if (passes.Count == 0)
            {
                Abort("Nothing to capture: enable an orientation and at least one scene.");
                yield break;
            }

            report.Begin(settings, passes);
            originalResolution = settings.GetRenderResolution?.Invoke();
            previousDamageNumberMode = ProjectB.Visuals.DamageNumberSettings.Current.Mode;
            ProjectB.Visuals.DamageNumberSettings.Current.SetMode(settings.MeasureDamageNumberMode, persist: false);
            CacheCards();

            ApplyResolution(passes[0]);
            if (!ApplyQualityLevel(passes[0])) yield break;
            bot = BalanceBotRunner.StartBatch(BuildBotConfig(passes.Count), Path.Combine(settings.OutputDirectory, "telemetry"));
            if (bot == null || !bot.IsRunning)
            {
                Abort("BalanceBotRunner failed to start.");
                yield break;
            }

            int totalSteps = 0;
            for (int p = 0; p < passes.Count; p++)
                totalSteps += passes[p].AbilityId != null ? AbilityLevels.Length :
                    passes[p].GroundFxOnly ? GroundFxScenes.Length : settings.Scenes.Count;
            int step = 0;
            for (int p = 0; p < passes.Count; p++)
            {
                VisualBenchmarkPass pass = passes[p];
                if (p > 0)
                {
                    if (pass.Resolution != passes[p - 1].Resolution) ApplyResolution(pass);
                    if (!ApplyQualityLevel(pass)) yield break;
                }
                Status = $"{pass.Label}: waiting for run #{p + 1}";

                float realStart = Time.realtimeSinceStartup;
                while (bot != null && bot.IsRunning && !(bot.CurrentJobIndex == p && bot.IsRunLive))
                {
                    if (Time.realtimeSinceStartup - realStart > REAL_TIMEOUT_SECONDS) break;
                    yield return null;
                }
                if (bot == null || !bot.IsRunning || bot.CurrentJobIndex != p)
                {
                    Abort($"Bot run #{p + 1} did not start ({bot?.LastError ?? "batch ended"}).");
                    yield break;
                }

                yield return ResolveRunServices();
                if (!HasCoreServices())
                {
                    Abort("Gameplay services not found in the run scene.");
                    yield break;
                }

                // Give the dedicated Ground FX run its own loadout; baseline scenes keep the usual bot build.
                if (pass.GroundFxOnly && !StageGroundFxBuild()) yield break;
                yield return WaitForResolution(pass.Resolution);
                if (pass.AbilityId != null)
                {
                    yield return RunAbilityPass(pass, step, totalSteps);
                    if (!IsRunning) yield break;
                    step += AbilityLevels.Length;
                    bot.EndCurrentRun("VisualBenchmarkAbilityDone");
                    yield return null;
                    continue;
                }
                if (!pass.GroundFxOnly)
                {
                    yield return WaitGameSeconds(2f);
                    StageBuild(settings.PrefillActiveIds);
                }
                IReadOnlyList<VisualBenchmarkScene> scenes = pass.GroundFxOnly ? GroundFxScenes : settings.Scenes;

                for (int s = 0; s < scenes.Count; s++)
                {
                    Status = $"{pass.Label}: {scenes[s]}";
                    yield return RunScene(pass, scenes[s]);
                    step++;
                    Progress = (float)step / totalSteps;
                    if (!IsRunning) yield break;
                }

                topUpTarget = 0;
                bot.EndCurrentRun("VisualBenchmarkPassDone");
                yield return null;
            }

            Status = "Finishing bot batch";
            float finishStart = Time.realtimeSinceStartup;
            while (bot != null && bot.IsRunning && Time.realtimeSinceStartup - finishStart < 30f)
            {
                yield return null;
            }

            RestoreResolution();
            LastReportPath = report.Write(settings.OutputDirectory, bot != null ? bot.LastOutputDirectory : null);
            Status = "Done";
            DevLog.Log($"[VisualBenchmark] Done. Report: {LastReportPath}");
            Cleanup();
            OnFinished?.Invoke(this);
        }

        private int? previousQualityLevel;

        /// <summary>
        /// Every scene runs on the Web quality level (the shipped one) unless the settings opt out; the isolated
        /// ability passes always do. The Editor's own level comes back when the benchmark ends.
        /// </summary>
        private bool ApplyQualityLevel(VisualBenchmarkPass pass)
        {
            if (!settings.UseWebQualityLevel && pass.AbilityId == null) return true;
            if (previousQualityLevel.HasValue) return true;
            int web = Array.IndexOf(QualitySettings.names, "Web");
            if (web < 0)
            {
                Abort("The Web quality level is missing.");
                return false;
            }
            previousQualityLevel = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(web, true);
            return true;
        }

        private void RestoreQualityLevel()
        {
            if (!previousQualityLevel.HasValue) return;
            QualitySettings.SetQualityLevel(previousQualityLevel.Value, true);
            previousQualityLevel = null;
        }

        private void Abort(string reason)
        {
            LastError = reason;
            Status = "Aborted: " + reason;
            Debug.LogError("[VisualBenchmark] " + reason);
            StopAllCoroutines();
            if (bot != null && bot.IsRunning) BalanceBotRunner.StopActiveBatch();
            RestoreResolution();
            Cleanup();
            OnFinished?.Invoke(this);
        }

        private void Cleanup()
        {
            IsRunning = false;
            RestoreQualityLevel();
            if (bossEncounter != null) bossEncounter.SuppressIntro = false;
            bossEncounter = null;
            lighting = null;
            if (cameraController != null) cameraController.SetLandscapeFovOverride(0f);
            if (previousDamageNumberMode.HasValue)
            {
                ProjectB.Visuals.DamageNumberSettings.Current.SetMode(previousDamageNumberMode.Value, persist: false);
                previousDamageNumberMode = null;
            }
            for (int i = 0; i < hiddenUi.Count; i++)
            {
                if (hiddenUi[i] != null) hiddenUi[i].SetActive(true);
            }
            hiddenUi.Clear();
            mainThreadRecorder.Dispose();
            gcRecorder.Dispose();
            setPassRecorder.Dispose();
            trianglesRecorder.Dispose();
            shadowCastersRecorder.Dispose();
            DisposeRecorders(drawCallRecorders);
            DisposeRecorders(instancedDrawRecorders);
            DisposeRecorders(submittedDrawRecorders);
        }

        private static ProfilerRecorder[] StartRecorders(string[] names)
        {
            var recorders = new ProfilerRecorder[names.Length];
            for (int i = 0; i < names.Length; i++) recorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, names[i], 1);
            return recorders;
        }

        private static void DisposeRecorders(ProfilerRecorder[] recorders)
        {
            if (recorders == null) return;
            for (int i = 0; i < recorders.Length; i++) recorders[i].Dispose();
        }

        /// <summary>Sum of the valid recorders' last values; −1 when none is available.</summary>
        private static long SumRecorders(ProfilerRecorder[] recorders)
        {
            if (recorders == null) return -1;
            long sum = 0;
            bool any = false;
            for (int i = 0; i < recorders.Length; i++)
            {
                if (!recorders[i].Valid) continue;
                any = true;
                sum += recorders[i].LastValue;
            }
            return any ? sum : -1;
        }

        // ───────────────────────── Setup ─────────────────────────

        private BalanceBotConfig BuildBotConfig(int runs)
        {
            BalanceBotConfig cfg = settings.BotConfigTemplate != null
                ? Instantiate(settings.BotConfigTemplate)
                : BalanceBotConfig.CreateRuntimeDefault();
            cfg.hideFlags = HideFlags.DontSave;
            cfg.heroIds = new List<string> { string.IsNullOrEmpty(settings.HeroId) ? "knight" : settings.HeroId };
            cfg.strategies = new List<BalanceBotStrategyKind> { BalanceBotStrategyKind.GreedyDamage };
            cfg.metaProfiles = new List<BalanceBotMetaProfile>();
            if (settings.MetaProfile != null) cfg.metaProfiles.Add(settings.MetaProfile);
            cfg.runsPerCombination = Mathf.Max(1, runs);
            cfg.baseSeed = settings.Seed;
            cfg.sameSeedForAllRuns = true;
            cfg.useFixedStepSimulation = true;
            cfg.simulationFps = 60;
            cfg.maxRunMinutes = 60f;
            cfg.bossEngageAfterSeconds = 0f;
            return cfg;
        }

        private void CacheCards()
        {
            cardById.Clear();
            CardCatalog catalog = Resources.Load<CardCatalog>("CardCatalog");
            if (catalog == null || catalog.cards == null) return;
            for (int i = 0; i < catalog.cards.Count; i++)
            {
                if (catalog.cards[i] is AbilityCardData ac && ac.abilityData != null && !string.IsNullOrEmpty(ac.abilityData.id))
                {
                    cardById[ac.abilityData.id] = ac;
                }
            }
        }

        private IEnumerator ResolveRunServices()
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 20f)
            {
                if (SceneManager.GetActiveScene().name == "Gameplay")
                {
                    gameManager = FindAnyObjectByType<GameManager>();
                    waveManager = FindAnyObjectByType<WaveManager>();
                    waveEventManager = FindAnyObjectByType<WaveEventManager>();
                    arena = FindAnyObjectByType<ArenaGenerator>();
                    heroHealth = FindAnyObjectByType<HeroHealth>();
                    heroAbilities = FindAnyObjectByType<HeroAbilities>();
                    heroUltimate = FindAnyObjectByType<HeroUltimate>();
                    cameraController = FindAnyObjectByType<CameraController>();
                    cheatMenu = FindAnyObjectByType<DebugCheatMenu>();
                    cardSelection = FindAnyObjectByType<CardSelectionUI>();
                    vfx = FindAnyObjectByType<VfxFeedbackManager>();
                    achievementPopup = FindAnyObjectByType<AchievementPopupUI>(FindObjectsInactive.Include);
                    eventBanner = FindAnyObjectByType<WaveEventBannerUI>(FindObjectsInactive.Include);
                    Transform toggle = cheatMenu != null ? cheatMenu.transform.Find("CheatToggleBtn") : null;
                    cheatToggleButton = toggle != null ? toggle.gameObject : null;
                    if (HasCoreServices() && gameManager.CurrentState == GameState.Playing)
                    {
                        var scope = FindAnyObjectByType<GameLifetimeScope>();
                        if (scope != null && scope.Container.TryResolve(out bossEncounter))
                            bossEncounter.SuppressIntro = settings.SuppressBossIntro;
                        if (scope != null) scope.Container.TryResolve(out lighting);
                        if (scope != null) scope.Container.TryResolve(out heroStats);
                        yield break;
                    }
                }
                yield return null;
            }
        }

        private bool HasCoreServices()
        {
            return gameManager != null && waveManager != null && heroHealth != null && heroAbilities != null && cheatMenu != null;
        }

        private bool StageGroundFxBuild()
        {
            heroAbilities.ClearActiveBuildForBenchmark();
            StageBuild(GroundFxAbilityIds);
            if (heroAbilities.CanAddActive()) GrantLevels("orbital_small_sword", 1);
            for (int i = 0; i < GroundFxAbilityIds.Length; i++)
            {
                if (heroAbilities.HasAbility(GroundFxAbilityIds[i])) continue;
                Abort($"Ground FX pass could not grant {GroundFxAbilityIds[i]}. Use the Full meta profile.");
                return false;
            }

            return true;
        }

        private void StageBuild(string[] abilityIds)
        {
            heroHealth.SetGodMode(true);
            if (RootServices.TryResolve<SaveManager>(out var saveManager)) saveManager.AddBonusPassiveSlots(2, false);
            heroAbilities.SetAbilityLevelCapOverride(Mathf.Max(30, settings.ReactionAbilityLevel));
            for (int i = 0; i < abilityIds.Length; i++)
            {
                if (!heroAbilities.CanAddActive()) break;
                string id = abilityIds[i];
                if (!heroAbilities.HasAbility(id)) GrantLevels(id, 1);
            }
            waveManager.JumpToTime(settings.StagedSeconds);
            waveManager.SetWavesFrozen(true);
            cheatMenu.ClearAllMobs();
            DevLog.Log($"[VisualBenchmark] Staged: actives {heroAbilities.ActiveAbilities.Count}/{heroAbilities.UnlockedActiveSlots}, run {waveManager.RunSeconds:F0}s");
        }

        private void GrantLevels(string id, int times)
        {
            if (!cardById.TryGetValue(id, out var card))
            {
                Debug.LogWarning($"[VisualBenchmark] No ability card '{id}'.");
                return;
            }
            for (int i = 0; i < times; i++) cheatMenu.GrantOrUpgradeAbility(card);
        }

        private void GrantUpTo(string id, int level)
        {
            int guard = 0;
            while (GetAbilityLevel(id) < level && guard++ < 80)
            {
                int before = GetAbilityLevel(id);
                GrantLevels(id, 1);
                if (GetAbilityLevel(id) == before) break; // capped, no free slot or unknown card
            }
        }

        private int GetAbilityLevel(string id)
        {
            var actives = heroAbilities.ActiveAbilities;
            for (int i = 0; i < actives.Count; i++)
            {
                if (actives[i] != null && actives[i].Data != null && actives[i].Data.id == id) return actives[i].Level;
            }
            var passives = heroAbilities.PassiveAbilities;
            for (int i = 0; i < passives.Count; i++)
            {
                if (passives[i] != null && passives[i].Data != null && passives[i].Data.id == id) return passives[i].Level;
            }
            return 0;
        }

        // ───────────────────────── Resolution ─────────────────────────

        private void ApplyResolution(VisualBenchmarkPass pass)
        {
            settings.SetRenderResolution?.Invoke(pass.Resolution.x, pass.Resolution.y);
        }

        private void RestoreResolution()
        {
            if (originalResolution.HasValue && settings?.SetRenderResolution != null)
            {
                settings.SetRenderResolution(originalResolution.Value.x, originalResolution.Value.y);
            }
            originalResolution = null;
        }

        private IEnumerator WaitForResolution(Vector2Int resolution)
        {
            if (settings.SetRenderResolution == null) yield break;
            float start = Time.realtimeSinceStartup;
            while ((Screen.width != resolution.x || Screen.height != resolution.y) && Time.realtimeSinceStartup - start < 5f)
            {
                Maintain();
                yield return null;
            }
            if (Screen.width != resolution.x || Screen.height != resolution.y)
            {
                Debug.LogWarning($"[VisualBenchmark] Render resolution is {Screen.width}x{Screen.height}, expected {resolution.x}x{resolution.y}.");
            }
            // Layout mode, safe area and canvas scalers settle over a few frames.
            for (int i = 0; i < 10; i++)
            {
                Maintain();
                yield return null;
            }
            cameraController?.RefreshFromScreen(force: true);
        }

        // ───────────────────────── Per-frame upkeep ─────────────────────────

        /// <summary>Keeps the staged scene clean every frame: no pause, no events, no popups, density topped up.</summary>
        private void Maintain()
        {
            if (gameManager != null && gameManager.IsPaused) gameManager.ResumeGame();

            HideUi(cheatToggleButton);
            if (achievementPopup != null) HideUi(achievementPopup.gameObject);
            if (eventBanner != null && eventBanner.isActiveAndEnabled) eventBanner.Hide();

            if (waveEventManager != null && heroHealth != null)
            {
                if (waveEventManager.IsMutatorActive) waveEventManager.EndCurrentMutator(false);
                if (waveEventManager.IsEventActive) waveEventManager.EndCurrentEvent(false, heroHealth.transform.position);
            }

            if (topUpTarget > 0 && waveManager != null && Time.time >= nextTopUpTime)
            {
                nextTopUpTime = Time.time + topUpInterval;
                int missing = topUpTarget - waveManager.EnemiesAlive;
                if (missing > 0) SpawnRing(topUpEnemy, Mathf.Min(missing, topUpBurst), topUpMin, topUpMax);
            }
        }

        private void HideUi(GameObject go)
        {
            if (go == null || !go.activeSelf) return;
            go.SetActive(false);
            if (!hiddenUi.Contains(go)) hiddenUi.Add(go);
        }

        private IEnumerator WaitGameSeconds(float seconds)
        {
            float start = Time.time;
            float realStart = Time.realtimeSinceStartup;
            while (Time.time - start < seconds && Time.realtimeSinceStartup - realStart < REAL_TIMEOUT_SECONDS)
            {
                Maintain();
                yield return null;
            }
        }

        private int SpawnRing(EnemyData data, int count, float rMin, float rMax)
        {
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                EnemyData d = data;
                if (d == null && settings.HordeMix != null && settings.HordeMix.Count > 0)
                {
                    d = settings.HordeMix[mixCursor++ % settings.HordeMix.Count];
                }
                if (d == null) break;
                if (waveManager.DebugSpawnEnemyNearHero(d, UnityEngine.Random.Range(rMin, rMax)) != null) spawned++;
            }
            return spawned;
        }

        /// <param name="interval">Game seconds between top-ups; a Lv 20 build needs a fast refill to keep the ring on screen.</param>
        private void SetTopUp(EnemyData data, int target, float rMin, float rMax, float interval = 1f, int burst = 40)
        {
            topUpEnemy = data;
            topUpTarget = target;
            topUpMin = rMin;
            topUpMax = rMax;
            topUpInterval = Mathf.Max(0.05f, interval);
            topUpBurst = Mathf.Max(1, burst);
            nextTopUpTime = Time.time + topUpInterval;
        }

        private void SpawnBarrelRing(int count, float radius, float phaseDeg)
        {
            if (arena == null || heroHealth == null) return;
            Vector3 center = heroHealth.transform.position;
            for (int i = 0; i < count; i++)
            {
                float a = (phaseDeg + i * 360f / count) * Mathf.Deg2Rad;
                var barrel = arena.SpawnBarrelAtPosition(center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
                if (barrel != null) stagedBarrels.Add(barrel);
            }
        }

        // ───────────────────────── Scenes ─────────────────────────

        /// <summary>Element power of the scene's build level, whatever level the bot's hero has reached (22.4a).</summary>
        private void PinElementHeroLevel(int level) => waveManager.Elemental?.Power.PinHeroLevel(level);

        private IEnumerator RunScene(VisualBenchmarkPass pass, VisualBenchmarkScene scene)
        {
            topUpTarget = 0;
            stagedBarrels.Clear();
            cheatMenu.ClearAllMobs();
            float settle = settings.SettleSeconds;
            float captureAt = settings.MeasureSeconds; // seconds into the measure window
            Action<float> cue = null;                  // called once per frame with seconds into the window
            PinElementHeroLevel(scene == VisualBenchmarkScene.Reactions || scene == VisualBenchmarkScene.GroundFxLv20
                ? settings.ElementHeroLevelLv20
                : settings.ElementHeroLevelLv1);

            if (scene == VisualBenchmarkScene.Surfaces)
            {
                yield return RunSurfacesScene(pass);
                yield break;
            }
            if (scene == VisualBenchmarkScene.HitFlash)
            {
                yield return RunHitFlashScene(pass);
                yield break;
            }
            if (scene == VisualBenchmarkScene.NumberColours)
            {
                yield return RunNumberColourScene(pass);
                yield break;
            }
            if (scene == VisualBenchmarkScene.Frozen)
            {
                yield return RunFrozenScene(pass);
                yield break;
            }
            if (scene == VisualBenchmarkScene.EnemyAttacks)
            {
                yield return RunEnemyAttacksScene(pass);
                yield break;
            }

            switch (scene)
            {
                case VisualBenchmarkScene.GroundFxBase:
                case VisualBenchmarkScene.GroundFxLv20:
                    Refreeze();
                    if (scene == VisualBenchmarkScene.GroundFxLv20) ScaleGroundFxBuild();
                    SpawnRing(settings.RingEnemy, 18, 11f, 14f);
                    captureAt = 0.10f;
                    bool groundCueFired = false;
                    cue = t =>
                    {
                        if (groundCueFired) return;
                        groundCueFired = true;
                        Vector3 center = heroHealth.transform.position;
                        heroAbilities.GetActiveAbility<PoisonFlaskAbility>()?.SpawnPuddleAt(center + new Vector3(1.8f, 0f, 1.4f));
                        heroAbilities.GetActiveAbility<SeismicHammerAbility>()?.TriggerSlam();
                        heroAbilities.GetActiveAbility<SkyfallSpireAbility>()?.StartStrike(center + new Vector3(-2.8f, 0f, 3.3f));
                    };
                    break;

                case VisualBenchmarkScene.GroundFxDanger:
                    Refreeze();
                    settle = 0.5f;
                    captureAt = 0.35f;
                    bool dangerCueFired = false;
                    cue = t =>
                    {
                        if (dangerCueFired) return;
                        dangerCueFired = true;
                        Vector3 center = heroHealth.transform.position;
                        if (settings.Boss != null &&
                            waveManager.DebugSpawnEnemyNearHero(settings.Boss, 5f) is DemonLordBoss demon)
                            demon.BeginMeteorBarrageTelegraph();
                        heroAbilities.GetActiveAbility<SkyfallSpireAbility>()?.StartStrike(center + new Vector3(-4f, 0f, 2f));
                    };
                    break;

                case VisualBenchmarkScene.NaturalW34:
                    waveManager.SetWavesFrozen(false);
                    waveManager.JumpToTime(settings.StagedSeconds);
                    settle = settings.NaturalSettleSeconds;
                    break;

                case VisualBenchmarkScene.Horde:
                    Refreeze();
                    yield return WaitGameSeconds(0.5f);
                    SpawnRing(null, settings.HordeCount, 9f, 15f);
                    SetTopUp(null, settings.HordeTopUp, 10f, 15f);
                    break;

                case VisualBenchmarkScene.Boss:
                    Refreeze();
                    yield return WaitGameSeconds(0.5f);
                    if (settings.Boss != null && waveManager.DebugSpawnEnemyNearHero(settings.Boss, 5f) == null)
                    {
                        Debug.LogWarning("[VisualBenchmark] Boss did not spawn.");
                    }
                    SpawnRing(settings.RingEnemy, settings.BossRingCount, 8f, 13f);
                    SetTopUp(settings.RingEnemy, settings.BossRingTopUp, 10f, 14f);
                    // The boss teleports and the bot kites, so the shot is taken while it is still next to the hero.
                    settle = 1f;
                    captureAt = Mathf.Min(settings.MeasureSeconds, 0.25f);
                    break;

                case VisualBenchmarkScene.Reactions:
                    Refreeze();
                    // The scene shows one elemental build, so the prefilled bot build makes room for it.
                    heroAbilities.ClearActiveBuildForBenchmark();
                    for (int i = 0; i < settings.ReactionAbilityIds.Length; i++) GrantUpTo(settings.ReactionAbilityIds[i], settings.ReactionAbilityLevel);
                    for (int i = 0; i < settings.ReactionPassiveIds.Length; i++) GrantUpTo(settings.ReactionPassiveIds[i], settings.ReactionPassiveLevel);
                    yield return WaitGameSeconds(0.5f);
                    SpawnRing(null, settings.HordeCount, 7f, 13f);
                    SetTopUp(null, settings.HordeTopUp, 8f, 13f, 0.2f, 60);
                    bool ultFired = false;
                    captureAt = Mathf.Min(settings.MeasureSeconds, 1.6f);
                    cue = t =>
                    {
                        if (ultFired || t < 0.5f || heroUltimate == null) return;
                        ultFired = true;
                        heroUltimate.ResetCooldown();
                        heroUltimate.TryActivate();
                    };
                    break;

                case VisualBenchmarkScene.Barrels:
                    Refreeze();
                    yield return WaitGameSeconds(0.5f);
                    SpawnRing(null, settings.BarrelRingEnemies, 8f, 12f);
                    SetTopUp(null, settings.BarrelRingTopUp, 8f, 12f, 0.2f, 60);
                    bool detonated = false;
                    // The Lv 20 build shoots barrels within a second, so they go down right before the window,
                    // the first ring is detonated on cue and the shot lands on the explosion peak.
                    captureAt = Mathf.Min(settings.MeasureSeconds, 0.27f);
                    cue = t =>
                    {
                        if (detonated || t < 0.15f) return;
                        detonated = true;
                        int ring = Mathf.Min(4, stagedBarrels.Count);
                        for (int i = 0; i < ring; i++)
                        {
                            if (stagedBarrels[i] != null && !stagedBarrels[i].IsDead) stagedBarrels[i].Detonate();
                        }
                    };
                    yield return WaitGameSeconds(settle);
                    SpawnBarrelRing(4, 5.0f, 20f);
                    SpawnBarrelRing(5, 6.0f, 0f);
                    SpawnBarrelRing(6, 6.5f, 30f);
                    settle = 0f;
                    break;
            }

            yield return WaitGameSeconds(settle);
            yield return MeasureWindow(pass, scene, captureAt, cue);
        }

        private void ScaleGroundFxBuild()
        {
            var hole = heroAbilities.GetActiveAbility<BlackHoleAbility>();
            var poison = heroAbilities.GetActiveAbility<PoisonFlaskAbility>();
            var ice = heroAbilities.GetActiveAbility<IceAuraAbility>();
            var seismic = heroAbilities.GetActiveAbility<SeismicHammerAbility>();
            var skyfall = heroAbilities.GetActiveAbility<SkyfallSpireAbility>();
            float holeRadius = hole.CurrentRadius;
            float poisonRadius = poison.EffectivePuddleRadius;
            float iceRadius = ice.EffectiveRadius;
            float seismicRadius = seismic.EffectiveRadius;
            float skyfallRadius = skyfall.EffectiveStrikeRadius;
            for (int i = 0; i < GroundFxAbilityIds.Length; i++) GrantUpTo(GroundFxAbilityIds[i], 20);

            // Compare the same footprint multiplier for every effect even when the cards pick different radius modifiers.
            ApplyBenchmarkRadius(hole, hole.CurrentRadius, holeRadius);
            ApplyBenchmarkRadius(poison, poison.EffectivePuddleRadius, poisonRadius);
            ApplyBenchmarkRadius(ice, ice.EffectiveRadius, iceRadius);
            ApplyBenchmarkRadius(seismic, seismic.EffectiveRadius, seismicRadius);
            ApplyBenchmarkRadius(skyfall, skyfall.EffectiveStrikeRadius, skyfallRadius);
            waveManager.Elemental?.Surfaces.Clear();
        }

        private static void ApplyBenchmarkRadius(ActiveAbility ability, float current, float baseline)
        {
            ability.ApplyModifier(ModifierType.Radius, (3f * baseline - current) / ability.AreaMultiplier);
        }

        /// <summary>How far the run clock may run past the staged moment before a scene restages it (about a former wave).</summary>
        private const float StagedDriftSeconds = 15f;

        private void Refreeze()
        {
            if (Mathf.Abs(waveManager.RunSeconds - settings.StagedSeconds) > StagedDriftSeconds || !waveManager.IsWaveFrozen)
            {
                waveManager.JumpToTime(settings.StagedSeconds);
                waveManager.SetWavesFrozen(true);
                cheatMenu.ClearAllMobs();
            }
        }

        // ───────────────────────── Measurement ─────────────────────────

        private IEnumerator MeasureWindow(VisualBenchmarkPass pass, VisualBenchmarkScene scene, float captureAt, Action<float> cue)
        {
            frameCount = 0;
            skipFrames = 1;
            lastFrameRealTime = Time.realtimeSinceStartupAsDouble;
            float start = Time.time;
            float realStart = Time.realtimeSinceStartup;
            bool captured = !settings.CaptureScreenshots;

            while (Time.time - start < settings.MeasureSeconds && Time.realtimeSinceStartup - realStart < REAL_TIMEOUT_SECONDS)
            {
                float t = Time.time - start;
                cue?.Invoke(t);
                Maintain();

                if (!captured && t >= captureAt)
                {
                    captured = true;
                    yield return Capture(pass, scene);
                    skipFrames = 2;
                    lastFrameRealTime = Time.realtimeSinceStartupAsDouble;
                }

                yield return null;
                SampleFrame();
            }

            if (!captured)
            {
                yield return Capture(pass, scene);
            }

            report.AddWindow(pass, scene, BuildWindowStats());
        }

        private void SampleFrame()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double dt = now - lastFrameRealTime;
            lastFrameRealTime = now;

            bool playing = gameManager != null && gameManager.CurrentState == GameState.Playing
                           && (cardSelection == null || !cardSelection.IsActive);
            if (skipFrames > 0 || !playing)
            {
                if (skipFrames > 0) skipFrames--;
                return;
            }
            if (frameCount >= MAX_FRAMES_PER_WINDOW) return;

            int i = frameCount++;
            frameMs[i] = (float)(dt * 1000.0);
            mainThreadMs[i] = mainThreadRecorder.Valid ? mainThreadRecorder.LastValue * 1e-6f : -1f;
            aliveSamples[i] = waveManager != null ? waveManager.EnemiesAlive : 0;
            damageNumberSamples[i] = vfx != null ? vfx.ActiveDamageNumberCount : 0;
            drawCallSamples[i] = SumRecorders(drawCallRecorders);
            instancedDrawSamples[i] = SumRecorders(instancedDrawRecorders);
            submittedDrawSamples[i] = SumRecorders(submittedDrawRecorders);
            setPassSamples[i] = setPassRecorder.Valid ? setPassRecorder.LastValue : -1;
            triangleSamples[i] = trianglesRecorder.Valid ? trianglesRecorder.LastValue : -1;
            shadowCasterSamples[i] = shadowCastersRecorder.Valid ? shadowCastersRecorder.LastValue : -1;
            gcSamples[i] = gcRecorder.Valid ? gcRecorder.LastValue : -1;
        }

        private VisualBenchmarkWindowStats BuildWindowStats()
        {
            var stats = new VisualBenchmarkWindowStats { Frames = frameCount };
            if (frameCount == 0) return stats;

            var scratch = new float[frameCount];
            Array.Copy(frameMs, scratch, frameCount);
            Array.Sort(scratch);
            stats.FrameMsP50 = VisualBenchmarkReport.NearestRank(scratch, 0.5f);
            stats.FrameMsP95 = VisualBenchmarkReport.NearestRank(scratch, 0.95f);
            stats.FrameMsMax = scratch[frameCount - 1];

            if (mainThreadRecorder.Valid)
            {
                Array.Copy(mainThreadMs, scratch, frameCount);
                Array.Sort(scratch);
                stats.MainThreadMsP50 = VisualBenchmarkReport.NearestRank(scratch, 0.5f);
                stats.MainThreadMsP95 = VisualBenchmarkReport.NearestRank(scratch, 0.95f);
            }
            else
            {
                stats.MainThreadMsP50 = stats.MainThreadMsP95 = -1f;
            }

            double aliveSum = 0, dmgSum = 0, drawSum = 0, instancedSum = 0, submittedSum = 0, setPassSum = 0, triSum = 0, shadowSum = 0, gcSum = 0;
            for (int i = 0; i < frameCount; i++)
            {
                aliveSum += aliveSamples[i];
                dmgSum += damageNumberSamples[i];
                drawSum += drawCallSamples[i];
                instancedSum += instancedDrawSamples[i];
                submittedSum += submittedDrawSamples[i];
                setPassSum += setPassSamples[i];
                triSum += triangleSamples[i];
                shadowSum += shadowCasterSamples[i];
                gcSum += gcSamples[i];
                stats.AliveMax = Mathf.Max(stats.AliveMax, aliveSamples[i]);
                stats.DamageNumbersMax = Mathf.Max(stats.DamageNumbersMax, damageNumberSamples[i]);
            }
            stats.AliveAvg = (float)(aliveSum / frameCount);
            stats.DamageNumbersAvg = (float)(dmgSum / frameCount);
            stats.DrawCallsAvg = drawCallSamples[0] >= 0 ? (float)(drawSum / frameCount) : -1f;
            stats.InstancedDrawCallsAvg = instancedDrawSamples[0] >= 0 ? (float)(instancedSum / frameCount) : -1f;
            stats.SubmittedDrawCallsAvg = submittedDrawSamples[0] >= 0 ? (float)(submittedSum / frameCount) : -1f;
            stats.SetPassAvg = setPassRecorder.Valid ? (float)(setPassSum / frameCount) : -1f;
            stats.TrianglesAvg = trianglesRecorder.Valid ? (float)(triSum / frameCount) : -1f;
            stats.ShadowCastersAvg = shadowCastersRecorder.Valid ? (float)(shadowSum / frameCount) : -1f;
            stats.GcBytesPerFrameAvg = gcRecorder.Valid ? (float)(gcSum / frameCount) : -1f;
            return stats;
        }

        // ───────────────────────── Capture ─────────────────────────

        private ProjectB.Visuals.DamageNumberMode? previousDamageNumberMode;

        // A one-frame LevelUp modal must not end up in the shot: wait for a clean Playing frame.
        private IEnumerator WaitCleanFrames()
        {
            float realStart = Time.realtimeSinceStartup;
            int cleanFrames = 0;
            while (cleanFrames < 2 && Time.realtimeSinceStartup - realStart < 5f)
            {
                bool clean = gameManager.CurrentState == GameState.Playing && (cardSelection == null || !cardSelection.IsActive);
                cleanFrames = clean ? cleanFrames + 1 : 0;
                Maintain();
                yield return null;
            }
#if UNITY_EDITOR
            // A preset switch (e.g. fog on) asks for new shader variants; the Editor draws them with a cyan
            // placeholder until async compilation ends, which would land in the capture.
            while (UnityEditor.ShaderUtil.anythingCompiling && Time.realtimeSinceStartup - realStart < 20f)
            {
                Maintain();
                yield return null;
            }
#endif
        }

        private IEnumerator Capture(VisualBenchmarkPass pass, VisualBenchmarkScene scene)
        {
            yield return WaitCleanFrames();

            for (int f = 0; f < pass.Fovs.Length; f++)
            {
                float fov = pass.Fovs[f];
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(fov);
                Maintain();
                yield return null;
                yield return new WaitForEndOfFrame();
                TakeShot(pass, scene, VisualBenchmarkSettings.VariantFolder(pass, fov));
                if (f == 0) yield return SurfaceEdgeShots(pass, scene);
            }

            if (settings.CaptureDamageNumberModes && !pass.GroundFxOnly)
            {
                // Sprint 19.3 (D5): one shot per damage-number mode at the default (first) FOV.
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
                var modes = VisualBenchmarkSettings.DamageNumberModeVariants;
                for (int m = 0; m < modes.Length; m++)
                {
                    ProjectB.Visuals.DamageNumberSettings.Current.SetMode(modes[m], persist: false);
                    yield return WaitGameSeconds(0.7f);
                    yield return WaitCleanFrames();
                    yield return new WaitForEndOfFrame();
                    TakeShot(pass, scene, VisualBenchmarkSettings.DamageModeFolder(pass, modes[m]));
                }
                ProjectB.Visuals.DamageNumberSettings.Current.SetMode(settings.MeasureDamageNumberMode, persist: false);
            }

            if (settings.CaptureLightingPresets && lighting != null && lighting.Count > 1 && !pass.GroundFxOnly)
            {
                // Sprint 19.7 (D3): one shot per lighting preset at the default (first) FOV.
                if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
                int measured = lighting.CurrentIndex;
                for (int i = 0; i < lighting.Count; i++)
                {
                    lighting.Apply(i);
                    yield return WaitCleanFrames();
                    yield return new WaitForEndOfFrame();
                    TakeShot(pass, scene, VisualBenchmarkSettings.LightingFolder(pass, lighting.Current.id));
                }
                lighting.Apply(measured);
            }

            if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(0f);
        }

        /// <summary>
        /// Puddle edge variants (21 backlog): one frame, once per soft-edge width of the hero's puddles, drawn by the
        /// camera alone (no HUD, nothing moves in between), so the shots differ only in the puddle edges. Usually the
        /// frame just shot; when it holds no puddle (the scene is not staged for them), the fight plays on until one
        /// has grown in, so every orientation gets a comparison. The regular shot keeps its moment either way.
        /// </summary>
        private IEnumerator SurfaceEdgeShots(VisualBenchmarkPass pass, VisualBenchmarkScene scene)
        {
            if (settings.SurfaceEdgeWidths == null || settings.SurfaceEdgeWidths.Count == 0 || pass.GroundFxOnly) yield break;
            ProjectB.Elements.SurfaceVisuals surfaces = waveManager.Elemental?.SurfaceVisuals;
            if (surfaces == null) yield break;
            if (surfaces.AliveCount == 0)
            {
                float start = Time.time;
                float realStart = Time.realtimeSinceStartup;
                while (surfaces.AliveCount == 0 && Time.time - start < SURFACE_EDGE_WAIT_SECONDS
                    && Time.realtimeSinceStartup - realStart < REAL_TIMEOUT_SECONDS)
                {
                    Maintain();
                    yield return null;
                }
                if (surfaces.AliveCount == 0)
                {
                    Debug.LogWarning($"[VisualBenchmark] {pass.Label} {scene}: no puddle within {SURFACE_EDGE_WAIT_SECONDS:F0} s, no edge shots.");
                    yield break;
                }
                yield return WaitGameSeconds(SURFACE_EDGE_GROW_SECONDS);
                yield return WaitCleanFrames();
                yield return new WaitForEndOfFrame();
            }
            TakeSurfaceEdgeShots(pass, scene, surfaces);
        }

        private void TakeSurfaceEdgeShots(VisualBenchmarkPass pass, VisualBenchmarkScene scene,
            ProjectB.Elements.SurfaceVisuals surfaces)
        {
            try
            {
                for (int i = 0; i < settings.SurfaceEdgeWidths.Count; i++)
                {
                    float width = settings.SurfaceEdgeWidths[i];
                    surfaces.SetEdgeOverride(width, -1f, settings.SurfaceEdgeRim);
                    TakeShot(pass, scene, VisualBenchmarkSettings.EdgeFolder(pass, width), cameraOnly: true);
                }
            }
            finally
            {
                surfaces.ClearEdgeOverride();
            }
        }

        /// <summary>The camera (and its stack) rendered into a texture now: the scene without the overlay HUD.</summary>
        private static Texture2D RenderCamera(Camera cam, int width, int height)
        {
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request))
            {
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
            }
            else
            {
                RenderTexture target = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = target;
            }
            RenderTexture active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        private void TakeShot(VisualBenchmarkPass pass, VisualBenchmarkScene scene, string variant, string fileName = null,
            bool cameraOnly = false)
        {
            Camera cam = cameraController != null ? cameraController.GetComponent<Camera>() : Camera.main;
            var shot = new VisualBenchmarkCapture
            {
                Pass = pass.Label,
                Variant = variant,
                Scene = scene,
                Fov = cam != null ? cam.fieldOfView : 0f,
                ScreenWidth = Screen.width,
                ScreenHeight = Screen.height,
                Alive = waveManager.EnemiesAlive,
                DamageNumbers = vfx != null ? vfx.ActiveDamageNumberCount : 0
            };
            shot.HasHero = VisualBenchmarkReport.TryGetScreenRect(cam, heroHealth.transform, out shot.HeroRect);
            EnemyBase boss = FindBoss();
            shot.HasBoss = boss != null && VisualBenchmarkReport.TryGetScreenRect(cam, boss.transform, out shot.BossRect);
            shot.BossOnScreen = shot.HasBoss && shot.BossRect.Overlaps(new Rect(0f, 0f, Screen.width, Screen.height));

            if (settings.CaptureScreenshots)
            {
                string dir = fileName == null ? Path.Combine(settings.OutputDirectory, shot.Variant) : settings.OutputDirectory;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, (fileName ?? VisualBenchmarkSettings.SceneFileName(scene)) + ".png");
                Texture2D tex = cameraOnly && cam != null
                    ? RenderCamera(cam, Screen.width, Screen.height)
                    : ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
                shot.FilePath = path;
            }
            report.AddCapture(shot);
        }

        private EnemyBase FindBoss()
        {
            if (waveManager == null) return null;
            foreach (var enemy in waveManager.ActiveEnemies)
            {
                if (enemy != null && !enemy.IsDead && enemy.IsBoss) return enemy;
            }
            return null;
        }
    }
}
#endif
