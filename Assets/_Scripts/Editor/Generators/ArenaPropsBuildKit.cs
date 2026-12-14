using System.IO;
using ProjectB.Arena;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Editor
{
    /// <summary>
    /// Shared steps of the arena prop builders (<see cref="SwampArenaPropsBuilder"/>, <see cref="ForestArenaPropsBuilder"/>):
    /// palette import settings, one material pair cloned from the arena lights, and prefabs shaped like the forest's first
    /// props (root collider, "Visuals" child) from the OBJs a Blender finalize script exported into one models folder.
    /// </summary>
    internal static class ArenaPropsBuildKit
    {
        public const string Materials = "Assets/_Materials/Voxels";
        public const string LightsPalette = "Assets/_VoxelModels/ArenaLights/arena_lights.png";
        public const int ObstacleLayer = 10;

        public enum Shape { Capsule, Box }

        public readonly struct ObstacleSpec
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

        public readonly struct LightSpec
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

        public static void ConfigurePalette(string path, string templatePath)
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

        public static Material CloneMaterial(string templatePath, string path, Texture2D palette)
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

        public static void ConfigurePropModels(string models)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { models }))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }

        /// <summary>Grass tufts are drawn straight from their models: the palette material is remapped in the importer.</summary>
        public static void ConfigureGrassModels(string models, Material grassMat)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { models }))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "palette"), grassMat);
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }

        public static GameObject BuildObstacle(string models, ObstacleSpec spec, Material mat, Material glow,
            string prefabFolder)
        {
            GameObject root = new GameObject(spec.Model) { layer = ObstacleLayer };
            Mesh mesh = AddVisuals(root, models, spec.Model, mat, glow, castShadows: true, layer: ObstacleLayer);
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

            return SavePrefab(root, $"{prefabFolder}/{spec.Model}.prefab");
        }

        public static GameObject BuildLight(string models, LightSpec spec, Material mat, Material glow, string prefabFolder)
        {
            GameObject root = new GameObject(spec.Model);
            AddVisuals(root, models, spec.Model, mat, glow, castShadows: true, layer: 0);
            AddCapsule(root, spec.Radius, spec.Height);
            var light = root.AddComponent<ArenaLightSource>();
            light.color = spec.Color;
            light.intensity = spec.Intensity;
            light.range = spec.Range;
            light.height = spec.LightHeight;
            light.haze = 0.025f;
            light.flicker = spec.Flicker;
            light.flickerSpeed = 7f;
            return SavePrefab(root, $"{prefabFolder}/{spec.Model}.prefab");
        }

        /// <summary>Small props: many per arena, drawn instanced by ArenaDecorationRenderer, no colliders, no shadows.</summary>
        public static GameObject BuildSmallProp(string models, string model, Material mat, Material glow, string prefabFolder)
        {
            GameObject root = new GameObject(model);
            Mesh mesh = LoadMesh(models, model);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = MaterialsFor(models, model, mesh, mat, glow);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return SavePrefab(root, $"{prefabFolder}/{model}.prefab");
        }

        public static Mesh AddVisuals(GameObject root, string models, string model, Material mat, Material glow,
            bool castShadows, int layer)
        {
            var visuals = new GameObject("Visuals") { layer = layer };
            visuals.transform.SetParent(root.transform, false);
            Mesh mesh = LoadMesh(models, model);
            visuals.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visuals.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = MaterialsFor(models, model, mesh, mat, glow);
            renderer.shadowCastingMode = castShadows
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            return mesh;
        }

        public static GameObject SavePrefab(GameObject root, string path)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void AddCapsule(GameObject root, float radius, float height)
        {
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = new Vector3(0f, height * 0.5f, 0f);
        }

        private static Mesh LoadMesh(string models, string model)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath($"{models}/{model}_Main.obj"))
            {
                if (asset is Mesh mesh)
                    return mesh;
            }

            throw new FileNotFoundException($"No mesh in {models}/{model}_Main.obj: export it from Blender first.");
        }

        // Submesh order follows the OBJ usemtl order: "palette" first, "palette_glow" when the model glows.
        private static Material[] MaterialsFor(string models, string model, Mesh mesh, Material mat, Material glow)
        {
            string[] lines = File.ReadAllLines($"{models}/{model}_Main.obj");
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
    }
}
