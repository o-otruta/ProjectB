using System;
using System.Collections.Generic;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    public sealed class BossDeathSequence : ILateTickable, IDisposable
    {
        private const int ProxyCapacity = 16;
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");

        private struct Proxy
        {
            public MeshRenderer Renderer;
            public MeshFilter Filter;
            public Vector3 Position;
            public Quaternion Rotation;
            public Quaternion CollapsedRotation;
        }

        private readonly BossEncounterConfig config;
        private readonly GameManager game;
        private readonly CameraController controller;
        private readonly Camera camera;
        private readonly DeathDebrisSystem debris;
        private readonly GroundFxSystem groundFx;
        private readonly GroundMarkSystem marks;
        private readonly ShockwaveService shockwaves;
        private readonly GameObject root;
        private readonly Proxy[] proxies = new Proxy[ProxyCapacity];
        private readonly Bounds[] bounds = new Bounds[ProxyCapacity];
        private readonly MaterialPropertyBlock properties = new();
        private readonly List<MeshRenderer> renderers = new(ProxyCapacity);
        private readonly List<Material> materials = new(2);
        private readonly System.Random random = new();
        private BossData data;
        private Vector3 position;
        private float bodyRadius;
        private float elapsed;
        private int count;

        internal int VisiblePartCount => count;

        public BossDeathSequence(BossEncounterConfig config, GameManager game, CameraController controller,
            DeathDebrisSystem debris, GroundFxSystem groundFx, GroundMarkSystem marks,
            ShockwaveService shockwaves = null)
        {
            this.config = config;
            this.game = game;
            this.controller = controller;
            this.debris = debris;
            this.groundFx = groundFx;
            this.marks = marks;
            this.shockwaves = shockwaves;
            camera = controller != null ? controller.GetComponent<Camera>() : null;

            root = new GameObject("Boss Death Proxies") { hideFlags = HideFlags.DontSave };
            for (int i = 0; i < proxies.Length; i++)
            {
                var child = new GameObject("Boss Death Part", typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(root.transform, false);
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.enabled = false;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                proxies[i].Renderer = renderer;
                proxies[i].Filter = child.GetComponent<MeshFilter>();
            }
        }

        internal bool Play(BossBase boss)
        {
            Vector3 origin = boss.transform.position;
            if (!HitFeelVisibility.Contains(camera, origin, 0f) &&
                !HitFeelVisibility.Contains(camera, boss.EncounterBounds.center, 0f)) return false;

            if (count > 0) Burst();
            position = origin;
            bodyRadius = boss.BodyRadius;
            data = boss.BossData;
            elapsed = 0f;

            Transform visuals = boss.Rig != null ? boss.Rig.transform : boss.transform.Find("Visuals");
            if (visuals != null)
            {
                visuals.GetComponentsInChildren(false, renderers);
                for (int i = 0; i < renderers.Count && count < proxies.Length; i++)
                {
                    MeshRenderer source = renderers[i];
                    if (!source.enabled || source.shadowCastingMode == ShadowCastingMode.ShadowsOnly ||
                        !source.TryGetComponent(out MeshFilter mesh) || mesh.sharedMesh == null) continue;

                    ref Proxy proxy = ref proxies[count++];
                    Transform sourceTransform = source.transform;
                    proxy.Position = sourceTransform.position;
                    proxy.Rotation = sourceTransform.rotation;
                    float tilt = Mathf.Lerp(config.deathCollapseTilt.x, config.deathCollapseTilt.y, (float)random.NextDouble());
                    proxy.CollapsedRotation = proxy.Rotation * Quaternion.Euler(0f, 0f, random.Next(2) == 0 ? tilt : -tilt);
                    Transform target = proxy.Renderer.transform;
                    target.SetPositionAndRotation(proxy.Position, proxy.Rotation);
                    target.localScale = sourceTransform.lossyScale;
                    proxy.Renderer.gameObject.layer = source.gameObject.layer;
                    proxy.Filter.sharedMesh = mesh.sharedMesh;
                    source.GetSharedMaterials(materials);
                    proxy.Renderer.SetSharedMaterials(materials);
                    source.GetPropertyBlock(properties);
                    properties.SetFloat(HitFlashId, 0f);
                    proxy.Renderer.SetPropertyBlock(properties);
                    proxy.Renderer.enabled = true;
                }
                renderers.Clear();
                materials.Clear();
            }

            if (count == 0 || config.deathCollapseDuration <= 0f) Burst();
            return true;
        }

        public void LateTick() => LateTick(Time.unscaledDeltaTime);

        internal void LateTick(float deltaTime)
        {
            // The collapse waits under a pause or LevelUp; it goes on after a victory (22.1e), in GameOver.
            if (count == 0 || game.CurrentState == GameState.Paused || game.CurrentState == GameState.LevelUp) return;
            elapsed += deltaTime;
            float progress = Mathf.Clamp01(elapsed / config.deathCollapseDuration);
            float movement = progress * progress;
            for (int i = 0; i < count; i++)
            {
                ref Proxy proxy = ref proxies[i];
                proxy.Renderer.transform.SetPositionAndRotation(
                    proxy.Position - Vector3.up * (movement * config.deathCollapseSink),
                    Quaternion.Slerp(proxy.Rotation, proxy.CollapsedRotation, movement));
                proxy.Renderer.GetPropertyBlock(properties);
                properties.SetFloat(HitFlashId, progress);
                proxy.Renderer.SetPropertyBlock(properties);
            }

            if (progress >= 1f) Burst();
        }

        private void Burst()
        {
            for (int i = 0; i < count; i++) bounds[i] = proxies[i].Renderer.bounds;
            Color color = data != null ? data.deathColor : Color.gray;
            Color accent = data != null ? data.deathAccentColor : Color.white;
            int partCount = count;
            Cancel();
            debris?.EmitBossBurst(position + Vector3.up * bodyRadius, color, accent, bounds, partCount);
            groundFx?.SpawnWave(position, bodyRadius + config.deathWavePadding, GroundFxPalette.Gold,
                config.deathWaveDuration);
            shockwaves?.Spawn(ProjectB.Data.ShockwaveConfig.ShockwaveSource.BossImpact,
                position, bodyRadius + config.deathWavePadding, 1.25f);
            controller?.AddTrauma(config.deathTrauma);
            marks?.TrySpawn(position, GroundMarkKind.Scorch, bodyRadius, color, camera);
        }

        internal void Cancel()
        {
            for (int i = 0; i < count; i++) proxies[i].Renderer.enabled = false;
            count = 0;
            data = null;
        }

        public void Dispose()
        {
            Cancel();
            if (Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
