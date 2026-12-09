using System;
using UnityEngine;

namespace ProjectB.Data.Platform
{
    /// <summary>Floor shader path of a graphics level (ProjectB/ArenaGround keywords).</summary>
    public enum FloorDetail
    {
        /// <summary>Full parallax trace of the stone relief (_GROUND_RELIEF).</summary>
        Full = 0,
        /// <summary>Grooves and stone walls without parallax (_GROUND_GROOVES): nearly the same look at under half the cost.</summary>
        Grooves = 1,
    }

    /// <summary>One step of the graphics ladder: what the picture keeps at this level.</summary>
    [Serializable]
    public struct GraphicsLevel
    {
        public FloorDetail floor;
        [Tooltip("3D pixels per CSS pixel. The URP render scale is this over the canvas pixel ratio, clamped to " +
                 "[0.3, 1]: a density at or above the canvas ratio draws the 3D at the full canvas resolution.")]
        [Range(0.3f, 3f)] public float renderDensity;
        [Tooltip("Highest canvas pixel ratio at this level (Web). It lowers the loader's value, never raises it; the UI " +
                 "is drawn at the canvas ratio, so this is the only switch that also costs text sharpness.")]
        [Range(0.5f, 3f)] public float pixelRatioCap;
        [Tooltip("Most local lights the shaders loop over (hero, boss, effects, nearest lanterns).")]
        [Range(1, 8)] public int lightCap;
        [Tooltip("Cheaper puddles and ground effects (global keyword PROJECTB_FX_LITE): no local light, glints or second " +
                 "noise layers in puddles, one noise layer in soft ground effects. The main pattern and edges stay.")]
        public bool liteEffects;

        public GraphicsLevel(FloorDetail floor, float renderDensity, float pixelRatioCap, int lightCap, bool liteEffects)
        {
            this.floor = floor;
            this.renderDensity = renderDensity;
            this.pixelRatioCap = pixelRatioCap;
            this.lightCap = lightCap;
            this.liteEffects = liteEffects;
        }
    }

    /// <summary>
    /// A level as it lands on this device: the canvas pixel ratio and render scale follow from the loader's pixel
    /// ratio, so on a screen with pixel ratio 1 the density steps above 1 all draw the same picture.
    /// </summary>
    public readonly struct GraphicsLevelState
    {
        public readonly FloorDetail Floor;
        /// <summary>Canvas pixel ratio in use (Web); 1 on other platforms, where it is never changed.</summary>
        public readonly float PixelRatio;
        /// <summary>Factor on the URP asset's own render scale (0.3..1).</summary>
        public readonly float RenderScale;
        public readonly int LightCap;
        public readonly bool LiteEffects;

        public GraphicsLevelState(FloorDetail floor, float pixelRatio, float renderScale, int lightCap, bool liteEffects)
        {
            Floor = floor;
            PixelRatio = pixelRatio;
            RenderScale = renderScale;
            LightCap = lightCap;
            LiteEffects = liteEffects;
        }

        /// <summary>3D pixels relative to a canvas at pixel ratio 1 (what the GPU pays per frame for the scene).</summary>
        public float ScenePixels => PixelRatio * PixelRatio * RenderScale * RenderScale;

        /// <summary>Draws the same picture (within rounding of the ratios).</summary>
        public bool SameAs(in GraphicsLevelState other) =>
            Floor == other.Floor && LightCap == other.LightCap && LiteEffects == other.LiteEffects &&
            Mathf.Abs(PixelRatio - other.PixelRatio) < 0.01f && Mathf.Abs(RenderScale - other.RenderScale) < 0.01f;

        /// <summary>Draws fewer pixels than <paramref name="other"/>: the canvas or the 3D got smaller.</summary>
        public bool HasFewerPixelsThan(in GraphicsLevelState other) =>
            PixelRatio < other.PixelRatio - 0.01f || RenderScale < other.RenderScale - 0.01f;
    }

