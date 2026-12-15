using System.Collections.Generic;
using System.IO;
using System.Text;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Bakes the emission masks that let <see cref="GlowSubmeshMerge"/> draw an enemy in one call (backlog 59). A voxel
    /// palette is a strip of colours; the glow submesh of a model samples a few of them. The mask is that palette with
    /// every colour no glow face uses turned black, and it becomes the glow material's emission map. The glow faces look
    /// as before (they only sample glow colours), and the body material with this emission lights only them.
    /// <para>
    /// Only the glow materials of non-boss enemies are baked, over every prefab that uses them. A colour that one
    /// model uses on a glow face and another on a body face would make that body glow, so such a material is left
    /// alone and reported; its enemies keep two draws. Run after a new enemy model or palette:
    /// ProjectB → Art → Bake Enemy Glow Masks.
    /// </para>
    /// The same pass marks the enemies' models for <see cref="VoxelGlowSubmeshPostprocessor"/>, which gives them the
    /// one-draw layout on import.
    /// </summary>
    public static class GlowMaskBaker
    {
        private const string PrefabsRoot = "Assets/_Prefabs";
        private const string EnemiesRoot = "Assets/_Prefabs/Enemies";
        private const string MaskSuffix = "_glow_mask";

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

        /// <summary>The faces of one glow material: palette texels used by glow faces and by body faces.</summary>
        public sealed class GlowUse
        {
            public Material Glow;
            public Texture2D Palette;
            public readonly HashSet<int> GlowTexels = new HashSet<int>();
            public readonly HashSet<int> BodyTexels = new HashSet<int>();
            public readonly HashSet<string> Prefabs = new HashSet<string>();

            public bool HasConflict
            {
                get
                {
                    foreach (int texel in GlowTexels)
                    {
                        if (BodyTexels.Contains(texel)) return true;
                    }
                    return false;
                }
            }
        }

        [MenuItem("ProjectB/Art/Bake Enemy Glow Masks")]
        public static void BakeMenu() => Debug.Log(Bake());

        /// <summary>Bakes and assigns every enemy glow mask; returns a report.</summary>
        public static string Bake()
        {
            var report = new StringBuilder("Enemy glow masks:\n");
            foreach (GlowUse use in Analyze().Values)
            {
                if (use.HasConflict)
                {
                    report.AppendLine($"  SKIPPED {use.Glow.name}: a palette colour is both glow and body ({string.Join(", ", use.Prefabs)})");
                    continue;
                }

                Texture2D mask = WriteMask(use);
                if (mask == null)
                {
                    report.AppendLine($"  SKIPPED {use.Glow.name}: palette is not a PNG asset");
                    continue;
                }

                if (use.Glow.GetTexture(EmissionMapId) != mask)
                {
                    use.Glow.SetTexture(EmissionMapId, mask);
                    EditorUtility.SetDirty(use.Glow);
                }
                report.AppendLine($"  {use.Glow.name}: {use.GlowTexels.Count} glow colours -> {AssetDatabase.GetAssetPath(mask)}");
            }
            AssetDatabase.SaveAssets();
            report.AppendLine($"  {MarkEnemyModels()} enemy models newly marked for the one-draw layout");
            return report.ToString();
        }

        /// <summary>
        /// Marks every glow model a non-boss enemy shows (body, flipbook frames, poses) for the one-draw import layout,
        /// and reimports it. Returns how many were newly marked.
        /// </summary>
        public static int MarkEnemyModels()
        {
            int marked = 0;
            foreach (string path in EnemyModelPaths())
            {
                var importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null || importer.userData == VoxelGlowSubmeshPostprocessor.Marker) continue;
                importer.userData = VoxelGlowSubmeshPostprocessor.Marker;
                importer.SaveAndReimport();
                marked++;
            }
            return marked;
        }

        /// <summary>OBJ files of the glow meshes that non-boss enemy prefabs reference.</summary>
        public static SortedSet<string> EnemyModelPaths()
        {
            var paths = new SortedSet<string>();
            foreach (GameObject prefab in LoadPrefabs(EnemiesRoot))
            {
                if (!IsMergedEnemy(prefab)) continue;
                foreach (Mesh mesh in ReferencedGlowMeshes(prefab))
                {
                    string path = AssetDatabase.GetAssetPath(mesh);
                    if (path.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase)) paths.Add(path);
                }
            }
            return paths;
        }

        /// <summary>A pooled non-boss enemy with at least one body + glow renderer: what EnemyBase merges.</summary>
        public static bool IsMergedEnemy(GameObject prefab)
        {
            if (prefab.GetComponentInChildren<ProjectB.Enemies.BossBase>(true) != null) return false;
            if (prefab.GetComponentInChildren<ProjectB.Enemies.EnemyBase>(true) == null) return false;
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (TryGetPair(renderer, out _, out _)) return true;
            }
            return false;
        }

        /// <summary>Glow materials of non-boss enemies, with the texels every prefab using them samples.</summary>
        public static Dictionary<Material, GlowUse> Analyze()
        {
            var enemyGlows = new HashSet<Material>();
            foreach (GameObject prefab in LoadPrefabs(EnemiesRoot))
            {
                if (!IsMergedEnemy(prefab)) continue;
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (TryGetPair(renderer, out _, out Material glow)) enemyGlows.Add(glow);
                }
            }

            var uses = new Dictionary<Material, GlowUse>();
            foreach (string path in PrefabPaths(PrefabsRoot))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                var pairs = new List<(MeshRenderer renderer, Material glow)>();
                foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (TryGetPair(renderer, out _, out Material glow) && enemyGlows.Contains(glow)) pairs.Add((renderer, glow));
                }
                if (pairs.Count == 0) continue;

                // Animation frames and poses are swapped onto the renderer later. With one glow material in the
                // prefab every glow mesh it references is that material's; with several, only the renderers' own.
                bool oneGlow = true;
                for (int i = 1; i < pairs.Count; i++) oneGlow &= pairs[i].glow == pairs[0].glow;
                List<Mesh> referenced = oneGlow ? ReferencedGlowMeshes(prefab) : null;

                foreach ((MeshRenderer renderer, Material glow) in pairs)
                {
                    if (!uses.TryGetValue(glow, out GlowUse use))
                    {
                        use = new GlowUse { Glow = glow, Palette = glow.GetTexture(BaseMapId) as Texture2D };
                        uses.Add(glow, use);
                    }
                    use.Prefabs.Add(prefab.name);
                    AddTexels(use, renderer.GetComponent<MeshFilter>()?.sharedMesh);
                    if (referenced != null)
                    {
                        foreach (Mesh mesh in referenced) AddTexels(use, mesh);
                    }
                }
            }
            return uses;
        }

        /// <summary>The mask pixel by pixel: the palette colour on glow texels, black elsewhere.</summary>
        public static Color32[] ExpectedMask(GlowUse use, Color32[] palette)
        {
            var mask = new Color32[palette.Length];
            for (int i = 0; i < palette.Length; i++)
            {
                mask[i] = use.GlowTexels.Contains(i) ? palette[i] : new Color32(0, 0, 0, 255);
            }
            return mask;
        }

        /// <summary>Pixels of a PNG asset as stored (no import conversion), bottom row first.</summary>
        public static Color32[] ReadPixels(Texture texture, out int width, out int height)
        {
            width = height = 0;
            string path = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) return null;
            var readable = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!readable.LoadImage(File.ReadAllBytes(path))) return null;
                width = readable.width;
                height = readable.height;
                return readable.GetPixels32();
            }
            finally
            {
                Object.DestroyImmediate(readable);
            }
        }

        public static string MaskPath(Texture palette)
        {
            string path = AssetDatabase.GetAssetPath(palette);
            return Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + MaskSuffix + ".png")
                .Replace('\\', '/');
        }

        public static bool TryGetPair(Renderer renderer, out Material body, out Material glow)
        {
            body = glow = null;
            if (renderer == null) return false;
            Material[] materials = renderer.sharedMaterials;
            if (materials.Length != 2 || materials[0] == null || materials[1] == null) return false;
            if (!materials[1].IsKeywordEnabled(GlowSubmeshMerge.EmissionKeyword) ||
                materials[0].IsKeywordEnabled(GlowSubmeshMerge.EmissionKeyword) ||
                materials[0].shader != materials[1].shader ||
                materials[0].GetTexture(BaseMapId) == null ||
                materials[0].GetTexture(BaseMapId) != materials[1].GetTexture(BaseMapId))
            {
                return false;
            }
            body = materials[0];
            glow = materials[1];
            return true;
        }

        /// <summary>Every two-submesh mesh the prefab's components reference (renderers, flipbook frames, poses).</summary>
        public static List<Mesh> ReferencedGlowMeshes(GameObject prefab)
        {
            var meshes = new List<Mesh>();
            foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            {
                if (component == null) continue;
                var serialized = new SerializedObject(component);
                SerializedProperty property = serialized.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                    if (property.objectReferenceValue is Mesh mesh && mesh.subMeshCount == 2 && !meshes.Contains(mesh))
                    {
                        meshes.Add(mesh);
                    }
                }
            }
            return meshes;
        }

        private static void AddTexels(GlowUse use, Mesh mesh)
        {
            if (mesh == null || mesh.subMeshCount != 2 || use.Palette == null) return;
            int width = use.Palette.width;
            int height = use.Palette.height;
            var uvs = new List<Vector2>();
            mesh.GetUVs(0, uvs);
            if (uvs.Count == 0) return;

            SubMeshDescriptor glowRange = mesh.GetSubMesh(1);
            int[] glowIndices = mesh.GetIndices(1);
            int[] bodyIndices = mesh.GetIndices(0);
            SubMeshDescriptor bodyRange = mesh.GetSubMesh(0);
            for (int i = 0; i < bodyIndices.Length; i++)
            {
                // Submesh 0 may already cover the glow faces (the import layout): those are not body faces.
                int bufferIndex = bodyRange.indexStart + i;
                if (bufferIndex >= glowRange.indexStart && bufferIndex < glowRange.indexStart + glowRange.indexCount) continue;
                use.BodyTexels.Add(Texel(uvs[bodyIndices[i]], width, height));
            }
            for (int i = 0; i < glowIndices.Length; i++)
            {
                use.GlowTexels.Add(Texel(uvs[glowIndices[i]], width, height));
            }
        }

        private static int Texel(Vector2 uv, int width, int height)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt(uv.x * width), 0, width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(uv.y * height), 0, height - 1);
            return y * width + x;
        }

        private static Texture2D WriteMask(GlowUse use)
        {
            Color32[] palette = ReadPixels(use.Palette, out int width, out int height);
            if (palette == null) return null;
            string maskPath = MaskPath(use.Palette);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(ExpectedMask(use, palette));
                texture.Apply();
                byte[] png = texture.EncodeToPNG();
                if (!File.Exists(maskPath) || !SameBytes(File.ReadAllBytes(maskPath), png))
                {
                    File.WriteAllBytes(maskPath, png);
                }
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(maskPath, ImportAssetOptions.ForceSynchronousImport);
            CopyImportSettings(AssetDatabase.GetAssetPath(use.Palette), maskPath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
        }

        /// <summary>The mask is sampled exactly like the palette: same colour space, filter, wrap and format.</summary>
        private static void CopyImportSettings(string palettePath, string maskPath)
        {
            var source = (TextureImporter)AssetImporter.GetAtPath(palettePath);
            var target = (TextureImporter)AssetImporter.GetAtPath(maskPath);
            if (source == null || target == null) return;

            var settings = new TextureImporterSettings();
            source.ReadTextureSettings(settings);
            target.SetTextureSettings(settings);
            target.SetPlatformTextureSettings(source.GetDefaultPlatformTextureSettings());
            foreach (string platform in new[] { "Standalone", "Android", "WebGL" })
            {
                TextureImporterPlatformSettings platformSettings = source.GetPlatformTextureSettings(platform);
                platformSettings.name = platform;
                target.SetPlatformTextureSettings(platformSettings);
            }
            target.SaveAndReimport();
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static IEnumerable<GameObject> LoadPrefabs(string root)
        {
            foreach (string path in PrefabPaths(root))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) yield return prefab;
            }
        }

        private static IEnumerable<string> PrefabPaths(string root)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { root }))
            {
                yield return AssetDatabase.GUIDToAssetPath(guid);
            }
        }
    }
}
