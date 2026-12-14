using System;
using UnityEngine;
using VContainer;
using ProjectB.Data.Platform;
using ProjectB.Player;
using ProjectB.Data;
using ProjectB.Visuals;

namespace ProjectB.Core
{
    [RequireComponent(typeof(Camera))]
    public partial class CameraController : MonoBehaviour
    {
        [Header("Target Tracking")]
        [Tooltip("The character the camera should follow")]
        public Transform target;

        [Tooltip("Offset relative to the target (e.g. 0, 20, -12 for a steeper top-down view)")]
        public Vector3 offset = new Vector3(0f, 20f, -12f);

        [Tooltip("How smoothly the camera catches up to the target")]
        public float smoothTime = 0.0f;

        [Header("Short-Side Framing & Spawn Bounds (Sprint 14.2)")]
        [SerializeField] private CameraConfig cameraConfig;

        private Camera cam;
        private LayoutModeService layoutModeService;
        private Action<LayoutMode> cachedLayoutModeHandler;
        private Action cachedScreenChangedHandler;
        private bool subscribedToLayout;

        private Vector3 velocity = Vector3.zero;
        private float defaultFOV = 60f;
        private float defaultOrthoSize = 5f;
        private float lastAspect = -1f;
        private bool hasCachedFrustum;

        private readonly Vector2[] frustumCornersXZ = new Vector2[4];
        private readonly Vector2[] frustumEdgeNormals = new Vector2[4];
        private readonly float[] frustumEdgeDists = new float[4];
        private readonly float[] baseFrustumEdgeDists = new float[4];
        private float baseFrustumMaxCorner;

        private float landscapeFovOverride;

        private HitFeelConfig hitFeel;
        private HitFeelOptions hitFeelOptions;
        private RunLaunchContext launchContext;
        private AttractModeConfig attractConfig;
        private bool IsAttractMode => launchContext != null && launchContext.IsAttract;
        private float trauma;
        private float noiseTime;
        private float nextHeroHitShake;
        private Vector3 shakeOffset;
        private Quaternion unshakenRotation;
        private bool hasShakeOffset;

        internal float Trauma => trauma;

        public float DefaultOrthoSize => defaultOrthoSize;
        public float DefaultFOV => defaultFOV;
        public float CachedAspect { get; private set; }
        private Vector3 leadOffset;
        private Vector3 leadVelocity;
        private Vector3 lastLeadTargetPosition;
        private bool hasLeadSample;
        public float CachedFrustumMaxRadius { get; private set; }
        public float CachedSpawnRadiusMin { get; private set; }
        public float CachedSpawnRadiusMax { get; private set; }
        public float CachedLeashSpawnRadiusMax { get; private set; }
        /// <summary>Sprint 19.7.4: off-axis vertical frustum shift in half-heights (negative = less ground above the hero).</summary>
        public float CachedFrameShift { get; private set; }
        /// <summary>Sprint 21.4: off-axis horizontal frustum shift in half-widths (+ = hero framed right of center for landscape menu).</summary>
        public float CachedHorizontalShift { get; private set; }
        /// <summary>Sprint 19.7.4: how far the lens backs the camera off to keep the framing with a narrower FOV.</summary>
        public float DistanceScale { get; private set; } = 1f;
        /// <summary>Camera offset from the hero actually used (base offset x <see cref="DistanceScale"/>).</summary>
        public Vector3 EffectiveOffset => offset * DistanceScale;
        /// <summary>
        /// Meters the camera sits behind the base offset right now (lens back-off x run zoom x boss pullback);
        /// linear fog distances add this to stay hero-relative. Negative while the run zoom holds the camera close.
        /// </summary>
        public float FogDistanceBias
        {
            get
            {
                if (!hasCachedFrustum) RefreshForAspect(ResolveCurrentAspect(), force: true);
                return (DistanceScale * CameraDistanceScale - 1f) * offset.magnitude;
            }
        }
        /// <summary>The gameplay camera, for systems outside the run scope (fog of lighting presets and mutators).</summary>
        public static CameraController Active { get; private set; }
        /// <summary>The Camera this controller drives (null before it is cached).</summary>
        public Camera ViewCamera => cam;
        public int FrustumCacheVersion { get; private set; }
        public CameraConfig Config => ResolveConfig();

