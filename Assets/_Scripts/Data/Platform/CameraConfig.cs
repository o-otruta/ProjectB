using System;
using UnityEngine;

namespace ProjectB.Data.Platform
{
    [Serializable]
    public struct CompassMargins
    {
        public float left;
        public float right;
        public float top;
        public float bottom;
    }

    /// <summary>
    /// Data-driven camera framing, ground-frustum spawn margin, and layout-aware compass HUD margins (Sprint 14.2).
    /// </summary>
    [CreateAssetMenu(fileName = "CameraConfig", menuName = "ProjectB/Platform/Camera Config")]
    public class CameraConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "CameraConfig";

        [Header("Short-Side Guaranteed View")]
        [Tooltip("Guaranteed FOV along the short screen side (35.98° preserves exact vFOV=60° on 9:16 portrait).")]
        [Range(20f, 80f)] public float shortSideFov = 35.98f;

        [Tooltip("Guaranteed vertical FOV in landscape (aspect >= 1). Separate from portrait shortSideFov so desktop 16:9 has comfortable view distance.")]
        [Range(20f, 80f)] public float landscapeShortSideFov = 50f;

        [Tooltip("Maximum aspect ratio before clamping horizontal expansion (21:9 ≈ 2.333).")]
        [Min(1f)] public float maxAspectRatio = 21f / 9f;

        [Tooltip("Minimum aspect ratio before clamping vertical expansion (9:21 ≈ 0.429).")]
        [Range(0.25f, 1f)] public float minAspectRatio = 9f / 21f;

        [Range(15f, 45f)] public float minVerticalFov = 22f;
        [Range(60f, 100f)] public float maxVerticalFov = 80f;

        [Min(1f)] public float shortSideOrthoSize = 5f;

        [Header("Lens (19.7.4)")]
        [Tooltip("Actual FOV = framing FOV (shortSideFov / landscapeShortSideFov) x this scale; the camera backs off so the hero's surroundings keep the same size. Below 1 flattens perspective: a 59-degree camera stops seeing twice as far up as down.")]
        [Range(0.3f, 1f)] public float lensFovScale = 0.65f;
        [Tooltip("Near clip plane (m). The camera hangs 30+ m above the arena, so a far near plane is safe and lets the single shadow cascade cover only the visible slice.")]
        [Min(0.1f)] public float nearClipPlane = 12f;

        [Header("Frame Shift (19.7.4)")]
        [Tooltip("Off-axis vertical frustum shift in half-heights; negative moves the hero up the screen. Off (0) by the author's call: the hero stays centered.")]
        [Range(-0.6f, 0.6f)] public float portraitFrameShift = 0f;
        [Range(-0.6f, 0.6f)] public float landscapeFrameShift = 0f;

        [Header("Look-Ahead (19.7.4)")]
        [Tooltip("Meters the camera leads in the hero's movement direction at full speed.")]
        [Min(0f)] public float leadDistance = 0.6f;
        [Tooltip("Hero speed (m/s) that gives the full lead.")]
        [Min(0.1f)] public float leadFullSpeed = 4.5f;
        [Min(0.01f)] public float leadSmoothTime = 0.35f;

        [Header("Run Zoom (20.7)")]
        [Tooltip("Start the run closer to the hero and back out to the full framing over the first minutes.")]
        public bool runZoomEnabled = true;
        [Tooltip("Camera distance at run start as a share of the full framing (portrait). 0.8 = hero ~1.25x larger.")]
        [Range(0.5f, 1f)] public float portraitRunZoomStart = 0.82f;
        [Tooltip("Camera distance at run start as a share of the full framing (landscape / Web).")]
        [Range(0.5f, 1f)] public float landscapeRunZoomStart = 0.78f;
        [Tooltip("Run seconds the close start framing holds before backing out.")]
        [Min(0f)] public float runZoomHold = 20f;
        [Tooltip("Run seconds from the end of the hold to the full framing (smoothstep). Run time stops on LevelUp and pause, so does the zoom.")]
        [Min(0f)] public float runZoomRampDuration = 200f;
        [Tooltip("From this wave on the full framing is used regardless of run time (debug jumps, restored checkpoints). 0 = off.")]
        [Min(0)] public int runZoomFullWave = 10;
        [Tooltip("Smoothing of zoom changes (s): the dolly never jumps, e.g. when a boss arrives mid-ramp.")]
        [Min(0.01f)] public float runZoomSmoothTime = 1.5f;
        [Tooltip("The spawn ring is reserved for the zoom this many run seconds ahead, so the frame never backs out over a fresh spawn.")]
        [Min(0f)] public float runZoomSpawnLookahead = 15f;

