using System;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7: embers of Burning, sparks of Shocked, stars of Stunned and drips of Wet — one shared particle
    /// system for every enemy, fed through <see cref="ParticleSystem.Emit(ParticleSystem.EmitParams, int)"/> with a
    /// per-frame budget. No objects per enemy, no allocations per particle.
    /// </summary>
    internal sealed class StatusParticles : IDisposable
    {
        public const StatusFlags EmittingStatuses =
            StatusFlags.Burning | StatusFlags.Shocked | StatusFlags.Stunned | StatusFlags.Wet;

        private readonly ElementConfig config;
        private readonly ParticleSystem particles;
        private readonly GameObject root;
        private int frame = -1;
        private int emittedThisFrame;

        public bool IsReady => particles != null;
        internal int EmittedThisFrame => frame == Time.frameCount ? emittedThisFrame : 0;

        public StatusParticles(ElementConfig config)
        {
            this.config = config;
            if (config == null || config.particleMaterial == null) return;

            root = new GameObject("Enemy Status Particles") { hideFlags = HideFlags.DontSave };
            particles = root.AddComponent<ParticleSystem>();
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.playOnAwake = false;
            // Looping keeps manually emitted particles simulating after an idle period.
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(1, config.particleCapacity);
            main.startLifetime = new ParticleSystem.MinMaxCurve(config.particleLifetime.x, config.particleLifetime.y);
            main.startSize = new ParticleSystem.MinMaxCurve(config.particleSize.x, config.particleSize.y);
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            main.startRotation3D = true;

            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;

            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0.45f, 1f, 1f, 0f));

            var renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = ParticleCubeMesh.For(config.particleMaterial);
            renderer.sharedMaterial = config.particleMaterial;
            renderer.enableGPUInstancing = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            particles.Play(false);
        }

        /// <summary>
        /// One particle for each emitting status in <paramref name="statuses"/> around a body of the given height
        /// and radius, while the frame budget lasts. Returns the particles emitted.
        /// </summary>
        public int Emit(StatusFlags statuses, Vector3 position, float height, float radius)
        {
            if (particles == null || (statuses & EmittingStatuses) == 0) return 0;
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                emittedThisFrame = 0;
            }

            int emitted = 0;
            if ((statuses & StatusFlags.Burning) != 0 && EmitOne(StatusFlags.Burning, position, height, radius)) emitted++;
            if ((statuses & StatusFlags.Shocked) != 0 && EmitOne(StatusFlags.Shocked, position, height, radius)) emitted++;
            if ((statuses & StatusFlags.Stunned) != 0 && EmitOne(StatusFlags.Stunned, position, height, radius)) emitted++;
            if ((statuses & StatusFlags.Wet) != 0 && EmitOne(StatusFlags.Wet, position, height, radius)) emitted++;
            return emitted;
        }

        private bool EmitOne(StatusFlags status, Vector3 position, float height, float radius)
        {
            if (emittedThisFrame >= config.particlesPerFrame) return false;
            emittedThisFrame++;

            float h = Mathf.Max(0.4f, height);
            float r = Mathf.Max(0.2f, radius);
            Vector2 ring = UnityEngine.Random.insideUnitCircle;
            var p = new ParticleSystem.EmitParams();
            switch (status)
            {
                case StatusFlags.Burning:
                    // Embers rise from the body.
                    p.position = position + new Vector3(ring.x * r, h * UnityEngine.Random.Range(0.25f, 0.9f), ring.y * r);
                    p.velocity = new Vector3(ring.x * 0.3f, UnityEngine.Random.Range(1.1f, 1.9f), ring.y * 0.3f);
                    p.startColor = config.burningParticle;
                    break;
                case StatusFlags.Shocked:
                    // Short sparks jump off the surface.
                    Vector3 dir = UnityEngine.Random.onUnitSphere;
                    p.position = position + new Vector3(dir.x * r, h * UnityEngine.Random.Range(0.3f, 0.95f), dir.z * r);
                    p.velocity = dir * UnityEngine.Random.Range(2f, 3.2f);
                    p.startColor = config.shockedParticle;
                    p.startLifetime = UnityEngine.Random.Range(0.12f, 0.22f);
                    break;
                case StatusFlags.Stunned:
                    // Stars circle above the head.
                    float angle = (Time.time * 5f + ring.x * 3f) % (Mathf.PI * 2f);
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    float orbit = Mathf.Min(0.45f, r * 0.8f);
                    p.position = position + new Vector3(cos * orbit, h + 0.25f, sin * orbit);
                    p.velocity = new Vector3(-sin * 1.6f, 0.1f, cos * 1.6f);
                    p.startColor = config.stunnedParticle;
                    p.startLifetime = UnityEngine.Random.Range(0.3f, 0.42f);
                    break;
                default:
                    // Wet: drips fall off the body.
                    p.position = position + new Vector3(ring.x * r * 0.8f, h * UnityEngine.Random.Range(0.5f, 0.9f), ring.y * r * 0.8f);
                    p.velocity = new Vector3(0f, -UnityEngine.Random.Range(1.2f, 1.8f), 0f);
                    p.startColor = config.wetParticle;
                    p.startSize = config.particleSize.x * 0.75f;
                    break;
            }
            particles.Emit(p, 1);
            return true;
        }

        public void Dispose()
        {
            if (root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