        /// <summary>Landscape short-side FOV override in degrees; 0 = use <see cref="CameraConfig.landscapeShortSideFov"/>.</summary>
        public float LandscapeFovOverride => landscapeFovOverride;

        /// <summary>
        /// Overrides the landscape short-side FOV (Sprint 19, decision D2: debug toggle 50° / 44° / 40°).
        /// Portrait framing is untouched. Pass 0 to return to the config value. Spawn ring radii are recomputed.
        /// </summary>
        public void SetLandscapeFovOverride(float fov)
        {
            float next = fov > 0f ? Mathf.Clamp(fov, 20f, 80f) : 0f;
            if (Mathf.Approximately(next, landscapeFovOverride)) return;
            landscapeFovOverride = next;
            RefreshFromScreen(force: true);
        }

        [Inject]
        public void Construct(
            HeroMovement hero,
            LayoutModeService layoutModeService = null,
            CameraConfig cameraConfig = null,
            HitFeelConfig hitFeel = null,
            HitFeelOptions hitFeelOptions = null,
            BossEncounterConfig bossEncounter = null,
            RunClock runClock = null,
            ProjectB.Core.Events.GameEventBus eventBus = null,
            RunLaunchContext launchContext = null,
            AttractModeConfig attractConfig = null)
        {
            if (target == null && hero != null)
            {
                target = hero.transform;
            }
            this.hitFeel = hitFeel;
            this.hitFeelOptions = hitFeelOptions;
            this.launchContext = launchContext;
            this.attractConfig = attractConfig;
            encounterConfig = bossEncounter;
            if (runClock != null) BindRunProgress(runClock);
            BindServices(layoutModeService, cameraConfig);
        }

        public void BindServices(LayoutModeService layoutMode, CameraConfig config = null)
        {
            UnsubscribeLayoutEvents();
            layoutModeService = layoutMode;
            if (config != null) cameraConfig = config;
            if (isActiveAndEnabled) SubscribeLayoutEvents();
            RefreshFromScreen(force: true);
        }

        public void Shake(float intensity = 0.28f, float duration = 0.16f)
        {
            if (IsAttractMode || intensity <= 0f || duration <= 0f) return;
            HitFeelConfig config = hitFeel ?? HitFeelConfig.Default;
            AddTrauma(Mathf.Sqrt(intensity) * config.legacyIntensityScale *
                      Mathf.Clamp01(duration * config.legacyDurationScale));
        }

