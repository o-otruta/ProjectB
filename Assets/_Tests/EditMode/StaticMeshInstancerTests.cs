using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Arena;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Obstacles, lanterns and braziers are drawn instanced (StaticMeshInstancer): their renderers go off, the visible
    /// ones are gathered per mesh, submesh and material, a caster just off screen still counts when its shadow falls
    /// into view, and clearing gives the renderers back.
    /// </summary>
    public sealed class StaticMeshInstancerTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        private GameObject Cube(Vector3 position, Material material)
        {
            GameObject go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.transform.position = position;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        private Material InstancedMaterial()
        {
            var material = Track(new Material(Shader.Find("Universal Render Pipeline/Lit")));
            material.enableInstancing = true;
            return material;
        }

        /// <summary>Straight down on the 10 × 10 m square around the origin.</summary>
        private Plane[] TopDownFrustum()
        {
            var camera = Track(new GameObject("Camera", typeof(Camera))).GetComponent<Camera>();
            camera.transform.SetPositionAndRotation(new Vector3(0f, 10f, 0f), Quaternion.Euler(90f, 0f, 0f));
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.aspect = 1f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 50f;
            return GeometryUtility.CalculateFrustumPlanes(camera);
        }

        private StaticMeshInstancer Instancer()
        {
            return Track(new GameObject("Statics")).AddComponent<StaticMeshInstancer>();
        }

        [Test]
        public void Build_TakesOverRenderers_GroupsByMeshSubmeshAndMaterial_ClearGivesThemBack()
        {
            Material stone = InstancedMaterial();
            Material moss = InstancedMaterial();
            GameObject a = Cube(Vector3.zero, stone);
            GameObject b = Cube(new Vector3(2f, 0f, 0f), stone);
            GameObject c = Cube(new Vector3(-2f, 0f, 0f), moss);

            // A lantern-like part: one mesh, two submeshes, two materials.
            var twoPart = Track(new Mesh { name = "TwoPart" });
            twoPart.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.forward };
            twoPart.subMeshCount = 2;
            twoPart.SetTriangles(new[] { 0, 1, 2 }, 0);
            twoPart.SetTriangles(new[] { 0, 2, 3 }, 1);
            GameObject lantern = Track(new GameObject("Lantern"));
            var visuals = new GameObject("Visuals", typeof(MeshFilter), typeof(MeshRenderer));
            visuals.transform.SetParent(lantern.transform, false);
            visuals.GetComponent<MeshFilter>().sharedMesh = twoPart;
            visuals.GetComponent<MeshRenderer>().sharedMaterials = new[] { stone, moss };

            StaticMeshInstancer instancer = Instancer();
            instancer.BuildNow(new[] { a, b, c, lantern });

            Assert.AreEqual(4, instancer.RendererCount);
            Assert.AreEqual(5, instancer.InstanceCount, "the two-submesh renderer gives two parts");
            Assert.AreEqual(4, instancer.SlotCount, "cube+stone, cube+moss, lantern part 0 and part 1");
            Assert.IsFalse(a.GetComponent<MeshRenderer>().enabled);
            Assert.IsFalse(visuals.GetComponent<MeshRenderer>().enabled);
            Assert.IsNotNull(a.GetComponent<BoxCollider>(), "colliders stay");

            instancer.Clear();
            Assert.AreEqual(0, instancer.InstanceCount);
            Assert.IsTrue(a.GetComponent<MeshRenderer>().enabled);
            Assert.IsTrue(visuals.GetComponent<MeshRenderer>().enabled);
        }

        [Test]
        public void Build_LeavesAloneRenderersItCannotCopy()
        {
            Material stone = InstancedMaterial();
            GameObject plain = Cube(Vector3.zero, stone);
            GameObject tinted = Cube(Vector3.one, stone);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", Color.red);
            tinted.GetComponent<MeshRenderer>().SetPropertyBlock(block);
            GameObject mirrored = Cube(Vector3.left, stone);
            mirrored.transform.localScale = new Vector3(-1f, 1f, 1f);
            GameObject hidden = Cube(Vector3.right, stone);
            hidden.GetComponent<MeshRenderer>().enabled = false;

            StaticMeshInstancer instancer = Instancer();
            instancer.BuildNow(new[] { plain, tinted, mirrored, hidden });

            Assert.AreEqual(1, instancer.RendererCount);
            Assert.IsTrue(tinted.GetComponent<MeshRenderer>().enabled, "a property block holds per-object data");
            Assert.IsTrue(mirrored.GetComponent<MeshRenderer>().enabled, "mirrored winding cannot share a draw");
            Assert.IsFalse(hidden.GetComponent<MeshRenderer>().enabled, "a hidden renderer stays hidden");
            instancer.Clear();
            Assert.IsFalse(hidden.GetComponent<MeshRenderer>().enabled, "and is not switched on by Clear");
        }

        [Test]
        public void Build_MaterialWithoutInstancing_DrawsThroughAnInstancedCopy_FreedOnClear()
        {
            var plain = Track(new Material(Shader.Find("Universal Render Pipeline/Lit")) { enableInstancing = false });
            GameObject cube = Cube(Vector3.zero, plain);
            StaticMeshInstancer instancer = Instancer();
            instancer.BuildNow(new[] { cube });

            Assert.IsFalse(plain.enableInstancing, "the shared asset is not changed");
            Assert.AreEqual(1, instancer.SlotCount);
            instancer.Clear();
            Assert.AreSame(plain, cube.GetComponent<MeshRenderer>().sharedMaterial);
        }

        [Test]
        public void Collect_GathersWhatIsInView_AndCastersWhoseShadowFallsIntoView()
        {
            Material stone = InstancedMaterial();
            GameObject inView = Cube(new Vector3(0f, 0.5f, 0f), stone);
            GameObject farAway = Cube(new Vector3(40f, 0.5f, 0f), stone);
            // Just past the right edge (x 5.5 … 6.5); a sun from the east throws its shadow 1 m per metre to the west.
            GameObject offRight = Cube(new Vector3(6f, 0.5f, 0f), stone);
            GameObject receiverOnly = Cube(new Vector3(6f, 0.5f, 2f), stone);
            receiverOnly.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            StaticMeshInstancer instancer = Instancer();
            instancer.BuildNow(new[] { inView, farAway, offRight, receiverOnly });
            Plane[] frustum = TopDownFrustum();

            Assert.AreEqual(1, instancer.Collect(frustum, Vector3.zero), "no shadows: only the cube in view");
            Assert.AreEqual(2, instancer.Collect(frustum, new Vector3(-1f, 0f, 0f)),
                "the caster off the right edge shades the ground in view; one that casts no shadow does not count");
            Assert.AreEqual(1, instancer.Collect(frustum, new Vector3(1f, 0f, 0f)), "a shadow thrown away from the view");

            int gathered = 0;
            for (int s = 0; s < instancer.SlotCount; s++) gathered += instancer.GatheredIn(s);
            Assert.AreEqual(1, gathered);
        }

        [Test]
        public void ShadowStretch_FollowsTheSun_IsZeroWithoutShadows_AndCapsALowSun()
        {
            var sun = Track(new GameObject("Sun", typeof(Light))).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.LookRotation(new Vector3(-0.65f, -0.62f, 0.45f));
            Vector3 dusk = StaticMeshInstancer.ShadowStretch(sun);
            Vector3 d = sun.transform.forward;
            Assert.AreEqual(d.x / -d.y, dusk.x, 1e-4f);
            Assert.AreEqual(0f, dusk.y);
            Assert.AreEqual(d.z / -d.y, dusk.z, 1e-4f);

            sun.transform.rotation = Quaternion.LookRotation(new Vector3(1f, -0.02f, 0f));
            Assert.That(StaticMeshInstancer.ShadowStretch(sun).magnitude, Is.InRange(2.99f, 3f),
                "a sun near the horizon is capped at 3 m per metre of height");

            sun.shadows = LightShadows.None;
            Assert.AreEqual(Vector3.zero, StaticMeshInstancer.ShadowStretch(sun));
            Assert.AreEqual(Vector3.zero, StaticMeshInstancer.ShadowStretch(null));
        }
    }
}
