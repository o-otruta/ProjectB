using System;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ShockwaveSource = ProjectB.Data.ShockwaveConfig.ShockwaveSource;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 20.10g: manages screen-space explosion shockwaves (up to 8 active slots),
    /// respects <see cref="ScreenShakeMode"/>, projects world centers to viewport every frame,
    /// and uploads global arrays only while waves are active. Zero-GC in <see cref="LateTick"/>.
    /// </summary>
    public sealed class ShockwaveService : IStartable, ILateTickable, IDisposable
    {
        private static readonly int WaveCenterRadiusId = Shader.PropertyToID("_PBShockwaveCenterRadius");
        private static readonly int WaveParamsId = Shader.PropertyToID("_PBShockwaveParams");
        private static readonly int WaveCountId = Shader.PropertyToID("_PBShockwaveCount");
        private static readonly int MaxOffsetId = Shader.PropertyToID("_PBShockwaveMaxOffset");
        private static readonly int HeroMaskId = Shader.PropertyToID("_PBShockwaveHeroMask");

        private struct ActiveWave
        {
            public bool Active;
            public Vector3 WorldCenter;
            public float WorldRadius;
            public float RadiusScale;
            public float Strength;
            public float Highlight;
            public float Duration;
            public float Age;
            public int Priority;
        }

        public static ShockwaveService Active { get; private set; }
        public static bool FeatureEnabled { get; set; } = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            FeatureEnabled = true;
            Shader.SetGlobalFloat(WaveCountId, 0f);
        }

        private readonly ShockwaveConfig config;
        private readonly GameEventBus eventBus;
        private readonly HitFeelOptions hitFeelOptions;
        private readonly CameraController cameraController;
        private readonly GameManager gameManager;
        private readonly Camera cachedCamera;

        private readonly ActiveWave[] waves = new ActiveWave[ShockwaveConfig.HardMaxActiveWaves];
        private readonly Vector4[] centerRadius = new Vector4[ShockwaveConfig.HardMaxActiveWaves];
        private readonly Vector4[] waveParams = new Vector4[ShockwaveConfig.HardMaxActiveWaves];

        private bool isSubscribed;
        private bool disposed;

        public int ActiveCount { get; private set; }
        public int LastUploadedCount { get; private set; }
        public Vector4 LastHeroMask { get; private set; }

        private ScreenShakeMode CurrentMode => (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode;

        public bool HasRenderableWaves =>
            !disposed &&
            FeatureEnabled &&
            ActiveCount > 0 &&
            CurrentMode != ScreenShakeMode.Off &&
            (gameManager == null || gameManager.CurrentState == GameState.Playing);

        [Inject]
        public ShockwaveService(
            ShockwaveConfig config = null,
            GameEventBus eventBus = null,
            HitFeelOptions hitFeelOptions = null,
            CameraController cameraController = null,
            GameManager gameManager = null)
        {
            this.config = config != null ? config : ShockwaveConfig.Default;
            this.eventBus = eventBus;
            this.hitFeelOptions = hitFeelOptions;
            this.cameraController = cameraController;
            this.gameManager = gameManager;
            cachedCamera = cameraController != null ? cameraController.GetComponent<Camera>() : null;

            Active = this;
            Subscribe();
        }

        public void Start() => Subscribe();

        public bool Spawn(ShockwaveSource source, Vector3 worldPosition, float worldRadius, float strengthMultiplier = 1f)
        {
            if (disposed || !FeatureEnabled || CurrentMode == ScreenShakeMode.Off || strengthMultiplier <= 0f)
                return false;

            ShockwaveConfig.ShockwavePreset preset = config.GetPreset(source);
            if (!preset.enabled || preset.strength <= 0f)
                return false;

            if (cachedCamera != null && !HitFeelVisibility.Contains(cachedCamera, worldPosition, config.viewportPadding))
                return false;

            float radiusScale = config.EvaluateRadiusScale(worldRadius) * Mathf.Max(0.25f, preset.radiusScale);
            float strength = config.baseStrength * preset.strength * radiusScale * strengthMultiplier;
            float tScale = Mathf.InverseLerp(config.minRadiusScale, config.maxRadiusScale, radiusScale);
            float duration = Mathf.Max(0.05f, config.baseDuration * preset.durationScale * Mathf.Lerp(0.85f, 1.15f, tScale));
            float highlight = config.crestHighlight * Mathf.Clamp(preset.strength * strengthMultiplier, 0.4f, 1.5f);
            float clampedWorldRadius = Mathf.Max(0.5f, worldRadius);

            int mergeIdx = FindMergeTarget(worldPosition);
            if (mergeIdx >= 0)
            {
                ref ActiveWave existing = ref waves[mergeIdx];
                existing.WorldCenter = Vector3.Lerp(existing.WorldCenter, worldPosition, 0.5f);
                existing.WorldRadius = Mathf.Max(existing.WorldRadius, clampedWorldRadius);
                existing.RadiusScale = Mathf.Max(existing.RadiusScale, radiusScale);
                existing.Strength = Mathf.Max(existing.Strength, strength);
                existing.Highlight = Mathf.Max(existing.Highlight, highlight);
                existing.Duration = Mathf.Max(existing.Duration, duration);
                existing.Age = 0f;
                existing.Priority = Mathf.Max(existing.Priority, preset.priority);

                TriggerCameraKick(preset, radiusScale, strengthMultiplier * 0.6f);
                return false;
            }

            int slot = AllocateSlot(preset.priority);
            if (slot < 0)
                return false;

            waves[slot] = new ActiveWave
            {
                Active = true,
                WorldCenter = worldPosition,
                WorldRadius = clampedWorldRadius,
                RadiusScale = radiusScale,
                Strength = strength,
                Highlight = highlight,
                Duration = duration,
                Age = 0f,
                Priority = preset.priority
            };
            ActiveCount = CountActive();

            TriggerCameraKick(preset, radiusScale, strengthMultiplier);
            return true;
        }

        public void LateTick() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (disposed) return;

            if (!FeatureEnabled || CurrentMode == ScreenShakeMode.Off)
            {
                if (ActiveCount > 0 || LastUploadedCount > 0) Clear();
                return;
            }

            if (ActiveCount == 0 || deltaTime <= 0f) return;

            for (int i = 0; i < waves.Length; i++)
            {
                if (!waves[i].Active) continue;
                waves[i].Age += deltaTime;
                if (waves[i].Age >= waves[i].Duration)
                {
                    waves[i].Active = false;
                    ActiveCount--;
                }
            }

            if (ActiveCount <= 0)
            {
                ActiveCount = 0;
                if (LastUploadedCount > 0)
                {
                    LastUploadedCount = 0;
                    Shader.SetGlobalFloat(WaveCountId, 0f);
                }
            }
        }

        public int PrepareAndUpload(Camera camera)
        {
            if (!HasRenderableWaves || camera == null)
            {
                LastUploadedCount = 0;
                return 0;
            }

            float modeScale = CurrentMode == ScreenShakeMode.Reduced ? config.reducedModeScale : 1f;
            float aspect = camera.pixelHeight > 0
                ? (float)camera.pixelWidth / camera.pixelHeight
                : Mathf.Max(0.1f, camera.aspect);
            Vector3 camRight = camera.transform.right;
            float ringWidth = Mathf.Max(0.005f, config.ringWidth);

            int uploaded = 0;
            for (int i = 0; i < waves.Length && uploaded < ShockwaveConfig.HardMaxActiveWaves; i++)
            {
                if (!waves[i].Active) continue;

                ref readonly ActiveWave wave = ref waves[i];
                Vector3 vp = camera.WorldToViewportPoint(wave.WorldCenter);
                if (vp.z <= camera.nearClipPlane) continue;

                Vector3 edgeVp = camera.WorldToViewportPoint(wave.WorldCenter + camRight * wave.WorldRadius);
                float dx = (edgeVp.x - vp.x) * aspect;
                float dy = edgeVp.y - vp.y;
                float screenWorldRadius = Mathf.Sqrt(dx * dx + dy * dy);
                float maxRadius = Mathf.Clamp(
                    screenWorldRadius * config.screenRadiusMultiplier,
                    config.minScreenRadius,
                    config.maxScreenRadius);

                float margin = maxRadius + ringWidth;
                if (vp.x < -margin || vp.x > 1f + margin || vp.y < -margin || vp.y > 1f + margin)
                    continue;

                float progress = wave.Duration > 0f ? Mathf.Clamp01(wave.Age / wave.Duration) : 1f;
                float inv = 1f - progress;
                float eased = 1f - inv * inv * inv;
                float currentRadius = Mathf.Lerp(0.015f, maxRadius, eased);
                float fade = inv * inv;
                float currentStrength = wave.Strength * fade * modeScale;
                float currentHighlight = wave.Highlight * fade * modeScale;
                float currentWidth = ringWidth * Mathf.Lerp(0.70f, 1.15f, progress);

                centerRadius[uploaded] = new Vector4(vp.x, vp.y, currentRadius, currentWidth);
                waveParams[uploaded] = new Vector4(currentStrength, currentHighlight, progress, 0f);
                uploaded++;
            }

            LastUploadedCount = uploaded;
            if (uploaded > 0)
            {
                Shader.SetGlobalVectorArray(WaveCenterRadiusId, centerRadius);
                Shader.SetGlobalVectorArray(WaveParamsId, waveParams);
                Shader.SetGlobalFloat(WaveCountId, uploaded);
                Shader.SetGlobalFloat(MaxOffsetId, config.maxTotalUvOffset * modeScale);
                LastHeroMask = ComputeHeroMask(camera, camRight, aspect);
                Shader.SetGlobalVector(HeroMaskId, LastHeroMask);
            }
            else
            {
                Shader.SetGlobalFloat(WaveCountId, 0f);
            }

            return uploaded;
        }

        /// <summary>
        /// Viewport-space no-distortion zone around the hero (xy centre, z inner, w outer radius;
        /// radii in aspect-corrected viewport units). w = 0 disables the mask.
        /// </summary>
        private Vector4 ComputeHeroMask(Camera camera, Vector3 camRight, float aspect)
        {
            Transform hero = cameraController != null ? cameraController.target : null;
            if (hero == null || config.heroMaskOuterRadius <= 0f) return Vector4.zero;

            Vector3 centre = hero.position + Vector3.up * config.heroMaskHeight;
            Vector3 vp = camera.WorldToViewportPoint(centre);
            if (vp.z <= camera.nearClipPlane) return Vector4.zero;

            float inner = ProjectRadius(camera, centre, vp, camRight, config.heroMaskInnerRadius, aspect);
            float outer = ProjectRadius(camera, centre, vp, camRight,
                Mathf.Max(config.heroMaskOuterRadius, config.heroMaskInnerRadius + 0.05f), aspect);
            return new Vector4(vp.x, vp.y, inner, outer);
        }

        private static float ProjectRadius(Camera camera, Vector3 centre, Vector3 centreVp, Vector3 camRight,
            float worldRadius, float aspect)
        {
            Vector3 edgeVp = camera.WorldToViewportPoint(centre + camRight * worldRadius);
            float dx = (edgeVp.x - centreVp.x) * aspect;
            float dy = edgeVp.y - centreVp.y;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        public void Clear()
        {
            for (int i = 0; i < waves.Length; i++) waves[i] = default;
            ActiveCount = 0;
            LastUploadedCount = 0;
            Shader.SetGlobalFloat(WaveCountId, 0f);
        }

        public void Dispose()
        {
            if (disposed) return;
            Unsubscribe();
            Clear();
            disposed = true;
            if (ReferenceEquals(Active, this)) Active = null;
        }

        private int FindMergeTarget(Vector3 worldPos)
        {
            float mergeWindow = config.mergeWindow;
            float mergeDistSq = config.mergeDistance * config.mergeDistance;
            if (mergeWindow <= 0f || mergeDistSq <= 0f) return -1;

            for (int i = 0; i < waves.Length; i++)
            {
                if (!waves[i].Active || waves[i].Age > mergeWindow) continue;
                float dx = waves[i].WorldCenter.x - worldPos.x;
                float dz = waves[i].WorldCenter.z - worldPos.z;
                if (dx * dx + dz * dz <= mergeDistSq) return i;
            }
            return -1;
        }

        private int AllocateSlot(int incomingPriority)
        {
            int limit = config.ResolvedMaxWaves;
            int active = 0;
            int firstFree = -1;
            int evictIdx = -1;
            int evictPriority = int.MaxValue;
            float evictProgress = -1f;

            for (int i = 0; i < limit; i++)
            {
                if (!waves[i].Active)
                {
                    if (firstFree < 0) firstFree = i;
                    continue;
                }

                active++;
                if (waves[i].Priority <= incomingPriority)
                {
                    float progress = waves[i].Duration > 0f ? waves[i].Age / waves[i].Duration : 1f;
                    if (waves[i].Priority < evictPriority ||
                        (waves[i].Priority == evictPriority && progress > evictProgress))
                    {
                        evictPriority = waves[i].Priority;
                        evictProgress = progress;
                        evictIdx = i;
                    }
                }
            }

            if (active < limit && firstFree >= 0) return firstFree;
            return evictIdx;
        }

        private int CountActive()
        {
            int count = 0;
            for (int i = 0; i < waves.Length; i++)
            {
                if (waves[i].Active) count++;
            }
            return count;
        }

        private void TriggerCameraKick(ShockwaveConfig.ShockwavePreset preset, float radiusScale, float strengthMultiplier)
        {
            if (preset.cameraKick <= 0f || cameraController == null) return;
            float degrees = config.maxCameraKickFov * preset.cameraKick * radiusScale * strengthMultiplier;
            cameraController.AddFovKick(degrees, config.cameraKickAttack, config.cameraKickDecay, Mathf.Abs(config.maxCameraKickFov));
        }

        private void Subscribe()
        {
            if (isSubscribed || eventBus == null) return;
            isSubscribed = true;

            eventBus.Subscribe<BarrelExplodedEvent>(OnBarrelExploded);
            eventBus.Subscribe<EnemyExplodedEvent>(OnEnemyExploded);
            eventBus.Subscribe<BossImpactEvent>(OnBossImpact);
            eventBus.Subscribe<MeteorImpactEvent>(OnMeteorImpact);
            eventBus.Subscribe<FrostLichNovaEvent>(OnFrostLichNova);
            eventBus.Subscribe<DemonLordEnragedEvent>(OnDemonLordEnraged);
            eventBus.Subscribe<ShieldShockwaveEvent>(OnShieldShockwave);
            eventBus.Subscribe<SoulNovaCastEvent>(OnSoulNovaCast);
            eventBus.Subscribe<ArrowRainWaveEvent>(OnArrowRainWave);
            eventBus.Subscribe<SecondWindTriggeredEvent>(OnSecondWind);
            eventBus.Subscribe<SeismicSlamEvent>(OnSeismicSlam);
            eventBus.Subscribe<AbilityVfxEvent>(OnAbilityVfx);
            eventBus.Subscribe<ReactionTriggeredEvent>(OnReactionTriggered);
            eventBus.Subscribe<SurfaceReactionBurstEvent>(OnSurfaceReactionBurst);
        }

        private void Unsubscribe()
        {
            if (!isSubscribed || eventBus == null) return;
            isSubscribed = false;

            eventBus.Unsubscribe<BarrelExplodedEvent>(OnBarrelExploded);
            eventBus.Unsubscribe<EnemyExplodedEvent>(OnEnemyExploded);
            eventBus.Unsubscribe<BossImpactEvent>(OnBossImpact);
            eventBus.Unsubscribe<MeteorImpactEvent>(OnMeteorImpact);
            eventBus.Unsubscribe<FrostLichNovaEvent>(OnFrostLichNova);
            eventBus.Unsubscribe<DemonLordEnragedEvent>(OnDemonLordEnraged);
            eventBus.Unsubscribe<ShieldShockwaveEvent>(OnShieldShockwave);
            eventBus.Unsubscribe<SoulNovaCastEvent>(OnSoulNovaCast);
            eventBus.Unsubscribe<ArrowRainWaveEvent>(OnArrowRainWave);
            eventBus.Unsubscribe<SecondWindTriggeredEvent>(OnSecondWind);
            eventBus.Unsubscribe<SeismicSlamEvent>(OnSeismicSlam);
            eventBus.Unsubscribe<AbilityVfxEvent>(OnAbilityVfx);
            eventBus.Unsubscribe<ReactionTriggeredEvent>(OnReactionTriggered);
            eventBus.Unsubscribe<SurfaceReactionBurstEvent>(OnSurfaceReactionBurst);
        }

        private void OnBarrelExploded(BarrelExplodedEvent evt)
        {
            float chainBonus = 1f + config.chainStrengthStep * Mathf.Min(Mathf.Max(0, evt.ChainDepth), config.chainMaxDepth);
            Spawn(ShockwaveSource.Barrel, evt.Position, evt.Radius, chainBonus);
        }

        /// <summary>A poison surface exploding (Sprint 21.7c) shakes the air like a smaller barrel.</summary>
        private void OnReactionTriggered(ReactionTriggeredEvent evt)
        {
            if (evt.IsSurfaceReaction && evt.Reaction == ProjectB.Elements.ReactionId.Explosion)
                Spawn(ShockwaveSource.Barrel, evt.Position, evt.Radius, 0.8f);
        }

        /// <summary>The explosion running on through the poison (21.18): smaller waves where it reaches.</summary>
        private void OnSurfaceReactionBurst(SurfaceReactionBurstEvent evt)
        {
            if (evt.Reaction == ProjectB.Elements.ReactionId.Explosion)
                Spawn(ShockwaveSource.Barrel, evt.Position, evt.Radius, 0.6f);
        }

        private void OnEnemyExploded(EnemyExplodedEvent evt) =>
            Spawn(ShockwaveSource.BombSlime, evt.Position, evt.Radius);

        private void OnBossImpact(BossImpactEvent evt) =>
            Spawn(ShockwaveSource.BossImpact, evt.Position, evt.Radius, evt.IsLeapLanding ? 1.15f : 1.0f);

        private void OnMeteorImpact(MeteorImpactEvent evt) =>
            Spawn(evt.IsEnemy ? ShockwaveSource.BossImpact : ShockwaveSource.HeroUltimate, evt.Position, evt.Radius, 0.85f);

        private void OnFrostLichNova(FrostLichNovaEvent evt) =>
            Spawn(ShockwaveSource.BossImpact, evt.Position, evt.Radius, evt.IsBlizzard ? 1.0f : 0.8f);

        private void OnDemonLordEnraged(DemonLordEnragedEvent evt) =>
            Spawn(ShockwaveSource.BossImpact, evt.Position, 4.5f, 1.0f);

        private void OnShieldShockwave(ShieldShockwaveEvent evt) =>
            Spawn(ShockwaveSource.HeroUltimate, evt.Position, evt.Radius);

        private void OnSoulNovaCast(SoulNovaCastEvent evt) =>
            Spawn(ShockwaveSource.HeroUltimate, evt.Position, Mathf.Min(evt.Range, 5.5f));

        private void OnArrowRainWave(ArrowRainWaveEvent evt) =>
            Spawn(ShockwaveSource.HeroUltimate, evt.Position, evt.Radius, 0.65f);

        private void OnSecondWind(SecondWindTriggeredEvent evt) =>
            Spawn(ShockwaveSource.HeroUltimate, evt.Position, evt.Radius);

        private void OnSeismicSlam(SeismicSlamEvent evt) =>
            Spawn(ShockwaveSource.SeismicHammer, evt.Position, evt.Radius);

        private void OnAbilityVfx(AbilityVfxEvent evt)
        {
            if (evt.VfxType == AbilityVfxType.SkyfallStrike)
                Spawn(ShockwaveSource.SkyfallStrike, evt.Position, evt.Radius);
        }
    }
}
