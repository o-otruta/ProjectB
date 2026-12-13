using System;
using ProjectB.Core;
using ProjectB.Enemies;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 19.7 (D3): applies a <see cref="LightingPreset"/> to the arena — key light, trilight ambient,
    /// fog and a runtime grading volume over the scene's Global Volume. Run events blend on top of it (<see cref="EventAtmosphere"/>).
    /// </summary>
    public sealed class LightingPresetService : IStartable, IDisposable
    {
        /// <summary>DEV / benchmark choice that outlives the run scope (editor session only).</summary>
        private static int? sessionPreset;
        private static readonly int GroundBaseId = Shader.PropertyToID("_GroundBase");
        private static readonly int GroundLightId = Shader.PropertyToID("_GroundLight");
        private static readonly int GroundDarkId = Shader.PropertyToID("_GroundDark");
        private static readonly int GroundPatchId = Shader.PropertyToID("_GroundPatch");
        private static readonly int GroundPathId = Shader.PropertyToID("_GroundPath");
        private static readonly int GroundMossId = Shader.PropertyToID("_GroundMoss");
        private static readonly int GroundLawnId = Shader.PropertyToID("_GroundLawn");

        private readonly LightingConfig config;
        private readonly RunEventService runEvents;
        private readonly RunScheduleProvider schedule;
        private Light sun;
        private Volume grading;

        public LightingPreset Current { get; private set; }
        public int CurrentIndex { get; private set; } = -1;
        public int Count => config != null ? config.Count : 0;
        public event Action<LightingPreset> Changed;

        public LightingPresetService(LightingConfig config = null, RunEventService runEvents = null,
            RunScheduleProvider schedule = null)
        {
            this.config = config;
            this.runEvents = runEvents;
            this.schedule = schedule;
        }

        public void Start()
        {
            // The menu's live background lights the hub's map too (22.10).
            LightingPreset mapPreset = schedule?.Map?.lighting;
            if (mapPreset != null)
            {
                CurrentIndex = config?.presets != null ? Array.IndexOf(config.presets, mapPreset) : -1;
                ApplyPreset(mapPreset);
                return;
            }
            if (config == null || config.Count == 0) return;
            Apply(sessionPreset ?? config.defaultPreset);
        }

        /// <summary>Applies a preset; <paramref name="remember"/> keeps it for the next runs of this session.</summary>
        public void Apply(int index, bool remember = false)
        {
            LightingPreset preset = config != null ? config.Get(index) : null;
            if (preset == null) return;
            CurrentIndex = Mathf.Clamp(index, 0, config.Count - 1);
            if (remember) sessionPreset = CurrentIndex;
            ApplyPreset(preset);
        }

        private void ApplyPreset(LightingPreset preset)
        {
            Current = preset;
            Light key = ResolveSun();
            if (key != null)
            {
                key.color = preset.sunColor;
                key.intensity = preset.sunIntensity;
                key.shadowStrength = preset.shadowStrength;
                key.transform.rotation = Quaternion.Euler(preset.sunEuler);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = preset.ambientSky;
            RenderSettings.ambientEquatorColor = preset.ambientEquator;
            RenderSettings.ambientGroundColor = preset.ambientGround;

            RenderSettings.fog = preset.fog;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = preset.fogColor;
            // Preset fog distances are hero-relative; the lens may have backed the camera off (19.7.4).
            float fogBias = ProjectB.Core.CameraController.Active != null ? ProjectB.Core.CameraController.Active.FogDistanceBias : 0f;
            RenderSettings.fogStartDistance = preset.fogStart + fogBias;
            RenderSettings.fogEndDistance = preset.fogEnd + fogBias;

            ApplyGround(preset);

            EnsureGradingVolume();
            if (grading != null)
            {
                grading.sharedProfile = preset.grading;
                grading.enabled = preset.grading != null;
            }

            runEvents?.Atmosphere.SetBase(preset.sunColor, preset.sunIntensity);
            Changed?.Invoke(preset);
        }

        /// <summary>Floor palette as shader globals; alpha 1 tells ArenaGround the preset is set.</summary>
        internal static void ApplyGround(LightingPreset preset)
        {
            Shader.SetGlobalColor(GroundBaseId, Opaque(preset.groundBase));
            Shader.SetGlobalColor(GroundLightId, Opaque(preset.groundLight));
            Shader.SetGlobalColor(GroundDarkId, Opaque(preset.groundDark));
            Shader.SetGlobalColor(GroundPatchId, Opaque(preset.groundPatch));
            Shader.SetGlobalColor(GroundPathId, Opaque(preset.groundPath));
            Shader.SetGlobalColor(GroundMossId, Opaque(preset.groundMoss));
            Shader.SetGlobalColor(GroundLawnId, Opaque(preset.groundLawn));
            GroundPaletteVersion++;
        }

        /// <summary>Bumped whenever the floor palette globals change (a baked floor bakes again).</summary>
        public static int GroundPaletteVersion { get; private set; }

        // SetGlobalColor passes values through unconverted; the shader works in linear space.
        private static Color Opaque(Color color)
        {
            Color linear = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            return new Color(linear.r, linear.g, linear.b, 1f);
        }

        public void Cycle() => Apply(Count == 0 ? 0 : (CurrentIndex + 1) % Count, remember: true);

        private Light ResolveSun()
        {
            if (sun != null) return sun;
            sun = runEvents != null ? runEvents.ArenaDirectionalLight : null;
            if (sun != null) return sun;

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type != LightType.Directional) continue;
                sun = lights[i];
                break;
            }
            return sun;
        }

        private void EnsureGradingVolume()
        {
            if (grading != null) return;
            var go = new GameObject("Lighting Preset Grading") { hideFlags = HideFlags.DontSave };
            grading = go.AddComponent<Volume>();
            grading.isGlobal = true;
            grading.priority = config.gradingPriority;
        }

        public void Dispose()
        {
            if (grading == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(grading.gameObject);
            else UnityEngine.Object.DestroyImmediate(grading.gameObject);
            grading = null;
        }
    }
}
