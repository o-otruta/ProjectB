using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Visuals
{
    /// <summary>
    /// WebGL-only: on the first Gameplay frames draws every <see cref="RenderPrewarmConfig"/> material as a tiny mesh
    /// in front of the camera (with the real fog / light / shadow keyword state) and emits one tiny instanced particle,
    /// so the browser compiles those shader programs while the loading overlay is still up instead of mid-combat.
    /// Browsers cache compiled programs, so later sessions pay almost nothing. Self-destroys after a few frames.
    /// </summary>
    public sealed class FirstDrawPrewarmer : MonoBehaviour
    {
        private const float DISTANCE_PAST_NEAR_PLANE = 1f;
        private const float DRAW_SCALE = 0.01f;
        private const float PARTICLE_LIFETIME = 0.5f;

        private RenderPrewarmConfig config;
        private Mesh mesh;
        private int framesLeft;
        private bool particlesEmitted;

        /// <summary>Starts the prewarm when the platform skips the up-front shader warmup (WebGL).</summary>
        public static void RunIfNeeded()
        {
            if (GameplayShaderWarmup.IsWarmupEnabled) return;

            RenderPrewarmConfig cfg = Resources.Load<RenderPrewarmConfig>(RenderPrewarmConfig.RESOURCE_PATH);
            if (cfg == null) return;

            var go = new GameObject(nameof(FirstDrawPrewarmer));
            var prewarmer = go.AddComponent<FirstDrawPrewarmer>();
            prewarmer.config = cfg;
            prewarmer.framesLeft = Mathf.Max(1, cfg.frames);
            prewarmer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null && mesh != null)
            {
                Transform camTransform = cam.transform;
                Vector3 pos = camTransform.position + camTransform.forward * (cam.nearClipPlane + DISTANCE_PAST_NEAR_PLANE);
                DrawMaterials(cam, pos, camTransform.rotation);

                if (!particlesEmitted)
                {
                    particlesEmitted = true;
                    EmitInstancedParticles(pos);
                }
            }

            framesLeft--;
            if (framesLeft <= 0)
            {
                Destroy(gameObject);
            }
        }

        private void DrawMaterials(Camera cam, Vector3 pos, Quaternion rot)
        {
            Matrix4x4 matrix = Matrix4x4.TRS(pos, rot, Vector3.one * DRAW_SCALE);
            int layer = FirstVisibleLayer(cam.cullingMask);
            Material[] mats = config.materials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                var rp = new RenderParams(mats[i])
                {
                    camera = cam,
                    layer = layer,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true
                };
                Graphics.RenderMesh(rp, mesh, 0, matrix);
            }
        }

        private void EmitInstancedParticles(Vector3 pos)
        {
            Material[] mats = config.instancedParticleMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;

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
                psRenderer.sharedMaterial = mats[i];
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
