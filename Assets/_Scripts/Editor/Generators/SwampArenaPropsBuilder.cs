using ProjectB.Data;
using UnityEditor;
using UnityEngine;
using static ProjectB.Editor.ArenaPropsBuildKit;

namespace ProjectB.Editor
{
    /// <summary>
    /// Sprint 22.5a4: turns the swamp props and swamp grass exported from Blender
    /// (ArtSources/Blender/arena/tools/swamp_props_finalize.py, vegetation/swamp_grass.py) into Unity assets:
    /// palette import settings, one material pair for the props and one wind material for the grass, prefabs shaped
    /// like their forest counterparts (root collider, "Visuals" child), and the slots of ArenaConfig_Swamp.
    /// Idempotent: rerun after every Blender export.
    /// </summary>
    public static class SwampArenaPropsBuilder
    {
        private const string PropsModels = "Assets/_VoxelModels/SwampProps";
        private const string GrassModels = "Assets/_VoxelModels/SwampGrass";
        private const string ObstaclePrefabs = "Assets/_Prefabs/Obstacles/Swamp";
        private const string DecorationPrefabs = "Assets/_Prefabs/Decorations/Swamp";
        private const string ArenaConfigPath = "Assets/Resources/Maps/ArenaConfig_Swamp.asset";

        // The forest's seven slots, then the ruins and trees of the author's mockup; colliders cover the trunk or the
        // masonry, not crowns and loose rubble.
        private static readonly ObstacleSpec[] Obstacles =
        {
            new("SwampDeadTree", Shape.Capsule, 0.5f, 2.5f),   // OakTree
            new("SwampSnag", Shape.Capsule, 0.45f, 2.5f),      // PineTree
            new("SwampStump", Shape.Capsule, 0.6f, 1.2f),      // TreeStump
            new("SwampCrypt", Shape.Box, 0f, 1.7f),            // BoulderLarge
            new("SwampGrave", Shape.Box, 0f, 1.4f, 0.75f),     // BoulderSmall
            new("SwampReeds", Shape.Capsule, 0.55f, 1.2f),     // ForestBush
            new("SwampFence", Shape.Box, 0f, 1.1f, 0.9f),      // FallenLog
            new("SwampPillar", Shape.Capsule, 0.55f, 2.8f),
            new("SwampPillarBroken", Shape.Box, 0f, 1.4f, 0.8f),
            new("SwampRuinWall", Shape.Box, 0f, 2.0f, 0f, 3.4f, 0.8f),
            new("SwampMossTree", Shape.Capsule, 0.45f, 2.5f),
        };

        // Relative chances, in the order above: the mockup is mostly leafy and dead trees, columns, walls and graves.
        private static readonly float[] ObstacleWeights = { 1.2f, 0.8f, 0.8f, 0.6f, 1.2f, 1.2f, 0.6f, 1.2f, 1.0f, 1.0f, 1.6f };

        private static readonly LightSpec[] Lights =
        {
            // StoneLantern -> candles on a grave slab: low, warm, lively flicker.
            new("SwampCandles", 0.45f, 1.0f, new Color(1f, 0.76f, 0.46f), 1.9f, 6.5f, 0.75f, 0.08f),
            // Brazier -> iron lantern on a crooked pole: the glass hangs 1.2-1.7 m up.
            new("SwampLantern", 0.35f, 2.3f, new Color(1f, 0.8f, 0.52f), 2.1f, 7.5f, 1.5f, 0.04f),
            // Stone brazier with green fire (the mockup): the flames burn 1.2-2.1 m up.
            // Green reads far brighter than the warm lights at the same intensity: weaker and shorter.
            new("SwampBrazier", 0.45f, 1.3f, new Color(0.45f, 1f, 0.3f), 1.5f, 6.5f, 1.6f, 0.07f),
        };

        private static readonly float[] LightWeights = { 0.3f, 0.2f, 0.5f };

        // Small props: many per arena, instanced, no colliders.
        private static readonly string[] SmallProps = { "SwampMushrooms", "SwampCross" };
        private static readonly float[] SmallPropWeights = { 0.7f, 0.3f };

        // Plank bridge over the poison canals (CanalSettings.BridgePrefab): walked along z, 3 m wide, its canal span 3 m.
        // Seamless rounded horizontal capsule rails keep the hero on the deck without catching on corners up to 60 deg.
        private const string BridgeModel = "SwampBridge";
        private const float BridgeDeckSink = 0.06f;   // the deck top (0.1 m in the model) sits just above the floor
        private const float BridgeRailX = 1.45f;      // capsule centre: inner face at 1.30 m (radius 0.15)
        private const float BridgeRailRadius = 0.15f;
        private const float BridgeRailCenterY = 0.70f; // overlaps hero [0.5..1.5], ObstacleGrid [0.15..0.85], rays (0.60)
        private const float BridgeRailLength = 2.80f;  // inset 0.10 m from canal curb +-1.50 so rounded caps guide onto deck

