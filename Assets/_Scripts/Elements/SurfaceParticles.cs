using System;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7g: particles above surfaces — columns of pixel flames and voxel embers over fire, sparks over live current, glowing
    /// fumes and drops over poison, drops over tar. Five shared particle systems fed through
    /// <see cref="ParticleSystem.Emit(ParticleSystem.EmitParams, int)"/> within a per-frame budget; no objects per
    /// puddle, no allocations per particle.
    /// </summary>
    internal sealed class SurfaceParticles : IDisposable
    {
        private readonly SurfaceVisualConfig config;
        private readonly ParticleSystem flames;
        private readonly ParticleSystem embers;
        private readonly ParticleSystem sparks;
        private readonly ParticleSystem fumes;
        private readonly ParticleSystem drops;
        private int frame = -1;
        private int emitted;

        public int EmittedThisFrame => frame == Time.frameCount ? emitted : 0;
        public bool HasBudget => emitted < config.particlesPerFrame;

        public SurfaceParticles(SurfaceVisualConfig config, Transform parent)
        {
            this.config = config;
            int capacity = Mathf.Max(16, config.particleCapacity);

            if (config.flameMaterial != null)
            {
                // Pixel flames standing on the ground: they flicker through the flipbook, swell, then burn out red.
                flames = Create("Surface Flames", parent, config.flameMaterial, null, ParticleSystemRenderMode.Billboard,
                    0f, capacity, Gradient(
                        (Color.white, 0f, 0f, 0f),
                        (Color.white, 0.12f, 1f, 0.12f),
                        (new Color(1f, 0.78f, 0.55f), 0.6f, 0.85f, 0.6f),
                        (new Color(0.9f, 0.35f, 0.25f), 1f, 0f, 1f)),
                    new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0.5f)));
                var main = flames.main;
                main.startSize3D = true;
                var sheet = flames.textureSheetAnimation;
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.numTilesX = Mathf.Max(1, config.flameSheetFrames);
                sheet.numTilesY = 1;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                // Normalized: a random frame to start from, so neighbouring flames never flicker in step.
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
                sheet.cycleCount = 2;
                // The sprite stands on its bottom edge.
                flames.GetComponent<ParticleSystemRenderer>().pivot = new Vector3(0f, 0.5f, 0f);
            }

            if (config.glowCubeMaterial != null)
            {
                // Voxel embers: tiny glowing cubes that drift up and cool from yellow to red.
                embers = Create("Surface Embers", parent, config.glowCubeMaterial, ParticleCubeMesh.For(config.glowCubeMaterial), ParticleSystemRenderMode.Mesh,
                    -0.04f, capacity / 2, Gradient(
                        (new Color(1f, 0.85f, 0.5f), 0f, 1f, 0f),
                        (new Color(1f, 0.5f, 0.15f), 0.5f, 0.9f, 0.6f),
                        (new Color(0.8f, 0.2f, 0.05f), 1f, 0f, 1f)),
                    AnimationCurve.Linear(0f, 1f, 1f, 0.4f));
            }

            if (config.glowDotMaterial != null)
            {
                sparks = Create("Surface Sparks", parent, config.glowDotMaterial, null, ParticleSystemRenderMode.Stretch,
                    1.4f, capacity / 2, Gradient(
                        (Color.white, 0f, 1f, 0f),
                        (new Color(0.75f, 0.88f, 1f), 0.5f, 1f, 0.5f),
                        (new Color(0.45f, 0.6f, 1f), 1f, 0f, 1f)),
                    AnimationCurve.Linear(0f, 1f, 1f, 0.6f));
                var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
                sparkRenderer.velocityScale = 0.05f;
                sparkRenderer.lengthScale = 1.6f;

                // Fade in, then out, while the puff grows.
                fumes = Create("Surface Fumes", parent, config.glowDotMaterial, null, ParticleSystemRenderMode.Billboard,
                    0f, capacity / 2, Gradient(
                        (Color.white, 0f, 0f, 0f),
                        (Color.white, 0.5f, 1f, 0.25f),
                        (Color.white, 1f, 0f, 1f)),
                    AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));
            }

            if (config.dropMaterial != null)
            {
                drops = Create("Surface Drops", parent, config.dropMaterial, ParticleCubeMesh.For(config.dropMaterial), ParticleSystemRenderMode.Mesh,
                    2.6f, capacity / 4, null, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            }
        }

        public void BeginFrame()
        {
            frame = Time.frameCount;
            emitted = 0;
        }

        /// <summary>One pixel flame of the column at <paramref name="at"/>: it flickers, rises a little and burns out.</summary>
        public bool Flame(Vector2 at, Color color)
        {
            if (flames == null || !Take()) return false;
            Vector2 jitter = UnityEngine.Random.insideUnitCircle * 0.07f;
            float height = UnityEngine.Random.Range(config.flameSize.x, config.flameSize.y);
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(at.x + jitter.x, 0.02f, at.y + jitter.y),
                velocity = new Vector3(UnityEngine.Random.Range(-0.05f, 0.05f),
                    UnityEngine.Random.Range(config.flameSpeed.x, config.flameSpeed.y),
                    UnityEngine.Random.Range(-0.05f, 0.05f)),
                startSize3D = new Vector3(height * config.flameAspect, height, 1f),
                startLifetime = UnityEngine.Random.Range(config.flameLifetime.x, config.flameLifetime.y),
                startColor = color
            };
            flames.Emit(p, 1);
            return true;
        }

        public bool Ember(Vector2 center, float radius)
        {
            if (embers == null || !Take()) return false;
            Vector2 o = UnityEngine.Random.insideUnitCircle * (radius * 0.8f);
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(center.x + o.x, 0.15f, center.y + o.y),
                velocity = new Vector3(UnityEngine.Random.Range(-0.35f, 0.35f), UnityEngine.Random.Range(1.6f, 3f),
                    UnityEngine.Random.Range(-0.35f, 0.35f)),
                startSize = UnityEngine.Random.Range(config.emberSize.x, config.emberSize.y),
                startLifetime = UnityEngine.Random.Range(config.emberLifetime.x, config.emberLifetime.y),
                startColor = config.emberColor,
                rotation3D = new Vector3(UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(0f, 360f), 0f),
                angularVelocity3D = new Vector3(UnityEngine.Random.Range(-200f, 200f), UnityEngine.Random.Range(-200f, 200f), 0f)
            };
            embers.Emit(p, 1);
            return true;
        }

        /// <summary>A crackle of sparks from one point of a live puddle. True when at least one spark flew.</summary>
        public bool SparkBurst(Vector2 center, float radius)
        {
            if (sparks == null) return false;
            Vector2 o = UnityEngine.Random.insideUnitCircle * (radius * 0.85f);
            var origin = new Vector3(center.x + o.x, 0.05f, center.y + o.y);
            int count = UnityEngine.Random.Range(config.sparksPerBurst.x, config.sparksPerBurst.y + 1);
            bool any = false;
            for (int i = 0; i < count && Take(); i++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f + 0.25f;
                dir.Normalize();
                var p = new ParticleSystem.EmitParams
                {
                    position = origin,
                    velocity = dir * UnityEngine.Random.Range(config.sparkSpeed.x, config.sparkSpeed.y),
                    startSize = UnityEngine.Random.Range(config.sparkSize.x, config.sparkSize.y),
                    startLifetime = UnityEngine.Random.Range(config.sparkLifetime.x, config.sparkLifetime.y),
                    startColor = config.sparkColor
                };
                sparks.Emit(p, 1);
                any = true;
            }
            return any;
        }

        public bool Fume(Vector2 center, float radius)
        {
            if (fumes == null || !Take()) return false;
            Vector2 o = UnityEngine.Random.insideUnitCircle * (radius * 0.75f);
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(center.x + o.x, 0.12f, center.y + o.y),
                velocity = new Vector3(UnityEngine.Random.Range(-0.08f, 0.08f), UnityEngine.Random.Range(0.35f, 0.6f),
                    UnityEngine.Random.Range(-0.08f, 0.08f)),
                startSize = UnityEngine.Random.Range(config.fumeSize.x, config.fumeSize.y),
                startLifetime = UnityEngine.Random.Range(config.fumeLifetime.x, config.fumeLifetime.y),
                startColor = config.fumeColor
            };
            fumes.Emit(p, 1);
            return true;
        }

        /// <summary>Two or three drops thrown up where a bubble popped. True when at least one drop flew.</summary>
        public bool DropBurst(Vector2 center, float radius, Color color)
        {
            if (drops == null) return false;
            Vector2 o = UnityEngine.Random.insideUnitCircle * (radius * 0.7f);
            var origin = new Vector3(center.x + o.x, 0.05f, center.y + o.y);
            int count = UnityEngine.Random.Range(2, 4);
            bool any = false;
            for (int i = 0; i < count && Take(); i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = origin,
                    velocity = new Vector3(UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(1.1f, 1.9f),
                        UnityEngine.Random.Range(-0.5f, 0.5f)),
                    startSize = UnityEngine.Random.Range(config.dropSize.x, config.dropSize.y),
                    startLifetime = UnityEngine.Random.Range(0.35f, 0.55f),
                    startColor = color,
                    rotation3D = new Vector3(0f, UnityEngine.Random.Range(0f, 360f), 0f)
                };
                drops.Emit(p, 1);
                any = true;
            }
            return any;
        }

        private bool Take()
        {
            if (frame != Time.frameCount) BeginFrame();
            if (emitted >= config.particlesPerFrame) return false;
            emitted++;
            return true;
        }

        private static Gradient Gradient(params (Color color, float colorTime, float alpha, float alphaTime)[] keys)
        {
            var colors = new GradientColorKey[keys.Length];
            var alphas = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                colors[i] = new GradientColorKey(keys[i].color, keys[i].colorTime);
                alphas[i] = new GradientAlphaKey(keys[i].alpha, keys[i].alphaTime);
            }
            var gradient = new Gradient();
            gradient.SetKeys(colors, alphas);
            return gradient;
        }

        private static ParticleSystem Create(string name, Transform parent, Material material, Mesh mesh,
            ParticleSystemRenderMode mode, float gravity, int capacity, Gradient color, AnimationCurve size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            // Looping keeps manually emitted particles simulating after an idle period.
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(8, capacity);
            main.startSpeed = 0f;
            main.gravityModifier = gravity;
            main.startRotation3D = mode == ParticleSystemRenderMode.Mesh;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            if (color != null)
            {
                var colorOverLifetime = ps.colorOverLifetime;
                colorOverLifetime.enabled = true;
                colorOverLifetime.color = new ParticleSystem.MinMaxGradient(color);
            }
            if (size != null)
            {
                var sizeOverLifetime = ps.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, size);
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = mode;
            if (mode == ParticleSystemRenderMode.Mesh)
            {
                renderer.mesh = mesh;
                renderer.enableGPUInstancing = true;
            }
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ps.Play(false);
            return ps;
        }

        public void Dispose()
        {
            // The systems live under the SurfaceVisuals root, which destroys them.
        }
    }
}
