using System;
using System.Collections.Generic;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 20.10e: the hero's death beat. Save, <c>GameOverEvent</c>, achievements and telemetry still fire at the
    /// moment of death in <see cref="GameManager"/>; this only delays the Game Over panel. Freeze, slow motion, the hero
    /// falls and shatters into voxels, the camera leans in, the scene darkens and loses colour, then the panel appears.
    /// Revive restores the hero model, the frame and time.
    /// </summary>
    public sealed class HeroDeathSequence : ITickable, IDisposable
    {
        private const int ProxyCapacity = 8;
        private const float MaxStep = 0.1f;
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");

        private readonly HeroDeathConfig config;
        private readonly GameManager game;
        private readonly HeroHealth hero;
        private readonly HitStopService time;
        private readonly CameraController controller;
        private readonly DeathDebrisSystem debris;
        private readonly AudioManager audio;
        private readonly HitFeelOptions options;
        private readonly GameObject root;
        private readonly Transform pivot;
        private readonly MeshRenderer[] proxies = new MeshRenderer[ProxyCapacity];
        private readonly MeshFilter[] filters = new MeshFilter[ProxyCapacity];
        private readonly Bounds[] bounds = new Bounds[ProxyCapacity];
        private readonly List<Renderer> hidden = new(ProxyCapacity);
        private readonly List<MeshRenderer> sources = new(ProxyCapacity);
        private readonly List<Material> materials = new(2);
        private readonly MaterialPropertyBlock properties = new();
        private readonly Action handleRevived;
        private Volume grade;
        private VolumeProfile gradeProfile;
        private Action onPresented;
        private Quaternion pivotRotation;
        private Vector3 pivotPosition;
        private Vector3 fallAxis;
        private float elapsed;
        private int proxyCount;
        private bool shattered;

        /// <summary>The beat is running and the Game Over panel is not shown yet.</summary>
        public bool IsPlaying { get; private set; }
        /// <summary>The hero model is hidden (beat running or Game Over panel shown) until revive.</summary>
        public bool IsHoldingDeathFrame { get; private set; }
        public int VisibleProxyCount
        {
            get
            {
                int visible = 0;
                for (int i = 0; i < proxyCount; i++) if (proxies[i].enabled) visible++;
                return visible;
            }
        }

        public HeroDeathSequence(HeroDeathConfig config, GameManager game, HeroHealth hero = null,
            HitStopService time = null, CameraController controller = null, DeathDebrisSystem debris = null,
            AudioManager audio = null, HitFeelOptions options = null)
        {
            this.config = config;
            this.game = game;
            this.hero = hero;
            this.time = time;
            this.controller = controller;
            this.debris = debris;
            this.audio = audio;
            this.options = options;

            root = new GameObject("Hero Death") { hideFlags = HideFlags.DontSave };
            pivot = new GameObject("Hero Death Pivot").transform;
            pivot.SetParent(root.transform, false);
            for (int i = 0; i < ProxyCapacity; i++)
            {
                var part = new GameObject("Hero Death Part", typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(pivot, false);
                proxies[i] = part.GetComponent<MeshRenderer>();
                proxies[i].enabled = false;
                filters[i] = part.GetComponent<MeshFilter>();
            }

            handleRevived = Restore;
            if (game != null)
            {
                game.BindDeathSequence(this);
                game.OnHeroRevived += handleRevived;
            }
        }

        private ScreenShakeMode ShakeMode => (options ?? HitFeelOptions.Current).ShakeMode;

        /// <summary>Starts the beat. Returns false when it cannot run (the caller then shows the panel at once).</summary>
        internal bool Play(Action presented)
        {
            if (config == null || hero == null) return false;
            Restore();
            onPresented = presented;
            elapsed = 0f;
            shattered = false;
            IsPlaying = true;
            IsHoldingDeathFrame = true;
            BuildProxies();
            audio?.PlaySfx(SfxType.HeroDeath, config.stingVolume, randomizePitch: false);
            time?.SetPresentationScale(TimeScaleAt(0f));
            Animate();
            return true;
        }

        public void Tick() => Tick(Time.unscaledDeltaTime);

        public void Tick(float deltaTime)
        {
            if (!IsPlaying) return;
            if (game != null && game.CurrentState != GameState.GameOver)
            {
                Restore();
                return;
            }

            // Clamp: a hitch, a background tab or an editor pause must not skip the beat.
            elapsed += Mathf.Clamp(deltaTime, 0f, MaxStep);
            time?.SetPresentationScale(TimeScaleAt(elapsed));
            Animate();
            if (elapsed >= config.panelDelaySeconds) Present();
        }

        /// <summary>Freeze, then slow motion, then an ease back to full speed so the voxels finish their flight.</summary>
        internal float TimeScaleAt(float seconds)
        {
            if (seconds < config.hitStopSeconds) return 0f;
            seconds -= config.hitStopSeconds;
            if (seconds < config.slowMotionSeconds) return config.slowMotionScale;
            seconds -= config.slowMotionSeconds;
            if (config.speedUpSeconds <= 0f) return 1f;
            return Mathf.Lerp(config.slowMotionScale, 1f, Mathf.Clamp01(seconds / config.speedUpSeconds));
        }

        private void Animate()
        {
            if (!shattered)
            {
                float fall = Mathf.Clamp01((elapsed - config.hitStopSeconds) / config.fallSeconds);
                float eased = fall * fall;
                pivot.SetPositionAndRotation(pivotPosition + Vector3.down * (config.fallSink * eased),
                    Quaternion.AngleAxis(-config.fallTiltDegrees * eased, fallAxis) * pivotRotation);
                float flash = elapsed < config.hitStopSeconds ? 1f : Mathf.Lerp(0.85f, 0.35f, fall);
                for (int i = 0; i < proxyCount; i++)
                {
                    proxies[i].GetPropertyBlock(properties);
                    properties.SetFloat(HitFlashId, flash);
                    proxies[i].SetPropertyBlock(properties);
                }
                if (elapsed >= config.shatterSeconds) Shatter();
            }

            float focus = ShakeMode == ScreenShakeMode.Off ? 0f : config.cameraFocus * Smooth(elapsed / config.cameraFocusSeconds);
            controller?.SetDeathFocus(focus);
            float weight = Smooth(elapsed / config.gradeSeconds);
            if (weight > 0f) EnsureGrade();
            if (grade != null) grade.weight = weight;
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private void Present()
        {
            IsPlaying = false;
            time?.ClearPresentation();
            Action presented = onPresented;
            onPresented = null;
            presented?.Invoke();
        }

        private void BuildProxies()
        {
            Transform heroTransform = hero.transform;
            pivotPosition = heroTransform.position;
            pivotRotation = Quaternion.identity;
            Vector3 right = heroTransform.right;
            right.y = 0f;
            fallAxis = right.sqrMagnitude > 0.0001f ? right.normalized : Vector3.right;
            pivot.SetPositionAndRotation(pivotPosition, pivotRotation);

            Transform visuals = heroTransform.Find("Visuals");
            (visuals != null ? visuals : heroTransform).GetComponentsInChildren(false, sources);
            for (int i = 0; i < sources.Count; i++)
            {
                MeshRenderer source = sources[i];
                if (!source.enabled || !IsBodyRenderer(source)) continue;
                hidden.Add(source);
                source.enabled = false;
                if (proxyCount >= ProxyCapacity || !source.TryGetComponent(out MeshFilter mesh) || mesh.sharedMesh == null)
                    continue;

                MeshRenderer proxy = proxies[proxyCount];
                Transform sourceTransform = source.transform;
                proxy.transform.SetPositionAndRotation(sourceTransform.position, sourceTransform.rotation);
                proxy.transform.localScale = sourceTransform.lossyScale;
                proxy.gameObject.layer = source.gameObject.layer;
                proxy.shadowCastingMode = source.shadowCastingMode;
                filters[proxyCount].sharedMesh = mesh.sharedMesh;
                source.GetSharedMaterials(materials);
                proxy.SetSharedMaterials(materials);
                source.GetPropertyBlock(properties);
                proxy.SetPropertyBlock(properties);
                proxy.enabled = true;
                proxyCount++;
            }
            sources.Clear();
            materials.Clear();
        }

        private static bool IsBodyRenderer(Renderer renderer)
        {
            string name = renderer.gameObject.name;
            return !name.Contains("ShieldVisual") && !name.Contains("Telegraph");
        }

        private void Shatter()
        {
            shattered = true;
            int count = proxyCount;
            for (int i = 0; i < count; i++)
            {
                bounds[i] = proxies[i].bounds;
                proxies[i].enabled = false;
            }
            if (count > 0)
            {
                Vector3 center = bounds[0].center;
                for (int i = 1; i < count; i++) center += bounds[i].center;
                debris?.EmitBurst(center / count, config.debrisColor, config.debrisAccent, bounds, count,
                    config.debrisCount, config.debrisSize);
            }
            controller?.AddTrauma(config.shatterTrauma);
        }

        private void EnsureGrade()
        {
            if (grade != null) return;
            gradeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            gradeProfile.hideFlags = HideFlags.DontSave;
            ColorAdjustments adjustments = gradeProfile.Add<ColorAdjustments>(true);
            adjustments.saturation.Override(config.gradeSaturation);
            adjustments.postExposure.Override(config.gradeExposure);

            var gradeObject = new GameObject("Hero Death Grade") { hideFlags = HideFlags.DontSave };
            gradeObject.transform.SetParent(root.transform, false);
            grade = gradeObject.AddComponent<Volume>();
            grade.isGlobal = true;
            grade.priority = 90f;
            grade.weight = 0f;
            grade.sharedProfile = gradeProfile;
        }

        /// <summary>Puts the hero model, the camera, the colour grade and time back; called on revive and before a new beat.</summary>
        internal void Restore()
        {
            IsPlaying = false;
            IsHoldingDeathFrame = false;
            onPresented = null;
            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null) hidden[i].enabled = true;
            }
            hidden.Clear();
            for (int i = 0; i < proxyCount; i++) proxies[i].enabled = false;
            proxyCount = 0;
            controller?.SetDeathFocus(0f);
            if (grade != null) grade.weight = 0f;
            time?.ClearPresentation();
        }

        public void Dispose()
        {
            Restore();
            if (game != null)
            {
                game.OnHeroRevived -= handleRevived;
                game.BindDeathSequence(null);
            }
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(root);
                if (gradeProfile != null) UnityEngine.Object.Destroy(gradeProfile);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (gradeProfile != null) UnityEngine.Object.DestroyImmediate(gradeProfile);
            }
        }
    }
}
