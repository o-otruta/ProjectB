using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.7.3: inverted-hull outline for the hero, elites and bosses only.</summary>
    public sealed class VoxelOutlineTests
    {
        private readonly List<Object> objects = new();
        private GameEventBus bus;
        private Transform hero;

        [SetUp]
        public void SetUp()
        {
            bus = new GameEventBus();
            hero = Track(new GameObject("Hero")).transform;
        }

        [TearDown]
        public void TearDown()
        {
            bus?.Dispose();
            for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [TestCase("Assets/Settings/PC_Renderer.asset")]
        [TestCase("Assets/Settings/Mobile_Renderer.asset")]
        public void RendererHasActiveOutlineFeature(string path)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            VoxelOutlineFeature feature = null;
            foreach (ScriptableRendererFeature f in data.rendererFeatures)
                if (f is VoxelOutlineFeature outline) feature = outline;
            Assert.That(feature, Is.Not.Null, $"{path}: VoxelOutlineFeature missing");
            Assert.That(feature.isActive, Is.True);
            var shader = (Shader)new SerializedObject(feature).FindProperty("outlineShader").objectReferenceValue;
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.GetShaderMessages(shader), Is.Empty, "VoxelOutline compiles without errors");
        }

        [Test]
        public void ApplySetsOneOutlineBitAndKeepsOtherLayers()
        {
            var renderer = Track(new GameObject("Part")).AddComponent<MeshRenderer>();
            renderer.renderingLayerMask = 1u | (1u << 3);
            var renderers = new Renderer[] { renderer, null };

            OutlineLayers.Apply(renderers, OutlineKind.Elite);
            Assert.That(renderer.renderingLayerMask, Is.EqualTo(1u | (1u << 3) | OutlineLayers.EliteBit));
            OutlineLayers.Apply(renderers, OutlineKind.Boss);
            Assert.That(renderer.renderingLayerMask, Is.EqualTo(1u | (1u << 3) | OutlineLayers.BossBit));
            OutlineLayers.Apply(renderers, OutlineKind.None);
            Assert.That(renderer.renderingLayerMask, Is.EqualTo(1u | (1u << 3)));
        }

        [Test]
        public void OnlyElitesAndBossesGetOutlinedAndPoolReuseClearsIt()
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_ScriptableObjects/Enemies/SkeletonData.asset");
            var enemy = Track(Object.Instantiate(data.modelPrefab)).GetComponent<EnemyBase>();
            enemy.Initialize(data, hero, null, bus);
            Assert.That(OutlineBits(enemy), Is.Zero, "regular enemies stay out of the outline pass");

            enemy.MakeElite(EliteArchetype.Berserker, 1f, 1f);
            Assert.That(OutlineBits(enemy), Is.EqualTo(OutlineLayers.EliteBit));

            enemy.Initialize(data, hero, null, bus);
            Assert.That(OutlineBits(enemy), Is.Zero, "a pooled elite comes back without an outline");

            enemy.MakeMiniBoss(1f, 1f, 1f, "Brute");
            Assert.That(OutlineBits(enemy), Is.EqualTo(OutlineLayers.BossBit));

            var bossData = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/GolemBossData.asset");
            var boss = Track(Object.Instantiate(bossData.modelPrefab)).GetComponent<BossBase>();
            boss.InitializeBoss(bossData, hero, null, bus, null, null, null);
            Assert.That(OutlineBits(boss), Is.EqualTo(OutlineLayers.BossBit), "every boss part is outlined");
        }

        [Test]
        public void VoxelMeshesCarrySmoothNormalsForTheHull()
        {
            Mesh mesh = null;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath("Assets/_VoxelModels/Slime/Slime_Idle.obj"))
                if (asset is Mesh m) mesh = m;
            Assert.That(mesh, Is.Not.Null);
            var smooth = new List<Vector3>();
            mesh.GetUVs(3, smooth);
            Assert.That(smooth.Count, Is.EqualTo(mesh.vertexCount));
            int diagonal = 0;
            foreach (Vector3 n in smooth)
            {
                Assert.That(n.magnitude, Is.EqualTo(1f).Within(0.01f));
                if (Mathf.Abs(n.x) > 0.1f && Mathf.Abs(n.y) > 0.1f) diagonal++;
            }
            Assert.That(diagonal, Is.GreaterThan(0), "edge vertices average their faces, so the hull does not split");
        }

        private static uint OutlineBits(EnemyBase enemy)
        {
            Transform visuals = enemy.transform.Find("Visuals");
            Assert.That(visuals, Is.Not.Null);
            MeshRenderer[] parts = visuals.GetComponentsInChildren<MeshRenderer>(true);
            uint bits = 0u;
            foreach (MeshRenderer r in parts) bits |= r.renderingLayerMask & (OutlineLayers.EliteBit | OutlineLayers.BossBit);
            foreach (MeshRenderer r in parts)
                Assert.That(r.renderingLayerMask & (OutlineLayers.EliteBit | OutlineLayers.BossBit), Is.EqualTo(bits), $"{r.name}: every model part shares the outline bit");
            return bits;
        }

        private T Track<T>(T obj) where T : Object
        {
            objects.Add(obj);
            return obj;
        }
    }
}
