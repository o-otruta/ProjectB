using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// One ambient particle system from the current <see cref="LightingPreset"/>, centred on the hero or on the view.
    /// World-space particles stay put as the emitter moves. The instance is replaced only when the prefab changes.
    /// </summary>
    public sealed class AmbientParticlesService : IStartable, ILateTickable, IDisposable
    {
        private readonly LightingPresetService lighting;
        private readonly Transform hero;
        private readonly Action<LightingPreset> onPresetChanged;
        private GameObject source;
        private GameObject instance;
        private Camera view;
        private bool followCamera;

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
            followCamera = preset != null && preset.ambientParticlesFollowCamera;
            if (followCamera && view == null) view = Camera.main;
            if (prefab == source && (instance != null || prefab == null)) return;
            DestroyInstance();
            source = prefab;
            if (prefab == null) return;
            instance = UnityEngine.Object.Instantiate(prefab, Anchor(), Quaternion.identity);
            instance.name = prefab.name;
        }

        public void LateTick()
        {
            if (instance != null) instance.transform.position = Anchor();
        }

        private Vector3 Anchor()
        {
            Vector3 focus = hero != null ? hero.position : Vector3.zero;
            if (!followCamera) return focus;
            if (view == null) view = Camera.main;
            if (view == null) return focus;
            Transform cameraTransform = view.transform;
            Vector3 forward = cameraTransform.forward;
            Vector3 origin = cameraTransform.position;
            return forward.y < -0.05f ? origin + forward * ((focus.y - origin.y) / forward.y) : focus;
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
