using System.Collections.Generic;
using System.IO;
using ProjectB.Data.Enemies;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace ProjectB.EditorScripts
{
    public static class EnemyDeathColorBaker
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [MenuItem("ProjectB/Rendering/Bake Enemy Death Colors")]
        public static void Bake()
        {
            var textures = new Dictionary<Texture2D, (Color32[] pixels, int width, int height)>();
            var bins = new Dictionary<int, (float weight, Vector3 sum)>();
            foreach (string guid in AssetDatabase.FindAssets("t:EnemyData", new[] { "Assets/_ScriptableObjects" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<EnemyData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data == null || data.modelPrefab == null) continue;

                bins.Clear();
                Transform visuals = data.modelPrefab.transform.Find("Visuals");
                if (visuals == null) visuals = data.modelPrefab.transform;
                foreach (MeshRenderer renderer in visuals.GetComponentsInChildren<MeshRenderer>())
                {
                    Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (!renderer.enabled || mesh == null) continue;
                    SampleMesh(mesh, renderer.sharedMaterials, textures, bins);
                }

                float bestWeight = 0f;
                Color dominant = data.deathColor;
                foreach (var bin in bins.Values)
                {
                    if (bin.weight <= bestWeight) continue;
                    bestWeight = bin.weight;
                    Vector3 mean = bin.sum / bin.weight;
                    dominant = new Color(mean.x, mean.y, mean.z);
                }

                if (bestWeight == 0f || data.deathColor == dominant) continue;
                Undo.RecordObject(data, "Bake enemy death color");
                data.deathColor = dominant;
                EditorUtility.SetDirty(data);
            }

            AssetDatabase.SaveAssets();
        }

        private static void SampleMesh(Mesh mesh, Material[] materials, Dictionary<Texture2D, (Color32[] pixels, int width, int height)> textures,
            Dictionary<int, (float weight, Vector3 sum)> bins)
        {
            using var read = MeshUtility.AcquireReadOnlyMeshData(mesh);
            Mesh.MeshData data = read[0];
            using var vertices = new NativeArray<Vector3>(data.vertexCount, Allocator.Temp);
            using var uvs = new NativeArray<Vector2>(data.vertexCount, Allocator.Temp);
            using var colors = new NativeArray<Color32>(data.vertexCount, Allocator.Temp);
            bool hasUv = data.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0);
            bool hasColor = data.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color);
            data.GetVertices(vertices);
            if (hasUv) data.GetUVs(0, uvs);
            if (hasColor) data.GetColors(colors);

            for (int sub = 0; sub < Mathf.Min(data.subMeshCount, materials.Length); sub++)
            {
                Material material = materials[sub];
                if (material == null || material.name.EndsWith("_Glow_Mat", System.StringComparison.Ordinal)) continue;
                Color tint = material.HasProperty(BaseColor) ? material.GetColor(BaseColor) : Color.white;
                Texture2D texture = hasUv ? material.mainTexture as Texture2D : null;
                (Color32[] pixels, int width, int height) sample = default;
                if (texture != null && !textures.TryGetValue(texture, out sample))
                {
                    sample = ReadPixels(texture);
                    textures.Add(texture, sample);
                }

                using var indices = new NativeArray<int>(data.GetSubMesh(sub).indexCount, Allocator.Temp);
                data.GetIndices(indices, sub, applyBaseVertex: true);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    float area = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).magnitude;
                    Color color = tint;
                    if (sample.pixels != null)
                    {
                        Vector2 uv = (uvs[a] + uvs[b] + uvs[c]) / 3f;
                        int x = Mathf.Min(Mathf.FloorToInt(Mathf.Clamp01(uv.x) * sample.width), sample.width - 1);
                        int y = Mathf.Min(Mathf.FloorToInt(Mathf.Clamp01(uv.y) * sample.height), sample.height - 1);
                        color *= sample.pixels[y * sample.width + x];
                    }
                    if (hasColor) color *= (Color)colors[a];
                    Add(bins, color, area);
                }
            }
        }

        private static void Add(Dictionary<int, (float weight, Vector3 sum)> bins, Color color, float weight)
        {
            if (color.a < 0.5f || weight <= 0f) return;
            Color32 pixel = color;
            int key = ((pixel.r >> 4) << 8) | ((pixel.g >> 4) << 4) | (pixel.b >> 4);
            bins.TryGetValue(key, out var bin);
            bins[key] = (bin.weight + weight, bin.sum + new Vector3(color.r, color.g, color.b) * weight);
        }

        private static (Color32[] pixels, int width, int height) ReadPixels(Texture2D texture)
        {
            if (texture.isReadable) return (texture.GetPixels32(), texture.width, texture.height);

            string path = AssetDatabase.GetAssetPath(texture);
            if (!File.Exists(path)) return default;

            var copy = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                return copy.LoadImage(File.ReadAllBytes(path)) ? (copy.GetPixels32(), copy.width, copy.height) : default;
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
        }
    }
}
