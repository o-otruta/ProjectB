using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// The floor of each map (22.5a4): the swamp brings its own material through ArenaConfig.FloorMaterial - the
    /// forest's cobblestone with soil lawns - the forest keeps the scene's floor, and the swamp's cell map bakes on the
    /// GPU within the WebGL texture limit.
    /// </summary>
    public sealed class ArenaFloorTests
    {
        private const string SoilKeyword = "_GROUND_SOIL";
        private const string SceneFloorPath = "Assets/_Materials/FloorMat.mat";
        private const int MaxTexels = 2048;

        private static MapData LoadMap(string name) =>
            AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/" + name + ".asset");

        [Test]
        public void Swamp_HasSoilLawns_AndTheForestKeepsTheMossyStones()
        {
            MapData swamp = LoadMap("Map_PoisonSwamp");
            Assert.IsNotNull(swamp, "Map_PoisonSwamp");
            Assert.IsNotNull(swamp.arena, "swamp arena");
            Material soil = swamp.arena.FloorMaterial;
            Assert.IsNotNull(soil, "swamp floor material");
            Assert.AreEqual("ProjectB/ArenaGround", soil.shader.name);
            Assert.IsTrue(soil.IsKeywordEnabled(SoilKeyword), "swamp lawns are soil");
            Assert.AreEqual(1f, soil.GetFloat("_GroundSoil"), "the toggle matches the keyword");
            float soilDepth = soil.GetFloat("_SoilDepth");
            Assert.Less(soilDepth, soil.GetFloat("_GrooveDepth"), "the relief trace must reach the soil");
            // ArenaGround's lowest stone top (a path stone) is 0.028 + 0.026 m below the floor plane: the soil goes
            // deeper, so every stone at a lawn edge stands out of the ground (the author's mockup, 14.12.2026).
            Assert.Greater(soilDepth, 0.054f, "stones must stand out of the soil");

            MapData forest = LoadMap("Map_NightForest");
            Assert.IsNotNull(forest, "Map_NightForest");
            Material forestFloor = forest.arena != null && forest.arena.FloorMaterial != null
                ? forest.arena.FloorMaterial
                : AssetDatabase.LoadAssetAtPath<Material>(SceneFloorPath);
            Assert.IsNotNull(forestFloor, "forest floor material");
            Assert.IsFalse(forestFloor.IsKeywordEnabled(SoilKeyword), "the forest keeps its overgrown stones");
        }

        [Test]
        public void SwampCellMap_BakesWithinTheTextureLimit()
        {
            ArenaConfig arena = LoadMap("Map_PoisonSwamp").arena;
            float skirt = arena.HasBorderPrefabs() ? Mathf.Max(0f, arena.BorderSkirtWidth) : 0f;
            GroundCellMap map = GroundCellMap.Bake(arena.FloorMaterial, arena.ArenaSize + skirt * 2f);
            try
            {
                Assert.IsNotNull(map, "the swamp cell map bakes");
                Assert.LessOrEqual(map.TexelsPerSide, MaxTexels);
            }
            finally
            {
                map?.Release();
            }
        }
    }
}
