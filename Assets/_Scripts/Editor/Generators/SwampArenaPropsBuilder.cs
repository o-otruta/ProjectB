using System.IO;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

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
        private const string Materials = "Assets/_Materials/Voxels";
        private const string ObstaclePrefabs = "Assets/_Prefabs/Obstacles/Swamp";
        private const string DecorationPrefabs = "Assets/_Prefabs/Decorations/Swamp";
        private const string ArenaConfigPath = "Assets/Resources/Maps/ArenaConfig_Swamp.asset";
        private const int ObstacleLayer = 10;

        private enum Shape { Capsule, Box }

        private readonly struct ObstacleSpec
        {
            public readonly string Model;
            public readonly Shape Shape;
            public readonly float Radius;      // capsule radius, metres
            public readonly float Height;      // collider height, metres
            public readonly float Footprint;   // box: share of the mesh footprint the collider covers
            public readonly Vector2 Size;      // box: explicit footprint (x, z) in metres, when the mesh has loose rubble

            public ObstacleSpec(string model, Shape shape, float radius, float height, float footprint = 0.85f,
                float sizeX = 0f, float sizeZ = 0f)
            {
                Model = model;
                Shape = shape;
                Radius = radius;
                Height = height;
                Footprint = footprint;
                Size = new Vector2(sizeX, sizeZ);
            }
        }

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

        private readonly struct LightSpec
        {
            public readonly string Model;
            public readonly float Radius;
            public readonly float Height;
            public readonly Color Color;
            public readonly float Intensity;
            public readonly float Range;
            public readonly float LightHeight;
            public readonly float Flicker;

            public LightSpec(string model, float radius, float height, Color color, float intensity, float range,
                float lightHeight, float flicker)
            {
                Model = model;
                Radius = radius;
                Height = height;
                Color = color;
                Intensity = intensity;
                Range = range;
                LightHeight = lightHeight;
                Flicker = flicker;
            }
        }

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
        private static readonly string[] SmallProps =
            { "SwampMushrooms", "SwampBones", "SwampCross", "SwampRubble", "SwampRoots" };
        private static readonly float[] SmallPropWeights = { 0.35f, 0.2f, 0.15f, 0.15f, 0.15f };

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
            ConfigurePalette($"{PropsModels}/swamp_props.png", "Assets/_VoxelModels/ArenaLights/arena_lights.png");
            ConfigurePalette($"{GrassModels}/grass_swamp.png", "Assets/_VoxelModels/Grass/grass_starlit.png");

            Texture2D propsPalette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PropsModels}/swamp_props.png");
            Texture2D grassPalette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{GrassModels}/grass_swamp.png");
            Material propsMat = CloneMaterial($"{Materials}/ArenaLights_Mat.mat", $"{Materials}/SwampProps_Mat.mat", propsPalette);
            Material propsGlow = CloneMaterial($"{Materials}/ArenaLights_Glow_Mat.mat", $"{Materials}/SwampProps_Glow_Mat.mat", propsPalette);
            Material grassMat = CloneMaterial($"{Materials}/Grass_Mat.mat", $"{Materials}/SwampGrass_Mat.mat", grassPalette);

            ConfigureGrassModels(grassMat);
            ConfigurePropModels();

            EnsureFolder(ObstaclePrefabs);
            EnsureFolder(DecorationPrefabs);

            var obstacles = new GameObject[Obstacles.Length];
            for (int i = 0; i < Obstacles.Length; i++)
                obstacles[i] = BuildObstacle(Obstacles[i], propsMat, propsGlow);

            var lights = new GameObject[Lights.Length];
            for (int i = 0; i < Lights.Length; i++)
                lights[i] = BuildLight(Lights[i], propsMat, propsGlow);

            var smallProps = new GameObject[SmallProps.Length];
            for (int i = 0; i < SmallProps.Length; i++)
                smallProps[i] = BuildSmallProp(SmallProps[i], propsMat, propsGlow);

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

        private static void ConfigurePalette(string path, string templatePath)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var template = (TextureImporter)AssetImporter.GetAtPath(templatePath);
            var settings = new TextureImporterSettings();
            template.ReadTextureSettings(settings);
            importer.SetTextureSettings(settings);
            importer.SetPlatformTextureSettings(template.GetDefaultPlatformTextureSettings());
            foreach (string platform in new[] { "Standalone", "WebGL", "Android", "iPhone" })
            {
                TextureImporterPlatformSettings platformSettings = template.GetPlatformTextureSettings(platform);
                platformSettings.name = platform;
                importer.SetPlatformTextureSettings(platformSettings);
            }

            importer.SaveAndReimport();
        }

        private static Material CloneMaterial(string templatePath, string path, Texture2D palette)
        {
            var template = AssetDatabase.LoadAssetAtPath<Material>(templatePath);
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(template);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.CopyPropertiesFromMaterial(template);
            }

            foreach (string slot in new[] { "_BaseMap", "_MainTex", "_EmissionMap" })
            {
                if (material.HasProperty(slot) && template.GetTexture(slot) != null)
                    material.SetTexture(slot, palette);
            }

            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ConfigureGrassModels(Material grassMat)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { GrassModels }))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "palette"), grassMat);
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }

        private static void ConfigurePropModels()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { PropsModels }))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }

        private static GameObject BuildObstacle(ObstacleSpec spec, Material mat, Material glow)
        {
            GameObject root = NewRoot(spec.Model, ObstacleLayer);
            Mesh mesh = AddVisuals(root, spec.Model, mat, glow, castShadows: true, layer: ObstacleLayer);
            if (spec.Shape == Shape.Capsule)
            {
                AddCapsule(root, spec.Radius, spec.Height);
            }
            else
            {
                Bounds b = mesh.bounds;
                var box = root.AddComponent<BoxCollider>();
                bool explicitSize = spec.Size.x > 0f && spec.Size.y > 0f;
                box.size = explicitSize
                    ? new Vector3(spec.Size.x, spec.Height, spec.Size.y)
                    : new Vector3(b.size.x * spec.Footprint, spec.Height, b.size.z * spec.Footprint);
                box.center = explicitSize
                    ? new Vector3(0f, spec.Height * 0.5f, 0f)
                    : new Vector3(b.center.x, spec.Height * 0.5f, b.center.z);
            }

            return SavePrefab(root, $"{ObstaclePrefabs}/{spec.Model}.prefab");
        }

        private static GameObject BuildBridge(Material mat, Material glow)
        {
            GameObject root = NewRoot(BridgeModel, ObstacleLayer);
            AddVisuals(root, BridgeModel, mat, glow, castShadows: true, layer: ObstacleLayer);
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

        private static GameObject BuildLight(LightSpec spec, Material mat, Material glow)
        {
            GameObject root = NewRoot(spec.Model, 0);
            AddVisuals(root, spec.Model, mat, glow, castShadows: true, layer: 0);
            AddCapsule(root, spec.Radius, spec.Height);
            var light = root.AddComponent<ArenaLightSource>();
            light.color = spec.Color;
            light.intensity = spec.Intensity;
            light.range = spec.Range;
            light.height = spec.LightHeight;
            light.haze = 0.025f;
            light.flicker = spec.Flicker;
            light.flickerSpeed = 7f;
            return SavePrefab(root, $"{ObstaclePrefabs}/{spec.Model}.prefab");
        }

        private static GameObject BuildSmallProp(string model, Material mat, Material glow)
        {
            GameObject root = NewRoot(model, 0);
            Mesh mesh = LoadMesh(model);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = MaterialsFor(model, mesh, mat, glow);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return SavePrefab(root, $"{DecorationPrefabs}/{model}.prefab");
        }

        private static GameObject NewRoot(string name, int layer)
        {
            var root = new GameObject(name) { layer = layer };
            return root;
        }

        private static Mesh AddVisuals(GameObject root, string model, Material mat, Material glow, bool castShadows,
            int layer)
        {
            var visuals = new GameObject("Visuals") { layer = layer };
            visuals.transform.SetParent(root.transform, false);
            Mesh mesh = LoadMesh(model);
            visuals.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visuals.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = MaterialsFor(model, mesh, mat, glow);
            renderer.shadowCastingMode = castShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            return mesh;
        }

        private static void AddCapsule(GameObject root, float radius, float height)
        {
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = new Vector3(0f, height * 0.5f, 0f);
        }

        private static Mesh LoadMesh(string model)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath($"{PropsModels}/{model}_Main.obj"))
            {
                if (asset is Mesh mesh)
                    return mesh;
            }

            throw new FileNotFoundException($"No mesh in {PropsModels}/{model}_Main.obj: export it from Blender first.");
        }

        // Submesh order follows the OBJ usemtl order: "palette" first, "palette_glow" when the model glows.
        private static Material[] MaterialsFor(string model, Mesh mesh, Material mat, Material glow)
        {
            string[] lines = File.ReadAllLines($"{PropsModels}/{model}_Main.obj");
            var materials = new Material[mesh.subMeshCount];
            int sub = 0;
            foreach (string line in lines)
            {
                if (!line.StartsWith("usemtl ") || sub >= materials.Length) continue;
                materials[sub++] = line.Contains("glow") ? glow : mat;
            }

            for (int i = 0; i < materials.Length; i++)
                materials[i] ??= mat;
            return materials;
        }

        private static GameObject SavePrefab(GameObject root, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
