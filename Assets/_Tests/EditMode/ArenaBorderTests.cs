using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    public class ArenaBorderTests
    {
        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null)
                {
                    Object.DestroyImmediate(spawned[i]);
                }
            }
            spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) spawned.Add(obj);
            return obj;
        }

        [Test]
        public void ArenaBorderAssets_BlenderSourceModelsMaterialAndPrefabs_AreWired()
        {
            Assert.IsTrue(File.Exists("ArtSources/Blender/ArenaBorderProps.blend"),
                "Missing ArtSources/Blender/ArenaBorderProps.blend");

            string texPath = "Assets/_VoxelModels/ArenaBorder/arena_border_palette.png";
            var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
            Assert.IsNotNull(ti, $"Missing texture importer for {texPath}");
            Assert.AreEqual(FilterMode.Point, ti.filterMode);
            Assert.IsFalse(ti.mipmapEnabled);

            Texture2D paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            Assert.IsNotNull(paletteTex);

            Material borderMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/Voxels/ArenaBorder_Mat.mat");
            Assert.IsNotNull(borderMat);
            Assert.AreEqual(Shader.Find("ProjectB/VoxelLit"), borderMat.shader);
            Assert.IsTrue(borderMat.enableInstancing);
            Assert.AreSame(paletteTex, borderMat.GetTexture("_BaseMap"));

            string[] modelNames =
            {
                "BorderMountainPeak",
                "BorderMountainRidge",
                "BorderCliffRock",
                "BorderRockCluster",
                "BorderPineTall",
                "BorderOakAncient"
            };

            int obstaclesLayer = LayerMask.NameToLayer("Obstacles");
            foreach (string modelName in modelNames)
            {
                string objPath = $"Assets/_VoxelModels/ArenaBorder/{modelName}.obj";
                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(objPath);
                Assert.IsNotNull(mesh, $"Missing mesh at {objPath}");
                Assert.AreEqual(1, mesh.subMeshCount, $"{modelName} must have 1 submesh for GPU instancing");

                string prefabPath = $"Assets/_Prefabs/Border/{modelName}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Assert.IsNotNull(prefab, $"Missing prefab at {prefabPath}");
                Assert.AreEqual(obstaclesLayer, prefab.layer);

                Transform visuals = prefab.transform.Find("Visuals");
                Assert.IsNotNull(visuals, $"{prefabPath} missing Visuals child");
                MeshFilter mf = visuals.GetComponent<MeshFilter>();
                MeshRenderer mr = visuals.GetComponent<MeshRenderer>();
                Assert.IsNotNull(mf);
                Assert.IsNotNull(mr);
                Assert.AreSame(mesh, mf.sharedMesh);
                Assert.AreEqual(1, mr.sharedMaterials.Length);
                Assert.AreSame(borderMat, mr.sharedMaterials[0]);
            }

            ArenaConfig config = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.IsNotNull(config);
            Assert.AreEqual(7, config.ObstaclePrefabs.Length, "Existing 7 ObstaclePrefabs must remain unchanged");
            Assert.AreEqual(3, config.PropDecorationPrefabs.Length, "Existing 3 PropDecorationPrefabs must remain unchanged");
            Assert.IsTrue(config.HasBorderPrefabs());
            Assert.AreEqual(2, config.BorderRockPrefabs.Length);
            Assert.AreEqual(2, config.BorderTreePrefabs.Length);
            Assert.AreEqual(2, config.BorderMountainPrefabs.Length);
        }

        [Test]
        public void ArenaGenerator_GeneratesBorderSceneryOutsidePlayableArena_AndExtendsFloorSkirt()
        {
            ArenaConfig realConfig = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.IsNotNull(realConfig);

            ArenaConfig cfg = Track(Object.Instantiate(realConfig));
            cfg.ArenaSize = 160f;
            cfg.MinObstacles = 4;
            cfg.MaxObstacles = 4;
            cfg.MinDecorations = 0;
            cfg.MaxDecorations = 0;
            cfg.MinPropDecorations = 0;
            cfg.MaxPropDecorations = 0;
            cfg.MinExplosiveBarrels = 0;
            cfg.MaxExplosiveBarrels = 0;
            cfg.ChallengeShrinePrefab = null;

            GameObject genGo = Track(new GameObject("TestBorderArenaGen"));
            ArenaGenerator gen = genGo.AddComponent<ArenaGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("_config").objectReferenceValue = cfg;
            so.FindProperty("_generateOnStart").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            gen.GenerateArena(overrideSeed: 7777);

            Assert.IsNotNull(gen.BorderRenderer);
            Assert.Greater(gen.BorderRenderer.TotalInstanceCount, 0);
            Assert.Greater(gen.BorderRenderer.RockInstanceCount, 0);
            Assert.Greater(gen.BorderRenderer.TreeInstanceCount, 0);
            Assert.Greater(gen.BorderRenderer.MountainInstanceCount, 0);
            Assert.Greater(gen.BorderRenderer.ChunkCount, 0);

            Transform floor = genGo.transform.Find("Arena_Floor");
            Assert.IsNotNull(floor);
            float expectedScale = (cfg.ArenaSize + 2f * cfg.BorderSkirtWidth) / 10f;
            Assert.AreEqual(expectedScale, floor.localScale.x, 0.001f);
            Assert.AreEqual(expectedScale, floor.localScale.z, 0.001f);

            int firstTotal = gen.BorderRenderer.TotalInstanceCount;
            int firstRocks = gen.BorderRenderer.RockInstanceCount;
            int firstTrees = gen.BorderRenderer.TreeInstanceCount;
            int firstMountains = gen.BorderRenderer.MountainInstanceCount;

            // Determinism check with same seed
            gen.GenerateArena(overrideSeed: 7777);
            Assert.AreEqual(firstTotal, gen.BorderRenderer.TotalInstanceCount);
            Assert.AreEqual(firstRocks, gen.BorderRenderer.RockInstanceCount);
            Assert.AreEqual(firstTrees, gen.BorderRenderer.TreeInstanceCount);
            Assert.AreEqual(firstMountains, gen.BorderRenderer.MountainInstanceCount);

            gen.ClearArena();
            Assert.AreEqual(0, gen.BorderRenderer.TotalInstanceCount);
            Assert.AreEqual(0, gen.BorderRenderer.ChunkCount);
        }

        [Test]
        public void ArenaGenerator_WithoutBorderPrefabs_LeavesFloorSizeUnchangedAndSpawnsNoBorder()
        {
            ArenaConfig cfg = Track(ScriptableObject.CreateInstance<ArenaConfig>());
            cfg.ArenaSize = 120f;
            cfg.BorderSkirtWidth = 48f;
            cfg.MinObstacles = 0;
            cfg.MaxObstacles = 0;
            cfg.MinDecorations = 0;
            cfg.MaxDecorations = 0;
            cfg.MinPropDecorations = 0;
            cfg.MaxPropDecorations = 0;
            cfg.MinExplosiveBarrels = 0;
            cfg.MaxExplosiveBarrels = 0;

            GameObject genGo = Track(new GameObject("TestNoBorderArenaGen"));
            ArenaGenerator gen = genGo.AddComponent<ArenaGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("_config").objectReferenceValue = cfg;
            so.FindProperty("_generateOnStart").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            gen.GenerateArena(overrideSeed: 123);

            Assert.IsTrue(gen.BorderRenderer == null || gen.BorderRenderer.TotalInstanceCount == 0);

            Transform floor = genGo.transform.Find("Arena_Floor");
            Assert.IsNotNull(floor);
            float expectedScale = cfg.ArenaSize / 10f;
            Assert.AreEqual(expectedScale, floor.localScale.x, 0.001f);
            Assert.AreEqual(expectedScale, floor.localScale.z, 0.001f);

            gen.ClearArena();
        }
    }
}
