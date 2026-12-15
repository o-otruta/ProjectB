using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.EditorScripts;
using ProjectB.Enemies;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Backlog 59: a regular enemy draws its body and glow in one call. The import widens submesh 0 over the glow
    /// faces, the glow material's emission map is the palette with only glow colours kept, and the enemy gets the body
    /// material with that emission. These tests catch a new enemy model or palette that was not run through
    /// ProjectB → Art → Bake Enemy Glow Masks (it would silently keep two draws, or light the wrong faces).
    /// </summary>
    public class EnemyGlowMergeTests
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
        }

        private static IEnumerable<GameObject> MergedEnemyPrefabs()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs/Enemies" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab != null && GlowMaskBaker.IsMergedEnemy(prefab)) yield return prefab;
            }
        }

        [Test]
        public void EveryRegularEnemy_HasMergeableGlowPairs()
        {
            int pairs = 0;
            foreach (GameObject prefab in MergedEnemyPrefabs())
            {
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!GlowMaskBaker.TryGetPair(renderer, out Material body, out Material glow)) continue;
                    pairs++;
                    Assert.IsTrue(GlowSubmeshMerge.CanMerge(body, glow),
                        $"{prefab.name}/{renderer.name}: {glow.name} has no glow mask - run ProjectB/Art/Bake Enemy Glow Masks");
                }
            }
            Assert.Greater(pairs, 10, "the enemy prefabs were found");
        }

        [Test]
        public void EveryModelARegularEnemyShows_IsImportedWithTheWholeModelInSubmeshZero()
        {
            var meshes = 0;
            foreach (GameObject prefab in MergedEnemyPrefabs())
            {
                foreach (Mesh mesh in GlowMaskBaker.ReferencedGlowMeshes(prefab))
                {
                    meshes++;
                    Assert.IsTrue(GlowSubmeshMerge.BaseCoversGlow(mesh),
                        $"{prefab.name}: {AssetDatabase.GetAssetPath(mesh)} keeps two separate submeshes - run ProjectB/Art/Bake Enemy Glow Masks");
                }
            }
            Assert.Greater(meshes, 50, "flipbook frames and poses are included");
        }

        [Test]
        public void OnlyBodyAndGlowPairs_DrawAModelWithTheWholeModelInSubmeshZero()
        {
            // Any other renderer of such a model would cover its glow faces with the material of submesh 0.
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    if (filter == null || !GlowSubmeshMerge.BaseCoversGlow(filter.sharedMesh)) continue;
                    Material[] materials = renderer.sharedMaterials;
                    Assert.IsTrue(materials.Length == 2 && GlowSubmeshMerge.CanMerge(materials[0], materials[1]),
                        $"{path}/{renderer.name} draws a one-draw model without its body + glow pair");
                }
            }
        }

        [Test]
        public void GlowMasks_KeepExactlyTheGlowColoursOfThePalette()
        {
            Dictionary<Material, GlowMaskBaker.GlowUse> uses = GlowMaskBaker.Analyze();
            Assert.Greater(uses.Count, 5);
            foreach (GlowMaskBaker.GlowUse use in uses.Values)
            {
                Assert.IsFalse(use.HasConflict, $"{use.Glow.name}: a palette colour is used by glow and body faces");
                Texture mask = use.Glow.GetTexture(EmissionMapId);
                Assert.AreEqual(GlowMaskBaker.MaskPath(use.Palette), AssetDatabase.GetAssetPath(mask), use.Glow.name);

                Color32[] palette = GlowMaskBaker.ReadPixels(use.Palette, out int pw, out int ph);
                Color32[] actual = GlowMaskBaker.ReadPixels(mask, out int mw, out int mh);
                Assert.AreEqual(pw, mw, use.Glow.name);
                Assert.AreEqual(ph, mh, use.Glow.name);
                Color32[] expected = GlowMaskBaker.ExpectedMask(use, palette);
                for (int i = 0; i < expected.Length; i++)
                {
                    Assert.AreEqual(expected[i], actual[i], $"{use.Glow.name}: mask texel {i} is stale - rebake");
                }

                var paletteImporter = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(use.Palette));
                var maskImporter = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mask));
                Assert.AreEqual(paletteImporter.sRGBTexture, maskImporter.sRGBTexture, use.Glow.name);
                Assert.AreEqual(paletteImporter.filterMode, maskImporter.filterMode, use.Glow.name);
                Assert.AreEqual(paletteImporter.wrapMode, maskImporter.wrapMode, use.Glow.name);
                Assert.AreEqual(paletteImporter.mipmapEnabled, maskImporter.mipmapEnabled, use.Glow.name);
            }
        }

        [Test]
        public void MergedMaterial_IsTheBodyWithTheGlowEmission()
        {
            foreach (GameObject prefab in MergedEnemyPrefabs())
            {
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!GlowMaskBaker.TryGetPair(renderer, out Material body, out Material glow)) continue;
                    Material merged = GlowSubmeshMerge.GetMerged(body, glow);
                    Assert.IsNotNull(merged, glow.name);
                    Assert.AreSame(merged, GlowSubmeshMerge.GetMerged(body, glow), "one shared material per pair");
                    Assert.IsTrue(merged.IsKeywordEnabled(GlowSubmeshMerge.EmissionKeyword));
                    Assert.AreSame(glow.GetTexture(EmissionMapId), merged.GetTexture(EmissionMapId));
                    Assert.AreEqual(glow.GetColor(EmissionColorId), merged.GetColor(EmissionColorId));
                    Assert.AreSame(body.GetTexture(BaseMapId), merged.GetTexture(BaseMapId));

                    // The glow faces get the body material's lighting: the pair must not differ in anything else. The
                    // slime glow is 0.02 glossier, which under its 1.6 emission does not show.
                    foreach (string name in body.GetPropertyNames(MaterialPropertyType.Float))
                    {
                        float tolerance = name == "_Smoothness" ? 0.025f : 1e-4f;
                        Assert.AreEqual(body.GetFloat(name), glow.GetFloat(name), tolerance, $"{body.name} / {glow.name}: {name}");
                    }
                    foreach (string name in body.GetPropertyNames(MaterialPropertyType.Vector))
                    {
                        if (name == "_EmissionColor" || name.EndsWith("_TexelSize") || name.EndsWith("_ST")) continue;
                        Assert.AreEqual(body.GetVector(name), glow.GetVector(name), $"{body.name} / {glow.name}: {name}");
                    }
                }
            }
        }

        [Test]
        public void PooledEnemy_DrawsInOneCall_AndKeepsItsLookCopy()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/OrcCharger.prefab");
            Assert.IsNotNull(prefab);
            var go = Track(Object.Instantiate(prefab));
            var enemy = go.GetComponent<EnemyBase>();
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 100;
            data.contactDamage = 5;
            enemy.Initialize(data, null, null, new GameEventBus(), 1f);
            var look = go.GetComponent<EnemyLookMaterials>();
            for (int i = 0; i < look.CopyCount; i++) Track(look.GetCopy(i));

            MeshRenderer renderer = go.transform.Find("Visuals").GetComponentInChildren<MeshRenderer>(true);
            Assert.AreEqual(1, renderer.sharedMaterials.Length, "body + glow merged");
            Material copy = renderer.sharedMaterial;
            Assert.IsTrue(copy.IsKeywordEnabled(GlowSubmeshMerge.EmissionKeyword));
            Assert.AreEqual(1, look.CopyCount, "one look copy instead of two");
            Assert.IsTrue(copy.name.EndsWith("(Enemy)"), "the look copy, not the shared merged material");
        }

        private T Track<T>(T obj) where T : Object
        {
            spawned.Add(obj);
            return obj;
        }
    }
}
