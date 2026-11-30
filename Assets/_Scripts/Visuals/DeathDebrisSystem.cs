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
        private Vector3 emitterScale;
        private int next;
        private int count;

        internal int LastEmittedCount { get; private set; }

        public DeathDebrisSystem(HitFeelConfig config, HitFeelOptions options)
        {
            this.config = config;
            this.options = options;
            pending = new EnemyDiedEvent[Mathf.Max(1, config.debrisCapacity)];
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

        public void LateTick()
        {
            LastEmittedCount = 0;
            if (particles == null) return;
            if (!options.EffectsEnabled)
            {
                count = 0;
                if (particles.particleCount > 0) particles.Clear(false);
                return;
            }
            if (count == 0) return;

            using var sample = Marker.Auto();
            int remaining = Mathf.Min(config.debrisFrameBudget, pending.Length - particles.particleCount);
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
            Vector3 center = death.Position + Vector3.up * (height * 0.5f);
            var flash = new ParticleSystem.EmitParams
            {
                position = center,
                velocity = Vector3.zero,
                startColor = Color.Lerp(color, Color.white, config.deathFlashLighten),
                startLifetime = config.deathFlashDuration,
                startSize = config.deathFlashSize * Mathf.Min(height, config.deathFlashMaxHeightScale)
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
