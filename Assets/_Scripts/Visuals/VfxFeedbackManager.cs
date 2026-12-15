using UnityEngine;
using Unity.Profiling;
using UnityEngine.Pool;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Player;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Centralized gameplay juice/feedback manager:
    /// - Pooled floating damage numbers (zero combat GC)
    /// - Single shared ParticleSystem using Emit(EmitParams, count) for 1-draw-call bursts
    /// - AudioManager SFX & gameplay music triggers
    /// - CameraController screen shake triggers
    /// </summary>
    public class VfxFeedbackManager : MonoBehaviour
    {
        [Header("Materials")]
        [SerializeField] private Material burstParticleMaterial;

        private GameEventBus eventBus;
        private AudioManager audioManager;
        private CameraController cameraController;
        private HeroHealth heroHealth;
        private HeroUltimate heroUltimate;
        private GameManager gameManager;

        private Camera mainCamera;
        private IObjectPool<DamageNumberItem> textPopupPool;
        private Canvas textPopupCanvas;
        private ParticleSystem burstParticles;
        private bool isSubscribed;
        private HitFeelConfig hitFeel;
        private HitFeelOptions hitFeelOptions;
        private HitStopService hitStop;
        private DeathDebrisSystem deathDebris;
        private GroundMarkSystem groundMarks;
        private RunLaunchContext launchContext;
        private bool IsAttractMode => launchContext != null && launchContext.IsAttract;

        public bool IsHitStopActive => hitStop?.IsActive == true;

        /// <summary>Hard cap of floating damage numbers on screen (the configured limit is ≤ this, default 30).</summary>
        public const int MAX_ACTIVE_DAMAGE_NUMBERS = DamageNumberConfig.HARD_MAX_ACTIVE;
        /// <summary>Sprint 19.1b: rare localized text popups (heal, shards, SECOND WIND, reaction names…) stay on TMP.</summary>
        public const int MAX_ACTIVE_TEXT_POPUPS = 12;
        private readonly System.Collections.Generic.List<DamageNumberItem> activeTextPopups =
            new System.Collections.Generic.List<DamageNumberItem>(MAX_ACTIVE_TEXT_POPUPS);
        private System.Action<DamageNumberItem> cachedTextPopupReleaseHandler;

        // Sprint 19.1b / 19.3: TMP-free damage numbers — per-target aggregation → display model → one dynamic mesh.
        private DamageNumberConfig damageNumberConfig;
        private DamageNumberSettings damageNumberSettings;
        private DamageNumberAggregator damageAggregator;
        private DamageNumberDisplayModel damageDisplay;
        private DamageNumberRenderer damageRenderer;
        private System.Action<DamageNumberMode> cachedModeChangedHandler;

        private static readonly string[] CachedShrineProgressStrings =
        {
            "SHRINE: 0/6",
            "SHRINE: 1/6",
            "SHRINE: 2/6",
            "SHRINE: 3/6",
            "SHRINE: 4/6",
            "SHRINE: 5/6",
            "SHRINE: 6/6"
        };
        // A burst adds up every enemy its barrels hit: up to the enemy cap.
        private static readonly string[] CachedBoomLabels = new string[301];
        private readonly BoomLabelTally boomTally = new BoomLabelTally();
        private const string CachedShrineStartText = "CHALLENGE! Defeat 6 Elites!";
        private const string CachedShrineCompleteText = "SHRINE CLEARED! +100 Coins";

        /// <summary>Floating damage numbers currently on screen (read by Visual Benchmark).</summary>
        public int ActiveDamageNumberCount => damageDisplay != null ? damageDisplay.Count : 0;
        /// <summary>TMP text popups currently on screen.</summary>
        public int ActiveTextPopupCount => activeTextPopups.Count;

        // Sprint 21.7e: reaction labels in the world (own pool of 8 on the popup canvas).
        private ReactionLabelService reactionLabels;

        /// <summary>Reaction labels (null in the menu background and before initialisation).</summary>
        public ReactionLabelService ReactionLabels => reactionLabels;
        public DamageNumberMode DamageNumberMode => damageDisplay != null ? damageDisplay.Mode : DamageNumberMode.Compact;
        public DamageNumberDisplayModel DamageNumberDisplay => damageDisplay;
        public DamageNumberRenderer DamageNumberRendererForTests => damageRenderer;

        private static readonly Color DeathColorNormal = new Color(0.95f, 0.35f, 0.28f, 1f);
        private static readonly Color DeathColorElite = new Color(0.75f, 0.22f, 0.95f, 1f);
        private static readonly Color DeathColorJuggernaut = new Color(0.96f, 0.72f, 0.18f, 1f);
        private static readonly Color DeathColorHasteAura = new Color(0.24f, 0.88f, 1f, 1f);
        private static readonly Color DeathColorBoss = new Color(1f, 0.72f, 0.15f, 1f);
        private static readonly Color ExploderPrimaryColor = new Color(1f, 0.24f, 0.16f, 1f);
        private static readonly Color ExploderSecondaryColor = new Color(1f, 0.76f, 0.2f, 1f);
        private static readonly Color FrostPrimaryColor = new Color(0.45f, 0.92f, 1f, 1f);
        private static readonly Color FrostSecondaryColor = new Color(0.88f, 0.98f, 1f, 1f);
        private static readonly Color XpSparkColor = new Color(0.32f, 1f, 0.45f, 1f);
        private static readonly Color CoinSparkColor = new Color(1f, 0.86f, 0.2f, 1f);
        private static readonly Color LevelUpColor = new Color(1f, 0.92f, 0.35f, 1f);
        private static readonly Color ShieldUltColor = new Color(0.28f, 0.88f, 1f, 1f);
        private static readonly Color MeteorUltColor = new Color(1f, 0.48f, 0.14f, 1f);
        private static readonly Color FireballPrimaryColor = new Color(1f, 0.45f, 0.12f, 1f);
        private static readonly Color FireballSecondaryColor = new Color(1f, 0.88f, 0.22f, 1f);
        private static readonly Color MeteorPrimaryColor = new Color(1f, 0.25f, 0.12f, 1f);
        private static readonly Color MeteorSecondaryColor = new Color(1f, 0.85f, 0.2f, 1f);
        private static readonly Color SecretPickupColor = new Color(0.88f, 0.4f, 1f, 1f);
        private static readonly Color SecretRewardTextColor = new Color(1f, 0.9f, 0.32f, 1f);
        private static readonly Color AccentGoldColor = new Color(1f, 0.84f, 0.2f, 1f);
        private static readonly Color SeismicPrimaryColor = new Color(0.92f, 0.58f, 0.16f, 1f);
        private static readonly Color SeismicSecondaryColor = new Color(0.68f, 0.44f, 0.22f, 1f);
        private static readonly Color ArrowRainPrimaryColor = new Color(0.32f, 0.95f, 0.45f, 1f);
        private static readonly Color ArrowRainSecondaryColor = new Color(0.95f, 0.88f, 0.28f, 1f);
        private static readonly Color SoulNovaPrimaryColor = new Color(0.28f, 0.92f, 1f, 1f);
        private static readonly Color SoulNovaSecondaryColor = new Color(0.62f, 0.34f, 1f, 1f);
        private static readonly Color SoulHealTextColor = new Color(0.38f, 1f, 0.55f, 1f);
        private static readonly Color EnemyHealPrimaryColor = new Color(0.30f, 1f, 0.42f, 1f);
        private static readonly Color EnemyHealSecondaryColor = new Color(0.75f, 1f, 0.55f, 1f);
        private static readonly Color BarrelPrimaryColor = new Color(1f, 0.42f, 0.12f, 1f);
        private static readonly Color BarrelSecondaryColor = new Color(1f, 0.88f, 0.2f, 1f);
        private static readonly Color VacuumPrimaryColor = new Color(0.25f, 0.95f, 1f, 1f);
        private static readonly Color VacuumSecondaryColor = new Color(1f, 0.35f, 0.85f, 1f);
        private static readonly Color ShrineStartColor = new Color(1f, 0.24f, 0.36f, 1f);
        private static readonly Color ShrineCompleteColor = new Color(1f, 0.86f, 0.24f, 1f);
        private static readonly Color OverdriveGoldColor = new Color(1f, 0.85f, 0.2f, 1f);
        private static readonly Color AwakenedCyanColor = new Color(0.35f, 0.96f, 1f, 1f);
        private static readonly Color MythicMagentaColor = new Color(0.95f, 0.36f, 1f, 1f);
        private static readonly Color SteamWhiteColor = new Color(0.92f, 0.98f, 1f, 1f);
        private static readonly Color ComboTextColor = new Color(1f, 0.68f, 0.16f, 1f);
        private static readonly Color BlockedDamageColor = new Color(0.68f, 0.78f, 0.88f, 1f);
        private static readonly Color DemonEnrageColor = new Color(1f, 0.18f, 0.14f, 1f);
        private static readonly Color BossShardColor = new Color(0.78f, 0.55f, 1f, 1f);
        private static readonly Color DecoyShadowColor = new Color(0.55f, 0.3f, 0.95f, 1f);
        private static readonly string[] CachedShardLabels = BuildShardLabels();

        private static string[] BuildShardLabels()
        {
            var labels = new string[11];
            for (int i = 0; i < labels.Length; i++) labels[i] = i == 1 ? "+1 BOSS SHARD" : $"+{i} BOSS SHARDS";
            return labels;
        }

        private BarrelConfig barrelConfig;

        private GroundFxSystem groundFx;

        public void Construct(
            GameEventBus eventBus,
            AudioManager audioManager = null,
            CameraController cameraController = null,
            HeroHealth heroHealth = null,
            HeroUltimate heroUltimate = null,
            GameManager gameManager = null,
            BarrelConfig barrelConfig = null,
            DamageNumberConfig damageNumberConfig = null,
            DamageNumberSettings damageNumberSettings = null,
            GroundFxSystem groundFx = null,
            HitFeelConfig hitFeel = null,
            HitFeelOptions hitFeelOptions = null,
            HitStopService hitStop = null,
            DeathDebrisSystem deathDebris = null,
            GroundMarkSystem groundMarks = null,
            RunLaunchContext launchContext = null)
        {
            this.barrelConfig = barrelConfig;
            this.groundFx = groundFx;
            this.hitFeel = hitFeel ?? HitFeelConfig.Default;
            this.hitFeelOptions = hitFeelOptions ?? HitFeelOptions.Current;
            this.hitStop = hitStop;
            this.deathDebris = deathDebris;
            this.groundMarks = groundMarks;
            this.launchContext = launchContext;
            if (damageNumberConfig != null) this.damageNumberConfig = damageNumberConfig;
            if (damageNumberSettings != null)
            {
                UnsubscribeDamageNumberMode();
                this.damageNumberSettings = damageNumberSettings;
            }
            this.eventBus = eventBus;
            this.audioManager = audioManager;
            this.cameraController = cameraController;
            this.heroHealth = heroHealth;
            this.heroUltimate = heroUltimate;
            this.gameManager = gameManager;
        }

        [Inject]
        private void InjectFromContainer(IObjectResolver resolver)
        {
            if (resolver == null) return;
            resolver.TryResolve(out GameEventBus resolvedBus);
            resolver.TryResolve(out AudioManager resolvedAudio);
            resolver.TryResolve(out CameraController resolvedCam);
            resolver.TryResolve(out HeroHealth resolvedHealth);
            resolver.TryResolve(out HeroUltimate resolvedUlt);
            resolver.TryResolve(out GameManager resolvedGm);
            resolver.TryResolve(out BarrelConfig resolvedBarrel);
            resolver.TryResolve(out DamageNumberConfig resolvedDmgCfg);
            resolver.TryResolve(out DamageNumberSettings resolvedDmgSettings);
            resolver.TryResolve(out GroundFxSystem resolvedGroundFx);
            resolver.TryResolve(out HitFeelConfig resolvedHitFeel);
            resolver.TryResolve(out HitFeelOptions resolvedHitFeelOpt);
            resolver.TryResolve(out HitStopService resolvedHitStop);
            resolver.TryResolve(out DeathDebrisSystem resolvedDebris);
            resolver.TryResolve(out GroundMarkSystem resolvedMarks);
            resolver.TryResolve(out RunLaunchContext resolvedLaunch);
            Construct(resolvedBus, resolvedAudio, resolvedCam, resolvedHealth, resolvedUlt, resolvedGm,
                resolvedBarrel, resolvedDmgCfg, resolvedDmgSettings, resolvedGroundFx, resolvedHitFeel,
                resolvedHitFeelOpt, resolvedHitStop, resolvedDebris, resolvedMarks, resolvedLaunch);
        }

        private void Start()
        {
            EnsureInitialized();
            if (!IsAttractMode)
            {
                audioManager?.PlayMusic(MusicType.Gameplay);
            }
        }

        public void EnsureInitialized()
        {
            if (mainCamera == null)
            {
                mainCamera = cameraController != null
                    ? cameraController.GetComponent<Camera>()
                    : Camera.main;
                if (mainCamera == null) mainCamera = Camera.main;
            }

            if (!IsAttractMode && textPopupPool == null)
            {
                InitializeTextPopupPool();
            }

            if (!IsAttractMode && damageDisplay == null)
            {
                InitializeDamageNumbers();
            }

            if (burstParticles == null)
            {
                InitializeBurstParticles();
            }

            Subscribe();
        }

        private void Update()
        {
            if (damageDisplay != null) TickDamageNumberModel(Time.deltaTime);
            reactionLabels?.Tick(Time.deltaTime, mainCamera);
        }

        private void LateUpdate()
        {
            // Hide floating numbers while any modal UI (pause / level-up / game over) is open.
            bool shouldShow = gameManager == null || gameManager.CurrentState == GameState.Playing;
            if (textPopupCanvas != null && textPopupCanvas.enabled != shouldShow)
            {
                textPopupCanvas.enabled = shouldShow;
            }

            if (shouldShow) DrawDamageNumbers();
            else damageRenderer?.Hide();
        }

        private void OnDisable()
        {
            hitStop?.Cancel();
        }

        private void OnDestroy()
        {
            hitStop?.Cancel();
            Unsubscribe();
            UnsubscribeDamageNumberMode();
            activeTextPopups.Clear();
            reactionLabels?.Dispose();
            reactionLabels = null;
            damageRenderer?.Dispose();
            damageRenderer = null;
        }

        // ------------------------------------------------------------------ damage numbers (19.1b / 19.3)

        private void InitializeDamageNumbers()
        {
            if (damageNumberConfig == null)
            {
                damageNumberConfig = Resources.Load<DamageNumberConfig>(DamageNumberConfig.DEFAULT_RESOURCE_PATH);
            }

            damageDisplay = new DamageNumberDisplayModel(damageNumberConfig);
            damageAggregator = new DamageNumberAggregator { Sink = damageDisplay };
            damageAggregator.Configure(damageNumberConfig);
            damageRenderer = new DamageNumberRenderer(damageNumberConfig);
            if (!damageRenderer.IsReady && Application.isPlaying)
            {
                Debug.LogWarning("[VfxFeedbackManager] DamageNumberConfig has no font atlas or material; damage numbers will not be drawn.");
            }

            damageNumberSettings ??= DamageNumberSettings.Current;
            ApplyDamageNumberMode(damageNumberSettings.Mode);
            cachedModeChangedHandler ??= ApplyDamageNumberMode;
            damageNumberSettings.ModeChanged -= cachedModeChangedHandler;
            damageNumberSettings.ModeChanged += cachedModeChangedHandler;
        }

        private void UnsubscribeDamageNumberMode()
        {
            if (damageNumberSettings != null && cachedModeChangedHandler != null)
            {
                damageNumberSettings.ModeChanged -= cachedModeChangedHandler;
            }
        }

        /// <summary>Applies a display mode at once (Off clears numbers on screen and open windows).</summary>
        public void ApplyDamageNumberMode(DamageNumberMode mode)
        {
            if (damageDisplay == null) return;
            damageDisplay.Mode = mode;
            if (mode == DamageNumberMode.Off)
            {
                damageAggregator?.Clear();
                damageDisplay.Clear();
            }
        }

        /// <summary>Advances damage numbers and the TMP text popups (tests; in play popups tick themselves).</summary>
        public void TickDamageNumbers(float deltaTime)
        {
            TickDamageNumberModel(deltaTime);
            reactionLabels?.Tick(deltaTime, mainCamera);

            for (int i = activeTextPopups.Count - 1; i >= 0; i--)
            {
                if (i >= activeTextPopups.Count) continue;
                var item = activeTextPopups[i];
                if (item != null)
                {
                    item.Tick(deltaTime);
                }
            }
        }

        private void TickDamageNumberModel(float deltaTime)
        {
            if (damageDisplay != null)
            {
                if (heroHealth != null)
                {
                    damageDisplay.HasHero = true;
                    damageDisplay.HeroPosition = heroHealth.transform.position;
                }
                else
                {
                    damageDisplay.HasHero = false;
                }

                if (mainCamera != null)
                {
                    Transform camTransform = mainCamera.transform;
                    damageDisplay.CameraRight = camTransform.right;
                    damageDisplay.CameraForward = camTransform.forward;
                    if (mainCamera.orthographic) damageDisplay.ClearScreen();
                    else damageDisplay.SetScreen(mainCamera.projectionMatrix, mainCamera.worldToCameraMatrix, mainCamera.pixelWidth, mainCamera.pixelHeight);
                }
                damageAggregator.Tick(deltaTime);
                damageDisplay.Tick(deltaTime);
            }
        }

        /// <summary>Sprint 21.11: re-applies the damage-number colour style to the numbers on screen and redraws them.</summary>
        public void RestyleDamageNumbers()
        {
            if (damageDisplay == null) return;
            damageDisplay.Restyle();
            DrawDamageNumbers();
        }

        private void DrawDamageNumbers()
        {
            if (damageRenderer == null || !damageRenderer.IsReady || damageDisplay == null || mainCamera == null) return;

            Transform camTransform = mainCamera.transform;
            float screenH = mainCamera.pixelHeight;
            float shortSide = Mathf.Min(mainCamera.pixelWidth, mainCamera.pixelHeight);
            damageRenderer.Build(
                damageDisplay,
                camTransform.position,
                camTransform.rotation,
                mainCamera.fieldOfView,
                mainCamera.orthographic,
                mainCamera.orthographicSize,
                screenH,
                shortSide);
            damageRenderer.Render(mainCamera);
        }

        public bool TryTriggerHitStop(float duration = 0.03f)
        {
            return heroHealth != null && TryTriggerHitStop(duration, heroHealth.transform.position);
        }

        private bool TryTriggerHitStop(float duration, Vector3 position) =>
            Application.isPlaying && hitStop?.TryTrigger(duration, position, mainCamera) == true;

        private void InitializeTextPopupPool()
        {
            cachedTextPopupReleaseHandler = HandleTextPopupReleased;

            var canvasGo = new GameObject("TextPopupCanvas");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Below the main UI canvas (order 0) so HUD, pause, level-up and game-over panels always cover the numbers.
            canvas.sortingOrder = -10;
            textPopupCanvas = canvas;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0f;
            // Sprint 14.1: same Portrait/Landscape reference + short-side match as the scene canvases.
            canvasGo.AddComponent<ProjectB.UI.AdaptiveCanvasScaler>();
            // Popups and reaction labels all switch off between bursts: keep the canvas registered so a burst allocates nothing.
            ProjectB.UI.GraphicRegistryAnchor.AddTo(canvasGo.transform);

            textPopupPool = new ObjectPool<DamageNumberItem>(
                createFunc: () =>
                {
                    var go = new GameObject("TextPopup", typeof(RectTransform));
                    go.transform.SetParent(canvasGo.transform, false);
                    var rt = (RectTransform)go.transform;
                    rt.sizeDelta = new Vector2(520f, 90f);

                    var tmp = go.AddComponent<TextMeshProUGUI>();
                    tmp.alignment = TextAlignmentOptions.Center;
                    tmp.fontSize = TEXT_POPUP_FONT_SIZE;
                    tmp.textWrappingMode = TextWrappingModes.NoWrap;
                    tmp.raycastTarget = false;

                    // Sprint 13: shared "Number" preset (hard drop shadow) from UiTheme — one material for every
                    // damage number instead of a per-text outline instance, so they batch.
                    ProjectB.UI.UiTheme theme = ProjectB.UI.UiTheme.Current;
                    if (theme.displayFont != null && theme.numberMaterial != null)
                    {
                        tmp.font = theme.displayFont;
                        tmp.fontSharedMaterial = theme.numberMaterial;
                    }
                    else
                    {
                        tmp.fontStyle = FontStyles.Bold;
                        tmp.outlineWidth = 0.22f;
                        tmp.outlineColor = new Color32(10, 10, 14, 220);
                    }
                    tmp.text = "00000!"; // Pre-allocate internal TMP char buffer at pool creation time

                    var item = go.AddComponent<DamageNumberItem>();
                    item.SetTextMesh(tmp);
                    item.SetReleaseCallback(cachedTextPopupReleaseHandler);
                    return item;
                },
                actionOnGet: item => item.gameObject.SetActive(true),
                actionOnRelease: item => item.gameObject.SetActive(false),
                actionOnDestroy: item =>
                {
                    if (item != null)
                    {
                        if (Application.isPlaying) Destroy(item.gameObject);
                        else DestroyImmediate(item.gameObject);
                    }
                },
                collectionCheck: false,
                defaultCapacity: MAX_ACTIVE_TEXT_POPUPS,
                maxSize: MAX_ACTIVE_TEXT_POPUPS);

            // Pre-warm all pooled DamageNumberItems upfront so combat never instantiates TextMeshProUGUI
            var prewarmBuffer = new DamageNumberItem[MAX_ACTIVE_TEXT_POPUPS];
            for (int i = 0; i < MAX_ACTIVE_TEXT_POPUPS; i++)
            {
                prewarmBuffer[i] = textPopupPool.Get();
            }
            for (int i = 0; i < MAX_ACTIVE_TEXT_POPUPS; i++)
            {
                textPopupPool.Release(prewarmBuffer[i]);
            }

            reactionLabels = new ReactionLabelService(canvasGo.transform, ReactionConfig.Default);
        }

        private void HandleTextPopupReleased(DamageNumberItem item)
        {
            activeTextPopups.Remove(item);
        }

        private DamageNumberItem AcquireTextPopupItem()
        {
            if (IsAttractMode || textPopupPool == null) return null;

            if (activeTextPopups.Count >= MAX_ACTIVE_TEXT_POPUPS)
            {
                DamageNumberItem oldest = activeTextPopups[0];
                if (oldest != null)
                {
                    oldest.ReturnToPool();
                }
                else
                {
                    activeTextPopups.RemoveAt(0);
                }
            }

            DamageNumberItem item = textPopupPool.Get();
            if (item != null)
            {
                activeTextPopups.Add(item);
            }
            return item;
        }

        private void InitializeBurstParticles()
        {
            var psGo = new GameObject("SharedBurstParticles");
            psGo.transform.SetParent(transform, false);

            burstParticles = psGo.AddComponent<ParticleSystem>();
            var main = burstParticles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.gravityModifier = 0.65f;
            main.maxParticles = 400;

            var emission = burstParticles.emission;
            emission.enabled = false;

            var shape = burstParticles.shape;
            shape.enabled = false;

            var sizeOverLifetime = burstParticles.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            AnimationCurve curve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, curve);

            var psRenderer = psGo.GetComponent<ParticleSystemRenderer>();
            if (psRenderer != null)
            {
                psRenderer.renderMode = ParticleSystemRenderMode.Mesh;
                // Cubes for crisp voxel-style debris bursts.
                if (burstParticleMaterial != null)
                {
                    psRenderer.sharedMaterial = burstParticleMaterial;
                }
                else
                {
                    GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    psRenderer.sharedMaterial = tempCube.GetComponent<MeshRenderer>().sharedMaterial;
                    if (Application.isPlaying) Destroy(tempCube);
                    else DestroyImmediate(tempCube);
                }
                psRenderer.mesh = ParticleCubeMesh.For(psRenderer.sharedMaterial);
                psRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psRenderer.receiveShadows = false;
                psRenderer.enableGPUInstancing = true;
            }
        }

        private void Subscribe()
        {
            if (isSubscribed) return;
            isSubscribed = true;

            if (eventBus != null)
            {
                eventBus.Subscribe<EnemyDamagedEvent>(OnEnemyDamaged);
                eventBus.Subscribe<EnemyDiedEvent>(OnEnemyDied);
                eventBus.Subscribe<UltimateActivatedEvent>(OnUltimateActivated);
                eventBus.Subscribe<XpCollectedEvent>(OnXpCollected);
                eventBus.Subscribe<CoinCollectedEvent>(OnCoinCollected);
                eventBus.Subscribe<HeroLeveledUpEvent>(OnHeroLeveledUp);
                eventBus.Subscribe<BossSpawnedEvent>(OnBossSpawned);
                eventBus.Subscribe<SecretItemCollectedEvent>(OnSecretItemCollected);
                eventBus.Subscribe<FireballExplodedEvent>(OnFireballExploded);
                eventBus.Subscribe<MeteorImpactEvent>(OnMeteorImpact);
                eventBus.Subscribe<SeismicSlamEvent>(OnSeismicSlam);
                eventBus.Subscribe<EnemyExplodedEvent>(OnEnemyExploded);
                eventBus.Subscribe<FrostLichNovaEvent>(OnFrostLichNova);
                eventBus.Subscribe<ArrowRainWaveEvent>(OnArrowRainWave);
                eventBus.Subscribe<SoulNovaCastEvent>(OnSoulNovaCast);
                eventBus.Subscribe<BarrelExplodedEvent>(OnBarrelExploded);
                eventBus.Subscribe<BarrelIgnitedEvent>(OnBarrelIgnited);
                eventBus.Subscribe<ReactionTriggeredEvent>(OnReactionTriggered);
                eventBus.Subscribe<SurfaceReactionBurstEvent>(OnSurfaceReactionBurst);
                eventBus.Subscribe<VacuumMagnetCollectedEvent>(OnVacuumMagnetCollected);
                eventBus.Subscribe<ChallengeShrineEvent>(OnChallengeShrine);
                eventBus.Subscribe<ShieldShockwaveEvent>(OnShieldShockwave);
                eventBus.Subscribe<AbilityOverdriveEvent>(OnAbilityOverdrive);
                eventBus.Subscribe<ComboMilestoneEvent>(OnComboMilestone);
                eventBus.Subscribe<BossDefeatedEvent>(OnBossDefeated);
                eventBus.Subscribe<AbilitySfxEvent>(OnAbilitySfx);
                eventBus.Subscribe<RunEventStartedEvent>(OnRunEventStarted);
                eventBus.Subscribe<RunEventEndedEvent>(OnRunEventEnded);
                eventBus.Subscribe<RunMutatorStartedEvent>(OnRunMutatorStarted);
                eventBus.Subscribe<RunMutatorEndedEvent>(OnRunMutatorEnded);
                eventBus.Subscribe<EnemySummonHealEvent>(OnEnemySummonHeal);
                eventBus.Subscribe<EnemyHealedEvent>(OnEnemyHealed);
                eventBus.Subscribe<DemonLordEnragedEvent>(OnDemonLordEnraged);
                eventBus.Subscribe<BossFootstepEvent>(OnBossFootstep);
                eventBus.Subscribe<BossEnragedEvent>(OnBossEnraged);
                eventBus.Subscribe<AbilityVfxEvent>(OnAbilityVfx);
                eventBus.Subscribe<BossShardsGainedEvent>(OnBossShardsGained);
                eventBus.Subscribe<SecondWindTriggeredEvent>(OnSecondWind);
                eventBus.Subscribe<EnemySplitEvent>(OnEnemySplit);
                eventBus.Subscribe<FrostWispZoneSpawnedEvent>(OnFrostWispZoneSpawned);
                eventBus.Subscribe<SiegeShellBrokenEvent>(OnSiegeShellBroken);
                eventBus.Subscribe<HeroHealedEvent>(OnHeroHealed);
            }

            if (heroHealth != null)
            {
                heroHealth.OnDamageTaken += OnHeroDamaged;
            }

            if (heroUltimate != null)
            {
                heroUltimate.OnStateChanged += OnUltimateStateChanged;
            }
        }

        private void Unsubscribe()
        {
            if (!isSubscribed) return;
            isSubscribed = false;

            if (eventBus != null)
            {
                eventBus.Unsubscribe<EnemyDamagedEvent>(OnEnemyDamaged);
                eventBus.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
                eventBus.Unsubscribe<UltimateActivatedEvent>(OnUltimateActivated);
                eventBus.Unsubscribe<XpCollectedEvent>(OnXpCollected);
                eventBus.Unsubscribe<CoinCollectedEvent>(OnCoinCollected);
                eventBus.Unsubscribe<HeroLeveledUpEvent>(OnHeroLeveledUp);
                eventBus.Unsubscribe<BossSpawnedEvent>(OnBossSpawned);
                eventBus.Unsubscribe<SecretItemCollectedEvent>(OnSecretItemCollected);
                eventBus.Unsubscribe<FireballExplodedEvent>(OnFireballExploded);
                eventBus.Unsubscribe<MeteorImpactEvent>(OnMeteorImpact);
                eventBus.Unsubscribe<SeismicSlamEvent>(OnSeismicSlam);
                eventBus.Unsubscribe<EnemyExplodedEvent>(OnEnemyExploded);
                eventBus.Unsubscribe<FrostLichNovaEvent>(OnFrostLichNova);
                eventBus.Unsubscribe<ArrowRainWaveEvent>(OnArrowRainWave);
                eventBus.Unsubscribe<SoulNovaCastEvent>(OnSoulNovaCast);
                eventBus.Unsubscribe<BarrelExplodedEvent>(OnBarrelExploded);
                eventBus.Unsubscribe<BarrelIgnitedEvent>(OnBarrelIgnited);
                eventBus.Unsubscribe<ReactionTriggeredEvent>(OnReactionTriggered);
                eventBus.Unsubscribe<SurfaceReactionBurstEvent>(OnSurfaceReactionBurst);
                eventBus.Unsubscribe<VacuumMagnetCollectedEvent>(OnVacuumMagnetCollected);
                eventBus.Unsubscribe<ChallengeShrineEvent>(OnChallengeShrine);
                eventBus.Unsubscribe<ShieldShockwaveEvent>(OnShieldShockwave);
                eventBus.Unsubscribe<AbilityOverdriveEvent>(OnAbilityOverdrive);
                eventBus.Unsubscribe<ComboMilestoneEvent>(OnComboMilestone);
                eventBus.Unsubscribe<BossDefeatedEvent>(OnBossDefeated);
                eventBus.Unsubscribe<AbilitySfxEvent>(OnAbilitySfx);
                eventBus.Unsubscribe<RunEventStartedEvent>(OnRunEventStarted);
                eventBus.Unsubscribe<RunEventEndedEvent>(OnRunEventEnded);
                eventBus.Unsubscribe<RunMutatorStartedEvent>(OnRunMutatorStarted);
                eventBus.Unsubscribe<RunMutatorEndedEvent>(OnRunMutatorEnded);
                eventBus.Unsubscribe<EnemySummonHealEvent>(OnEnemySummonHeal);
                eventBus.Unsubscribe<EnemyHealedEvent>(OnEnemyHealed);
                eventBus.Unsubscribe<DemonLordEnragedEvent>(OnDemonLordEnraged);
                eventBus.Unsubscribe<BossFootstepEvent>(OnBossFootstep);
                eventBus.Unsubscribe<BossEnragedEvent>(OnBossEnraged);
                eventBus.Unsubscribe<AbilityVfxEvent>(OnAbilityVfx);
                eventBus.Unsubscribe<BossShardsGainedEvent>(OnBossShardsGained);
                eventBus.Unsubscribe<SecondWindTriggeredEvent>(OnSecondWind);
                eventBus.Unsubscribe<EnemySplitEvent>(OnEnemySplit);
                eventBus.Unsubscribe<FrostWispZoneSpawnedEvent>(OnFrostWispZoneSpawned);
                eventBus.Unsubscribe<SiegeShellBrokenEvent>(OnSiegeShellBroken);
                eventBus.Unsubscribe<HeroHealedEvent>(OnHeroHealed);
            }

            if (heroHealth != null)
            {
                heroHealth.OnDamageTaken -= OnHeroDamaged;
            }

            if (heroUltimate != null)
            {
                heroUltimate.OnStateChanged -= OnUltimateStateChanged;
            }
        }

        private static readonly ProfilerMarker DamageNumberMarker = new("EnemyDeath.DamageNumber");
        private static readonly ProfilerMarker DeathVfxMarker = new("EnemyDeath.Vfx");

        private float ComputeWorldSfxScale(Vector3 worldPos, float minFloor = 0f)
        {
            if (audioManager == null) return 0f;
            if (mainCamera == null) return Mathf.Max(minFloor, 1f);
            Vector3 vp = mainCamera.WorldToViewportPoint(worldPos);
            float atten = AudioManager.ComputeViewportAttenuation(
                vp,
                audioManager.OffscreenInnerPadding,
                audioManager.OffscreenOuterPadding,
                audioManager.OffscreenMinVolume);
            if (atten <= 0f) return minFloor;
            return minFloor > 0f ? Mathf.Max(minFloor, atten) : atten;
        }

        private void OnEnemyDamaged(EnemyDamagedEvent evt)
        {
            if (damageAggregator != null && evt.Damage > 0 && damageDisplay.Mode != DamageNumberMode.Off)
            {
                using var sample = DamageNumberMarker.Auto();
                var hit = new DamageHit
                {
                    TargetId = evt.TargetId,
                    Damage = evt.Damage,
                    TargetMaxHp = evt.TargetMaxHp,
                    IsBoss = evt.IsBossOrMiniBoss,
                    IsCrit = evt.IsCrit,
                    IsBlocked = evt.IsBlocked,
                    IsKillingBlow = evt.IsKillingBlow,
                    TargetRadius = evt.TargetRadius,
                    Position = evt.Position,
                    Element = evt.Element
                };
                damageAggregator.AddHit(in hit);
            }

            if (evt.IsBlocked)
            {
                EmitBurst(evt.Position + Vector3.up * 0.7f, BlockedDamageColor, 3, 2.8f, 0.16f);
            }

            // Burning / Poisoned ticks are quiet: no hit sound (Sprint 21.7).
            if (evt.IsStatusDamage) return;

            float worldScale = ComputeWorldSfxScale(evt.Position, evt.IsBossOrMiniBoss ? 0.5f : 0f);
            if (worldScale > 0.001f)
            {
                float hitScale = (evt.IsBlocked ? 0.55f : 1.0f) * worldScale;
                audioManager?.PlaySfx(evt.IsCrit ? SfxType.CritHit : SfxType.Hit, volumeScale: hitScale, randomizePitch: true);
            }
        }

        private void OnEnemyDied(EnemyDiedEvent evt)
        {
            using var sample = DeathVfxMarker.Auto();
            if (!evt.WasBoss && hitFeelOptions?.EffectsEnabled != true)
            {
                int count = evt.WasMiniBoss ? 18 : evt.WasElite ? 12 : 7;
                Color color = evt.WasMiniBoss ? DeathColorBoss :
                    evt.WasElite ? GetEliteDeathColor(evt.EliteArchetype) : DeathColorNormal;
                EmitBurst(evt.Position + Vector3.up * 0.6f, color, count, 5.2f, 0.28f);
            }
            else if (!evt.WasBoss)
            {
                deathDebris?.Enqueue(in evt, mainCamera);
                groundMarks?.OnDeath(in evt, mainCamera);
            }

            if (hitFeel != null)
            {
                float stop = evt.WasBoss ? hitFeel.bossStop : evt.WasMiniBoss ? hitFeel.miniBossStop :
                    evt.WasElite ? hitFeel.eliteStop : 0f;
                if (stop > 0f) TryTriggerHitStop(stop, evt.Position);
            }

            if (evt.WasBoss)
            {
                audioManager?.PlaySfx(SfxType.BossDeath, volumeScale: 1.0f, randomizePitch: false);
            }
            else
            {
                float worldScale = ComputeWorldSfxScale(evt.Position, evt.WasMiniBoss ? 0.5f : 0f);
                bool isHeavy = evt.WasMiniBoss || evt.WasElite || (evt.EnemyData != null && evt.EnemyData.tier == EnemyTier.Heavy);
                if (worldScale > 0.001f)
                {
                    audioManager?.PlaySfx(
                        isHeavy ? SfxType.EnemyDeathHeavy : SfxType.EnemyDeath,
                        volumeScale: (evt.WasMiniBoss ? 1.0f : 0.9f) * worldScale,
                        randomizePitch: true);
                }
                if (evt.WasMiniBoss)
                {
                    cameraController?.Shake(0.26f, 0.2f);
                }
            }
        }

        private static Color GetEliteDeathColor(EliteArchetype archetype)
        {
            return archetype switch
            {
                EliteArchetype.Juggernaut => DeathColorJuggernaut,
                EliteArchetype.HasteAura => DeathColorHasteAura,
                _ => DeathColorElite
            };
        }

        /// <summary>
        /// Times the hero's hit feedback (sound and camera shake) played (tests, Play Mode checks of 22.4d).
        /// </summary>
        public int HeroHitFeedbackCount { get; private set; }

        /// <summary>
        /// The red number, the hit sound and the camera shake of damage to the hero. A status tick plays only what
        /// <see cref="HeroHealth.StatusFeedback"/> allows (<see cref="HeroDamageFeedback"/>, 22.4d).
        /// </summary>
        private void OnHeroDamaged(int amount, HeroDamageKind kind)
        {
            HeroStatusFeedback mode = heroHealth != null ? heroHealth.StatusFeedback : HeroStatusFeedback.Full;
            if (heroHealth != null && damageDisplay != null && amount > 0 && HeroDamageFeedback.ShowsNumber(kind, mode))
            {
                damageDisplay.AddHeroDamage(heroHealth.transform.position, amount);
            }

            if (!HeroDamageFeedback.HitFeel(kind, mode)) return;
            HeroHitFeedbackCount++;
            audioManager?.PlaySfx(SfxType.HeroHit, volumeScale: 0.9f, randomizePitch: true);
            cameraController?.AddHeroHitTrauma();
        }

        private void OnHeroHealed(HeroHealedEvent evt)
        {
            if (heroHealth == null || evt.Amount <= 0) return;
            Vector3 heroPos = heroHealth.transform.position;
            EmitBurst(heroPos + Vector3.up * 0.95f, SoulHealTextColor, 5, 2.8f, 0.16f);
            if (textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(heroPos, DamageNumberItem.GetCachedHealText(evt.Amount), SoulHealTextColor, 1.0f, 1.2f, mainCamera, textPopupPool);
            }
        }

        private void OnXpCollected(XpCollectedEvent _)
        {
            if (heroHealth != null)
            {
                EmitBurst(heroHealth.transform.position + Vector3.up * 0.8f, XpSparkColor, 3, 3.2f, 0.18f);
            }
            audioManager?.PlaySfx(SfxType.XpPickup, volumeScale: 1.0f, randomizePitch: true);
        }

        private void OnCoinCollected(CoinCollectedEvent _)
        {
            if (heroHealth != null)
            {
                EmitBurst(heroHealth.transform.position + Vector3.up * 0.9f, CoinSparkColor, 4, 3.6f, 0.2f);
            }
            audioManager?.PlaySfx(SfxType.CoinPickup, volumeScale: 1.0f, randomizePitch: true);
        }

        private void OnHeroLeveledUp(HeroLeveledUpEvent _)
        {
            if (heroHealth != null)
            {
                EmitBurst(heroHealth.transform.position + Vector3.up * 0.8f, LevelUpColor, 22, 6.8f, 0.32f);
            }
            audioManager?.PlaySfx(SfxType.LevelUp, volumeScale: 0.9f, randomizePitch: false);
        }

        private void OnBossSpawned(BossSpawnedEvent evt)
        {
            if (!evt.IsMiniBoss && !IsAttractMode)
            {
                audioManager?.PlayMusic(MusicType.Boss);
                if (evt.Boss != null) return;
            }
            audioManager?.PlaySfx(SfxType.BossSpawn, volumeScale: evt.IsMiniBoss ? 0.75f : 1.0f, randomizePitch: false);
            cameraController?.Shake(evt.IsMiniBoss ? 0.22f : 0.42f, evt.IsMiniBoss ? 0.2f : 0.35f);
        }

        private void OnBossDefeated(BossDefeatedEvent evt)
        {
            if (!evt.IsMiniBoss && !IsAttractMode)
            {
                audioManager?.PlayMusic(MusicType.Gameplay);
            }
        }

        private void OnAbilitySfx(AbilitySfxEvent evt)
        {
            audioManager?.PlaySfx(evt.SfxType, volumeScale: evt.VolumeScale, randomizePitch: true);
        }

        private void OnRunEventStarted(RunEventStartedEvent evt)
        {
            Vector3 heroPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            Color accent = ProjectB.UI.RunEventBannerUI.GetEventAccentColor(evt.EventType);
            EmitExplosionRing(heroPos + Vector3.up * 0.7f, 2.8f, accent, LevelUpColor, 5.8f, 0.28f, GroundFxPalette.Gold);
            audioManager?.PlaySfx(evt.EventType == RunEventType.GoldGoblin ? SfxType.ComboMilestone : SfxType.ShrineStart, volumeScale: 0.9f, randomizePitch: false);
            cameraController?.Shake(0.2f, 0.14f);
        }

        private void OnRunEventEnded(RunEventEndedEvent evt)
        {
            if (!evt.Completed) return;
            Color accent = ProjectB.UI.RunEventBannerUI.GetEventAccentColor(evt.EventType);
            EmitExplosionRing(evt.RewardPosition + Vector3.up * 0.6f, 2.6f, accent, CoinSparkColor, 6.0f, 0.3f, GroundFxPalette.Gold);
            audioManager?.PlaySfx(SfxType.Fanfare, volumeScale: 0.85f, randomizePitch: false);
        }

        private void OnRunMutatorStarted(RunMutatorStartedEvent evt)
        {
            Vector3 heroPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            Color accent = ProjectB.UI.RunEventBannerUI.GetMutatorAccentColor(evt.MutatorType);
            EmitExplosionRing(heroPos + Vector3.up * 0.7f, 3.0f, accent, LevelUpColor, 5.8f, 0.28f, GroundFxPalette.Gold);
            audioManager?.PlaySfx(SfxType.ShrineStart, volumeScale: 0.9f, randomizePitch: false);
            cameraController?.Shake(0.18f, 0.14f);
        }

        private void OnRunMutatorEnded(RunMutatorEndedEvent evt)
        {
            if (!evt.Completed) return;
            Vector3 heroPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            Color accent = ProjectB.UI.RunEventBannerUI.GetMutatorAccentColor(evt.MutatorType);
            EmitExplosionRing(heroPos + Vector3.up * 0.6f, 2.4f, accent, CoinSparkColor, 5.2f, 0.24f, GroundFxPalette.Gold);
        }

        private void OnEnemySummonHeal(EnemySummonHealEvent evt)
        {
            // Small green + purple spark on the healer itself; beams to targets come from EnemyHealedEvent.
            EmitBurst(evt.Position + Vector3.up * 1.4f, EnemyHealPrimaryColor, 10, 3.2f, 0.3f);
            EmitBurst(evt.Position + Vector3.up * 0.8f, SoulNovaSecondaryColor, 4, 3.0f, 0.26f);
        }

        private void OnEnemyHealed(EnemyHealedEvent evt)
        {
            // Beam of green motes from the healer to the healed enemy, then a "+" burst on the target.
            Vector3 from = evt.SourcePosition + Vector3.up * 1.3f;
            Vector3 to = evt.TargetPosition + Vector3.up * (evt.TargetIsBoss ? 1.8f : 1.0f);
            EmitHealBeam(from, to, evt.TargetIsBoss ? 12 : 7, evt.TargetIsBoss ? 0.34f : 0.26f);
            EmitBurst(to, EnemyHealPrimaryColor, evt.TargetIsBoss ? 14 : 6, 2.6f, evt.TargetIsBoss ? 0.34f : 0.24f);

            if (evt.TargetIsBoss && evt.Amount > 0 && textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.TargetPosition + Vector3.up * 1.2f, DamageNumberItem.GetCachedHealText(evt.Amount), EnemyHealPrimaryColor, 1.35f, 1.2f, mainCamera, textPopupPool);
            }
        }

        private void EmitHealBeam(Vector3 from, Vector3 to, int count, float size)
        {
            if (burstParticles == null || count <= 0) return;

            var emitParams = new ParticleSystem.EmitParams { startSize = size };
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count;
                Vector3 pos = Vector3.Lerp(from, to, t);
                pos.y += Mathf.Sin(t * Mathf.PI) * 0.8f; // slight arc
                emitParams.position = pos;
                emitParams.velocity = new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0.8f, 1.6f), Random.Range(-0.3f, 0.3f));
                emitParams.startColor = (i & 1) == 0 ? EnemyHealPrimaryColor : EnemyHealSecondaryColor;
                burstParticles.Emit(emitParams, 1);
            }
        }


        private void OnAbilityVfx(AbilityVfxEvent evt)
        {
            Vector3 p = evt.Position;
            switch (evt.VfxType)
            {
                case AbilityVfxType.SkyfallTelegraph:
                    EmitBurst(p + Vector3.up * 0.2f,
                        groundFx != null ? groundFx.GetRimColor(GroundFxPalette.Lightning) : AwakenedCyanColor, 6, 2.2f, 0.18f);
                    break;
                case AbilityVfxType.SkyfallStrike:
                    // A lightning strike: white-blue discharges in the colours of the lightning spire.
                    groundMarks?.Scorch(p, evt.Radius, mainCamera);
                    EmitExplosionRing(p + Vector3.up * 0.4f, Mathf.Max(1.5f, evt.Radius), SteamWhiteColor, AwakenedCyanColor, 6.4f, 0.34f, GroundFxPalette.Lightning);
                    EmitBurst(p + Vector3.up * 1.2f, AwakenedCyanColor, 8, 5.2f, 0.16f);
                    audioManager?.PlaySfx(SfxType.LightningZap, volumeScale: 0.7f * ComputeWorldSfxScale(p, 0.35f), randomizePitch: true);
                    audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.4f * ComputeWorldSfxScale(p, 0.35f), randomizePitch: true);
                    cameraController?.Shake(0.16f, 0.1f);
                    break;
                case AbilityVfxType.GlacialFreeze:
                    EmitExplosionRing(p + Vector3.up * 0.3f, Mathf.Max(1.5f, evt.Radius), FrostPrimaryColor, FrostSecondaryColor, 6.8f, 0.24f, emitGround: false);
                    audioManager?.PlaySfx(SfxType.IceShatter, volumeScale: 0.45f * ComputeWorldSfxScale(p, 0.35f), randomizePitch: true);
                    break;
                case AbilityVfxType.GlacialShatter:
                    EmitBurst(p + Vector3.up * 0.6f, FrostSecondaryColor, 8, 4.2f, 0.2f);
                    audioManager?.PlaySfx(SfxType.IceShatter, volumeScale: 0.35f * ComputeWorldSfxScale(p, 0.35f), randomizePitch: true);
                    break;
                case AbilityVfxType.DecoyDeploy:
                    EmitBurst(p + Vector3.up * 0.8f, DecoyShadowColor, 12, 3.6f, 0.24f);
                    break;
                case AbilityVfxType.DecoyDetonate:
                    EmitExplosionRing(p + Vector3.up * 0.6f, Mathf.Max(1.5f, evt.Radius), DecoyShadowColor, SoulNovaPrimaryColor, 6.0f, 0.3f, GroundFxPalette.Arcane);
                    audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.6f * ComputeWorldSfxScale(p, 0.35f), randomizePitch: true);
                    break;
                case AbilityVfxType.ChakramRicochet:
                    EmitBurst(p + Vector3.up * 0.5f, SteamWhiteColor, 3, 3.0f, 0.12f);
                    break;
                case AbilityVfxType.VampiricHeal:
                    EmitBurst(p + Vector3.up * 1.0f, CrimsonHealColor, 6, 2.6f, 0.16f);
                    break;
                case AbilityVfxType.EarthSpikesErupt:
                    EmitBurst(p + Vector3.up * 0.35f, EarthDustColor, 6, 3.6f, 0.18f);
                    audioManager?.PlaySfx(SfxType.Hit, volumeScale: 0.5f * ComputeWorldSfxScale(p, 0.35f), randomizePitch: true);
                    break;
            }
        }

        private static readonly Color CrimsonHealColor = new Color(1f, 0.25f, 0.38f, 1f);
        private static readonly Color EarthDustColor = new Color(0.86f, 0.66f, 0.38f, 1f);

        private void OnBossShardsGained(BossShardsGainedEvent evt)
        {
            EmitBurst(evt.Position + Vector3.up * 1.2f, BossShardColor, 16, 5.0f, 0.26f);
            if (textPopupPool != null && evt.Amount > 0)
            {
                string label = evt.Amount < CachedShardLabels.Length ? CachedShardLabels[evt.Amount] : CachedShardLabels[CachedShardLabels.Length - 1];
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.Position, label, BossShardColor, 1.35f, 1.7f, mainCamera, textPopupPool);
            }
            audioManager?.PlaySfx(SfxType.SecretPickup, volumeScale: 0.8f, randomizePitch: false);
        }

        private void OnSecondWind(SecondWindTriggeredEvent evt)
        {
            EmitExplosionRing(evt.Position + Vector3.up * 0.8f, Mathf.Max(2f, evt.Radius), ShieldUltColor, LevelUpColor, 7.5f, 0.4f, GroundFxPalette.Ice);
            if (textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.Position, "SECOND WIND!", ShieldUltColor, 1.6f, 2.0f, mainCamera, textPopupPool);
            }
            audioManager?.PlaySfx(SfxType.Fanfare, volumeScale: 1.0f, randomizePitch: false);
            cameraController?.Shake(0.35f, 0.25f);
        }

        private void OnBossEnraged(BossEnragedEvent evt)
        {
            EmitExplosionRing(evt.Position + Vector3.up * 0.8f, 3.2f, DemonEnrageColor, FireballSecondaryColor, 6.5f, 0.35f, GroundFxPalette.Danger);
            if (evt.Level == 1 && textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.Position, Loc.Get("ui.hud.boss_enraged", "ENRAGED!"), DemonEnrageColor, 1.45f, 1.8f, mainCamera, textPopupPool);
            }
            if (evt.Level == 1) audioManager?.PlaySfx(SfxType.BossSpawn, volumeScale: 0.85f, randomizePitch: false);
            cameraController?.Shake(evt.Level == 1 ? 0.32f : 0.18f, 0.22f);
        }

        private void OnDemonLordEnraged(DemonLordEnragedEvent evt)
        {
            EmitExplosionRing(evt.Position + Vector3.up * 0.8f, 4.0f, DemonEnrageColor, FireballSecondaryColor, 7.5f, 0.4f, GroundFxPalette.Danger);
            if (textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.Position, "DEMON LORD ENRAGED!", DemonEnrageColor, 1.55f, 2.0f, mainCamera, textPopupPool);
            }
            audioManager?.PlaySfx(SfxType.BossSpawn, volumeScale: 1.0f, randomizePitch: false);
            cameraController?.Shake(0.42f, 0.3f);
        }

        // Sprint 19.6.4: heavy boss steps nudge the trauma shake (already faded by distance).
        private void OnBossFootstep(BossFootstepEvent evt)
        {
            cameraController?.AddTrauma(evt.Trauma);
        }

        private void OnSecretItemCollected(SecretItemCollectedEvent evt)
        {
            if (heroHealth != null)
            {
                Vector3 heroPos = heroHealth.transform.position;
                EmitBurst(heroPos + Vector3.up * 1.0f, SecretPickupColor, 18, 6.0f, 0.28f);

                if (textPopupPool != null)
                {
                    string label = !string.IsNullOrEmpty(evt.RewardSummary) ? evt.RewardSummary : evt.DisplayName;
                    if (!string.IsNullOrEmpty(label))
                    {
                        var item = AcquireTextPopupItem();
                        item?.ShowText(heroPos, label, SecretRewardTextColor, 1.35f, 1.6f, mainCamera, textPopupPool);
                    }
                }
            }
            audioManager?.PlaySfx(SfxType.SecretPickup, volumeScale: 0.9f, randomizePitch: false);
        }

        private void OnFireballExploded(FireballExplodedEvent evt)
        {
            groundMarks?.Scorch(evt.Position, evt.Radius, mainCamera);
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.35f,
                Mathf.Max(1f, evt.Radius),
                FireballPrimaryColor,
                FireballSecondaryColor,
                speed: 4.5f,
                size: 0.3f);
            audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.55f * ComputeWorldSfxScale(evt.Position, 0.35f), randomizePitch: true);
            cameraController?.Shake(0.08f, 0.08f);
        }

        private void OnMeteorImpact(MeteorImpactEvent evt)
        {
            groundMarks?.Scorch(evt.Position, evt.Radius, mainCamera);
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.4f,
                Mathf.Max(1.5f, evt.Radius),
                MeteorPrimaryColor,
                MeteorSecondaryColor,
                speed: 6.5f,
                size: 0.4f, evt.IsEnemy ? GroundFxPalette.Danger : GroundFxPalette.Fire, emitGround: !evt.IsEnemy);
            cameraController?.Shake(0.28f, 0.18f);
            audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.78f, randomizePitch: true);
        }

        private void OnSeismicSlam(SeismicSlamEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.35f,
                Mathf.Max(1.5f, evt.Radius),
                SeismicPrimaryColor,
                SeismicSecondaryColor,
                speed: 6.0f,
                size: 0.38f, emitGround: false);
            audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.72f, randomizePitch: true);
            cameraController?.Shake(0.22f, 0.16f);
        }

        private void OnEnemyExploded(EnemyExplodedEvent evt)
        {
            groundMarks?.Scorch(evt.Position, evt.Radius, mainCamera);
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.35f,
                Mathf.Max(1.2f, evt.Radius),
                ExploderPrimaryColor,
                ExploderSecondaryColor,
                speed: 5.5f,
                size: 0.34f, GroundFxPalette.Danger);
            audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.62f * ComputeWorldSfxScale(evt.Position, 0.35f), randomizePitch: true);
            cameraController?.Shake(0.18f, 0.14f);
        }

        private void OnEnemySplit(EnemySplitEvent evt)
        {
            EmitBurst(evt.Position + Vector3.up * 0.35f, XpSparkColor, count: 14, speed: 4.5f, size: 0.28f);
            EmitBurst(evt.Position + Vector3.up * 0.45f, FrostPrimaryColor, count: 8, speed: 3.4f, size: 0.22f);
        }

        private void OnFrostWispZoneSpawned(FrostWispZoneSpawnedEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.25f,
                Mathf.Max(1.2f, evt.Radius),
                FrostPrimaryColor,
                FrostSecondaryColor,
                speed: 4.2f,
                size: 0.26f, GroundFxPalette.FrostDanger);
            audioManager?.PlaySfx(SfxType.IceShatter, volumeScale: 0.45f * ComputeWorldSfxScale(evt.Position, 0.35f), randomizePitch: true);
        }

        private void OnSiegeShellBroken(SiegeShellBrokenEvent evt)
        {
            float scale = Mathf.Max(0.8f, evt.Scale);
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.65f,
                2.2f * scale,
                SeismicSecondaryColor,
                FireballPrimaryColor,
                speed: 6.4f,
                size: 0.38f, GroundFxPalette.Earth);
            audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.55f * ComputeWorldSfxScale(evt.Position, 0.35f), randomizePitch: true);
            cameraController?.Shake(0.18f, 0.12f);
            if (hitFeel != null) TryTriggerHitStop(hitFeel.shellStop, evt.Position);
        }

        private void OnFrostLichNova(FrostLichNovaEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.35f,
                Mathf.Max(2f, evt.Radius),
                FrostPrimaryColor,
                FrostSecondaryColor,
                speed: 6.2f,
                size: 0.36f, emitGround: false);
            audioManager?.PlaySfx(SfxType.IceShatter, volumeScale: 0.8f, randomizePitch: true);
            cameraController?.Shake(evt.IsBlizzard ? 0.22f : 0.18f, 0.15f);
        }

        private void OnArrowRainWave(ArrowRainWaveEvent evt)
        {
            if (burstParticles != null)
            {
                float radius = Mathf.Max(2f, evt.Radius);
                var emitParams = new ParticleSystem.EmitParams
                {
                    startSize = 0.26f
                };

                for (int i = 0; i < 18; i++)
                {
                    Vector2 offset = Random.insideUnitCircle * radius;
                    emitParams.position = new Vector3(
                        evt.Position.x + offset.x,
                        evt.Position.y + Random.Range(5.5f, 7.2f),
                        evt.Position.z + offset.y);
                    emitParams.velocity = new Vector3(
                        Random.Range(-0.8f, 0.8f),
                        Random.Range(-19f, -15f),
                        Random.Range(-0.8f, 0.8f));
                    emitParams.startColor = (i & 1) == 0 ? ArrowRainPrimaryColor : ArrowRainSecondaryColor;
                    burstParticles.Emit(emitParams, 1);
                }
            }

            EmitExplosionRing(
                evt.Position + Vector3.up * 0.2f,
                Mathf.Max(2f, evt.Radius * 0.65f),
                ArrowRainPrimaryColor,
                ArrowRainSecondaryColor,
                speed: 4.2f,
                size: 0.22f, GroundFxPalette.Gold);
            audioManager?.PlaySfx(SfxType.ArrowWhoosh, volumeScale: 0.85f, randomizePitch: true);
            cameraController?.Shake(0.14f, 0.1f);
        }

        private void OnSoulNovaCast(SoulNovaCastEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.6f,
                2.4f,
                SoulNovaPrimaryColor,
                SoulNovaSecondaryColor,
                speed: 6.5f,
                size: 0.34f, GroundFxPalette.Arcane);

            if (evt.HealAmount > 0 && textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.Position, DamageNumberItem.GetCachedHealText(evt.HealAmount), SoulHealTextColor, 1.3f, 1.4f, mainCamera, textPopupPool);
            }
        }

        private void OnBarrelExploded(BarrelExplodedEvent evt)
        {
            groundMarks?.Scorch(evt.Position, evt.Radius, mainCamera);
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.5f,
                Mathf.Max(1.5f, evt.Radius),
                BarrelPrimaryColor,
                BarrelSecondaryColor,
                speed: 7.5f,
                size: 0.42f);
            audioManager?.PlaySfx(SfxType.Explosion, volumeScale: 0.95f * ComputeWorldSfxScale(evt.Position, 0.45f), randomizePitch: true);

            float shake = barrelConfig != null ? barrelConfig.GetShakeIntensity(evt.ChainDepth) : Mathf.Min(0.6f, 0.32f + 0.08f * evt.ChainDepth);
            cameraController?.Shake(shake, 0.24f + 0.04f * Mathf.Min(evt.ChainDepth, 4));
            if (hitFeel != null && (evt.ChainDepth >= hitFeel.bigBarrelChainDepth || evt.Radius >= hitFeel.bigBarrelRadius))
                TryTriggerHitStop(hitFeel.barrelStop, evt.Position);

            ShowBoomLabel(evt.Position, evt.EnemiesHit);
        }

        /// <summary>Font size of the world text popups (BOOM, secrets, events) before their own scale.</summary>
        private const float TEXT_POPUP_FONT_SIZE = 44f;

        /// <summary>
        /// 21.11: one "BOOM! xN" per burst of barrels (<see cref="BoomLabelTally"/>), standing off the hero like the
        /// reaction labels, at the size of a reaction label. Before, every barrel of a chain had its own label and a
        /// ring of barrels covered the hero.
        /// </summary>
        private void ShowBoomLabel(Vector3 position, int enemiesHit)
        {
            if (textPopupPool == null) return;
            int minEnemies = barrelConfig != null ? barrelConfig.boomLabelMinEnemies : 2;
            float window = barrelConfig != null ? barrelConfig.boomLabelMergeWindow : 0.5f;
            float radius = barrelConfig != null ? barrelConfig.boomLabelMergeRadius : 10f;
            int burst = boomTally.Add(position, enemiesHit, Time.time, window, radius, out int total, out Vector3 anchor);
            if (total < minEnemies) return;

            string text = GetBoomLabel(total);
            float growth = barrelConfig != null ? barrelConfig.boomLabelGrowthPerEnemy : 0.015f;
            float scale = BoomLabelTally.LabelScale(total, ReactionConfig.Default.labelFontSize, TEXT_POPUP_FONT_SIZE, growth);
            DamageNumberItem label = boomTally.GetLabel(burst);
            if (label != null)
            {
                label.Retext(text, scale);
                return;
            }

            label = AcquireTextPopupItem();
            if (label == null) return;
            // ShowText lifts the label by its own height: keep that point, not the barrel, off the hero.
            Vector3 start = anchor + Vector3.up * DamageNumberItem.TextLift;
            if (damageDisplay != null)
            {
                start = damageDisplay.PushOutOfHeroZone(start, Vector3.right);
                start = damageDisplay.PushOutOfHeroScreenBox(start);
            }
            label.ShowText(start - Vector3.up * DamageNumberItem.TextLift, text, BarrelSecondaryColor, scale, 1.5f, mainCamera, textPopupPool);
            boomTally.SetLabel(burst, label);
        }

        /// <summary>
        /// Reactions of surfaces and clouds (Sprint 21.7c): the poison explosion reads like a barrel, the others are
        /// short bursts in the element's colour. Hit reactions on single enemies (radius 0) keep their status look.
        /// </summary>
        private void OnReactionTriggered(ReactionTriggeredEvent evt)
        {
            Vector3 p = evt.Position;

            // Sprint 21.7e: every labelled reaction gets its word in the world (following the damage number mode)
            // and its sound; the mixer limits voices when a wave freezes or stuns a crowd at once.
            if (reactionLabels != null && DamageNumberMode != DamageNumberMode.Off)
                reactionLabels.TrySpawn(evt.Reaction, evt.Staggered, p, mainCamera, damageDisplay);
            ReactionLook look = ReactionConfig.Default.GetLook(evt.Reaction);
            if (look.soundVolume > 0f && audioManager != null)
                audioManager.PlaySfx(look.sound, volumeScale: look.soundVolume * ComputeWorldSfxScale(p, 0.3f), randomizePitch: true);

            if (evt.IsSurfaceReaction) SurfaceReactionVisuals(evt.Reaction, p, evt.Radius, 1f);
        }

        /// <summary>
        /// A spreading reaction (21.18) reached more cells of a puddle: the same burst where it runs now, with a
        /// lighter shake (the first cells already shook the camera; the label and sound played once).
        /// </summary>
        private void OnSurfaceReactionBurst(SurfaceReactionBurstEvent evt) =>
            SurfaceReactionVisuals(evt.Reaction, evt.Position, evt.Radius, 0.4f);

        private void SurfaceReactionVisuals(ReactionId reaction, Vector3 p, float radius, float shake)
        {
            ElementConfig colors = ElementConfig.Default;
            switch (reaction)
            {
                case ReactionId.Explosion:
                    groundMarks?.Scorch(p, radius, mainCamera);
                    EmitExplosionRing(p + Vector3.up * 0.45f, Mathf.Max(1.2f, radius), BarrelPrimaryColor,
                        colors.GetElementColor(Element.Poison), speed: 6.8f, size: 0.38f);
                    cameraController?.Shake(0.2f * shake, 0.16f);
                    break;
                case ReactionId.Wildfire:
                    groundFx?.SpawnWave(p, radius, GroundFxPalette.Fire, 0.45f);
                    EmitBurst(p + Vector3.up * 0.3f, FireballPrimaryColor, count: 8, speed: 3.6f, size: 0.26f);
                    EmitBurst(p + Vector3.up * 0.3f, FireballSecondaryColor, count: 5, speed: 2.8f, size: 0.2f);
                    break;
                case ReactionId.Steam:
                    EmitBurst(p + Vector3.up * 0.4f, SteamWhiteColor, count: 9, speed: 2.2f, size: 0.32f);
                    break;
                case ReactionId.Electrify:
                    EmitBurst(p + Vector3.up * 0.25f, colors.shockedParticle, count: 8, speed: 5.5f, size: 0.14f);
                    break;
                case ReactionId.Ice:
                    EmitBurst(p + Vector3.up * 0.25f, FrostSecondaryColor, count: 8, speed: 2.6f, size: 0.22f);
                    break;
                case ReactionId.Thaw:
                    EmitBurst(p + Vector3.up * 0.25f, FrostPrimaryColor, count: 6, speed: 2f, size: 0.2f);
                    break;
            }
        }

        private void OnBarrelIgnited(BarrelIgnitedEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 1.3f,
                0.6f,
                BarrelSecondaryColor,
                BarrelPrimaryColor,
                speed: 3.2f,
                size: 0.16f);
            audioManager?.PlaySfx(SfxType.ArrowWhoosh, volumeScale: 0.7f, randomizePitch: true);
            cameraController?.Shake(0.06f, 0.08f);
        }

        /// <summary>Cached "BOOM! xN" labels (Zero-GC after first use of each N).</summary>
        public static string GetBoomLabel(int enemiesHit)
        {
            int n = Mathf.Clamp(enemiesHit, 0, CachedBoomLabels.Length - 1);
            return CachedBoomLabels[n] ??= "BOOM! x" + n;
        }

        private void OnVacuumMagnetCollected(VacuumMagnetCollectedEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.7f,
                2.6f,
                VacuumPrimaryColor,
                VacuumSecondaryColor,
                speed: 6.0f,
                size: 0.3f, GroundFxPalette.Ice);

            if (textPopupPool != null)
            {
                var item = AcquireTextPopupItem();
                item?.ShowText(evt.Position, "VACUUM MAGNET!", VacuumPrimaryColor, 1.35f, 1.6f, mainCamera, textPopupPool);
            }

            audioManager?.PlaySfx(SfxType.SecretPickup, volumeScale: 0.95f, randomizePitch: false);
            cameraController?.Shake(0.16f, 0.12f);
        }

        private void OnShieldShockwave(ShieldShockwaveEvent evt)
        {
            EmitExplosionRing(
                evt.Position + Vector3.up * 0.6f,
                Mathf.Max(1.5f, evt.Radius),
                ShieldUltColor,
                LevelUpColor,
                speed: 6.2f,
                size: 0.32f, GroundFxPalette.Ice);
            cameraController?.Shake(0.18f, 0.12f);
        }

        private void OnAbilityOverdrive(AbilityOverdriveEvent evt)
        {
            Vector3 heroPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            Color primary = evt.Tier == 1
                ? OverdriveGoldColor
                : (evt.Tier == 2 ? AwakenedCyanColor : MythicMagentaColor);

            EmitExplosionRing(
                heroPos + Vector3.up * 0.9f,
                2.6f,
                primary,
                AccentGoldColor,
                speed: 6.4f,
                size: 0.34f, GroundFxPalette.Gold);

            if (textPopupPool != null && !string.IsNullOrEmpty(evt.TierLabel))
            {
                string label = !string.IsNullOrEmpty(evt.AbilityName)
                    ? $"{evt.AbilityName.ToUpperInvariant()} {evt.TierLabel}"
                    : evt.TierLabel;
                var item = AcquireTextPopupItem();
                item?.ShowText(heroPos, label, primary, 1.45f, 1.8f, mainCamera, textPopupPool);
            }

            audioManager?.PlaySfx(SfxType.LevelUp, volumeScale: 0.95f, randomizePitch: false);
            cameraController?.Shake(0.24f, 0.16f);
        }

        private void OnComboMilestone(ComboMilestoneEvent evt)
        {
            Vector3 heroPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            EmitBurst(heroPos + Vector3.up * 1.1f, ComboTextColor, 14, 5.2f, 0.24f);
            // 21.11: no world caption — the combo HUD already shows the tier and its bonus.
            audioManager?.PlaySfx(SfxType.ComboMilestone, volumeScale: 0.85f, randomizePitch: false);
        }

        private void OnChallengeShrine(ChallengeShrineEvent evt)
        {
            switch (evt.EventType)
            {
                case ShrineEventType.Started:
                    EmitExplosionRing(
                        evt.Position + Vector3.up * 0.6f,
                        3.2f,
                        ShrineStartColor,
                        SoulNovaSecondaryColor,
                        speed: 6.2f,
                        size: 0.34f, GroundFxPalette.Arcane);
                    if (textPopupPool != null)
                    {
                        var item = AcquireTextPopupItem();
                        string startMsg = evt.TotalElites == 6
                            ? CachedShrineStartText
                            : $"CHALLENGE! Defeat {evt.TotalElites} Elites!";
                        item?.ShowText(evt.Position, startMsg, ShrineStartColor, 1.35f, 1.8f, mainCamera, textPopupPool);
                    }
                    audioManager?.PlaySfx(SfxType.ShrineStart, volumeScale: 0.9f, randomizePitch: false);
                    cameraController?.Shake(0.26f, 0.2f);
                    break;

                case ShrineEventType.Progress:
                    EmitBurst(evt.Position + Vector3.up * 0.8f, ShrineStartColor, 8, 4.2f, 0.24f);
                    if (textPopupPool != null)
                    {
                        int defeated = Mathf.Max(0, evt.TotalElites - evt.RemainingElites);
                        string progMsg = evt.TotalElites == 6 && defeated >= 0 && defeated < CachedShrineProgressStrings.Length
                            ? CachedShrineProgressStrings[defeated]
                            : $"SHRINE: {defeated}/{evt.TotalElites}";
                        var item = AcquireTextPopupItem();
                        item?.ShowText(evt.Position, progMsg, ShrineStartColor, 1.15f, 1.1f, mainCamera, textPopupPool);
                    }
                    break;

                case ShrineEventType.Completed:
                    EmitExplosionRing(
                        evt.Position + Vector3.up * 0.8f,
                        3.6f,
                        ShrineCompleteColor,
                        AccentGoldColor,
                        speed: 6.8f,
                        size: 0.38f, GroundFxPalette.Gold);
                    if (textPopupPool != null)
                    {
                        var item = AcquireTextPopupItem();
                        string completeMsg = evt.CoinReward == 100
                            ? CachedShrineCompleteText
                            : $"SHRINE CLEARED! +{evt.CoinReward} Coins";
                        item?.ShowText(evt.Position, completeMsg, ShrineCompleteColor, 1.45f, 2.0f, mainCamera, textPopupPool);
                    }
                    audioManager?.PlaySfx(SfxType.LevelUp, volumeScale: 0.95f, randomizePitch: false);
                    audioManager?.PlaySfx(SfxType.SecretPickup, volumeScale: 0.9f, randomizePitch: false);
                    cameraController?.Shake(0.3f, 0.22f);
                    break;
            }
        }

        private void OnUltimateActivated(UltimateActivatedEvent _)
        {
            if (hitFeel != null && heroHealth != null)
                TryTriggerHitStop(hitFeel.ultimateStop, heroHealth.transform.position);
        }

        private void OnUltimateStateChanged()
        {
            if (heroUltimate != null && heroUltimate.IsActive && heroHealth != null)
            {
                HeroUltimateType ultType = heroUltimate.ActiveHeroData != null
                    ? heroUltimate.ActiveHeroData.ultimateType
                    : HeroUltimateType.Shield;

                Color burstColor = ultType switch
                {
                    HeroUltimateType.MeteorStrike => MeteorUltColor,
                    HeroUltimateType.ArrowRain => ArrowRainPrimaryColor,
                    HeroUltimateType.SoulNova => SoulNovaPrimaryColor,
                    _ => ShieldUltColor
                };
                EmitBurst(heroHealth.transform.position + Vector3.up * 1.0f, burstColor, 18, 6.5f, 0.3f);
                audioManager?.PlaySfx(SfxType.ShieldUlt, volumeScale: 0.9f, randomizePitch: false);
                cameraController?.Shake(0.18f, 0.14f);
            }
        }

        public void EmitExplosionRing(
            Vector3 worldPos,
            float radius,
            Color primaryColor,
            Color secondaryColor,
            float speed,
            float size,
            GroundFxPalette palette = GroundFxPalette.Fire,
            bool emitGround = true)
        {
            if (emitGround) groundFx?.SpawnWave(worldPos, radius, palette);
            int count = groundFx?.ExplosionParticles ?? 8;
            int primaryCount = (count + 1) / 2;
            EmitBurst(worldPos, primaryColor, primaryCount, speed, size);
            EmitBurst(worldPos, secondaryColor, count - primaryCount, speed * 0.8f, size);
        }

        public void EmitBurst(Vector3 worldPos, Color color, int count, float speed, float size)
        {
            if (burstParticles == null || count <= 0) return;

            var emitParams = new ParticleSystem.EmitParams
            {
                startColor = color,
                startSize = size
            };

            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.85f + 0.35f;
                emitParams.position = worldPos;
                emitParams.velocity = dir.normalized * Random.Range(speed * 0.55f, speed);
                burstParticles.Emit(emitParams, 1);
            }
        }
    }
}
