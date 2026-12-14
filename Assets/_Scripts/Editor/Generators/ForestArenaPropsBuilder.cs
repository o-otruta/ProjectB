using System.Collections.Generic;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;
using static ProjectB.Editor.ArenaPropsBuildKit;

namespace ProjectB.Editor
{
    /// <summary>
    /// Sprint 22.3g2: turns the forest props exported from Blender (ArtSources/Blender/arena/tools/forest_props_finalize.py)
    /// into Unity assets: palette import settings, one material pair, prefabs, and the prop slots, weights and themes of
    /// the night forest's arenas (the run's default ArenaConfig and the menu's light AttractArenaConfig), and the small
    /// things painted into the ground around the props (22.3g3, ArenaGroundDetails_Forest). The counts and colours stay in
    /// the arena assets and the floor material. Idempotent: rerun after every Blender export.
    /// </summary>
    public static class ForestArenaPropsBuilder
    {
        private const string PropsModels = "Assets/_VoxelModels/ForestProps";
        private const string GrassModels = "Assets/_VoxelModels/ForestGrass";
        private const string ObstaclePrefabs = "Assets/_Prefabs/Obstacles/Forest";
        private const string DecorationPrefabs = "Assets/_Prefabs/Decorations/Forest";
        private const string GroundDetailsPath = "Assets/Resources/Maps/ArenaGroundDetails_Forest.asset";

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

