using ProjectB.Core;
using ProjectB.Data.Platform;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Arena
{
    /// <summary>
    /// Keeps the floor's <see cref="GroundSurfaceBake"/> under the camera while the graphics level bakes the floor
    /// (<see cref="GraphicsQualityService.WantsBakedFloor"/>), and tells the service when the floor may draw from it.
    /// Runs after the camera has moved. A baked texel is about one 3D pixel at the centre of the view, in the framing
    /// the camera plans for (<see cref="CameraController.PlannedFramingRatio"/>: the slow run zoom, the boss pullback's
    /// full reach in a boss fight), so the floor is as sharp as the one drawn per pixel at every level. When the wanted
    /// texel drifts (the run zoom, a boss fight, a level change, a rotated screen) a new bake is made at the new size
    /// over a few frames while the current one keeps drawing. Off the baked levels the bakes are released.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class GroundSurfaceBakeDriver : MonoBehaviour
    {
        private Material floorSource;
        private MeshRenderer floorRenderer;
        private GraphicsQualityService quality;
        private Camera cachedCamera;
        private CameraController cachedController;
        // The bake the floor draws from (or the first one, being baked); the next one, baked at a new texel size.
        private GroundSurfaceBake bake;
        private GroundSurfaceBake next;
        private int paletteVersion;

        /// <summary>The floor's driver (DEV probe).</summary>
        public static GroundSurfaceBakeDriver Active { get; private set; }

        public GroundSurfaceBake Bake => bake;
        /// <summary>The bake being made at a new texel size, if any (DEV probe).</summary>
        public GroundSurfaceBake NextBake => next;
        /// <summary>Bakes replaced by one at a new texel size (DEV probe).</summary>
        public int Rebuilds { get; private set; }
        /// <summary>The ground the camera sees now (DEV probe), metres.</summary>
        public Rect LastView { get; private set; }
        /// <summary>The texel the bake wants now (DEV probe), metres.</summary>
        public float WantedTexel { get; private set; }

        /// <param name="camera">The camera to follow; null finds the game camera (tests pass their own).</param>
        public void Init(Material source, MeshRenderer renderer, GraphicsQualityService service, Camera camera = null)
        {
            floorSource = source;
            floorRenderer = renderer;
            quality = service;
            if (camera != null)
            {
                cachedCamera = camera;
                cachedController = camera.GetComponent<CameraController>();
            }
            Active = this;
        }

        private void LateUpdate() => Tick();

        /// <summary>One frame of upkeep (LateUpdate; tests call it directly).</summary>
        public void Tick()
        {
            if (quality == null || floorSource == null || !quality.WantsBakedFloor)
            {
                ReleaseBakes();
                return;
            }
            // A DEV measurement copy on the renderer draws the floor per pixel: nothing to keep up meanwhile.
            if (floorRenderer == null || floorRenderer.sharedMaterial != quality.FloorMaterial) return;
            if (!ResolveCamera() || !TryGroundView(cachedCamera, out Rect view))
            {
                quality.FloorBakeReady = false;
                return;
            }
            LastView = view;

            GraphicsQualityConfig config = quality.Config;
            float planned = cachedController != null ? Mathf.Max(0.1f, cachedController.PlannedFramingRatio) : 1f;
            float pixels = cachedCamera.pixelWidth * RenderScale();
            if (!TryPixelFootprint(cachedCamera, pixels, out float pixel)) pixel = view.width / Mathf.Max(1f, pixels);
            WantedTexel = Mathf.Max(1f / Mathf.Max(1f, config.bakedFloorTexelsPerMeter),
                pixel * planned / Mathf.Max(0.25f, config.bakedFloorTexelsPerPixel));
            Vector2 plannedView = view.size * (planned * config.bakedFloorMargin);
            Vector2 window = plannedView * config.bakedFloorRebuildRatio;

            if (paletteVersion != LightingPresetService.GroundPaletteVersion)
            {
                paletteVersion = LightingPresetService.GroundPaletteVersion;
                bake?.Invalidate();
                next?.Invalidate();
            }

            if (bake == null)
            {
                bake = CreateBake(config, window, config.bakedFloorBakeFrames);
                if (bake == null)
                {
                    quality.FloorBakeReady = false;
                    enabled = false;
                    return;
                }
            }
            else if (next == null && NeedsRebuild(bake, config, plannedView, window))
            {
                next = CreateBake(config, window, config.bakedFloorRebuildFrames);
            }

            Vector3 toCamera = cachedController != null ? cachedController.EffectiveOffset : -cachedCamera.transform.forward;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            long texelsBefore = bake.TexelsBaked + (next != null ? next.TexelsBaked : 0);
#endif
            bake.Track(view.center, toCamera);
            if (next != null)
            {
                next.Track(view.center, toCamera);
                if (next.Ready)
                {
                    // Catch up with the camera's moves since the full bake started, then draw from it.
                    next.Track(view.center, toCamera);
                    next.SetBakeFrames(config.bakedFloorBakeFrames);
                    bake.Release();
                    bake = next;
                    next = null;
                    Rebuilds++;
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long texelsAfter = bake.TexelsBaked + (next != null ? next.TexelsBaked : 0);
            CountTrackTime(System.Diagnostics.Stopwatch.GetTimestamp() - started, texelsAfter != texelsBefore);
#endif
            // The view may have outgrown the window before the next bake is ready: the grooves path meanwhile.
            bool ready = bake.Ready && bake.Fits(view.size);
            if (ready && GroundSurfaceBake.Bound != bake) bake.Bind();
            quality.FloorBakeReady = ready;
        }

        private GroundSurfaceBake CreateBake(GraphicsQualityConfig config, Vector2 window, int frames) =>
            GroundSurfaceBake.Create(floorSource, window, 1f / WantedTexel, config.bakedFloorMaxTexels,
                config.bakedFloorMips, config.bakedFloorStepTexels, frames);

        /// <summary>
        /// The planned view outgrew the bake, or the texel it would get now drifted past the rebuild ratio either way
        /// (coarser: the camera backs out; finer: it comes closer or the level draws more pixels).
        /// </summary>
        private bool NeedsRebuild(GroundSurfaceBake current, GraphicsQualityConfig config, Vector2 plannedView, Vector2 window)
        {
            if (!current.Fits(plannedView)) return true;
            GroundSurfaceBake.ComputeLayout(window, 1f / WantedTexel, GroundSurfaceBake.TexelLimit(config.bakedFloorMaxTexels),
                current.MipCount, config.bakedFloorStepTexels, out _, out _, out float texel, out _);
            float drift = texel / current.TexelMetres;
            float ratio = Mathf.Max(1.01f, config.bakedFloorRebuildRatio);
            return drift > ratio || drift * ratio < 1f;
        }

        private static float RenderScale()
        {
            UniversalRenderPipelineAsset asset = UniversalRenderPipeline.asset;
            return asset != null ? asset.renderScale : 1f;
        }

        private bool ResolveCamera()
        {
            if (cachedCamera != null && cachedCamera.isActiveAndEnabled) return true;
            cachedController = CameraController.Active;
            cachedCamera = cachedController != null ? cachedController.GetComponent<Camera>() : Camera.main;
            if (cachedCamera != null && cachedController == null) cachedController = cachedCamera.GetComponent<CameraController>();
            return cachedCamera != null;
        }

        /// <summary>The bounding box on the ground (y = 0) of what the camera sees; false when a corner looks above it.</summary>
        public static bool TryGroundView(Camera camera, out Rect view)
        {
            view = default;
            if (camera == null) return false;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                if (!TryGroundPoint(camera, new Vector2(i & 1, i >> 1), out Vector2 point)) return false;
                minX = Mathf.Min(minX, point.x);
                maxX = Mathf.Max(maxX, point.x);
                minZ = Mathf.Min(minZ, point.y);
                maxZ = Mathf.Max(maxZ, point.y);
            }
            view = Rect.MinMaxRect(minX, minZ, maxX, maxZ);
            return true;
        }

        /// <summary>
        /// Metres of ground across one of <paramref name="pixels"/> horizontal 3D pixels at the centre of the view (the
        /// finer of its two sides: the camera looks down at an angle, so a pixel is longer than wide on the ground).
        /// </summary>
        public static bool TryPixelFootprint(Camera camera, float pixels, out float metres)
        {
            metres = 0f;
            if (camera == null || pixels < 1f) return false;
            float step = 1f / pixels;
            if (!TryGroundPoint(camera, new Vector2(0.5f - step * 0.5f, 0.5f), out Vector2 a) ||
                !TryGroundPoint(camera, new Vector2(0.5f + step * 0.5f, 0.5f), out Vector2 b)) return false;
            metres = Vector2.Distance(a, b);
            return metres > 1e-5f;
        }

        private static bool TryGroundPoint(Camera camera, Vector2 viewport, out Vector2 point)
        {
            Ray ray = camera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            point = default;
            if (ray.direction.y > -0.02f) return false;
            float t = -ray.origin.y / ray.direction.y;
            point = new Vector2(ray.origin.x + ray.direction.x * t, ray.origin.z + ray.direction.z * t);
            return true;
        }

        private void ReleaseBakes()
        {
            next?.Release();
            next = null;
            if (bake == null) return;
            bake.Release();
            bake = null;
            if (quality != null) quality.FloorBakeReady = false;
        }

        private void OnDisable() => ReleaseBakes();

        private void OnDestroy()
        {
            ReleaseBakes();
            if (Active == this) Active = null;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private long trackTicks;
        private long trackBakeTicks;
        private long trackMaxTicks;
        private int trackFrames;
        private int trackBakeFrames;

        private void CountTrackTime(long ticks, bool baked)
        {
            trackTicks += ticks;
            trackFrames++;
            if (ticks > trackMaxTicks) trackMaxTicks = ticks;
            if (!baked) return;
            trackBakeTicks += ticks;
            trackBakeFrames++;
        }

        /// <summary>DEV probe: processor time of <see cref="GroundSurfaceBake.Track"/> since the last reset.</summary>
        public string TrackTimeReport(bool reset)
        {
            double msPerTick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            string report = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "track {0} frames, {1:0.000} ms per frame; baking in {2} frames, {3:0.000} ms each; max {4:0.000} ms",
                trackFrames, trackFrames > 0 ? trackTicks * msPerTick / trackFrames : 0.0, trackBakeFrames,
                trackBakeFrames > 0 ? trackBakeTicks * msPerTick / trackBakeFrames : 0.0, trackMaxTicks * msPerTick);
            if (reset)
            {
                trackTicks = trackBakeTicks = trackMaxTicks = 0;
                trackFrames = trackBakeFrames = 0;
            }
            return report;
        }
#endif
    }
}
