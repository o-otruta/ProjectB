using ProjectB.Data;
using UnityEditor;
using UnityEngine;
using static ProjectB.Editor.ArenaPropsBuildKit;

namespace ProjectB.Editor
{
    /// <summary>
    /// Sprint 22.3g2: turns the forest props exported from Blender (ArtSources/Blender/arena/tools/forest_props_finalize.py)
    /// into Unity assets: palette import settings, one material pair, prefabs, and the prop slots, weights and themes of
    /// the night forest's arenas (the run's default ArenaConfig and the menu's light AttractArenaConfig). The counts stay
    /// in the arena assets. Idempotent: rerun after every Blender export.
    /// </summary>
    public static class ForestArenaPropsBuilder
    {
        private const string PropsModels = "Assets/_VoxelModels/ForestProps";
        private const string GrassModels = "Assets/_VoxelModels/ForestGrass";
        private const string ObstaclePrefabs = "Assets/_Prefabs/Obstacles/Forest";
        private const string DecorationPrefabs = "Assets/_Prefabs/Decorations/Forest";

        private static readonly string[] ArenaConfigPaths =
        {
            "Assets/_ScriptableObjects/ArenaConfig.asset",
            "Assets/_ScriptableObjects/Attract/AttractArenaConfig.asset",
        };

        // Themes of ArenaConfig.ObstaclePrefabThemes: groves and ruins take turns over the arena (author 14.12.2026).
        private const int Anywhere = 0;
        private const int Grove = 1;
        private const int Ruins = 2;

        // Colliders cover the trunk or the masonry, not crowns and loose blocks; they only space the props (22.12a).
        private static readonly ObstacleSpec[] Obstacles =
        {
            new("ForestTree", Shape.Capsule, 0.45f, 2.5f),
            new("ForestTreeSmall", Shape.Capsule, 0.35f, 2.2f),
            new("ForestStump", Shape.Capsule, 0.5f, 0.7f),
            new("ForestLog", Shape.Box, 0f, 0.9f, 0.85f),
            new("ForestPillar", Shape.Capsule, 0.55f, 2.8f),
            new("ForestArch", Shape.Box, 0f, 2.8f, 0f, 3.3f, 0.9f),
            new("ForestRuinWall", Shape.Box, 0f, 2.5f, 0f, 2.4f, 0.8f),
            new("ForestRubble", Shape.Box, 0f, 0.7f, 0.85f),
            new("ForestStele", Shape.Box, 0f, 1.8f, 0.8f),
        };

        // Relative chances and themes, in the order above: trees lead the groves, columns and walls the ruins, rune
        // stelae stand in both.
        private static readonly float[] ObstacleWeights = { 1.6f, 1.2f, 0.6f, 0.8f, 1.0f, 0.5f, 0.9f, 0.9f, 0.45f };
        private static readonly int[] ObstacleThemes = { Grove, Grove, Grove, Grove, Ruins, Ruins, Ruins, Ruins, Anywhere };

        private static readonly LightSpec[] Lights =
        {
            // Stone brazier with warm fire (the mockup): the flames burn 1.2-2.0 m up.
            new("ForestBrazier", 0.45f, 1.3f, new Color(1f, 0.6f, 0.28f), 2.5f, 8f, 1.6f, 0.12f),
        };

        private static readonly float[] LightWeights = { 1f };

        // Small props: many per arena, instanced, no colliders.
        private static readonly string[] SmallProps = { "ForestGlowMushrooms", "ForestAmanita", "ForestCrystals", "ForestStones" };
        private static readonly float[] SmallPropWeights = { 0.35f, 0.2f, 0.2f, 0.25f };

        // Lawn grass (ArtSources/Blender/vegetation/forest_grass.py): upright blades standing apart, as on the mockup.
        private static readonly string[] Grass = { "Blades", "Tall", "Sprig", "Dry" };
        private static readonly float[] GrassWeights = { 6.0f, 1.6f, 4.0f, 1.0f };

        [MenuItem("ProjectB/Arena/Build Forest Props")]
        public static void Build()
        {
            ConfigurePalette($"{PropsModels}/forest_props.png", LightsPalette);
            Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PropsModels}/forest_props.png");
            Material mat = CloneMaterial($"{Materials}/ArenaLights_Mat.mat", $"{Materials}/ForestProps_Mat.mat", palette);
            Material glow = CloneMaterial($"{Materials}/ArenaLights_Glow_Mat.mat", $"{Materials}/ForestProps_Glow_Mat.mat",
                palette);
            ConfigurePropModels(PropsModels);

            ConfigurePalette($"{GrassModels}/grass_forest.png", "Assets/_VoxelModels/Grass/grass_starlit.png");
            Material grassMat = CloneMaterial($"{Materials}/Grass_Mat.mat", $"{Materials}/ForestGrass_Mat.mat",
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{GrassModels}/grass_forest.png"));
            ConfigureGrassModels(GrassModels, grassMat);
            var grass = new GameObject[Grass.Length];
            for (int i = 0; i < Grass.Length; i++)
                grass[i] = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassModels}/ForestGrass_{Grass[i]}.obj");
            var seamGrass = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassModels}/ForestGrass_Seam.obj");
            var edgeGrass = AssetDatabase.LoadAssetAtPath<GameObject>($"{GrassModels}/ForestGrass_Edge.obj");

            EnsureFolder(ObstaclePrefabs);
            EnsureFolder(DecorationPrefabs);

            var obstacles = new GameObject[Obstacles.Length];
            for (int i = 0; i < Obstacles.Length; i++)
                obstacles[i] = BuildObstacle(PropsModels, Obstacles[i], mat, glow, ObstaclePrefabs);

            var lights = new GameObject[Lights.Length];
            for (int i = 0; i < Lights.Length; i++)
                lights[i] = BuildLight(PropsModels, Lights[i], mat, glow, ObstaclePrefabs);

            var smallProps = new GameObject[SmallProps.Length];
            for (int i = 0; i < SmallProps.Length; i++)
                smallProps[i] = BuildSmallProp(PropsModels, SmallProps[i], mat, glow, DecorationPrefabs);

            foreach (string path in ArenaConfigPaths)
            {
                var config = AssetDatabase.LoadAssetAtPath<ArenaConfig>(path);
                Undo.RecordObject(config, "Build Forest Props");
                config.ObstaclePrefabs = (GameObject[])obstacles.Clone();
                config.ObstaclePrefabWeights = (float[])ObstacleWeights.Clone();
                config.ObstaclePrefabThemes = (int[])ObstacleThemes.Clone();
                config.LightPrefabs = (GameObject[])lights.Clone();
                config.LightPrefabWeights = (float[])LightWeights.Clone();
                config.PropDecorationPrefabs = (GameObject[])smallProps.Clone();
                config.PropDecorationWeights = (float[])SmallPropWeights.Clone();
                config.DecorationPrefabs = (GameObject[])grass.Clone();
                config.GrassVariantWeights = (float[])GrassWeights.Clone();
                config.SeamGrassPrefab = seamGrass;
                config.EdgeGrassPrefab = edgeGrass;
                EditorUtility.SetDirty(config);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[ForestArenaPropsBuilder] {obstacles.Length} obstacles, {lights.Length} lights, " +
                      $"{smallProps.Length} small props, {grass.Length} grass tufts -> {string.Join(", ", ArenaConfigPaths)}");
        }
    }
}
