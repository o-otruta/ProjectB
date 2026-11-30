using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Sprint 19.7.2: soft darkening of the ground around obstacle bases, baked once per arena into an R8
    /// texture that ProjectB/ArenaGround samples by world XZ (_GroundOcclusion, _GroundOcclusionRect).
    /// </summary>
    public static class GroundOcclusionMap
    {
        private static readonly int MapId = Shader.PropertyToID("_GroundOcclusion");
        private static readonly int RectId = Shader.PropertyToID("_GroundOcclusionRect");

        /// <param name="innerFraction">Radius fraction that gets the full <paramref name="darkest"/> value.</param>
        /// <param name="outerFraction">Radius multiple where the darkening has faded out.</param>
        public static Texture2D Bake(float arenaSize, IReadOnlyList<Vector3> positions, IReadOnlyList<float> radii,
            int resolution, float darkest, float innerFraction, float outerFraction)
        {
            resolution = Mathf.Clamp(resolution, 16, 2048);
            byte[] pixels = BakePixels(arenaSize, positions, radii, resolution, darkest, innerFraction, outerFraction);
            var texture = new Texture2D(resolution, resolution, TextureFormat.R8, false, true)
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
