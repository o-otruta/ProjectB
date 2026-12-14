using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// The floor of each map (22.5a4, 22.3g1): the swamp brings its own material through ArenaConfig.FloorMaterial - the
    /// forest's cobblestone with soil lawns - the forest keeps the scene's floor, whose lawns are a grass mosaic, and the
    /// swamp's cell map bakes on the GPU within the WebGL texture limit.
    /// </summary>
    public sealed class ArenaFloorTests
    {
        private const string SoilKeyword = "_GROUND_SOIL";
        private const string SceneFloorPath = "Assets/_Materials/FloorMat.mat";
        private const int MaxTexels = 2048;

        private static MapData LoadMap(string name) =>
            AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/" + name + ".asset");

        [Test]
        public void Swamp_HasSoilLawns_AndTheForestHasGrassMosaicLawns()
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
            Assert.AreEqual(0f, soil.GetFloat("_SoilMosaic"), "swamp lawns are soil, not the forest's grass mosaic");

            MapData forest = LoadMap("Map_NightForest");
            Assert.IsNotNull(forest, "Map_NightForest");
            Material forestFloor = forest.arena != null && forest.arena.FloorMaterial != null
                ? forest.arena.FloorMaterial
                : AssetDatabase.LoadAssetAtPath<Material>(SceneFloorPath);
            Assert.IsNotNull(forestFloor, "forest floor material");
            // The Gemini mockup (22.3g1): the forest lawns are a mosaic of grass voxels whose stepped edge crosses the
            // stones. The grass lies on the floor plane, so a lawn sits about level with the stone tops.
            Assert.IsTrue(forestFloor.IsKeywordEnabled(SoilKeyword), "forest lawns have no stones");
            Assert.AreEqual(1f, forestFloor.GetFloat("_GroundSoil"), "the toggle matches the keyword");
            Assert.AreEqual(1f, forestFloor.GetFloat("_SoilMosaic"), "forest lawns are a grass mosaic");
            Assert.Less(forestFloor.GetFloat("_SoilDepth"), 0.03f, "the grass lies about level with the stone tops");
            // The moss by the grass takes the grass tones and turns into the moss colour further out (author 14.12.2026).
            Vector4 blend = forestFloor.GetVector("_MosaicMossBlend");
            Assert.Greater(blend.x, blend.y, "moss close to the grass is grass-toned, further out it is moss");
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
