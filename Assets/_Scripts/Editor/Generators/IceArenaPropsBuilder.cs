using ProjectB.Data;
using UnityEditor;
using UnityEngine;
using static ProjectB.Editor.ArenaPropsBuildKit;

namespace ProjectB.Editor
{
    /// <summary>Imports the Ice Waste voxel palette and wires the exported props into the arena and its ground details.</summary>
    public static class IceArenaPropsBuilder
    {
        private const string Models = "Assets/_VoxelModels/IceProps";
        private const string Obstacles = "Assets/_Prefabs/Obstacles/Ice";
        private const string Decorations = "Assets/_Prefabs/Decorations/Ice";
        private const string Maps = "Assets/Resources/Maps";

        [MenuItem("ProjectB/Arena/Build Ice Props")]
        public static void Build()
        {
            const string palettePath = Models + "/ice_props.png";
            ConfigurePalette(palettePath, LightsPalette);
            ConfigurePropModels(Models);
            Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath);
            Material stone = CloneMaterial($"{Materials}/ArenaLights_Mat.mat", $"{Materials}/IceProps_Mat.mat", palette);
            Material glow = CloneMaterial($"{Materials}/ArenaLights_Glow_Mat.mat", $"{Materials}/IceProps_Glow_Mat.mat", palette);
            glow.SetColor("_EmissionColor", new Color(0.82f, 1.12f, 1.28f));
            EditorUtility.SetDirty(glow);
            EnsureFolder(Obstacles);
            EnsureFolder(Decorations);

            GameObject spruce = Obstacle(new("IceSpruce", Shape.Capsule, 0.31f, 2.6f));
            GameObject sapling = Obstacle(new("IceSpruceSmall", Shape.Capsule, 0.24f, 1.7f));
            GameObject crystals = Obstacle(new("IceCrystals", Shape.Capsule, 0.62f, 2.0f));
            GameObject wall = Obstacle(new("IceRuinWall", Shape.Box, 0f, 1.8f, sizeX: 3.4f, sizeZ: 0.9f));
            GameObject arch = BuildArch(stone, glow);
            GameObject grave = Obstacle(new("IceGravestone", Shape.Box, 0f, 1.3f, sizeX: 0.9f, sizeZ: 0.55f));
            GameObject boulder = Obstacle(new("IceBoulder", Shape.Box, 0f, 0.8f, sizeX: 1.45f, sizeZ: 1.0f));
            GameObject pedestal = BuildLight(Models, new LightSpec("IcePedestal", 0.62f, 1.3f,
                new Color(0.34f, 0.76f, 1f), 1.6f, 6f, 1.75f, 0.055f), stone, glow, Obstacles);
            GameObject smallCrystals = Decoration("IceCrystalsSmall");
            GameObject rubble = Decoration("IceRubble");
            GameObject snow = Decoration("IceSnowTuft");
            GameObject grass = Decoration("IceFrozenGrass");

            var details = AssetDatabase.LoadAssetAtPath<GroundDetailConfig>($"{Maps}/ArenaGroundDetails_Ice.asset");
            Undo.RecordObject(details, "Build Ice Ground Details");
            details.Stamps = new[]
            {
                new GroundDetailConfig.Stamp
                {
                    Prefabs = new[] { grave }, Size = new Vector2(2.5f, 1.6f), LocalCenter = new Vector2(0.45f, -0.61f),
                    Rows = new[] { ".....2....", ".1....1...", "..2.....2.", ".......1..", ".2........", "......2..." }
                },
                new GroundDetailConfig.Stamp
                {
                    Prefabs = new[] { wall, arch }, Size = new Vector2(5f, 2.75f),
                    Rows = new[] { "....4..........3....", ".43............34...", "..4...............3.",
                        "....................", "3..................4", "....................",
                        "......3.....43....3.", "...34........4...4..", "...4.....3..........",
                        ".4.........34.......", "...........3.....4.." }
                }
            };
            details.Roots = null;
            details.Sticks = null;
            details.MushroomHalos = new[]
            {
                Halo(crystals, GroundDetailConfig.HaloTint.Main, 1.65f, 0.72f),
                Halo(smallCrystals, GroundDetailConfig.HaloTint.Main, 0.76f, 0.60f),
                Halo(pedestal, GroundDetailConfig.HaloTint.Second, 4.1f, 0.88f)
            };
            EditorUtility.SetDirty(details);

            var config = AssetDatabase.LoadAssetAtPath<ArenaConfig>($"{Maps}/ArenaConfig_Ice.asset");
            Undo.RecordObject(config, "Build Ice Props");
            config.GroundDetails = details;
            config.Geysers.Enabled = true;
            config.Geysers.VentPrefab = Decoration("IceGeyser");
            config.Geysers.SteamMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/SteamCloudMat.mat");
            config.ObstaclePrefabs = new[] { spruce, sapling, crystals, wall, arch, grave, boulder };
            config.ObstaclePrefabWeights = new[] { 2.4f, 1.65f, 1.25f, 1.95f, 0.9f, 1.45f, 0.85f };
            config.ObstaclePrefabThemes = new[] { 1, 1, 0, 2, 2, 2, 0 };
            config.LightPrefabs = new[] { pedestal };
            config.LightPrefabWeights = new[] { 1f };
            config.DecorationPrefabs = new[] { snow, grass };
            config.GrassVariantWeights = new[] { 7f, 1f };
            config.SeamGrassPrefab = null;
            config.EdgeGrassPrefab = null;
            config.PropDecorationPrefabs = new[] { smallCrystals, rubble };
            config.PropDecorationWeights = new[] { 0.55f, 0.45f };
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            GameObject Obstacle(ObstacleSpec spec) => BuildObstacle(Models, spec, stone, glow, Obstacles);
            GameObject Decoration(string name) => BuildSmallProp(Models, name, stone, glow, Decorations);
        }

        private static GameObject BuildArch(Material stone, Material glow)
        {
            const string name = "IceArch";
            var root = new GameObject(name) { layer = ObstacleLayer };
            AddVisuals(root, Models, name, stone, glow, castShadows: true, layer: ObstacleLayer);
            foreach (float x in new[] { -1.2f, 1.2f })
            {
                var foot = root.AddComponent<BoxCollider>();
                foot.center = new Vector3(x, 0.8f, 0f);
                foot.size = new Vector3(0.85f, 1.6f, 0.85f);
            }
            return SavePrefab(root, $"{Obstacles}/{name}.prefab");
        }

        private static GroundDetailConfig.MushroomHalo Halo(GameObject prefab, GroundDetailConfig.HaloTint tint,
            float radius, float strength) => new() { Prefab = prefab, Tint = tint, Radius = radius, Strength = strength };
    }
}
