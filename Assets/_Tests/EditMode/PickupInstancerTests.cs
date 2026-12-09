using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.LevelUp;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// XP crystals and coins are drawn instanced (PickupInstancer): one part per mesh submesh, the pooled pickups'
    /// renderers off, out-of-view pickups skipped, and each instance placed exactly where its renderer would draw it.
    /// </summary>
    public sealed class PickupInstancerTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<PickupInstancer> instancers = new List<PickupInstancer>();

        [TearDown]
        public void TearDown()
        {
            foreach (PickupInstancer instancer in instancers) instancer.Dispose();
            instancers.Clear();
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

        private GameObject Pickup(Quaternion rootRotation, Vector3 visualsOffset, bool twoMaterials)
        {
            var mesh = Track(new Mesh { name = "Gem" });
            mesh.vertices = new[] { new Vector3(-0.2f, 0f, 0f), new Vector3(0.2f, 0f, 0f), new Vector3(0f, 0.4f, 0f), new Vector3(0f, 0f, 0.2f) };
            mesh.subMeshCount = twoMaterials ? 2 : 1;
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            if (twoMaterials) mesh.SetTriangles(new[] { 0, 2, 3 }, 1);
            mesh.RecalculateBounds();

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var body = Track(new Material(shader) { enableInstancing = true });
            var glow = Track(new Material(shader) { enableInstancing = false });

            var root = Track(new GameObject("Pickup"));
            root.transform.rotation = rootRotation;
            var visuals = new GameObject("Visuals", typeof(MeshFilter), typeof(MeshRenderer));
            visuals.transform.SetParent(root.transform, false);
            visuals.transform.localPosition = visualsOffset;
            visuals.GetComponent<MeshFilter>().sharedMesh = mesh;
            visuals.GetComponent<MeshRenderer>().sharedMaterials = twoMaterials ? new[] { body, glow } : new[] { body };
            return root;
        }

        private PickupInstancer From(GameObject prefab)
        {
            PickupInstancer instancer = PickupInstancer.FromPrefab(prefab);
            if (instancer != null) instancers.Add(instancer);
            return instancer;
        }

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

        [Test]
        public void FromPrefab_OnePartPerSubmesh_NothingToDrawGivesNull()
        {
            Assert.AreEqual(2, From(Pickup(Quaternion.identity, Vector3.zero, twoMaterials: true)).PartCount);
            Assert.AreEqual(1, From(Pickup(Quaternion.identity, Vector3.zero, twoMaterials: false)).PartCount);
            Assert.IsNull(PickupInstancer.FromPrefab(Track(new GameObject("Empty"))));
            Assert.IsNull(PickupInstancer.FromPrefab(null));
        }

        [Test]
        public void TakeOver_SwitchesOffThePooledRenderers()
        {
            GameObject pooled = Pickup(Quaternion.identity, Vector3.zero, twoMaterials: false);
            PickupInstancer.TakeOver(pooled);
            Assert.IsFalse(pooled.GetComponentInChildren<MeshRenderer>(true).enabled);
        }

        [Test]
        public void Add_SkipsPickupsOutOfView_AndPlacesEachWhereItsRendererWould()
        {
            Quaternion rotation = Quaternion.Euler(0f, 30f, 0f);
            var offset = new Vector3(0f, 0.3f, 0.1f);
            GameObject prefab = Pickup(rotation, offset, twoMaterials: true);
            PickupInstancer instancer = From(prefab);

            instancer.Begin(TopDownFrustum());
            var position = new Vector3(1f, 0.25f, -2f);
            Assert.IsTrue(instancer.Add(position, 1f));
            Assert.IsFalse(instancer.Add(new Vector3(30f, 0.25f, 0f), 1f), "out of view");
            Assert.IsTrue(instancer.Add(new Vector3(-3f, 0.25f, 3f), 2f), "a merged, larger pickup");
            Assert.AreEqual(2, instancer.Count);

            // Where the pooled object's renderer would draw: root at the position, prefab rotation, merge size.
            Transform visuals = prefab.transform.GetChild(0);
            Matrix4x4 local = prefab.transform.worldToLocalMatrix * visuals.localToWorldMatrix;
            Matrix4x4 expected = Matrix4x4.TRS(position, rotation, Vector3.one) * local;
            AssertMatrix(expected, instancer.MatrixOf(0, 0));
            AssertMatrix(expected, instancer.MatrixOf(1, 0));
            Matrix4x4 merged = Matrix4x4.TRS(new Vector3(-3f, 0.25f, 3f), rotation, Vector3.one * 2f) * local;
            AssertMatrix(merged, instancer.MatrixOf(0, 1));

            instancer.Begin(TopDownFrustum());
            Assert.AreEqual(0, instancer.Count, "each frame starts empty");
        }

        [Test]
        public void Add_GrowsPastTheFirstBuffer()
        {
            PickupInstancer instancer = From(Pickup(Quaternion.identity, Vector3.zero, twoMaterials: false));
            instancer.Begin(null);
            for (int i = 0; i < 300; i++) Assert.IsTrue(instancer.Add(new Vector3(i * 0.01f, 0f, 0f), 1f));
            Assert.AreEqual(300, instancer.Count);
            Assert.AreEqual(2.99f, instancer.MatrixOf(0, 299).m03, 1e-4f);
        }

        private static void AssertMatrix(Matrix4x4 expected, Matrix4x4 actual)
        {
            for (int i = 0; i < 16; i++) Assert.AreEqual(expected[i], actual[i], 1e-4f, "element " + i);
        }
    }
}
