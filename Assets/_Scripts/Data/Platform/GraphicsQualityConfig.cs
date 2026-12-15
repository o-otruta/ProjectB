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
        /// <summary>
        /// The grooves look baked into a world-space texture around the camera (_GROUND_BAKED, GroundSurfaceBake): the
        /// floor pass only samples and lights it. Grooves until the first bake is ready.
        /// </summary>
        Baked = 2,
    }

    /// <summary>One step of the graphics ladder: what the picture keeps at this level.</summary>
    [Serializable]
    public struct GraphicsLevel
    {
        public FloorDetail floor;
        [Tooltip("3D pixels per CSS pixel. The URP render scale is this over the canvas pixel ratio, clamped to " +
                 "[minRenderDensity / ratio, 1]: a density at or above the canvas ratio draws the 3D at the full canvas " +
                 "resolution. The canvas itself (and the UI on it) always keeps the loader's pixel ratio.")]
        [Range(0.3f, 3f)] public float renderDensity;
        [Tooltip("Most local lights the shaders loop over (hero, boss, effects, nearest lanterns).")]
        [Range(1, 8)] public int lightCap;
        [Tooltip("Cheaper puddles and ground effects (global keyword PROJECTB_FX_LITE): no local light, glints or second " +
                 "noise layers in puddles, one noise layer in soft ground effects. The main pattern and edges stay.")]
        public bool liteEffects;
        [Tooltip("Physics steps per second at this level; 0 keeps the project's fixed timestep (50). Only for the weak-device " +
                 "levels, where frames run near 30 fps: input is read once a frame there, so 30 steps cost no control, and " +
                 "the hero's Rigidbody interpolates between them. Enemies and projectiles move in Update and do not care.")]
        [Range(0, 60)] public int physicsHz;
        [Tooltip("No sun shadows (the URP asset's shadow distance goes to 0): the shadow casters are neither culled nor " +
                 "drawn, about 0.9 ms of the main thread on the weak tablet. Visible (trees, props and the hero lose their " +
                 "shadows; enemies keep their blob shadows), so only the bottom level. A frame held by the CPU steps here too.")]
        public bool noShadows;
        [Tooltip("Share of the grass left out (tufts, seam wisps, lawn-edge blades; whole clumps go): 0 draws all of it. " +
                 "Small props stay. Grass is the main cost of a lawn-heavy map on weak GPUs (task 51).")]
        [Range(0f, 0.9f)] public float grassThinning;

        public GraphicsLevel(FloorDetail floor, float renderDensity, int lightCap, bool liteEffects, int physicsHz = 0,
            bool noShadows = false, float grassThinning = 0f)
        {
            this.floor = floor;
            this.renderDensity = renderDensity;
            this.lightCap = lightCap;
            this.liteEffects = liteEffects;
            this.physicsHz = physicsHz;
            this.noShadows = noShadows;
            this.grassThinning = grassThinning;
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
        /// <summary>Factor on the URP asset's own render scale (minRenderScale..1).</summary>
        public readonly float RenderScale;
        public readonly int LightCap;
        public readonly bool LiteEffects;
        /// <summary>Physics steps per second; 0 keeps the project's fixed timestep.</summary>
        public readonly int PhysicsHz;
        /// <summary>Sun shadows drawn.</summary>
        public readonly bool Shadows;
        /// <summary>Share of the grass drawn (1 = all of it).</summary>
        public readonly float GrassShare;

        public GraphicsLevelState(FloorDetail floor, float pixelRatio, float renderScale, int lightCap, bool liteEffects,
            int physicsHz = 0, bool shadows = true, float grassShare = 1f)
        {
            Floor = floor;
            PixelRatio = pixelRatio;
            RenderScale = renderScale;
            LightCap = lightCap;
            LiteEffects = liteEffects;
            PhysicsHz = physicsHz;
            Shadows = shadows;
            GrassShare = grassShare;
        }

        /// <summary>3D pixels relative to a canvas at pixel ratio 1 (what the GPU pays per frame for the scene).</summary>
        public float ScenePixels => PixelRatio * PixelRatio * RenderScale * RenderScale;

        /// <summary>Same settings: draws the same picture (within rounding of the ratios) at the same physics rate.</summary>
        public bool SameAs(in GraphicsLevelState other) =>
            Floor == other.Floor && LightCap == other.LightCap && LiteEffects == other.LiteEffects &&
            PhysicsHz == other.PhysicsHz && Shadows == other.Shadows &&
            Mathf.Abs(GrassShare - other.GrassShare) < 0.01f &&
            Mathf.Abs(PixelRatio - other.PixelRatio) < 0.01f && Mathf.Abs(RenderScale - other.RenderScale) < 0.01f;

        /// <summary>Draws fewer pixels than <paramref name="other"/>: the canvas or the 3D got smaller.</summary>
        public bool HasFewerPixelsThan(in GraphicsLevelState other) =>
            PixelRatio < other.PixelRatio - 0.01f || RenderScale < other.RenderScale - 0.01f;

        /// <summary>
        /// Takes less main-thread work than <paramref name="other"/>: the shadows go off or physics steps less often
        /// (0 is the project's own rate, the fastest on the ladder).
        /// </summary>
        public bool SavesCpuOver(in GraphicsLevelState other) =>
            (!Shadows && other.Shadows) || (PhysicsHz > 0 && (other.PhysicsHz <= 0 || PhysicsHz < other.PhysicsHz));
    }

    /// <summary>
    /// Adaptive graphics quality for weak GPUs (mobile Web first). The ladder goes from the full picture down. Every scene
    /// starts at this device's start level and steps down while gameplay frames stay slower than the target and the frame
    /// waits for the GPU (a CPU-bound frame gains nothing from fewer pixels); a frame held by the CPU steps only to a next
    /// level that keeps the pixels and takes less main-thread work (<see cref="CpuStepDown"/>). A step that draws fewer
    /// pixels but does not shorten the frame is undone. Steps in the first <see cref="startWindowSeconds"/> of a scene (a light opening) set
    /// the start level; later ones (a crowd, a screen of puddles) last until the next scene, so one heavy fight does not
    /// blur the next run. A scene opening with a lot of headroom steps up once.
    /// Only the 3D resolution changes: the canvas keeps the loader's pixel ratio (above <see cref="maxPixelRatio"/> it is
    /// lowered once, the same at every level), so UI text stays as sharp as the browser draws it (author's decision
    /// 09.12.2026: a lower canvas ratio softened every font).
    /// </summary>
    [CreateAssetMenu(fileName = "GraphicsQualityConfig", menuName = "ProjectB/Platform/Graphics Quality Config")]
    public class GraphicsQualityConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "GraphicsQualityConfig";

        [Tooltip("Level 0 is the full picture; each next level is cheaper. Ordered from best to cheapest. Levels that " +
                 "draw the same picture on a device (e.g. density steps above its pixel ratio) are skipped there.")]
        public GraphicsLevel[] levels = DefaultLevels();

        [Tooltip("3D pixels per CSS pixel never go below this at any level (author's floor: the 3D blurs too much below " +
                 "0.75 of a CSS pixel; at pixel ratio 1.5 that is render scale 0.5). Levels whose density would go lower " +
                 "draw at this density and differ only in their other settings.")]
        [Range(0.3f, 1f)] public float minRenderDensity = 0.75f;

        [Header("Canvas pixel ratio (Web)")]
        [Tooltip("The loader's devicePixelRatio is lowered to this when higher, never raised (CrazyGames already gives 1 on " +
                 "iOS and low-memory Android). The same at every level: text above ratio 2 looks no sharper on a phone.")]
        [Range(1f, 4f)] public float maxPixelRatio = 2f;

        [Header("Menu background (22.10)")]
        [Tooltip("The main menu and its attract fight draw lighter than the run, whatever the ladder level (author's " +
                 "decision 12.12.2026: the tablet's menu sat right on the calm-fight threshold with a 54 ms frame every " +
                 "twentieth). Only parts that switch no shader variant, so the menu needs no other warmup than the run: " +
                 "the floor path, the cheap-effects keyword and the sun shadows (_MAIN_LIGHT_SHADOWS) keep the level's. " +
                 "Measured 13.12.2026 on the tablet, the 3D resolution is what counts there; shadows off saved ~4 ms of " +
                 "the 95th-percentile frame. The run drops the profile.")]
        public bool menuProfile = true;
        [Tooltip("Most local lights in the menu (hero, effects, nearest lanterns); the ladder's cap applies when lower.")]
        [Range(1, 8)] public int menuLightCap = 4;
        [Tooltip("The menu's 3D resolution as a share of the ladder level's, never below minRenderDensity. The UI keeps " +
                 "the canvas resolution.")]
        [Range(0.3f, 1f)] public float menuRenderScale = 0.75f;

        [Header("Post-processing")]
        [Tooltip("Below render scale 1, run bloom, grading, tonemapping and vignette at the 3D resolution and upscale " +
                 "after them (one bilinear copy) instead of once per screen pixel. Looks the same; about 2 ms of a busy " +
                 "frame on the weak tablet at pixel ratio 1.5 and render scale 0.5. The UI is drawn at the screen's " +
                 "resolution either way.")]
        public bool postAtSceneResolution = true;

        [Header("Baked floor (levels with FloorDetail.Baked)")]
        [Tooltip("Baked texels per 3D pixel at the centre of the view (in the framing the camera plans for: the run zoom, " +
                 "the boss pullback's full reach in a boss fight). 1 keeps the floor as sharp as the one drawn per pixel.")]
        [Range(0.5f, 2f)] public float bakedFloorTexelsPerPixel = 1f;
        [Tooltip("Texels per metre of the baked floor at most (bounds the memory on large high-density screens).")]
        [Range(8f, 128f)] public float bakedFloorTexelsPerMeter = 64f;
        [Tooltip("Largest side of the baked floor textures; the device's own limit applies on top (WebGL2 guarantees " +
                 "2048). Past it the texel grows.")]
        [Range(256, 4096)] public int bakedFloorMaxTexels = 2560;
        [Tooltip("Mip levels baked (each by the shader at its own texel size): 3 covers the far edge of the view.")]
        [Range(1, 4)] public int bakedFloorMips = 3;
        [Tooltip("The window moves in steps of this many texels: fewer, larger strips to bake as the camera moves.")]
        [Range(4, 64)] public int bakedFloorStepTexels = 16;
        [Tooltip("Frames a full bake is spread over when nothing is baked yet or after a jump (the floor draws the " +
                 "grooves path meanwhile).")]
        [Range(1, 60)] public int bakedFloorBakeFrames = 12;
        [Tooltip("Frames a rebuild at a new texel size is spread over (the previous bake keeps drawing meanwhile).")]
        [Range(1, 120)] public int bakedFloorRebuildFrames = 24;
        [Tooltip("The window covers the planned view times this (shake and the shockwave FOV kick widen it for a moment).")]
        [Range(1f, 1.5f)] public float bakedFloorMargin = 1.12f;
        [Tooltip("The bake is rebuilt when the texel it wants drifts past this ratio (the run zoom, a boss fight, a level " +
                 "change); the window has this much room for the view to grow meanwhile.")]
        [Range(1.02f, 1.5f)] public float bakedFloorRebuildRatio = 1.1f;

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
        [Tooltip("A longer frame counts as a stop, not as the device's speed: a throttled tab gets a frame every 0.5–6 s " +
                 "even while the page reports itself visible (seen on a Galaxy S10). The slowest real frames measured are " +
                 "about 50 ms.")]
        [Range(100f, 2000f)] public float maxFrameMs = 400f;
        [Tooltip("On a touch device a frame is idle this long after the last touch event (0: never idle). Without a moving " +
                 "finger Android keeps Chrome on the little cores, and the frames run at the same 28 fps on every level " +
                 "(tablet, 15.12.2026); the big cores drop off within 0.25 s of the last event.")]
        [Range(0f, 2f)] public float touchIdleSeconds = 0.25f;
        [Tooltip("Target of idle touch frames: below it the ladder still steps down (a weak GPU is slow on any core), above " +
                 "it the little cores may be the cause and nothing changes; idle frames never step up. 0: idle frames are " +
                 "ignored.")]
        [Range(0f, 30f)] public float touchIdleTargetFps = 20f;
        [Tooltip("Gameplay seconds at the start of a scene whose steps become this device's start level (the opening of " +
                 "a run is light); steps after it last until the next scene loads.")]
        [Range(5f, 120f)] public float startWindowSeconds = 30f;
        [Tooltip("In the start window, a frame this many display refreshes under the target allows one step up per scene " +
                 "(a level saved after a slow start or a busy moment comes back); after a cold-start drop below the opening " +
                 "level the scene climbs back step by step. Frames are vsync-rounded, so one refresh is the smallest real " +
                 "headroom: 22.2 ms frames on a 90 Hz screen with a 30 fps target.")]
        [Range(0.5f, 3f)] public float upHeadroomRefreshes = 1f;
        [Tooltip("A step check needs comparable scenes: when the CPU work moved by more than this share between the " +
                 "windows before and after the step, the scene changed (a crowd came or went) and the step is kept.")]
        [Range(0.05f, 1f)] public float sceneChangeCpu = 0.25f;
        [Tooltip("Calibrate in the Editor too (its frame times are not representative; off by default).")]
        public bool calibrateInEditor;

        public int LevelCount => levels != null ? levels.Length : 0;

        public GraphicsLevel GetLevel(int index)
        {
            if (levels == null || levels.Length == 0) return new GraphicsLevel(FloorDetail.Full, 4f, 8, false);
            return levels[Mathf.Clamp(index, 0, levels.Length - 1)];
        }

        /// <summary>
        /// Level <paramref name="index"/> on a device whose loader gave <paramref name="loaderPixelRatio"/> (0 when the
        /// platform has no canvas pixel ratio: everything is then relative to the native framebuffer).
        /// </summary>
        public GraphicsLevelState Resolve(int index, float loaderPixelRatio)
        {
            GraphicsLevel level = GetLevel(index);
            float canvas = CanvasPixelRatio(loaderPixelRatio);
            float floorScale = Mathf.Clamp(Mathf.Clamp(minRenderDensity, 0.1f, 1f) / canvas, 0.1f, 1f);
            float scale = Mathf.Clamp(level.renderDensity / canvas, floorScale, 1f);
            return new GraphicsLevelState(level.floor, canvas, scale, Mathf.Clamp(level.lightCap, 1, 8), level.liteEffects,
                Mathf.Max(0, level.physicsHz), !level.noShadows, 1f - Mathf.Clamp(level.grassThinning, 0f, 0.9f));
        }

        /// <summary>
        /// <paramref name="state"/> as the menu draws it (<see cref="menuProfile"/>): the light cap and the 3D resolution
        /// lowered, never below <see cref="minRenderDensity"/>. Floor, cheap effects, shadows, canvas ratio and physics
        /// stay the level's. Off, the state itself.
        /// </summary>
        public GraphicsLevelState ApplyMenuProfile(in GraphicsLevelState state)
        {
            if (!menuProfile) return state;
            float canvas = Mathf.Max(0.01f, state.PixelRatio);
            float floorScale = Mathf.Clamp(Mathf.Clamp(minRenderDensity, 0.1f, 1f) / canvas, 0.1f, 1f);
            float scale = Mathf.Max(Mathf.Min(floorScale, state.RenderScale), state.RenderScale * Mathf.Clamp01(menuRenderScale));
            return new GraphicsLevelState(state.Floor, state.PixelRatio, scale,
                Mathf.Min(state.LightCap, Mathf.Clamp(menuLightCap, 1, 8)), state.LiteEffects, state.PhysicsHz,
                state.Shadows, state.GrassShare);
        }

        /// <summary>The canvas pixel ratio on this device: the loader's, at most <see cref="maxPixelRatio"/>; 1 off the Web.</summary>
        public float CanvasPixelRatio(float loaderPixelRatio) =>
            loaderPixelRatio > 0f ? Mathf.Min(loaderPixelRatio, Mathf.Max(1f, maxPixelRatio)) : 1f;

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

        /// <summary>
        /// Where a frame held by the CPU steps from <paramref name="from"/>: the next visible level when it takes less
        /// main-thread work and keeps the pixels (fewer pixels would not shorten a CPU-bound frame); otherwise
        /// <paramref name="from"/> itself.
        /// </summary>
        public int CpuStepDown(int from, float loaderPixelRatio)
        {
            int level = Mathf.Clamp(from, 0, Mathf.Max(0, LevelCount - 1));
            int next = StepDown(level, 1, loaderPixelRatio);
            if (next == level) return level;
            GraphicsLevelState current = Resolve(level, loaderPixelRatio);
            GraphicsLevelState cheaper = Resolve(next, loaderPixelRatio);
            return !cheaper.HasFewerPixelsThan(current) && cheaper.SavesCpuOver(current) ? next : level;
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
        /// weak GPU, little of the look: from level 3 the floor is baked, the stone shapes were a quarter of a weak
        /// device's frame); then the 3D resolution, then fewer lights with the 3D down to 0.75 of a CSS pixel (the
        /// author's floor). Below one 3D pixel per CSS pixel only weak devices remain, running near 30 fps: physics
        /// steps 30 times a second there. The bottom level drops the sun shadows too (main-thread work, author's
        /// decision 09.12.2026).
        /// </summary>
        public static GraphicsLevel[] DefaultLevels() => new[]
        {
            new GraphicsLevel(FloorDetail.Full, 2f, 8, false),
            new GraphicsLevel(FloorDetail.Grooves, 2f, 8, false),
            new GraphicsLevel(FloorDetail.Grooves, 2f, 8, true),
            new GraphicsLevel(FloorDetail.Baked, 1.5f, 8, true),
            new GraphicsLevel(FloorDetail.Baked, 1.25f, 8, true),
            new GraphicsLevel(FloorDetail.Baked, 1f, 8, true),
            new GraphicsLevel(FloorDetail.Baked, 0.85f, 6, true, 30),
            new GraphicsLevel(FloorDetail.Baked, 0.75f, 6, true, 30),
            new GraphicsLevel(FloorDetail.Baked, 0.75f, 4, true, 30, noShadows: true, grassThinning: 0.5f),
        };

        public static GraphicsQualityConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<GraphicsQualityConfig>();
            config.hideFlags = HideFlags.DontSave;
            return config;
        }
    }
}
