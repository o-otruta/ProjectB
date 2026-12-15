using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Visuals
{
    internal static class FrostHazardParticles
    {
        public static ParticleSystem Create(Transform parent, string name, Material material, int capacity, Mesh mesh = null)
        {
            if (material == null) return null;
            var root = new GameObject(name);
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            var particles = root.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = capacity;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var renderer = root.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            if (mesh != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = mesh;
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            root.SetActive(true);
            particles.Play();
            return particles;
        }

        public static void Emit(ParticleSystem particles, Vector3 from, Vector3 velocity, Color tint,
            float size, float seconds, uint seed)
        {
            if (particles == null) return;
            particles.Emit(new ParticleSystem.EmitParams
            {
                position = from,
                velocity = velocity,
                startColor = tint,
                startSize = size,
                startLifetime = seconds,
                randomSeed = seed
            }, 1);
        }
    }
}
