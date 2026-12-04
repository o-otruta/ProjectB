using System.Collections.Generic;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Sprint 19.7.2: soft darkening of the ground around obstacle bases, baked once per arena into an R8
    /// texture that ProjectB/ArenaGround samples by world XZ (_GroundOcclusion, _GroundOcclusionRect).
    /// With grass patches, the second channel stores the scatter pattern's coverage at the same coordinates.
    /// </summary>
    public static class GroundOcclusionMap
    {
        private static readonly int MapId = Shader.PropertyToID("_GroundOcclusion");
        private static readonly int RectId = Shader.PropertyToID("_GroundOcclusionRect");

        /// <param name="innerFraction">Radius fraction that gets the full <paramref name="darkest"/> value.</param>
        /// <param name="outerFraction">Radius multiple where the darkening has faded out.</param>
        public static Texture2D Bake(float arenaSize, IReadOnlyList<Vector3> positions, IReadOnlyList<float> radii,
            int resolution, float darkest, float innerFraction, float outerFraction,
            GrassScatterPattern grass = default, Vector2? grassOffset = null)
        {
            resolution = Mathf.Clamp(resolution, 16, 2048);
            byte[] pixels = BakePixels(arenaSize, positions, radii, resolution, darkest, innerFraction, outerFraction);
            TextureFormat format = TextureFormat.R8;
            if (grass.Enabled && grassOffset is Vector2 offset && SystemInfo.SupportsTextureFormat(TextureFormat.RG16))
            {
                pixels = PackGrassCoverage(pixels, resolution, arenaSize, grass, offset);
                format = TextureFormat.RG16;
            }
            var texture = new Texture2D(resolution, resolution, format, false, true)
            {
                name = "Ground Occlusion",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(false, true);
            return texture;
        }

        private static byte[] PackGrassCoverage(byte[] occlusion, int resolution, float arenaSize,
            GrassScatterPattern pattern, Vector2 offset)
        {
            var pixels = new byte[occlusion.Length * 2];
            float texel = arenaSize / resolution;
            float origin = -arenaSize * 0.5f + texel * 0.5f;
            for (int z = 0; z < resolution; z++)
            {
                float worldZ = origin + z * texel;
                for (int x = 0; x < resolution; x++)
                {
                    float coverage = pattern.Acceptance(pattern.Noise(origin + x * texel, worldZ, offset.x, offset.y));
                    int i = z * resolution + x;
                    pixels[i * 2] = occlusion[i];
                    pixels[i * 2 + 1] = (byte)Mathf.RoundToInt(coverage * 255f);
                }
            }
            return pixels;
        }

        /// <summary>Row-major R8 texels, row 0 at world z = -arenaSize / 2.</summary>
        public static byte[] BakePixels(float arenaSize, IReadOnlyList<Vector3> positions, IReadOnlyList<float> radii,
            int resolution, float darkest, float innerFraction, float outerFraction)
        {
            var pixels = new byte[resolution * resolution];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 255;

            float half = arenaSize * 0.5f;
            float texel = arenaSize / resolution;
            for (int o = 0; o < positions.Count; o++)
            {
                Vector3 p = positions[o];
                float inner = radii[o] * innerFraction;
                float outer = Mathf.Max(inner + texel, radii[o] * outerFraction);
                int minX = Mathf.Max(0, Mathf.FloorToInt((p.x - outer + half) / texel));
                int maxX = Mathf.Min(resolution - 1, Mathf.CeilToInt((p.x + outer + half) / texel));
                int minY = Mathf.Max(0, Mathf.FloorToInt((p.z - outer + half) / texel));
                int maxY = Mathf.Min(resolution - 1, Mathf.CeilToInt((p.z + outer + half) / texel));
                for (int y = minY; y <= maxY; y++)
                {
                    float wz = (y + 0.5f) * texel - half;
                    for (int x = minX; x <= maxX; x++)
                    {
                        float wx = (x + 0.5f) * texel - half;
                        float d = Mathf.Sqrt((wx - p.x) * (wx - p.x) + (wz - p.z) * (wz - p.z));
                        if (d >= outer) continue;
                        float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, outer, d));
                        byte value = (byte)Mathf.RoundToInt(Mathf.Lerp(darkest, 1f, t) * 255f);
                        int index = y * resolution + x;
                        if (value < pixels[index]) pixels[index] = value;
                    }
                }
            }
            return pixels;
        }

        public static void Bind(Texture2D map, float arenaSize)
        {
            float half = arenaSize * 0.5f;
            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalVector(RectId, map != null
                ? new Vector4(-half, -half, 1f / arenaSize, 1f / arenaSize)
                : Vector4.zero);
        }

        public static void Unbind() => Shader.SetGlobalVector(RectId, Vector4.zero);
    }
}