        // Primary lawn grass and its weights; seam and edge wisps go to their own slots. Green sedge and moss hummocks
        // lead, as on the mockup's lawns; straw grass, cotton grass and heather only vary them.
        private static readonly string[] Grass = { "Sedge", "Cotton", "Dry", "Hummock", "Heather" };
        private static readonly float[] GrassWeights = { 6.0f, 1.2f, 2.2f, 1.6f, 0.5f };

        [MenuItem("ProjectB/Arena/Build Swamp Props")]
        public static void Build()
        {
            ConfigurePalette($"{PropsModels}/swamp_props.png", LightsPalette);
            ConfigurePalette($"{GrassModels}/grass_swamp.png", "Assets/_VoxelModels/Grass/grass_starlit.png");

            Texture2D propsPalette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PropsModels}/swamp_props.png");
            Texture2D grassPalette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{GrassModels}/grass_swamp.png");
            Material propsMat = CloneMaterial($"{Materials}/ArenaLights_Mat.mat",
                $"{Materials}/SwampProps_Mat.mat", propsPalette);
            Material propsGlow = CloneMaterial($"{Materials}/ArenaLights_Glow_Mat.mat",
                $"{Materials}/SwampProps_Glow_Mat.mat", propsPalette);
            Material grassMat = CloneMaterial($"{Materials}/Grass_Mat.mat",
                $"{Materials}/SwampGrass_Mat.mat", grassPalette);

            ConfigureGrassModels(GrassModels, grassMat);
            ConfigurePropModels(PropsModels);

            EnsureFolder(ObstaclePrefabs);
            EnsureFolder(DecorationPrefabs);

            var obstacles = new GameObject[Obstacles.Length];
            for (int i = 0; i < Obstacles.Length; i++)
                obstacles[i] = BuildObstacle(PropsModels, Obstacles[i], propsMat, propsGlow, ObstaclePrefabs);

            var lights = new GameObject[Lights.Length];
            for (int i = 0; i < Lights.Length; i++)
                lights[i] = BuildLight(PropsModels, Lights[i], propsMat, propsGlow, ObstaclePrefabs);

            var smallProps = new GameObject[SmallProps.Length];
            for (int i = 0; i < SmallProps.Length; i++)
                smallProps[i] = BuildSmallProp(PropsModels, SmallProps[i], propsMat, propsGlow,
                    DecorationPrefabs);

            GameObject bridge = BuildBridge(propsMat, propsGlow);

            var grass = new GameObject[Grass.Length];
            for (int i = 0; i < Grass.Length; i++)
                grass[i] = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassModels}/SwampGrass_{Grass[i]}.obj");

            var config = AssetDatabase.LoadAssetAtPath<ArenaConfig>(ArenaConfigPath);
            Undo.RecordObject(config, "Build Swamp Props");
            config.ObstaclePrefabs = obstacles;
            config.ObstaclePrefabWeights = (float[])ObstacleWeights.Clone();
            config.LightPrefabs = lights;
            config.LightPrefabWeights = (float[])LightWeights.Clone();
            config.DecorationPrefabs = grass;
            config.GrassVariantWeights = (float[])GrassWeights.Clone();
            config.SeamGrassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassModels}/SwampGrass_Seam.obj");
            config.EdgeGrassPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassModels}/SwampGrass_Edge.obj");
            config.PropDecorationPrefabs = smallProps;
            config.PropDecorationWeights = (float[])SmallPropWeights.Clone();
            config.Canals.BridgePrefab = bridge;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SwampArenaPropsBuilder] {obstacles.Length} obstacles, {lights.Length} lights, " +
                      $"{smallProps.Length} small props, {grass.Length} grass tufts -> {ArenaConfigPath}");
        }

        private static GameObject BuildBridge(Material mat, Material glow)
        {
            var root = new GameObject(BridgeModel) { layer = ObstacleLayer };
            AddVisuals(root, PropsModels, BridgeModel, mat, glow, castShadows: true, layer: ObstacleLayer);
            root.transform.Find("Visuals").localPosition = new Vector3(0f, -BridgeDeckSink, 0f);
            // Seamless rounded rails keep the hero on the deck and guide angled entries onto the bridge (22.12b).
            foreach (float x in new[] { -BridgeRailX, BridgeRailX })
            {
                var rail = root.AddComponent<CapsuleCollider>();
                rail.direction = 2; // Z-axis along the bridge span
                rail.center = new Vector3(x, BridgeRailCenterY, 0f);
                rail.radius = BridgeRailRadius;
                rail.height = BridgeRailLength;
            }

            return SavePrefab(root, $"{ObstaclePrefabs}/{BridgeModel}.prefab");
        }
    }
}