        public void AddTrauma(float amount)
        {
            if (IsAttractMode || (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode == ScreenShakeMode.Off) return;
            trauma = Mathf.Clamp01(trauma + Mathf.Max(0f, amount));
        }

        public void AddHeroHitTrauma()
        {
            if (IsAttractMode) return;
            HitFeelConfig config = hitFeel ?? HitFeelConfig.Default;
            float now = Time.unscaledTime;
            if (now < nextHeroHitShake ||
                (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode == ScreenShakeMode.Off) return;
            nextHeroHitShake = now + config.heroHitShakeInterval;
            trauma = Mathf.Max(trauma, Mathf.Min(config.heroHitTraumaCap, trauma + config.heroHitTrauma));
        }

        private void RemoveShake()
        {
            if (!hasShakeOffset) return;
            transform.position -= shakeOffset;
            transform.rotation = unshakenRotation;
            hasShakeOffset = false;
        }

        internal void ApplyTrauma(float deltaTime)
        {
            HitFeelConfig config = hitFeel ?? HitFeelConfig.Default;
            ScreenShakeMode mode = (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode;
            trauma = mode == ScreenShakeMode.Off ? 0f : Mathf.Max(0f, trauma - config.traumaDecay * deltaTime);
            if (trauma <= 0f) return;

            noiseTime += deltaTime * config.noiseFrequency;
            float amplitude = trauma * trauma * (mode == ScreenShakeMode.Reduced ? config.reducedShakeScale : 1f);
            var t = transform;
            unshakenRotation = t.rotation;
            shakeOffset = (t.right * Noise(11f) + t.up * Noise(37f)) * (config.shakeTranslation * amplitude);
            float angle = amplitude * config.shakeRotation;
            var rotation = Quaternion.Euler(Noise(71f) * angle, Noise(101f) * angle, Noise(131f) * angle * 0.5f);
            t.SetPositionAndRotation(t.position + shakeOffset, unshakenRotation * rotation);
            hasShakeOffset = true;
        }

        private float Noise(float seed) => Mathf.Clamp(Mathf.PerlinNoise(seed, noiseTime) * 2f - 1f, -1f, 1f);

        private void Awake()
        {
            EnsureCameraCached();
        }

        private void OnEnable()
        {
            EnsureCameraCached();
            if (Application.isPlaying) Active = this;
            if (layoutModeService == null && Application.isPlaying)
            {
                RootServices.TryResolve(out layoutModeService);
            }
            if (cameraConfig == null && Application.isPlaying)
            {
                RootServices.TryResolve(out cameraConfig);
            }
            SubscribeLayoutEvents();
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            RemoveShake();
            ResetFovKick();
            trauma = 0f;
            UnsubscribeLayoutEvents();
        }

        private void Start()
        {
            EnsureCameraCached();
            if (offset != Vector3.zero)
            {
                transform.rotation = Quaternion.LookRotation(-offset);
            }
            RefreshFromScreen(force: true);
        }

        private void LateUpdate()
        {
            RemoveShake();
            if (layoutModeService == null && Screen.height > 0)
            {
                float currentAspect = (float)Screen.width / Screen.height;
                if (Mathf.Abs(currentAspect - lastAspect) > 0.005f)
                {
                    RefreshForAspect(currentAspect);
                }
            }

            if (target == null) return;

            if (!hasAppliedFogBias) TrackFogBias(); // fog was applied for the distance before this frame's dolly
            UpdateBossFraming(Time.unscaledDeltaTime);
            UpdateRunZoom(Time.deltaTime);
            UpdateLead(Time.deltaTime);
            TrackFogBias();
            Vector3 targetPosition = target.position + leadOffset + EffectiveOffset * CameraDistanceScale;
            if (smoothTime > 0f)
            {
                transform.position = Vector3.SmoothDamp(transform.position, targetPosition, ref velocity, smoothTime);
            }
            else
            {
                transform.position = targetPosition;
            }

            ApplyTrauma(Time.unscaledDeltaTime);
            UpdateFovKick(Time.unscaledDeltaTime);
        }

        public void SetDefaultOrthoSize(float newOrthoSize)
        {
            defaultOrthoSize = Mathf.Max(1f, newOrthoSize);
            RefreshFromScreen(force: true);
        }

        public void SetDefaultFOV(float newFOV)
        {
            defaultFOV = Mathf.Clamp(newFOV, 10f, 120f);
            RefreshFromScreen(force: true);
        }

        public void RefreshFromScreen(bool force = false)
        {
            float aspect = ResolveCurrentAspect();
            RefreshForAspect(aspect, force);
        }

        public void RefreshForAspect(float aspect, bool force = false)
        {
            EnsureCameraCached();
            if (aspect <= 0.01f) aspect = 9f / 16f;
            if (!force && hasCachedFrustum && Mathf.Abs(aspect - lastAspect) <= 0.001f)
            {
                return;
            }

            lastAspect = aspect;
            CachedAspect = aspect;
            CameraConfig cfg = ResolveConfig();

            if (cam != null)
            {
                if (cam.orthographic)
                {
                    cam.orthographicSize = CalculateOrthoSize(aspect, cfg) * CameraDistanceScale;
                    DistanceScale = 1f;
                }
                else
                {
                    float framingFov = CalculateVerticalFov(aspect, cfg, landscapeFovOverride);
                    float lensFov = framingFov * Mathf.Clamp(cfg.lensFovScale, 0.3f, 1f);
                    baseLensFov = lensFov;
                    cam.fieldOfView = hasAppliedFovKick ? Mathf.Clamp(lensFov + fovKickCurrent, 10f, 120f) : lensFov;
                    DistanceScale = Mathf.Tan(framingFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(lensFov * 0.5f * Mathf.Deg2Rad);
                    cam.nearClipPlane = Mathf.Clamp(cfg.nearClipPlane, 0.1f, offset.magnitude * DistanceScale * 0.5f);
                }
            }
            CachedFrameShift = IsAttractMode && aspect < 1f && attractConfig != null
                ? attractConfig.portraitVerticalFrameShift
                : ResolveFrameShift(aspect, cfg);
            CachedHorizontalShift = IsAttractMode && aspect >= 1f && attractConfig != null
                ? attractConfig.landscapeHorizontalFrameShift
                : 0f;
            ApplyFrameShift(cam, CachedFrameShift, CachedHorizontalShift);

            Quaternion viewRot = offset != Vector3.zero ? Quaternion.LookRotation(-offset) :
                hasShakeOffset ? unshakenRotation : transform.rotation;
            float vFov = cam != null ? (baseLensFov > 0f ? baseLensFov : cam.fieldOfView) : CalculateVerticalFov(aspect, cfg, landscapeFovOverride);
            bool ortho = cam != null && cam.orthographic;
            float orthoSize = CalculateOrthoSize(aspect, cfg);

            ComputeGroundFrustumQuad(
                EffectiveOffset,
                viewRot,
                vFov,
                aspect,
                ortho,
                orthoSize,
                frustumCornersXZ,
                frustumEdgeNormals,
                baseFrustumEdgeDists,
                out baseFrustumMaxCorner,
                CachedFrameShift,
                CachedHorizontalShift);
            hasCachedFrustum = true;
            ApplySpawnBounds();
        }

        /// <summary>
        /// Scales the full-framing ground quad to the reserved zoom: a dolly along the optical axis scales the quad
        /// around the hero, so the run zoom (20.7) and the boss pullback are plain multipliers.
        /// </summary>
        private void ApplySpawnBounds()
        {
            if (!hasCachedFrustum) return;
            CameraConfig cfg = ResolveConfig();
            float maxScale = (1f + MaxBossPullback) * spawnRingZoom;
            float spawnScale = (reserveBossSpawnBounds ? 1f + MaxBossPullback : 1f) * spawnRingZoom;
            // The look-ahead slides the view up to leadDistance off the hero; widen the hero-relative quad by it.
            float lead = cfg.leadDistance;
            for (int i = 0; i < frustumEdgeDists.Length; i++)
                frustumEdgeDists[i] = baseFrustumEdgeDists[i] * spawnScale + lead;
            float maxCornerRad = baseFrustumMaxCorner + lead;
            CachedFrustumMaxRadius = maxCornerRad * spawnScale;
            CachedSpawnRadiusMin = CachedFrustumMaxRadius + cfg.spawnMargin;
            CachedSpawnRadiusMax = CachedSpawnRadiusMin + cfg.spawnBandWidth;
            CachedLeashSpawnRadiusMax = maxCornerRad * maxScale + cfg.spawnMargin + cfg.spawnBandWidth;
            FrustumCacheVersion++;
        }

        /// <summary>
        /// Exact Zero-GC ray exit distance from target along <paramref name="dirXZ"/> to lie <c>spawnMargin + extraMargin</c>
        /// meters outside the projected ground frustum.
        /// </summary>
        public float GetOffscreenSpawnDistance(Vector3 dirXZ, float extraMargin = 0f)
        {
            if (!hasCachedFrustum)
            {
                RefreshForAspect(ResolveCurrentAspect(), force: true);
            }

            Vector2 d = new Vector2(dirXZ.x, dirXZ.z);
            float sqrMag = d.sqrMagnitude;
            if (sqrMag <= 1e-6f)
            {
                d = Vector2.up;
            }
            else
            {
                float inv = 1f / Mathf.Sqrt(sqrMag);
                d.x *= inv;
                d.y *= inv;
            }

            float margin = ResolveConfig().spawnMargin + Mathf.Max(0f, extraMargin);
            float minExit = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                float denom = frustumEdgeNormals[i].x * d.x + frustumEdgeNormals[i].y * d.y;
                if (denom > 1e-4f)
                {
                    float t = (frustumEdgeDists[i] + margin) / denom;
                    if (t < minExit) minExit = t;
                }
            }

            if (minExit == float.MaxValue || minExit <= 0f)
            {
                return CachedSpawnRadiusMin + Mathf.Max(0f, extraMargin);
            }

            return minExit;
        }

        public bool IsWorldOffsetInsideFrustum(Vector3 offsetFromTargetXZ, float margin = 0f)
        {
            if (!hasCachedFrustum)
            {
                RefreshForAspect(ResolveCurrentAspect(), force: true);
            }

            Vector2 p = new Vector2(offsetFromTargetXZ.x, offsetFromTargetXZ.z);
            for (int i = 0; i < 4; i++)
            {
                float signedDist = frustumEdgeNormals[i].x * p.x + frustumEdgeNormals[i].y * p.y - frustumEdgeDists[i];
                if (signedDist >= margin) return false;
            }
            return true;
        }

        public static float CalculateVerticalFov(float aspect, CameraConfig config)
        {
            return CalculateVerticalFov(aspect, config, 0f);
        }

        /// <param name="landscapeFovOverride">When &gt; 0, replaces <see cref="CameraConfig.landscapeShortSideFov"/>.</param>
        public static float CalculateVerticalFov(float aspect, CameraConfig config, float landscapeFovOverride)
        {
            if (aspect <= 0.01f) aspect = 9f / 16f;
            float shortSideFov = config != null ? config.shortSideFov : 35.98f;
            float landscapeFov = landscapeFovOverride > 0f
                ? landscapeFovOverride
                : (config != null ? config.landscapeShortSideFov : 50f);
            float minAspect = config != null ? config.minAspectRatio : (9f / 21f);
            float maxAspect = config != null ? config.maxAspectRatio : (21f / 9f);
            float minFov = config != null ? config.minVerticalFov : 22f;
            float maxFov = config != null ? config.maxVerticalFov : 80f;

            float vFov;
            if (aspect < 1f)
            {
                float effectiveAspect = Mathf.Max(aspect, minAspect);
                vFov = Camera.HorizontalToVerticalFieldOfView(shortSideFov, effectiveAspect);
            }
            else if (aspect <= maxAspect)
            {
                vFov = landscapeFov;
            }
            else
            {
                float clampedHorizontalFov = Camera.VerticalToHorizontalFieldOfView(landscapeFov, maxAspect);
                vFov = Camera.HorizontalToVerticalFieldOfView(clampedHorizontalFov, aspect);
            }

            return Mathf.Clamp(vFov, minFov, maxFov);
        }

        public static float CalculateOrthoSize(float aspect, CameraConfig config)
        {
            if (aspect <= 0.01f) aspect = 9f / 16f;
            float shortOrtho = config != null ? config.shortSideOrthoSize : 5f;
            float minAspect = config != null ? config.minAspectRatio : (9f / 21f);
            float maxAspect = config != null ? config.maxAspectRatio : (21f / 9f);

            if (aspect < 1f)
            {
                return shortOrtho / Mathf.Max(aspect, minAspect);
            }
            if (aspect <= maxAspect)
            {
                return shortOrtho;
            }
            return shortOrtho * (maxAspect / aspect);
        }

        public static void ComputeGroundFrustumQuad(
            Vector3 cameraOffset,
            Quaternion cameraRotation,
            float verticalFovDeg,
            float aspect,
            bool orthographic,
            float orthoSize,
            Vector2[] outCornersXZ,
            Vector2[] outEdgeNormals,
            float[] outEdgeDists,
            out float maxCornerRadius,
            float verticalShift = 0f,
            float horizontalShift = 0f)
        {
            if (aspect <= 0.01f) aspect = 9f / 16f;
            float topScale = 1f + verticalShift;
            float bottomScale = 1f - verticalShift;
            float leftScale = 1f - horizontalShift;
            float rightScale = 1f + horizontalShift;

            Vector3 fwd = cameraRotation * Vector3.forward;
            Vector3 right = cameraRotation * Vector3.right;
            Vector3 up = cameraRotation * Vector3.up;

            if (orthographic)
            {
                float halfH = Mathf.Max(0.5f, orthoSize);
                float halfW = halfH * aspect;
                outCornersXZ[0] = IntersectGround(cameraOffset - right * (halfW * leftScale) - up * (halfH * bottomScale), fwd);
                outCornersXZ[1] = IntersectGround(cameraOffset + right * (halfW * rightScale) - up * (halfH * bottomScale), fwd);
                outCornersXZ[2] = IntersectGround(cameraOffset + right * (halfW * rightScale) + up * (halfH * topScale), fwd);
                outCornersXZ[3] = IntersectGround(cameraOffset - right * (halfW * leftScale) + up * (halfH * topScale), fwd);
            }
            else
            {
                float halfH = Mathf.Tan(Mathf.Clamp(verticalFovDeg, 5f, 140f) * 0.5f * Mathf.Deg2Rad);
                float halfW = halfH * aspect;
                outCornersXZ[0] = IntersectGround(cameraOffset, (fwd - right * (halfW * leftScale) - up * (halfH * bottomScale)).normalized);
                outCornersXZ[1] = IntersectGround(cameraOffset, (fwd + right * (halfW * rightScale) - up * (halfH * bottomScale)).normalized);
                outCornersXZ[2] = IntersectGround(cameraOffset, (fwd + right * (halfW * rightScale) + up * (halfH * topScale)).normalized);
                outCornersXZ[3] = IntersectGround(cameraOffset, (fwd - right * (halfW * leftScale) + up * (halfH * topScale)).normalized);
            }

            Vector2 centroid = Vector2.zero;
            float maxRadSq = 0f;
            for (int i = 0; i < 4; i++)
            {
                centroid += outCornersXZ[i];
                float sq = outCornersXZ[i].sqrMagnitude;
                if (sq > maxRadSq) maxRadSq = sq;
            }
            centroid *= 0.25f;
            maxCornerRadius = Mathf.Sqrt(maxRadSq);

            for (int i = 0; i < 4; i++)
            {
                Vector2 a = outCornersXZ[i];
                Vector2 b = outCornersXZ[(i + 1) & 3];
                Vector2 edge = b - a;
                Vector2 n = new Vector2(edge.y, -edge.x);
                float lenSq = n.sqrMagnitude;
                if (lenSq > 1e-8f)
                {
                    n /= Mathf.Sqrt(lenSq);
                }
                else
                {
                    n = Vector2.up;
                }

                if (Vector2.Dot(n, a - centroid) < 0f)
                {
                    n = -n;
                }

                outEdgeNormals[i] = n;
                outEdgeDists[i] = Vector2.Dot(n, a);
            }
        }

        public static float ResolveFrameShift(float aspect, CameraConfig config)
        {
            if (config == null) return 0f;
            return aspect < 1f ? config.portraitFrameShift : config.landscapeFrameShift;
        }

        /// <summary>
        /// Off-axis projection: the frustum keeps its angle and FOV but slides vertically, so the hero sits off
        /// screen center. Same effect as a physical lens shift, without switching the camera to physical mode.
        /// </summary>
        public static void ApplyFrameShift(Camera camera, float shift, float horizontalShift = 0f)
        {
            if (camera == null) return;
            camera.ResetProjectionMatrix();
            if (Mathf.Abs(shift) < 1e-4f && Mathf.Abs(horizontalShift) < 1e-4f) return;
            Matrix4x4 projection = camera.projectionMatrix;
            if (camera.orthographic)
            {
                projection[1, 3] = -shift;
                projection[0, 3] = -horizontalShift;
            }
            else
            {
                projection[1, 2] = shift;
                projection[0, 2] = horizontalShift;
            }
            camera.projectionMatrix = projection;
        }

        private void UpdateLead(float deltaTime)
        {
            Vector3 position = target.position;
            if (!hasLeadSample || deltaTime <= 0f)
            {
                hasLeadSample = deltaTime > 0f || hasLeadSample;
                lastLeadTargetPosition = position;
                return;
            }

            CameraConfig cfg = ResolveConfig();
            Vector3 velocity = (position - lastLeadTargetPosition) / deltaTime;
            lastLeadTargetPosition = position;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            // Teleports and respawns read as huge speeds: ignore them instead of whipping the camera.
            Vector3 desired = speed > 0.01f && speed < cfg.leadFullSpeed * 6f
                ? velocity / speed * (cfg.leadDistance * Mathf.Clamp01(speed / cfg.leadFullSpeed))
                : (speed >= cfg.leadFullSpeed * 6f ? leadOffset : Vector3.zero);
            leadOffset = Vector3.SmoothDamp(leadOffset, desired, ref leadVelocity, cfg.leadSmoothTime, Mathf.Infinity, deltaTime);
        }

        private static Vector2 IntersectGround(Vector3 rayOrigin, Vector3 rayDir)
        {
            float dy = rayDir.y;
            if (dy > -0.05f) dy = -0.05f;
            float originY = Mathf.Max(0.5f, rayOrigin.y);
            float t = -originY / dy;
            return new Vector2(rayOrigin.x + rayDir.x * t, rayOrigin.z + rayDir.z * t);
        }

        private void EnsureCameraCached()
        {
            if (cam == null)
            {
                cam = GetComponent<Camera>();
                if (cam != null)
                {
                    defaultFOV = cam.fieldOfView;
                    defaultOrthoSize = cam.orthographicSize;
                }
            }
        }

        private float ResolveCurrentAspect()
        {
            if (layoutModeService != null && layoutModeService.ScreenHeight > 0)
            {
                return layoutModeService.Aspect;
            }
            if (Screen.height > 0)
            {
                return (float)Screen.width / Screen.height;
            }
            if (cam != null && cam.aspect > 0.01f)
            {
                return cam.aspect;
            }
            return 9f / 16f;
        }

        private CameraConfig ResolveConfig()
        {
            if (cameraConfig == null)
            {
                cameraConfig = Resources.Load<CameraConfig>(CameraConfig.RESOURCE_PATH);
                if (cameraConfig == null)
                {
                    cameraConfig = CameraConfig.CreateRuntimeDefault();
                }
            }
            return cameraConfig;
        }

        private void SubscribeLayoutEvents()
        {
            if (subscribedToLayout || layoutModeService == null) return;
            cachedLayoutModeHandler ??= HandleLayoutModeChanged;
            cachedScreenChangedHandler ??= HandleScreenChanged;
            layoutModeService.LayoutModeChanged += cachedLayoutModeHandler;
            layoutModeService.ScreenChanged += cachedScreenChangedHandler;
            subscribedToLayout = true;
        }

        private void UnsubscribeLayoutEvents()
        {
            if (!subscribedToLayout || layoutModeService == null) return;
            if (cachedLayoutModeHandler != null) layoutModeService.LayoutModeChanged -= cachedLayoutModeHandler;
            if (cachedScreenChangedHandler != null) layoutModeService.ScreenChanged -= cachedScreenChangedHandler;
            subscribedToLayout = false;
        }

        private void HandleLayoutModeChanged(LayoutMode _)
        {
            RefreshFromScreen(force: true);
        }

        private void HandleScreenChanged()
        {
            RefreshFromScreen(force: false);
        }
    }
}
