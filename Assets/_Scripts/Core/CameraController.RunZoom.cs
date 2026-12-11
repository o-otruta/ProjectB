using System;
using ProjectB.Core.Events;
using UnityEngine;

namespace ProjectB.Core
{
    /// <summary>
    /// Sprint 20.7: the run starts close to the hero and backs out to the full framing over the first minutes.
    /// The spawn ring follows the zoom (reserved for the zoom a few seconds ahead) and the linear fog stays hero-relative.
    /// </summary>
    public partial class CameraController
    {
        private RunClock runClock;
        private GameEventBus runZoomBus;
        private Action<WaveCompletedEvent> cachedWaveHandler;
        private int runZoomWave = 1;
        private float runZoomScale = 1f;
        private float runZoomVelocity;
        private float lastRunZoomTime;
        private bool hasRunZoomSample;
        private float spawnRingZoom = 1f;
        private float appliedFogBias;
        private bool hasAppliedFogBias;

        /// <summary>Current camera distance as a share of the full framing (1 = full, below 1 = closer).</summary>
        public float RunZoomScale => runZoomScale;
        /// <summary>Zoom the spawn ring and leash are sized for (&gt;= <see cref="RunZoomScale"/>).</summary>
        public float SpawnRingZoom => spawnRingZoom;

        /// <summary>
        /// Binds the run clock (22.1a) and wave counter; without them (menus, tests) the camera keeps the full framing.
        /// The wave counter still gives the full framing from <see cref="CameraConfig.runZoomFullWave"/> (W10 at 2:48,
        /// before the clock's 3:40); it goes with the waves (22.1d / 22.1h).
        /// </summary>
        public void BindRunProgress(RunClock clock, GameEventBus bus = null)
        {
            runClock = clock;
            if (runZoomBus != bus)
            {
                if (runZoomBus != null && cachedWaveHandler != null) runZoomBus.Unsubscribe(cachedWaveHandler);
                runZoomBus = bus;
                if (runZoomBus != null)
                {
                    cachedWaveHandler ??= HandleWaveCompleted;
                    runZoomBus.Subscribe(cachedWaveHandler);
                }
            }
            runZoomWave = 1;
            hasRunZoomSample = false;
        }

        private void HandleWaveCompleted(WaveCompletedEvent evt) => runZoomWave = evt.NextWave;

        private void UnbindRunProgress()
        {
            if (runZoomBus != null && cachedWaveHandler != null) runZoomBus.Unsubscribe(cachedWaveHandler);
            runZoomBus = null;
        }

        private float RunZoomTarget(float playTime)
        {
            if (IsAttractMode)
            {
                return attractConfig != null ? Mathf.Clamp(attractConfig.cameraDistanceMultiplier, 0.7f, 1.8f) : 1.15f;
            }
            if (runClock == null || framedBoss != null) return 1f;
            return ResolveConfig().EvaluateRunZoom(CachedAspect >= 1f, playTime, runZoomWave);
        }

        /// <param name="deltaTime">Scaled time: the zoom holds still on LevelUp and pause.</param>
        internal void UpdateRunZoom(float deltaTime)
        {
            float playTime = runClock != null ? runClock.Seconds : 0f;
            float target = RunZoomTarget(playTime);
            float maxScale = IsAttractMode ? 1.8f : 1f;
            if (!hasRunZoomSample || playTime + 1f < lastRunZoomTime)
            {
                // First frame of a run (or a restored checkpoint, or a new run on the same camera): no dolly from 1.
                runZoomScale = target;
                runZoomVelocity = 0f;
                hasRunZoomSample = true;
            }
            else if (deltaTime > 0f)
            {
                runZoomScale = Mathf.SmoothDamp(runZoomScale, target, ref runZoomVelocity,
                    ResolveConfig().runZoomSmoothTime, Mathf.Infinity, deltaTime);
                runZoomScale = Mathf.Clamp(runZoomScale, 0.5f, maxScale);
            }
            lastRunZoomTime = playTime;

            // Reserve the ring for the widest frame of the next few seconds, in 0.02 steps so it refreshes rarely.
            float ahead = RunZoomTarget(playTime + ResolveConfig().runZoomSpawnLookahead);
            float ring = Mathf.Max(runZoomScale, Mathf.Max(target, ahead));
            ring = Mathf.Min(1f, Mathf.Ceil(ring * 50f - 0.001f) / 50f);
            if (!Mathf.Approximately(ring, spawnRingZoom))
            {
                spawnRingZoom = ring;
                ApplySpawnBounds();
            }

            if (cam != null && cam.orthographic) ApplyOrthoSize();
        }

        private float CameraDistanceScale => runZoomScale * (1f + currentPullback) * (1f - deathFocus);

        /// <summary>
        /// The framing the camera plans for now over the one it shows: the run zoom with the boss pullback's full reach
        /// while a boss is framed, and without the death focus. The ground in view scales by it; it moves only with the
        /// slow run zoom and when a boss fight starts or ends, not with the pullback following the boss.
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
