using ProjectB.Data;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Core
{
    /// <summary>
    /// Sprint 20.10g: brief explosion FOV kick that punches out and decays smoothly back to base lens FOV.
    /// Does not alter camera position, run zoom, or spawn ring bounds. Respects <see cref="ScreenShakeMode"/>.
    /// </summary>
    public partial class CameraController
    {
        private float fovKickTarget;
        private float fovKickCurrent;
        private float fovKickAttack = 0.025f;
        private float fovKickDecay = 0.14f;
        private float baseLensFov;
        private bool hasAppliedFovKick;

        internal float CurrentFovKick => fovKickCurrent;

        public void AddFovKick(float degrees, float attack = 0.025f, float decay = 0.14f, float maxAbsDegrees = 2.2f)
        {
            ScreenShakeMode mode = (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode;
            if (mode == ScreenShakeMode.Off || Mathf.Approximately(degrees, 0f)) return;

            HitFeelConfig cfg = hitFeel ?? HitFeelConfig.Default;
            float modeScale = mode == ScreenShakeMode.Reduced ? cfg.reducedShakeScale : 1f;
            float scaled = degrees * modeScale;
            float limit = Mathf.Max(0.1f, Mathf.Abs(maxAbsDegrees) * modeScale);

            if (fovKickTarget * scaled > 0f)
            {
                float absTarget = Mathf.Abs(fovKickTarget);
                float absScaled = Mathf.Abs(scaled);
                float combined = Mathf.Max(absTarget, absScaled) + 0.25f * Mathf.Min(absTarget, absScaled);
                fovKickTarget = Mathf.Sign(scaled) * Mathf.Min(limit, combined);
            }
            else
            {
                fovKickTarget = Mathf.Clamp(scaled, -limit, limit);
            }

            fovKickAttack = Mathf.Max(0.005f, attack);
            fovKickDecay = Mathf.Max(0.02f, decay);
        }

        internal void UpdateFovKick(float deltaTime)
        {
            if (cam == null) return;

            ScreenShakeMode mode = (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode;
            if (mode == ScreenShakeMode.Off)
            {
                ResetFovKick();
                return;
            }

            if (baseLensFov <= 0f && !cam.orthographic) baseLensFov = cam.fieldOfView;

            if (Mathf.Abs(fovKickTarget) > 0.001f)
            {
                float step = (Mathf.Abs(fovKickTarget) / Mathf.Max(0.005f, fovKickAttack)) * Mathf.Max(0f, deltaTime);
                fovKickCurrent = Mathf.MoveTowards(fovKickCurrent, fovKickTarget, step);
                if (Mathf.Abs(fovKickCurrent - fovKickTarget) <= 0.02f)
                {
                    fovKickCurrent = fovKickTarget;
                    fovKickTarget = 0f;
                }
            }
            else if (Mathf.Abs(fovKickCurrent) > 0.001f)
            {
                fovKickCurrent *= Mathf.Exp(-Mathf.Max(0f, deltaTime) * 4.5f / Mathf.Max(0.02f, fovKickDecay));
                if (Mathf.Abs(fovKickCurrent) < 0.01f) fovKickCurrent = 0f;
            }

            if (Mathf.Abs(fovKickCurrent) > 0.001f || hasAppliedFovKick)
            {
                ApplyCurrentFovKick();
                hasAppliedFovKick = Mathf.Abs(fovKickCurrent) > 0.001f;
            }
        }

        private void ApplyCurrentFovKick()
        {
            if (cam == null) return;
            if (cam.orthographic)
            {
                float baseOrtho = CalculateOrthoSize(CachedAspect, ResolveConfig()) * CameraDistanceScale;
                float scale = 1f + fovKickCurrent / Mathf.Max(15f, defaultFOV);
                cam.orthographicSize = Mathf.Max(0.5f, baseOrtho * scale);
            }
            else
            {
                float baseFov = baseLensFov > 0f ? baseLensFov : cam.fieldOfView;
                cam.fieldOfView = Mathf.Clamp(baseFov + fovKickCurrent, 10f, 120f);
            }
            ApplyFrameShift(cam, CachedFrameShift, CachedHorizontalShift);
        }

        private void ResetFovKick()
        {
            fovKickTarget = 0f;
            fovKickCurrent = 0f;
            if (hasAppliedFovKick && cam != null)
            {
                ApplyCurrentFovKick();
            }
            hasAppliedFovKick = false;
        }
    }
}
