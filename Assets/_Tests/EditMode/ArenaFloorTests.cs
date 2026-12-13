using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// The floor of each map (22.5a4): the swamp brings its own peat material through ArenaConfig.FloorMaterial, the
    /// forest keeps the scene's cobblestone, and the peat cell map bakes on the GPU within the WebGL texture limit.
    /// </summary>
    public sealed class ArenaFloorTests
    {
        private const string PeatKeyword = "_GROUND_PEAT";
        private const string SceneFloorPath = "Assets/_Materials/FloorMat.mat";
        private const int MaxTexels = 2048;

        private static MapData LoadMap(string name) =>
            AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/" + name + ".asset");

        [Test]
        public void Swamp_HasItsPeatFloor_AndTheForestKeepsTheCobblestone()
        {
            MapData swamp = LoadMap("Map_PoisonSwamp");
            Assert.IsNotNull(swamp, "Map_PoisonSwamp");
            Assert.IsNotNull(swamp.arena, "swamp arena");
            Material peat = swamp.arena.FloorMaterial;
            Assert.IsNotNull(peat, "swamp floor material");
            Assert.AreEqual("ProjectB/ArenaGround", peat.shader.name);
            Assert.IsTrue(peat.IsKeywordEnabled(PeatKeyword), "swamp floor is peat");
            Assert.LessOrEqual(peat.GetFloat("_PeatStep") * 3f, peat.GetFloat("_GrooveDepth"),
                "the relief trace must reach the lowest terrace");
            Assert.AreEqual(0, swamp.arena.MaxSeamGrass, "peat has no stone grooves for seam grass");

            MapData forest = LoadMap("Map_NightForest");
            Assert.IsNotNull(forest, "Map_NightForest");
            Material forestFloor = forest.arena != null && forest.arena.FloorMaterial != null
                ? forest.arena.FloorMaterial
                : AssetDatabase.LoadAssetAtPath<Material>(SceneFloorPath);
            Assert.IsNotNull(forestFloor, "forest floor material");
            Assert.IsFalse(forestFloor.IsKeywordEnabled(PeatKeyword), "the forest keeps the cobblestone");
        }

        [Test]
        public void PeatCellMap_BakesWithinTheTextureLimit()
        {
            ArenaConfig arena = LoadMap("Map_PoisonSwamp").arena;
            float skirt = arena.HasBorderPrefabs() ? Mathf.Max(0f, arena.BorderSkirtWidth) : 0f;
            GroundCellMap map = GroundCellMap.Bake(arena.FloorMaterial, arena.ArenaSize + skirt * 2f);
            try
            {
                Assert.IsNotNull(map, "the peat cell map bakes");
                Assert.LessOrEqual(map.TexelsPerSide, MaxTexels);
            }
            finally
            {
                map?.Release();
            }
        }
    }
}