    /// <summary>
    /// Adaptive graphics quality for weak GPUs (mobile Web first). The ladder goes from the full picture down. Every scene
    /// starts at this device's start level and steps down while gameplay frames stay slower than the target and the frame
    /// waits for the GPU (a CPU-bound frame gains nothing from fewer pixels). A step that draws fewer pixels but does not
    /// shorten the frame is undone. Steps in the first <see cref="startWindowSeconds"/> of a scene (a light opening) set
    /// the start level; later ones (a crowd, a screen of puddles) last until the next scene, so one heavy fight does not
    /// blur the next run. A scene opening with a lot of headroom steps up once.
    /// The canvas pixel ratio is only ever lowered from the loader's value (<see cref="maxPixelRatio"/> and the level caps).
    /// </summary>
    [CreateAssetMenu(fileName = "GraphicsQualityConfig", menuName = "ProjectB/Platform/Graphics Quality Config")]
    public class GraphicsQualityConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "GraphicsQualityConfig";
        public const float MinRenderScale = 0.3f;

        [Tooltip("Level 0 is the full picture; each next level is cheaper. Ordered from best to cheapest. Levels that " +
                 "draw the same picture on a device (e.g. density steps above its pixel ratio) are skipped there.")]
        public GraphicsLevel[] levels = DefaultLevels();

        [Header("Canvas pixel ratio (Web)")]
        [Tooltip("The loader's devicePixelRatio is lowered to this when higher, never raised (CrazyGames already gives 1 on iOS and low-memory Android).")]
        [Range(1f, 4f)] public float maxPixelRatio = 2f;

        [Header("Calibration")]
        [Tooltip("Frame rate the ladder aims for during gameplay.")]
        [Range(15f, 60f)] public float targetFps = 30f;
        [Tooltip("Step down when the frame (the window's mean, its slowest 5% left out) is slower than the target by this " +
                 "factor. Frames start on a vsync, so near the target they mix 33.3 ms with a refresh longer: 1.05 keeps about " +
                 "28 fps or more (hysteresis against noise).")]
        [Range(1f, 1.5f)] public float slowFactor = 1.05f;
        [Tooltip("A frame counts as GPU-bound when its interval exceeds the CPU work by this factor, plus 1.5 ms and one " +
                 "display refresh (frames wait for the next vsync, so a CPU-bound frame can be a refresh longer than its work).")]
        [Range(1f, 2f)] public float gpuBoundFactor = 1.15f;
        [Tooltip("Gameplay seconds sampled per decision.")]
        [Range(1f, 10f)] public float windowSeconds = 3f;
        [Tooltip("Seconds ignored after a level change, a scene load or a pause, while shaders, pools and the frame settle.")]
        [Range(0f, 10f)] public float settleSeconds = 2f;
        [Tooltip("Frames needed in a window before it can decide.")]
        [Range(5, 300)] public int minFrames = 15;
        [Tooltip("Most levels skipped in one decision when frames are far slower than the target.")]
        [Range(1, 6)] public int maxStepsPerDecision = 4;
        [Tooltip("A step that draws fewer pixels must shorten the frame by this share or bring it within the target, or it " +
                 "is undone and the ladder holds there until frames get clearly slower (the frame was not waiting for pixels).")]
        [Range(0f, 0.3f)] public float minStepGain = 0.07f;
        [Tooltip("After an undone step, try again only once the frame is this much slower than when it failed.")]
        [Range(1f, 2f)] public float retryAfterSlowdown = 1.2f;
        [Tooltip("Hit-stops and other short freezes keep the window; a longer stop (pause, LevelUp) restarts it.")]
        [Range(0.1f, 5f)] public float pauseResetSeconds = 0.5f;
        [Tooltip("Gameplay seconds at the start of a scene whose steps become this device's start level (the opening of " +
                 "a run is light); steps after it last until the next scene loads.")]
        [Range(5f, 120f)] public float startWindowSeconds = 30f;
        [Tooltip("In the start window, a frame at or below this share of the target allows one step up per scene " +
                 "(a level saved after a slow start or a busy moment comes back).")]
        [Range(0.3f, 0.9f)] public float upHeadroom = 0.6f;
        [Tooltip("A step check needs comparable scenes: when the CPU work moved by more than this share between the " +
                 "windows before and after the step, the scene changed (a crowd came or went) and the step is kept.")]
        [Range(0.05f, 1f)] public float sceneChangeCpu = 0.25f;
        [Tooltip("Calibrate in the Editor too (its frame times are not representative; off by default).")]
        public bool calibrateInEditor;

        public int LevelCount => levels != null ? levels.Length : 0;

        public GraphicsLevel GetLevel(int index)
        {
            if (levels == null || levels.Length == 0) return new GraphicsLevel(FloorDetail.Full, 4f, 4f, 8, false);
            return levels[Mathf.Clamp(index, 0, levels.Length - 1)];
        }