        [Header("Off-Screen Frustum Spawn Ring")]
        [Tooltip("Extra world-space meters outside the projected camera ground frustum.")]
        [Min(0.5f)] public float spawnMargin = 2.5f;

        [Tooltip("Radial depth in meters of the spawn band beyond spawnMargin.")]
        [Min(0.5f)] public float spawnBandWidth = 4.5f;

        [Tooltip("Extra buffer beyond max spawn radius before leash teleports lagging enemies.")]
        [Min(2f)] public float leashMargin = 10f;

        [Tooltip("Push boss & VoidSummoner minion spawns outside the camera frustum along the caster's direction.")]
        public bool spawnSummonsOffscreen = false;

        [Header("Compass HUD Safe Margins (reference canvas units)")]
        public CompassMargins portraitCompassMargins = new CompassMargins
        {
            left = 85f,
            right = 85f,
            top = 240f,
            bottom = 260f
        };

        public CompassMargins landscapeCompassMargins = new CompassMargins
        {
            left = 220f,
            right = 200f,
            top = 184f,
            bottom = 90f
        };

        public CompassMargins GetCompassMargins(LayoutMode mode)
        {
            return mode == LayoutMode.Landscape ? landscapeCompassMargins : portraitCompassMargins;
        }

        /// <summary>Hidden in-memory instance with default values, used when the Resources asset is missing.</summary>
        public static CameraConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<CameraConfig>();
            config.hideFlags = HideFlags.HideAndDontSave;
            return config;
        }

        private void OnValidate()
        {
            shortSideFov = Mathf.Clamp(shortSideFov, 20f, 80f);
            landscapeShortSideFov = Mathf.Clamp(landscapeShortSideFov, 20f, 80f);
            maxAspectRatio = Mathf.Max(1f, maxAspectRatio);
            minAspectRatio = Mathf.Clamp(minAspectRatio, 0.25f, 1f);
            minVerticalFov = Mathf.Clamp(minVerticalFov, 15f, 45f);
            maxVerticalFov = Mathf.Clamp(maxVerticalFov, minVerticalFov + 5f, 100f);
            shortSideOrthoSize = Mathf.Max(1f, shortSideOrthoSize);
            spawnMargin = Mathf.Max(0.5f, spawnMargin);
            spawnBandWidth = Mathf.Max(0.5f, spawnBandWidth);
            leashMargin = Mathf.Max(2f, leashMargin);
            portraitRunZoomStart = Mathf.Clamp(portraitRunZoomStart, 0.5f, 1f);
            landscapeRunZoomStart = Mathf.Clamp(landscapeRunZoomStart, 0.5f, 1f);
        }

        /// <summary>
        /// Sprint 20.7: camera distance as a share of the full framing at this point of the run (&lt;= 1).
        /// Driven by run time, not by alive enemies: a kill-driven zoom would pump in and out with every cleared pack.
        /// </summary>
        public float EvaluateRunZoom(bool landscape, float playTime, int wave)
        {
            if (!runZoomEnabled) return 1f;
            if (runZoomFullWave > 0 && wave >= runZoomFullWave) return 1f;
            float start = Mathf.Clamp(landscape ? landscapeRunZoomStart : portraitRunZoomStart, 0.5f, 1f);
            float t = runZoomRampDuration > 0f ? Mathf.Clamp01((playTime - runZoomHold) / runZoomRampDuration) : (playTime >= runZoomHold ? 1f : 0f);
            t = t * t * (3f - 2f * t);
            return Mathf.Lerp(start, 1f, t);
        }
    }
}
