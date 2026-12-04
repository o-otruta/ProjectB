using System;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    public sealed class DeathDebrisSystem : ILateTickable, IDisposable
    {
        private static readonly ProfilerMarker Marker = new("HitFeel.Debris");
        private readonly HitFeelConfig config;
        private readonly HitFeelOptions options;
        private readonly ParticleSystem particles;
        private readonly EnemyDiedEvent[] pending;
        private readonly ParticleSystem.EmitParams[] bossPending;
        private readonly System.Random bossRandom = new();
        private Vector3 emitterScale;
        private float emitterSizeScale = 1f;
        private int next;
        private int count;
        private int bossNext;
        private int bossCount;

        internal int LastEmittedCount { get; private set; }

        public DeathDebrisSystem(HitFeelConfig config, HitFeelOptions options)
        {
            this.config = config;
            this.options = options;
            pending = new EnemyDiedEvent[Mathf.Max(1, config.debrisCapacity)];
            bossPending = new ParticleSystem.EmitParams[pending.Length];
            if (config.debrisMaterial == null) return;

            var root = new GameObject("Enemy Death Debris") { hideFlags = HideFlags.DontSave };
            particles = root.AddComponent<ParticleSystem>();
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            // Looping keeps manually emitted particles simulating after an idle period.
            main.loop = true;
            main.gravityModifier = config.debrisGravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = pending.Length;
            main.startLifetime = new ParticleSystem.MinMaxCurve(config.debrisLifetime.x, config.debrisLifetime.y);
            main.startSize = new ParticleSystem.MinMaxCurve(config.debrisSize.x, config.debrisSize.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(config.debrisSpeed.x, config.debrisSpeed.y);
            main.startRotation3D = true;
            var rotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationX = rotation;
            main.startRotationY = rotation;
            main.startRotationZ = rotation;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1f;
            var lift = particles.velocityOverLifetime;
            lift.enabled = true;
            lift.space = ParticleSystemSimulationSpace.World;
            lift.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            lift.y = new ParticleSystem.MinMaxCurve(config.debrisLift.x, config.debrisLift.y);
            lift.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(config.debrisShrinkStart, 1f, 1f, 0f));
            var spin = particles.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);

            var renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            renderer.sharedMaterial = config.debrisMaterial;
            renderer.enableGPUInstancing = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles.Play(false);
        }

        internal int GetDebrisCount(in EnemyDiedEvent death) => death.WasMiniBoss ? config.miniBossDebris :
            death.WasElite ? config.heavyDebris : death.EnemyData?.tier switch
            {
                EnemyTier.Fodder => config.fodderDebris,
                EnemyTier.Heavy => config.heavyDebris,
                _ => config.regularDebris
            };

        public void Enqueue(in EnemyDiedEvent death, Camera camera)
        {
            using var sample = Marker.Auto();
            if (particles == null || !options.EffectsEnabled || death.WasBoss || count == pending.Length ||
                !HitFeelVisibility.Contains(camera, death.Position, config.viewportPadding)) return;
            pending[(next + count) % pending.Length] = death;
            count++;
        }

        internal void EmitBossBurst(Vector3 center, Color color, Color accent, Bounds[] parts, int partCount) =>
            EmitBurst(center, color, accent, parts, partCount, config.bossDebris, config.bossDebrisSize);

        /// <summary>Large volume-stratified burst (boss collapse, Sprint 20.10e hero death) from the shared pool.</summary>
        internal void EmitBurst(Vector3 center, Color color, Color accent, Bounds[] parts, int partCount,
            int requested, Vector2 sizeRange)
        {
            if (particles == null || !options.EffectsEnabled || partCount == 0 || requested <= 0) return;

            float totalVolume = 0f;
            for (int i = 0; i < partCount; i++) totalVolume += Volume(parts[i]);

            int emitCount = Mathf.Min(requested, bossPending.Length - bossCount);
            int part = 0;
            float cumulativeVolume = Volume(parts[0]);
            for (int i = 0; i < emitCount; i++)
            {
                // Stratify the volume samples so small parts still get their share of the burst.
                float sample = totalVolume * ((i + BossRandom()) / emitCount);
                while (part < partCount - 1 && sample >= cumulativeVolume)
                    cumulativeVolume += Volume(parts[++part]);

                Bounds bounds = parts[part];
                Vector3 min = bounds.min;
                Vector3 size = bounds.size;
                var position = min + new Vector3(size.x * BossRandom(), size.y * BossRandom(), size.z * BossRandom());
                Vector3 direction = (position - center).normalized;
                bossPending[(bossNext + bossCount) % bossPending.Length] = new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = direction * Mathf.Lerp(config.debrisSpeed.x, config.debrisSpeed.y, BossRandom()),
                    startColor = i % 4 == 0 ? accent : color,
                    startSize = Mathf.Lerp(sizeRange.x, sizeRange.y, BossRandom())
                };
                bossCount++;
            }
        }

        private static float Volume(Bounds bounds) => bounds.size.x * bounds.size.y * bounds.size.z;
        private float BossRandom() => (float)bossRandom.NextDouble();

        public void LateTick()
        {
            LastEmittedCount = 0;
            if (particles == null) return;
            if (!options.EffectsEnabled)
            {
                count = bossCount = 0;
                if (particles.particleCount > 0) particles.Clear(false);
                return;
            }
            if (count == 0 && bossCount == 0) return;

            using var sample = Marker.Auto();
            int remaining = Mathf.Min(config.debrisFrameBudget, pending.Length - particles.particleCount);
            while (remaining > 0 && bossCount > 0)
            {
                particles.Emit(bossPending[bossNext], 1);
                bossNext = (bossNext + 1) % bossPending.Length;
                bossCount--;
                remaining--;
                LastEmittedCount++;
            }

            while (remaining > 0 && count > 0)
            {
                ref EnemyDiedEvent death = ref pending[next];
                int allowance = Mathf.Max(1, remaining / count);
                int emitted = Emit(in death, Mathf.Min(GetDebrisCount(in death) + 1, allowance));
                remaining -= emitted;
                LastEmittedCount += emitted;
                death = default;
                next = (next + 1) % pending.Length;
                count--;
            }
        }

        private int Emit(in EnemyDiedEvent death, int count)
        {
            Color color = death.EnemyData != null ? death.EnemyData.deathColor : Color.gray;
            if (death.WasElite)
            {
                Color tint = death.EliteArchetype switch
                {
                    EliteArchetype.Juggernaut => config.juggernautDebris,
                    EliteArchetype.HasteAura => config.hasteDebris,
                    _ => config.eliteDebris
                };
                color = Color.Lerp(color, tint, config.eliteColorBlend);
            }

            float radius = death.BodyRadius > 0f ? death.BodyRadius : config.debrisFallbackRadius;
            float height = death.BodyHeight > 0f ? death.BodyHeight : config.debrisFallbackHeight;
            float sizeScale = death.EnemyData?.tier == EnemyTier.Fodder && !death.WasMiniBoss && !death.WasElite
                ? config.fodderDebrisScale : 1f;
            Vector3 center = death.Position + Vector3.up * (height * 0.5f);
            var flash = new ParticleSystem.EmitParams
            {
                position = center,
                velocity = Vector3.zero,
                startColor = Color.Lerp(color, Color.white, config.deathFlashLighten),
                startLifetime = config.deathFlashDuration,
                startSize = config.deathFlashSize * Mathf.Min(height, config.deathFlashMaxHeightScale) * sizeScale
            };
            particles.Emit(flash, 1);

            if (count > 1)
            {
                var scale = new Vector3(radius, height * 0.5f, radius);
                if (emitterScale != scale)
                {
                    emitterScale = scale;
                    var shape = particles.shape;
                    shape.scale = scale;
                }
                if (emitterSizeScale != sizeScale)
                {
                    emitterSizeScale = sizeScale;
                    var main = particles.main;
                    main.startSize = new ParticleSystem.MinMaxCurve(
                        config.debrisSize.x * sizeScale, config.debrisSize.y * sizeScale);
                }
                var burst = new ParticleSystem.EmitParams
                {
                    position = center,
                    applyShapeToPosition = true,
                    startColor = color
                };
                particles.Emit(burst, count - 1);
            }
            return count;
        }

        public void Dispose()
        {
            if (particles == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(particles.gameObject);
            else UnityEngine.Object.DestroyImmediate(particles.gameObject);
        }
    }
}
