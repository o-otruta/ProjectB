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
        private const string MosaicKeyword = "_GROUND_MOSAIC";
        private const string SceneFloorPath = "Assets/_Materials/FloorMat.mat";
        private const int MaxTexels = 2048;
        private static readonly int GrassMaskId = Shader.PropertyToID("_GroundGrassLo");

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
            // 22.3g4: the mosaic is compiled in only where it is used (the swamp's floor would pay for it otherwise).
            Assert.IsFalse(soil.IsKeywordEnabled(MosaicKeyword), "the toggle matches the keyword");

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
            Assert.IsTrue(forestFloor.IsKeywordEnabled(MosaicKeyword), "the toggle matches the keyword");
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
                Assert.IsNull(Shader.GetGlobalTexture(GrassMaskId), "no grass mosaic, no grass voxel mask");
            }
            finally
            {
                map?.Release();
            }
        }

        // 22.3g4: the forest floor reads which voxels of a lawn-edge tile are grass from a mask baked with the cell map,
        // not from noise per pixel.
        [Test]
        public void ForestCellMap_BakesTheGrassVoxelMask()
        {
            Material floor = AssetDatabase.LoadAssetAtPath<Material>(SceneFloorPath);
            GroundCellMap map = GroundCellMap.Bake(floor, 500f);
            try
            {
                Assert.IsNotNull(map, "the forest cell map bakes");
                Texture mask = Shader.GetGlobalTexture(GrassMaskId);
                Assert.IsNotNull(mask, "the grass voxel mask is bound");
                Assert.AreEqual(map.TexelsPerSide, mask.width, "one texel per tile");
            }
            finally
            {
                map?.Release();
            }
        }

        [Test]
        public void IceWaste_HasSteppedSnowAndWalkableLakes_AndBakesWithinTextureLimit()
        {
            MapData ice = LoadMap("Map_IceWaste");
            Assert.IsNotNull(ice, "Map_IceWaste");
            Assert.IsNotNull(ice.arena, "ice arena");
            Assert.IsFalse(ice.arena.Canals.Enabled, "Ice Waste has no poison canals");
            Assert.IsTrue(CanalLayout.Generate(ice.arena.Canals, ice.arena.ArenaSize, 4242).IsEmpty);

            Material floor = ice.arena.FloorMaterial;
            Assert.IsNotNull(floor, "ice floor material");
            Assert.AreEqual("ProjectB/ArenaGround", floor.shader.name);
            Assert.IsTrue(floor.IsKeywordEnabled(SoilKeyword), "ice lawns are soil-mode flat snow");
            Assert.AreEqual(1f, floor.GetFloat("_GroundSoil"));
            Assert.IsFalse(floor.IsKeywordEnabled("_GROUND_CANALS"), "ice floor disables canals");
            Assert.AreEqual(0f, floor.GetFloat("_GroundCanals"));
            Assert.AreEqual(1f, floor.GetFloat("_SoilMosaic"));
            Assert.IsTrue(floor.IsKeywordEnabled(MosaicKeyword), "snow uses the stepped lawn outline");
            Assert.IsTrue(floor.IsKeywordEnabled("_GROUND_ICE"));
            Assert.AreEqual(1f, floor.GetFloat("_GroundIce"));
            Assert.Greater(ice.arena.FrozenLakeSpacing, 0f);
            Assert.Less(floor.GetFloat("_SoilDepth"), 0.03f);

            float skirt = ice.arena.HasBorderPrefabs() ? Mathf.Max(0f, ice.arena.BorderSkirtWidth) : 0f;
            GroundCellMap map = GroundCellMap.Bake(floor, ice.arena.ArenaSize + skirt * 2f);
            try
            {
                Assert.IsNotNull(map, "the ice cell map bakes");
                Assert.LessOrEqual(map.TexelsPerSide, MaxTexels);
                Assert.IsNotNull(Shader.GetGlobalTexture(GrassMaskId), "snow uses the baked voxel mask");
            }
            finally
            {
                map?.Release();
            }
        }
    }
}
