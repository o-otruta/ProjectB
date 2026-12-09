using System;
using System.Collections.Generic;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Enemies;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 20.2: feeds authored light pools to <c>ProjectBLocalLights.hlsl</c> (VoxelLit, ArenaGround) as
    /// shader globals once per frame. Slot 0 is the hero light of the current <see cref="LightingPreset"/>;
    /// the active boss gets the next slot, effect lights (burning ground and live current, 21.7g) follow, and nearby
    /// arena lanterns and braziers use the remaining slots. Same look on Forward and Forward+, no per-object limit.
    /// </summary>
    public sealed class LocalLightService : ILateTickable, IDisposable
    {
        public const int MaxLights = 8;

        private static readonly int PositionsId = Shader.PropertyToID("_PBLocalLightPos");
        private static readonly int ColorsId = Shader.PropertyToID("_PBLocalLightColor");
        private static readonly int CountId = Shader.PropertyToID("_PBLocalLightCount");

        private readonly Vector4[] positions = new Vector4[MaxLights];
        private readonly Vector4[] colors = new Vector4[MaxLights];
        private readonly Func<LightingPreset> currentPreset;
        private readonly Transform hero;
        private readonly Func<IReadOnlyList<ArenaLightSource>> arenaLights;
        private readonly Func<float> viewRadius;
        private readonly BossEncounter bossEncounter;
        private readonly EffectLightBuffer effectLights;
        private readonly ArenaLightSource[] picked = new ArenaLightSource[MaxLights];
        private readonly float[] pickedDistSq = new float[MaxLights];

        private static int lightCap = MaxLights;

        /// <summary>
        /// Most lights the shaders get, 0..<see cref="MaxLights"/> (graphics quality, DEV probe). Lights are written in
        /// priority order (hero, boss, effect lights, nearest lanterns), so a lower cap drops the far ones first.
        /// </summary>
        public static int LightCap
        {
            get => lightCap;
            set => lightCap = Mathf.Clamp(value, 0, MaxLights);
        }

        /// <summary>Lights written to the shader globals on the last refresh.</summary>
        public int ActiveCount { get; private set; }

        public LocalLightService(LightingPresetService lighting = null, ProjectB.Player.HeroMovement hero = null,
            ArenaGenerator arena = null, BossEncounter bossEncounter = null, EffectLightBuffer effectLights = null)
            : this(lighting != null ? () => lighting.Current : null, hero != null ? hero.transform : null,
                arena != null ? () => arena.ArenaLights : null, ResolveViewRadius, effectLights)
        {
            this.bossEncounter = bossEncounter;
        }

        [Inject]
        public LocalLightService(IObjectResolver resolver)
            : this(
                TryResolve<LightingPresetService>(resolver),
                TryResolve<ProjectB.Player.HeroMovement>(resolver),
                TryResolve<ArenaGenerator>(resolver),
                TryResolve<BossEncounter>(resolver),
                TryResolve<EffectLightBuffer>(resolver))
        {
        }

        private static T TryResolve<T>(IObjectResolver resolver) where T : class
        {
            return resolver != null && resolver.TryResolve(out T value) ? value : null;
        }

        /// <param name="currentPreset">Returns the active preset (null = no lights).</param>
        /// <param name="arenaLights">Light props of the arena (null = none).</param>
        /// <param name="viewRadius">Hero-to-farthest-frame-corner distance on the ground, metres.</param>
        /// <param name="effectLights">Lights of burning ground and live current (null = none).</param>
        public LocalLightService(Func<LightingPreset> currentPreset, Transform hero,
            Func<IReadOnlyList<ArenaLightSource>> arenaLights = null, Func<float> viewRadius = null,
            EffectLightBuffer effectLights = null)
        {
            this.currentPreset = currentPreset;
            this.hero = hero;
            this.arenaLights = arenaLights;
            this.viewRadius = viewRadius;
            this.effectLights = effectLights;
        }

        private static float ResolveViewRadius() =>
            ProjectB.Core.CameraController.Active != null ? ProjectB.Core.CameraController.Active.CachedFrustumMaxRadius : 30f;

        public void LateTick() => Refresh();

        public void Refresh()
        {
            int count = 0;
            LightingPreset preset = currentPreset != null ? currentPreset() : null;
            if (preset != null && hero != null && preset.heroLightIntensity > 0f)
            {
                WriteLight(count++, hero.position + new Vector3(0f, preset.heroLightHeight, 0f),
                    preset.heroLightRange, preset.heroLightColor, preset.heroLightIntensity);
            }

            if (preset != null && preset.bossLightIntensity > 0f && bossEncounter?.ActiveBoss is BossBase boss)
            {
                Vector3 position = boss.transform.position + Vector3.up * preset.bossLightHeight;
                if (CameraController.Active != null)
                {
                    Vector3 towardCamera = CameraController.Active.transform.position - position;
                    towardCamera.y = 0f;
                    position += towardCamera.normalized * preset.bossLightCameraOffset;
                }
                WriteLight(count++, position, preset.bossLightRange, preset.bossLightColor, preset.bossLightIntensity);
            }

            // Effect lights are pools like the lanterns: the night preset shows them, the day preset does not.
            if (preset != null && preset.arenaLightScale > 0f && effectLights != null)
                count = WriteEffectLights(count, preset.arenaLightScale);

            if (preset != null && hero != null && preset.arenaLightScale > 0f && arenaLights != null)
                count = WriteArenaLights(count, preset.arenaLightScale);

            if (count > lightCap) count = lightCap;
            ActiveCount = count;
            Shader.SetGlobalVectorArray(PositionsId, positions);
            Shader.SetGlobalVectorArray(ColorsId, colors);
            Shader.SetGlobalFloat(CountId, count);
        }

        private int WriteEffectLights(int start, float scale)
        {
            int count = start;
            for (int i = 0; i < effectLights.Count && count < MaxLights; i++)
            {
                effectLights.Get(i, out Vector3 position, out float radius, out Color color, out float intensity, out float haze);
                if (intensity * scale > 0.001f) WriteLight(count++, position, radius, color, intensity * scale, haze);
            }
            return count;
        }

        /// <summary>
        /// Nearest props to the hero into the free slots. A pool is dropped only once it is out of the frame
        /// (frame radius + its range), and fades over the last half range, so props never pop on screen.
        /// </summary>
        private int WriteArenaLights(int start, float scale)
        {
            IReadOnlyList<ArenaLightSource> lights = arenaLights();
            if (lights == null || lights.Count == 0) return start;
            int slots = MaxLights - start;
            int found = 0;
            float frame = viewRadius != null ? viewRadius() : 30f;
            Vector3 center = hero.position;
            for (int i = 0; i < lights.Count; i++)
            {
                ArenaLightSource light = lights[i];
                if (light == null || !light.isActiveAndEnabled) continue;
                Vector3 d = light.transform.position - center;
                float distSq = d.x * d.x + d.z * d.z;
                float cull = frame + light.range;
                if (distSq >= cull * cull) continue;
                // Insertion into the sorted nearest-N list.
                int at = found < slots ? found++ : slots;
                while (at > 0 && pickedDistSq[at - 1] > distSq)
                {
                    if (at < slots) { picked[at] = picked[at - 1]; pickedDistSq[at] = pickedDistSq[at - 1]; }
                    at--;
                }
                if (at < slots) { picked[at] = light; pickedDistSq[at] = distSq; }
            }

            float time = Time.time;
            int count = start;
            for (int i = 0; i < found; i++)
            {
                ArenaLightSource light = picked[i];
                float dist = Mathf.Sqrt(pickedDistSq[i]);
                float cull = frame + light.range;
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cull - light.range * 0.5f, cull, dist));
                float intensity = light.IntensityAt(time) * scale * fade;
                if (intensity > 0.001f) WriteLight(count++, light.LightPosition, light.range, light.color, intensity, light.haze);
                picked[i] = null;
            }
            return count;
        }

        private void WriteLight(int index, Vector3 position, float radius, Color color, float intensity, float haze = 0f)
        {
            float r = Mathf.Max(0.5f, radius);
            positions[index] = new Vector4(position.x, position.y, position.z, 1f / (r * r));
            // SetGlobalVectorArray passes values through unconverted; the shaders work in linear space.
            Color linear = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            colors[index] = new Vector4(linear.r * intensity, linear.g * intensity, linear.b * intensity, haze);
        }

        public void Dispose()
        {
            ActiveCount = 0;
            Shader.SetGlobalFloat(CountId, 0f);
        }
    }
}
