using ProjectB.Core;
using ProjectB.Data.Platform;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Keeps the floor's <see cref="GroundSurfaceBake"/> under the camera while the graphics level bakes the floor
    /// (<see cref="GraphicsQualityService.WantsBakedFloor"/>), and tells the service when the floor may draw from it.
    /// Runs after the camera has moved. The window is sized for the widest view of the camera's mode (the run's full
    /// framing with the boss pullback, or the attract fight), and grows if the view still outgrows it. Off the baked
    /// levels the bake is released.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class GroundSurfaceBakeDriver : MonoBehaviour
    {
        private Material floorSource;
        private MeshRenderer floorRenderer;
        private GraphicsQualityService quality;
        private Camera cachedCamera;
        private CameraController cachedController;
        private GroundSurfaceBake bake;
        private int paletteVersion;

        /// <summary>The floor's driver (DEV probe).</summary>
        public static GroundSurfaceBakeDriver Active { get; private set; }

        public GroundSurfaceBake Bake => bake;

        /// <summary>The ground the camera sees now (DEV probe), metres.</summary>
        public Rect LastView { get; private set; }

        public void Init(Material source, MeshRenderer renderer, GraphicsQualityService service)
        {
            floorSource = source;
            floorRenderer = renderer;
            quality = service;
            Active = this;
        }

        private void LateUpdate()
        {
            if (quality == null || floorSource == null || !quality.WantsBakedFloor)
            {
                ReleaseBake();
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
            Vector2 needed = view.size * config.bakedFloorMargin;
            if (bake != null && !bake.Fits(needed)) ReleaseBake();
            if (bake == null)
            {
                // Sized for the widest view of this mode: a dolly scales the ground in view about one point.
                float widest = cachedController != null
                    ? Mathf.Max(1f, cachedController.MaxFramingScale / Mathf.Max(0.1f, cachedController.FramingScale))
                    : 1f;
                bake = GroundSurfaceBake.Create(floorSource, needed * widest, config.bakedFloorTexelsPerMeter,
                    config.bakedFloorMaxTexels, config.bakedFloorMips, config.bakedFloorStepTexels,
                    config.bakedFloorBakeFrames);
                paletteVersion = LightingPresetService.GroundPaletteVersion;
                if (bake == null)
                {
                    quality.FloorBakeReady = false;
                    enabled = false;
                    return;
                }
            }
            if (paletteVersion != LightingPresetService.GroundPaletteVersion)
            {
                paletteVersion = LightingPresetService.GroundPaletteVersion;
                bake.Invalidate();
            }

            Vector3 toCamera = cachedController != null ? cachedController.EffectiveOffset : -cachedCamera.transform.forward;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            long texelsBefore = bake.TexelsBaked;
#endif
            bake.Track(view.center, toCamera);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            CountTrackTime(System.Diagnostics.Stopwatch.GetTimestamp() - started, bake.TexelsBaked != texelsBefore);
#endif
            quality.FloorBakeReady = bake.Ready;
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
                Ray ray = camera.ViewportPointToRay(new Vector3(i & 1, i >> 1, 0f));
                if (ray.direction.y > -0.02f) return false;
                float t = -ray.origin.y / ray.direction.y;
                float x = ray.origin.x + ray.direction.x * t;
                float z = ray.origin.z + ray.direction.z * t;
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                minZ = Mathf.Min(minZ, z);
                maxZ = Mathf.Max(maxZ, z);
            }
            view = Rect.MinMaxRect(minX, minZ, maxX, maxZ);
            return true;
        }

        private void ReleaseBake()
        {
            if (bake == null) return;
            bake.Release();
            bake = null;
            if (quality != null) quality.FloorBakeReady = false;
        }

        private void OnDisable() => ReleaseBake();

        private void OnDestroy()
        {
            ReleaseBake();
            if (Active == this) Active = null;
        }
    }
}
