using ProjectB.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Visuals
{
    /// <summary>
    /// WebGL-only: draws <see cref="RenderPrewarmConfig"/> materials as a tiny mesh in front of the camera (with the real
    /// fog / light / shadow keyword state) and emits one tiny instanced particle per instanced material, so the browser
    /// compiles those shader programs when nobody is looking instead of mid-combat. Browsers cache compiled programs, so
    /// later sessions pay almost nothing.
    /// <para>On the first Gameplay frames (under the loading screen) it draws <see cref="RenderPrewarmConfig.materials"/>,
    /// what the first seconds of a run need. Then it stays to draw <see cref="RenderPrewarmConfig.laterMaterials"/> (ability,
    /// element and secret content) one per frame in quiet moments, once the Web shader warmup has finished its own later
    /// part and under the same rule (<see cref="WebShaderWarmup.MayStallNow"/>), and destroys itself when done (21.17).</para>
    /// </summary>
    public sealed class FirstDrawPrewarmer : MonoBehaviour
    {
        private const float DISTANCE_PAST_NEAR_PLANE = 1f;
        private const float DRAW_SCALE = 0.01f;
        private const float PARTICLE_LIFETIME = 0.5f;
        /// <summary>Frames kept after the last emitted particle so that it renders before the object goes.</summary>
        private const int LINGER_FRAMES = 3;

        private RenderPrewarmConfig config;
        private WebShaderWarmup warmup;
        private Mesh mesh;
        private int framesLeft;
        private bool particlesEmitted;
        private int nextLater;
        private int nextLaterParticle;
        private int lingerFrames = LINGER_FRAMES;

        /// <summary>Later materials and particles drawn so far (for tests and the DEV log).</summary>
        public int LaterDrawn => nextLater + nextLaterParticle;

        /// <summary>Starts the prewarm when the platform skips the up-front shader warmup (WebGL).</summary>
        public static void RunIfNeeded()
        {
            if (GameplayShaderWarmup.IsWarmupEnabled) return;

            RenderPrewarmConfig cfg = Resources.Load<RenderPrewarmConfig>(RenderPrewarmConfig.RESOURCE_PATH);
            if (cfg == null) return;

            RootServices.TryResolve(out WebShaderWarmup shaderWarmup);
            Create(cfg, shaderWarmup);
        }

        /// <summary>Builds the prewarmer; <paramref name="shaderWarmup"/> null draws the later part without waiting (tests).</summary>
        public static FirstDrawPrewarmer Create(RenderPrewarmConfig cfg, WebShaderWarmup shaderWarmup)
        {
            var go = new GameObject(nameof(FirstDrawPrewarmer));
            var prewarmer = go.AddComponent<FirstDrawPrewarmer>();
            prewarmer.config = cfg;
            prewarmer.warmup = shaderWarmup;
            prewarmer.framesLeft = Mathf.Max(1, cfg.frames);
            prewarmer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            return prewarmer;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            bool canDraw = cam != null && mesh != null && config != null;
            if (framesLeft > 0)
            {
                if (canDraw)
                {
                    DrawFirstFrame(cam);
                }
                framesLeft--;
                return;
            }

            Material[] later = config != null ? config.laterMaterials : null;
            Material[] laterParticles = config != null ? config.laterInstancedParticleMaterials : null;
            int laterCount = later != null ? later.Length : 0;
            int laterParticleCount = laterParticles != null ? laterParticles.Length : 0;
            if (nextLater >= laterCount && nextLaterParticle >= laterParticleCount)
            {
                if (--lingerFrames <= 0) Destroy(gameObject);
                return;
            }
            if (!canDraw || !MayDrawLater()) return;

            // One per frame: the compile happens inside the camera's render, out of reach of a time budget.
            Vector3 pos = PrewarmPosition(cam);
            if (nextLater < laterCount)
            {
                Material m = later[nextLater++];
                if (m != null) DrawMaterial(cam, m, Matrix4x4.TRS(pos, cam.transform.rotation, Vector3.one * DRAW_SCALE));
            }
            else
            {
                Material m = laterParticles[nextLaterParticle++];
                if (m != null) EmitInstancedParticle(m, pos);
            }
        }

        /// <summary>After the Web shader warmup's own later part, in a quiet moment; at once without the warmup.</summary>
        private bool MayDrawLater() => warmup == null || (warmup.IsDone && warmup.MayStallNow);

        private void DrawFirstFrame(Camera cam)
        {
            Vector3 pos = PrewarmPosition(cam);
            Matrix4x4 matrix = Matrix4x4.TRS(pos, cam.transform.rotation, Vector3.one * DRAW_SCALE);
            Material[] mats = config.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null) DrawMaterial(cam, mats[i], matrix);
            }

            if (particlesEmitted) return;
            particlesEmitted = true;
            Material[] particles = config.instancedParticleMaterials;
            for (int i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null) EmitInstancedParticle(particles[i], pos);
            }
        }

        private static Vector3 PrewarmPosition(Camera cam)
        {
            Transform camTransform = cam.transform;
            return camTransform.position + camTransform.forward * (cam.nearClipPlane + DISTANCE_PAST_NEAR_PLANE);
        }

        private void DrawMaterial(Camera cam, Material material, Matrix4x4 matrix)
        {
            var rp = new RenderParams(material)
            {
                camera = cam,
                layer = FirstVisibleLayer(cam.cullingMask),
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true
            };
            Graphics.RenderMesh(rp, mesh, 0, matrix);
        }

        private void EmitInstancedParticle(Material material, Vector3 pos)
        {
            var psGo = new GameObject("PrewarmParticles");
            psGo.transform.SetParent(transform, false);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            var psRenderer = psGo.GetComponent<ParticleSystemRenderer>();
            psRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            psRenderer.mesh = mesh;
            psRenderer.sharedMaterial = material;
            psRenderer.enableGPUInstancing = true;
            psRenderer.shadowCastingMode = ShadowCastingMode.Off;

            var emitParams = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = Vector3.zero,
                startSize = DRAW_SCALE,
                startLifetime = PARTICLE_LIFETIME,
                applyShapeToPosition = false
            };
            ps.Emit(emitParams, 1);
        }

        private static int FirstVisibleLayer(int cullingMask)
        {
            for (int layer = 0; layer < 32; layer++)
            {
                if ((cullingMask & (1 << layer)) != 0) return layer;
            }
            return 0;
        }
    }
}
