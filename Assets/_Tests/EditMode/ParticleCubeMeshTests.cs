using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Mesh particles are transformed vertex by vertex on the CPU in WebGL (no compute buffers, no particle
    /// instancing). Unlit untextured particle cubes use an 8-corner cube that must draw exactly the built-in cube.
    /// </summary>
    public class ParticleCubeMeshTests
    {
        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
                if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        [Test]
        public void LightCube_HasEightCornersAndTheBuiltinCubesBounds()
        {
            Mesh light = ParticleCubeMesh.LightCube;
            Mesh builtin = ParticleCubeMesh.BuiltinCube;

            Assert.AreEqual(8, light.vertexCount);
            Assert.AreEqual(24, builtin.vertexCount, "the built-in cube this replaces");
            Assert.AreEqual(builtin.triangles.Length, light.triangles.Length, "same 12 triangles");
            Assert.AreEqual(builtin.bounds.center, light.bounds.center);
            Assert.AreEqual(builtin.bounds.size, light.bounds.size);
            Assert.IsTrue(light.isReadable, "the particle system reads the vertices on the CPU");
        }

        [Test]
        public void LightCube_FacesOutwardsOnTheSameSixPlanesAsTheBuiltinCube()
        {
            Assert.That(FacePlanes(ParticleCubeMesh.LightCube), Is.EquivalentTo(FacePlanes(ParticleCubeMesh.BuiltinCube)));

            Mesh light = ParticleCubeMesh.LightCube;
            Vector3[] v = light.vertices;
            int[] t = light.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 normal = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                Vector3 centre = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                Assert.Greater(Vector3.Dot(normal, centre), 0f, $"triangle {i / 3} faces inwards and would be culled");
            }
        }

        [Test]
        public void UnlitUntexturedParticleMaterials_TakeTheLightCube()
        {
            Assert.AreSame(ParticleCubeMesh.LightCube, ParticleCubeMesh.For(Make("Universal Render Pipeline/Particles/Unlit")));
            Assert.AreSame(ParticleCubeMesh.LightCube, ParticleCubeMesh.For(Make("ProjectB/ElementGlowParticle")));
        }

        [Test]
        public void LitTexturedOrMissingMaterials_KeepTheBuiltinCube()
        {
            Material textured = Make("Universal Render Pipeline/Particles/Unlit");
            var texture = new Texture2D(2, 2);
            created.Add(texture);
            textured.SetTexture("_BaseMap", texture);

            Assert.AreSame(ParticleCubeMesh.BuiltinCube, ParticleCubeMesh.For(textured), "UVs matter with a texture");
            Assert.AreSame(ParticleCubeMesh.BuiltinCube, ParticleCubeMesh.For(Make("Universal Render Pipeline/Lit")), "lighting needs flat normals");
            Assert.AreSame(ParticleCubeMesh.BuiltinCube, ParticleCubeMesh.For(Make("ProjectB/VoxelLit")), "lighting needs flat normals");
            Assert.AreSame(ParticleCubeMesh.BuiltinCube, ParticleCubeMesh.For(null));
        }

        [Test]
        public void ShippedCubeParticleMaterials_TakeTheLightCube()
        {
            var elements = Resources.Load<ElementConfig>("ElementConfig");
            var surfaces = Resources.Load<SurfaceVisualConfig>("SurfaceVisualConfig");
            var hitFeel = Resources.Load<HitFeelConfig>("HitFeelConfig");
            var groundFx = Resources.Load<GroundFxConfig>("GroundFxConfig");

            var materials = new Dictionary<string, Material>
            {
                { "status particles", elements.particleMaterial },
                { "puddle embers", surfaces.glowCubeMaterial },
                { "puddle drops", surfaces.dropMaterial },
                { "death debris", hitFeel.debrisMaterial },
                { "ground bubbles", groundFx.bubbleMaterial },
            };
            foreach (var pair in materials)
                Assert.IsTrue(ParticleCubeMesh.DrawsFlatSilhouette(pair.Value),
                    $"{pair.Key}: {pair.Value?.name} ({pair.Value?.shader?.name}) no longer takes the 8-corner cube");
        }

        private Material Make(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            Assert.IsNotNull(shader, shaderName);
            var material = new Material(shader);
            created.Add(material);
            return material;
        }

        /// <summary>Outward unit normal of every triangle's plane, two per face.</summary>
        private static List<Vector3Int> FacePlanes(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            var planes = new List<Vector3Int>();
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).normalized;
                planes.Add(Vector3Int.RoundToInt(n));
            }
            return planes;
        }
    }
}
