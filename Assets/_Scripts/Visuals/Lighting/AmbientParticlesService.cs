using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 20.6: one ambient particle system (fireflies at night) from the current <see cref="LightingPreset"/>,
    /// kept centred on the hero. World-space simulation: particles stay put as the emitter moves, so the hero walks
    /// through them. One instance per run, swapped when the preset changes; 0 B GC per frame.
    /// </summary>
    public sealed class AmbientParticlesService : IStartable, ILateTickable, IDisposable
    {
        private readonly LightingPresetService lighting;
        private readonly Transform hero;
        private readonly Action<LightingPreset> onPresetChanged;
        private GameObject source;
        private GameObject instance;

        public GameObject Instance => instance;

        [Inject]
        public AmbientParticlesService(LightingPresetService lighting = null, ProjectB.Player.HeroMovement hero = null)
            : this(lighting, hero != null ? hero.transform : null)
        {
        }

        public AmbientParticlesService(LightingPresetService lighting, Transform hero)
        {
            this.lighting = lighting;
            this.hero = hero;
            onPresetChanged = Apply;
        }

        public void Start()
        {
            if (lighting == null) return;
            lighting.Changed += onPresetChanged;
            Apply(lighting.Current);
        }

        public void Apply(LightingPreset preset)
        {
            GameObject prefab = preset != null ? preset.ambientParticles : null;
            if (prefab == source && (instance != null || prefab == null)) return;
            DestroyInstance();
            source = prefab;
            if (prefab == null) return;
            Vector3 at = hero != null ? hero.position : Vector3.zero;
            instance = UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
            instance.name = prefab.name;
        }

        public void LateTick()
        {
            if (instance != null && hero != null) instance.transform.position = hero.position;
        }

        private void DestroyInstance()
        {
            if (instance == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
            else UnityEngine.Object.DestroyImmediate(instance);
            instance = null;
        }

        public void Dispose()
        {
            if (lighting != null) lighting.Changed -= onPresetChanged;
            DestroyInstance();
            source = null;
        }
    }
}