            GroundDetailConfig details = BuildGroundDetails(obstacles, lights, smallProps);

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
                config.GroundDetails = details;
                EditorUtility.SetDirty(config);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[ForestArenaPropsBuilder] {obstacles.Length} obstacles, {lights.Length} lights, " +
                      $"{smallProps.Length} small props, {grass.Length} grass tufts -> {string.Join(", ", ArenaConfigPaths)}");
        }

        // 22.3g3: the small things on the ground around the props, after the swamp (map_style.md): roots and sticks
        // around trees, stumps and logs; stone rubble (stamp ink 3-4) around the ruins; warm glow around the yellow
        // mushrooms and the braziers' fire, blue around the crystals (the floor's second halo colour).
        private static GroundDetailConfig BuildGroundDetails(GameObject[] obstacles, GameObject[] lights,
            GameObject[] smallProps)
        {
            var byName = new Dictionary<string, GameObject>();
            foreach (GameObject[] set in new[] { obstacles, lights, smallProps })
                foreach (GameObject prefab in set) byName[prefab.name] = prefab;
            GameObject[] Of(params string[] names)
            {
                var found = new GameObject[names.Length];
                for (int i = 0; i < names.Length; i++) found[i] = byName[names[i]];
                return found;
            }

            var details = AssetDatabase.LoadAssetAtPath<GroundDetailConfig>(GroundDetailsPath);
            if (details == null)
            {
                details = ScriptableObject.CreateInstance<GroundDetailConfig>();
                AssetDatabase.CreateAsset(details, GroundDetailsPath);
            }
            Undo.RecordObject(details, "Build Forest Ground Details");
            details.PixelsPerMetre = 4f;
            details.RootBend = 0.14f;
            // Stones lie around the feet of the ruins: a stamp cell is 25 cm (4 px a metre), 3 keeps one stone, 4 two.
            // The model covers the middle of the stamp, so the stones are scattered outside its footprint.
            details.Stamps = new[]
            {
                RubbleStamp(Of("ForestArch"), new Vector2(5f, 3f), new Vector2(3.4f, 1f), 10, 11),
                RubbleStamp(Of("ForestRuinWall"), new Vector2(4f, 2.8f), new Vector2(2.5f, 0.9f), 8, 12),
                RubbleStamp(Of("ForestPillar"), new Vector2(3f, 3f), new Vector2(1.3f, 1.3f), 7, 13),
                RubbleStamp(Of("ForestRubble"), new Vector2(3f, 2.6f), new Vector2(1.3f, 1.1f), 6, 14),
            };
            details.Roots = new[]
            {
                new GroundDetailConfig.RootSource
                {
                    Prefabs = Of("ForestTree"), Chance = 0.75f, Count = new Vector2Int(3, 5), Start = 0.45f,
                    Length = new Vector2(0.8f, 1.6f), Width = 0.18f, BranchChance = 0.5f,
                },
                new GroundDetailConfig.RootSource
                {
                    Prefabs = Of("ForestTreeSmall"), Chance = 0.6f, Count = new Vector2Int(2, 4), Start = 0.35f,
                    Length = new Vector2(0.6f, 1.2f), Width = 0.14f, BranchChance = 0.4f,
                },
                new GroundDetailConfig.RootSource
                {
                    Prefabs = Of("ForestStump"), Chance = 0.6f, Count = new Vector2Int(2, 4), Start = 0.45f,
                    Length = new Vector2(0.6f, 1.1f), Width = 0.15f, BranchChance = 0.4f,
                },
            };
            details.Sticks = new[]
            {
                new GroundDetailConfig.StickSource
                {
                    Prefabs = Of("ForestTree", "ForestTreeSmall", "ForestStump", "ForestLog"), Chance = 0.35f,
                    Count = new Vector2Int(1, 2), Distance = new Vector2(1.3f, 3.2f), Length = new Vector2(0.35f, 0.8f),
                    Width = 0.09f,
                },
            };
            details.MushroomHalos = new[]
            {
                new GroundDetailConfig.MushroomHalo
                {
                    Prefab = byName["ForestGlowMushrooms"], Radius = 1.2f, Strength = 0.35f,
                    Tint = GroundDetailConfig.HaloTint.Main,
                },
                new GroundDetailConfig.MushroomHalo
                {
                    Prefab = byName["ForestCrystals"], Radius = 0.9f, Strength = 0.45f,
                    Tint = GroundDetailConfig.HaloTint.Second,
                },
                // The fire of a brazier that burns without a light slot (ArenaConfig.LightHaloShare): its pool on the
                // ground, as wide as the light's (range 8 m at 1.6 m up).
                new GroundDetailConfig.MushroomHalo
                {
                    Prefab = byName["ForestBrazier"], Radius = 7f, Strength = 1f,
                    Tint = GroundDetailConfig.HaloTint.Main,
                },
            };
            EditorUtility.SetDirty(details);
            return details;
        }
    
        // A stamp of loose stones around a prop: clusters of one to three cells in the ring between the prop's
        // footprint (core, metres) and the stamp's edge, more of them near the footprint. Seeded, so a rebuild
        // writes the same rows.
        private static GroundDetailConfig.Stamp RubbleStamp(GameObject[] prefabs, Vector2 size, Vector2 core,
            int clusters, int seed)
        {
            const float cellMetres = 0.25f;
            int columns = Mathf.RoundToInt(size.x / cellMetres);
            int rows = Mathf.RoundToInt(size.y / cellMetres);
            var cells = new char[rows, columns];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++) cells[y, x] = '.';

            var random = new System.Random(seed);
            Vector2 inner = new(core.x / size.x, core.y / size.y);
            for (int placed = 0, attempt = 0; placed < clusters && attempt < clusters * 40; attempt++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                Vector2 dir = new(Mathf.Cos(angle), Mathf.Sin(angle));
                // From the edge of the footprint (an ellipse through the core's corners) out to the stamp's edge.
                float from = 1f / Mathf.Sqrt(dir.x * dir.x / (inner.x * inner.x * 2f) + dir.y * dir.y / (inner.y * inner.y * 2f));
                float to = Mathf.Min(1f / Mathf.Abs(dir.x == 0f ? 1e-4f : dir.x), 1f / Mathf.Abs(dir.y == 0f ? 1e-4f : dir.y));
                if (from >= to * 0.92f) continue;
                float u = (float)random.NextDouble();
                float reach = Mathf.Lerp(from, to * 0.92f, u * u);
                int cx = Mathf.Clamp(Mathf.FloorToInt((dir.x * reach * 0.5f + 0.5f) * columns), 0, columns - 1);
                int cy = Mathf.Clamp(Mathf.FloorToInt((dir.y * reach * 0.5f + 0.5f) * rows), 0, rows - 1);
                if (cells[cy, cx] != '.') continue;
                cells[cy, cx] = '4';
                int extra = random.Next(0, 3);
                for (int i = 0; i < extra; i++)
                {
                    int nx = Mathf.Clamp(cx + random.Next(-1, 2), 0, columns - 1);
                    int ny = Mathf.Clamp(cy + random.Next(-1, 2), 0, rows - 1);
                    if (cells[ny, nx] == '.') cells[ny, nx] = random.NextDouble() < 0.6 ? '3' : '4';
                }
                placed++;
            }

            var lines = new string[rows];
            var line = new char[columns];
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++) line[x] = cells[y, x];
                lines[y] = new string(line);
            }
            return new GroundDetailConfig.Stamp { Prefabs = prefabs, Size = size, Rows = lines };
        }
    }
}
