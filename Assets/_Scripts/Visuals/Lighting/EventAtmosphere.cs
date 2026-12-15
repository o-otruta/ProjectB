using ProjectB.Core;
using ProjectB.Data.Enemies;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// The look of run events over the lighting preset (22.1h2, split out of the event service): Blood Moon tints the
    /// key light red, a fog mutator draws its fog and light tint. Both blend in and out over the preset's base, which
    /// <see cref="LightingPresetService"/> hands over (<see cref="SetBase"/>) or which is read from the light and
    /// <see cref="RenderSettings"/> the first time it is needed. Plain state, driven by
    /// <see cref="ProjectB.Enemies.RunEventService"/>; zero GC allocations per tick.
    /// </summary>
    public sealed class EventAtmosphere
    {
        private static readonly Color BloodMoonLightColor = new Color(1.0f, 0.28f, 0.24f, 1.0f);

        private bool hasLightBase;
        private Color baseLightColor = Color.white;
        private float baseLightIntensity = 1f;
        private float bloodMoonBlend;
        private float hailBlend;
        private HailConfig hailLook;

        private float fogBlend;
        private bool hasFogBase;
        private bool baseFogEnabled;
        private FogMode baseFogMode;
        private Color baseFogColor;
        private float baseFogStartDistance;
        private float baseFogEndDistance;
        private float baseFogDensity;
        private RunMutatorData fogMutator;

        /// <summary>0 without fog, 1 with the fog mutator's fog fully in.</summary>
        public float FogBlend => fogBlend;

        /// <summary>Alpha of the full-screen fog vignette for the fog now on screen.</summary>
        public float FogOverlayTargetAlpha => fogMutator != null ? Mathf.Clamp01(fogMutator.fogOverlayAlpha) * fogBlend : 0f;

        public float SnowEmissionScale => hailLook != null ? Mathf.Lerp(1f, hailLook.snowMultiplier, hailBlend) : 1f;
        public float BloodMoonBlend => bloodMoonBlend;
        public Color BaseLightColor => baseLightColor;
        public float BaseLightIntensity => baseLightIntensity;
        public Color BaseFogColor => baseFogColor;

        /// <summary>A lighting preset was applied: events blend over this light, and over the fog it has just written.</summary>
        public void SetBase(Color lightColor, float lightIntensity)
        {
            baseLightColor = lightColor;
            baseLightIntensity = lightIntensity;
            hasLightBase = true;
            hasFogBase = false;
            CaptureFogBase();
        }

        /// <summary>Another key light: its colour becomes the base the next time one is needed.</summary>
        public void ForgetLightBase() => hasLightBase = false;

        /// <summary>Reads the light's colour as the base unless a preset or an earlier read set it.</summary>
        public void CaptureLightBase(Light light)
        {
            if (light == null || hasLightBase) return;
            hasLightBase = true;
            baseLightColor = light.color;
            baseLightIntensity = light.intensity;
        }

        /// <summary>A fog mutator started: its fog blends over the fog of this moment.</summary>
        public void BeginFog(Light light, RunMutatorData mutator)
        {
            CaptureLightBase(light);
            CaptureFogBase();
            fogMutator = mutator;
        }

        /// <summary>Blends fog and light toward what the running event and mutator ask for.</summary>
        public void Tick(float deltaTime, Light light, bool bloodMoon, RunMutatorData mutator,
            HailConfig hail = null)
        {
            if (hail != null) hailLook = hail;
            if (hailLook != null)
            {
                hailBlend = Mathf.MoveTowards(hailBlend, hail != null ? 1f : 0f, deltaTime * 2.5f);
                if (hailBlend <= 0f && hail == null) hailLook = null;
            }
            UpdateFog(deltaTime, mutator);
            UpdateLight(deltaTime, light, bloodMoon);
        }

        /// <summary>Puts the preset's light and fog back at once (run end, teardown).</summary>
        public void RestoreImmediate(Light light)
        {
            hailLook = null;
            hailBlend = 0f;
            bloodMoonBlend = 0f;
            if (light != null && hasLightBase)
            {
                light.color = baseLightColor;
                light.intensity = baseLightIntensity;
            }
            RestoreFog();
        }

        private void UpdateLight(float deltaTime, Light light, bool bloodMoon)
        {
            if (light == null) return;
            CaptureLightBase(light);

            float bloodTarget = bloodMoon ? 1f : 0f;
            if (!Mathf.Approximately(bloodMoonBlend, bloodTarget))
            {
                bloodMoonBlend = Mathf.MoveTowards(bloodMoonBlend, bloodTarget, deltaTime * 2.5f);
            }

            Color targetColor = baseLightColor;
            float targetIntensity = baseLightIntensity;

            if (fogBlend > 0.001f && fogMutator != null)
            {
                targetColor = Color.Lerp(targetColor, fogMutator.directionalLightTint, fogBlend);
                targetIntensity = Mathf.Lerp(targetIntensity, baseLightIntensity * fogMutator.directionalLightIntensityScale, fogBlend);
            }

            if (bloodMoonBlend > 0.001f)
            {
                targetColor = Color.Lerp(targetColor, BloodMoonLightColor, bloodMoonBlend);
                targetIntensity = Mathf.Lerp(targetIntensity, baseLightIntensity * 0.85f, bloodMoonBlend);
            }

            if (hailLook != null)
                targetIntensity *= Mathf.Lerp(1f, hailLook.lightScale, hailBlend);

            light.color = targetColor;
            light.intensity = targetIntensity;
        }

        private static float CurrentFogBias() => CameraController.Active != null ? CameraController.Active.FogDistanceBias : 0f;

        private void CaptureFogBase()
        {
            if (hasFogBase) return;
            hasFogBase = true;
            baseFogEnabled = RenderSettings.fog;
            baseFogMode = RenderSettings.fogMode;
            baseFogColor = RenderSettings.fogColor;
            // Stored hero-relative: the camera dollies during the run (20.7), restore adds the bias of that moment.
            float bias = CurrentFogBias();
            baseFogStartDistance = RenderSettings.fogStartDistance - bias;
            baseFogEndDistance = RenderSettings.fogEndDistance - bias;
            baseFogDensity = RenderSettings.fogDensity;
        }

        private void UpdateFog(float deltaTime, RunMutatorData mutator)
        {
            bool wantFog = mutator != null && mutator.enableFogVisuals;
            if (wantFog)
            {
                CaptureFogBase();
                fogMutator = mutator;
            }

            float target = wantFog ? 1f : 0f;
            if (Mathf.Approximately(fogBlend, target))
            {
                if (!wantFog && hasFogBase && fogBlend <= 0.0001f)
                {
                    RestoreFog();
                }
                return;
            }

            fogBlend = Mathf.MoveTowards(fogBlend, target, deltaTime * 2.0f);

            if (fogBlend > 0.001f && fogMutator != null)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                // Mutator fog distances are hero-relative; add how far the lens backed the camera off (19.7.4).
                float fogBias = CurrentFogBias();
                float defaultStart = Mathf.Max(fogMutator.fogEndDistance * 2.5f, 45f) + fogBias;
                float defaultEnd = Mathf.Max(fogMutator.fogEndDistance * 3.5f, 75f) + fogBias;
                bool hasVisibleBaseFog = hasFogBase && baseFogEnabled && baseFogEndDistance + fogBias < 200f;
                Color baseColor = hasVisibleBaseFog ? baseFogColor : fogMutator.fogColor;
                float baseStart = hasVisibleBaseFog ? baseFogStartDistance + fogBias : defaultStart;
                float baseEnd = hasVisibleBaseFog ? baseFogEndDistance + fogBias : defaultEnd;
                RenderSettings.fogColor = Color.Lerp(baseColor, fogMutator.fogColor, fogBlend);
                RenderSettings.fogStartDistance = Mathf.Lerp(baseStart, Mathf.Max(1f, fogMutator.fogStartDistance) + fogBias, fogBlend);
                RenderSettings.fogEndDistance = Mathf.Lerp(baseEnd, Mathf.Max(fogMutator.fogStartDistance + 1f, fogMutator.fogEndDistance) + fogBias, fogBlend);
            }
            else if (!wantFog && fogBlend <= 0.001f)
            {
                RestoreFog();
            }
        }

        private void RestoreFog()
        {
            fogBlend = 0f;
            fogMutator = null;
            if (!hasFogBase) return;
            RenderSettings.fog = baseFogEnabled;
            RenderSettings.fogMode = baseFogMode;
            RenderSettings.fogColor = baseFogColor;
            float bias = CurrentFogBias();
            RenderSettings.fogStartDistance = baseFogStartDistance + bias;
            RenderSettings.fogEndDistance = baseFogEndDistance + bias;
            RenderSettings.fogDensity = baseFogDensity;
            hasFogBase = false;
        }
    }
}