        /// <summary>
        /// Level <paramref name="index"/> on a device whose loader gave <paramref name="loaderPixelRatio"/> (0 when the
        /// platform has no canvas pixel ratio: everything is then relative to the native framebuffer).
        /// </summary>
        public GraphicsLevelState Resolve(int index, float loaderPixelRatio)
        {
            GraphicsLevel level = GetLevel(index);
            float canvas = loaderPixelRatio > 0f
                ? Mathf.Min(loaderPixelRatio, Mathf.Min(maxPixelRatio, Mathf.Max(0.5f, level.pixelRatioCap)))
                : 1f;
            float scale = Mathf.Clamp(level.renderDensity / canvas, MinRenderScale, 1f);
            return new GraphicsLevelState(level.floor, canvas, scale, Mathf.Clamp(level.lightCap, 1, 8), level.liteEffects);
        }

        /// <summary>
        /// The level <paramref name="steps"/> visible steps below <paramref name="from"/> on this device: levels that
        /// draw the same picture as the one before them do not count. Stops at the bottom.
        /// </summary>
        public int StepDown(int from, int steps, float loaderPixelRatio)
        {
            int level = Mathf.Clamp(from, 0, Mathf.Max(0, LevelCount - 1));
            GraphicsLevelState current = Resolve(level, loaderPixelRatio);
            for (int s = 0; s < steps; s++)
            {
                int next = level + 1;
                while (next < LevelCount && Resolve(next, loaderPixelRatio).SameAs(current)) next++;
                if (next >= LevelCount) break;
                level = next;
                current = Resolve(level, loaderPixelRatio);
            }
            return level;
        }

        /// <summary>No cheaper picture below <paramref name="level"/> on this device.</summary>
        public bool IsBottom(int level, float loaderPixelRatio) => StepDown(level, 1, loaderPixelRatio) == level;

        /// <summary>
        /// The next better picture above <paramref name="from"/> on this device: the highest-index level above it that
        /// draws differently, among levels that draw the same picture the first of them (as <see cref="StepDown"/> would
        /// land on it). <paramref name="from"/> itself at the top.
        /// </summary>
        public int StepUp(int from, float loaderPixelRatio)
        {
            int level = Mathf.Clamp(from, 0, Mathf.Max(0, LevelCount - 1));
            GraphicsLevelState current = Resolve(level, loaderPixelRatio);
            int up = level - 1;
            while (up >= 0 && Resolve(up, loaderPixelRatio).SameAs(current)) up--;
            if (up < 0) return level;
            // Several levels may draw that better picture: take the first of them, the one stepping down lands on.
            GraphicsLevelState better = Resolve(up, loaderPixelRatio);
            while (up > 0 && Resolve(up - 1, loaderPixelRatio).SameAs(better)) up--;
            return up;
        }

        /// <summary>
        /// Best to cheapest. Puddle effects and the floor get cheaper first (most of the GPU frame in a busy fight on a
        /// weak GPU, little of the look); then the 3D resolution, then the canvas pixel ratio (it also softens the UI),
        /// then fewer lights with ever lower 3D resolution.
        /// </summary>
        public static GraphicsLevel[] DefaultLevels() => new[]
        {
            new GraphicsLevel(FloorDetail.Full, 2f, 2f, 8, false),
            new GraphicsLevel(FloorDetail.Grooves, 2f, 2f, 8, false),
            new GraphicsLevel(FloorDetail.Grooves, 2f, 2f, 8, true),
            new GraphicsLevel(FloorDetail.Grooves, 1.5f, 2f, 8, true),
            new GraphicsLevel(FloorDetail.Grooves, 1.25f, 1.5f, 8, true),
            new GraphicsLevel(FloorDetail.Grooves, 1f, 1f, 8, true),
            new GraphicsLevel(FloorDetail.Grooves, 0.85f, 1f, 6, true),
            new GraphicsLevel(FloorDetail.Grooves, 0.75f, 1f, 6, true),
            new GraphicsLevel(FloorDetail.Grooves, 0.67f, 1f, 4, true),
            new GraphicsLevel(FloorDetail.Grooves, 0.6f, 1f, 4, true),
            new GraphicsLevel(FloorDetail.Grooves, 0.53f, 1f, 4, true),
        };

        public static GraphicsQualityConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<GraphicsQualityConfig>();
            config.hideFlags = HideFlags.DontSave;
            return config;
        }
    }
}
