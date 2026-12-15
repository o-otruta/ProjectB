using UnityEngine;

namespace ProjectB.Core
{
    /// <summary>
    /// The run camera holds one framing closer than the full one for the whole run (<see cref="Data.Platform.CameraConfig.EvaluateRunZoom"/>,
    /// author 15.12.2026). The boss pullback multiplies it, so a boss fight backs out from this height and returns to it.
    /// The spawn ring follows the framing and the linear fog stays hero-relative.
    /// </summary>
    public partial class CameraController
    {
        private RunClock runClock;
        private float runZoomScale = 1f;
        private float spawnRingZoom = 1f;
        private float appliedFogBias;
        private bool hasAppliedFogBias;

        /// <summary>Current camera distance as a share of the full framing (1 = full, below 1 = closer).</summary>
        public float RunZoomScale => runZoomScale;
        /// <summary>Zoom the spawn ring and leash are sized for (the run framing, at most the full one).</summary>
        public float SpawnRingZoom => spawnRingZoom;

        /// <summary>
        /// Binds the run clock (22.1a): it marks the camera as a run camera. Without it (menus, tests) the camera keeps
        /// the full framing.
        /// </summary>
        public void BindRunProgress(RunClock clock) => runClock = clock;

        private float RunZoomTarget()
        {
            if (IsAttractMode)
            {
                return attractConfig != null ? Mathf.Clamp(attractConfig.cameraDistanceMultiplier, 0.7f, 1.8f) : 1.15f;
            }
            if (runClock == null) return 1f;
            return ResolveConfig().EvaluateRunZoom(CachedAspect >= 1f);
        }

        /// <summary>Takes the run framing for the current orientation; it changes only when the screen turns.</summary>
        internal void UpdateRunZoom()
        {
            float target = RunZoomTarget();
            if (target != runZoomScale)
            {
                runZoomScale = target;
                float ring = Mathf.Min(1f, target);
                if (ring != spawnRingZoom)
                {
                    spawnRingZoom = ring;
                    ApplySpawnBounds();
                }
            }

            if (cam != null && cam.orthographic) ApplyOrthoSize();
        }

        private float CameraDistanceScale => runZoomScale * (1f + currentPullback) * (1f - deathFocus);

        /// <summary>
        /// The framing the camera plans for now over the one it shows: the boss pullback's full reach while a boss is
        /// framed, and without the death focus. The ground in view scales by it; it moves only when a boss fight starts
        /// or ends, not with the pullback following the boss.
        /// </summary>
        public float PlannedFramingRatio =>
            (reserveBossSpawnBounds ? 1f + MaxBossPullback : 1f) / Mathf.Max(0.1f, (1f + currentPullback) * (1f - deathFocus));

        private void ApplyOrthoSize()
        {
            cam.orthographicSize = CalculateOrthoSize(CachedAspect, ResolveConfig()) * CameraDistanceScale;
            ApplyFrameShift(cam, CachedFrameShift, CachedHorizontalShift);
        }

        /// <summary>
        /// Linear fog is set hero-relative (preset / mutator distance + <see cref="FogDistanceBias"/>) when it is applied;
        /// as the camera dollies the difference is added here so the fog band stays put around the hero.
        /// </summary>
        private void TrackFogBias()
        {
            if (!Application.isPlaying) return;
            float bias = FogDistanceBias;
            if (!hasAppliedFogBias)
            {
                appliedFogBias = bias;
                hasAppliedFogBias = true;
                return;
            }
            float delta = bias - appliedFogBias;
            if (Mathf.Abs(delta) < 0.005f) return;
            appliedFogBias = bias;
            RenderSettings.fogStartDistance += delta;
            RenderSettings.fogEndDistance += delta;
        }
    }
}
