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
        private readonly Func<Camera> viewCamera;
        private readonly Plane[] frustumPlanes = new Plane[6];
        private bool frustumReady;

        private static int lightCap = MaxLights;

        /// <summary>
        /// Metres a light's reach may sit outside the camera frustum and still be written: the camera may move after the
        /// lights are picked in the same frame, and the pool is near zero at its edge anyway.
        /// </summary>
        public const float FrameMargin = 1f;

        /// <summary>
        /// Lanterns and effect lights whose reach misses the camera frustum are skipped (task 50): each written light
        /// costs every floor and voxel pixel, seen or not. Off (DEV probe A/B) keeps the circle around the frame only.
        /// </summary>
        public static bool CullToFrame { get; set; } = true;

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

        private static long writtenTotal;
        private static int writtenMost;
        private static int writtenFrames;

        /// <summary>Lights written per refresh since the last call (DEV probe), then starts counting again.</summary>
        public static void TakeWrittenStats(out float mean, out int most, out int frames)
        {
            frames = writtenFrames;
            mean = frames > 0 ? (float)writtenTotal / frames : 0f;
            most = writtenMost;
            writtenTotal = 0;
            writtenMost = 0;
            writtenFrames = 0;
        }

        public LocalLightService(LightingPresetService lighting = null, ProjectB.Player.HeroMovement hero = null,
            ArenaGenerator arena = null, BossEncounter bossEncounter = null, EffectLightBuffer effectLights = null)
            : this(lighting != null ? () => lighting.Current : null, hero != null ? hero.transform : null,
                arena != null ? () => arena.ArenaLights : null, ResolveViewRadius, effectLights, ResolveViewCamera)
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
        /// <param name="viewCamera">The camera whose frustum the lights must reach (null = no frustum test).</param>
        public LocalLightService(Func<LightingPreset> currentPreset, Transform hero,
            Func<IReadOnlyList<ArenaLightSource>> arenaLights = null, Func<float> viewRadius = null,
            EffectLightBuffer effectLights = null, Func<Camera> viewCamera = null)
        {
            this.currentPreset = currentPreset;
            this.hero = hero;
            this.arenaLights = arenaLights;
            this.viewRadius = viewRadius;
            this.effectLights = effectLights;
            this.viewCamera = viewCamera;
        }

        private static float ResolveViewRadius() =>
            ProjectB.Core.CameraController.Active != null ? ProjectB.Core.CameraController.Active.CachedFrustumMaxRadius : 30f;

        private static Camera ResolveViewCamera() =>
            CameraController.Active != null ? CameraController.Active.ViewCamera : null;

        public void LateTick() => Refresh();

        public void Refresh()
        {
            int count = 0;
            LightingPreset preset = currentPreset != null ? currentPreset() : null;
            frustumReady = PrepareFrustum();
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
            writtenTotal += count;
            writtenFrames++;
            if (count > writtenMost) writtenMost = count;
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
                if (intensity * scale > 0.001f && ReachesFrame(position, radius))
                    WriteLight(count++, position, radius, color, intensity * scale, haze);
            }
            return count;
        }

        /// <summary>
        /// Nearest props to the hero into the free slots. A pool is dropped once its reach misses the camera frustum
        /// (the circle of frame radius + its range around the hero when there is no camera), and fades over the last half
        /// range of that circle, so props never pop on screen.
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
                if (!ReachesFrame(light.LightPosition, light.range)) continue;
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

        private bool PrepareFrustum()
        {
            if (!CullToFrame || viewCamera == null) return false;
            Camera camera = viewCamera();
            if (camera == null || !camera.isActiveAndEnabled) return false;
            GeometryUtility.CalculateFrustumPlanes(camera, frustumPlanes);
            return true;
        }

        /// <summary>The sphere the light reaches (its pool falls to zero at <paramref name="radius"/>) meets the frustum.</summary>
        private bool ReachesFrame(Vector3 position, float radius)
        {
            if (!frustumReady) return true;
            float reach = radius + FrameMargin;
            for (int i = 0; i < 6; i++)
                if (frustumPlanes[i].GetDistanceToPoint(position) < -reach) return false;
            return true;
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
