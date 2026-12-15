using System;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>Seeded, walkable lakes. The floor and prop placement read the same stepped shoreline.</summary>
    internal sealed class FrozenLakeMap : IDisposable
    {
        private const float CellSize = 0.25f;
        private static readonly int MaskId = Shader.PropertyToID("_FrozenLakes");
        private static readonly int RectId = Shader.PropertyToID("_FrozenLakeRect");
        private readonly Texture2D texture;
        private readonly byte[] ink;
        private readonly int size;
        private readonly float halfSize;
        private readonly float texelsPerMetre;
        public int Count { get; }

        public FrozenLakeMap(ArenaConfig config, int seed, Vector2 lawnOffset)
        {
            float arenaSize = config.ArenaSize;
            halfSize = arenaSize * 0.5f;
            size = Mathf.Min(2048, Mathf.CeilToInt(arenaSize / CellSize));
            texelsPerMetre = size / arenaSize;
            float spacing = Mathf.Max(1f, config.FrozenLakeSpacing);
            float maxRadius = Mathf.Clamp(config.FrozenLakeRadii.y, CellSize, spacing * 0.34f);
            float minRadius = Mathf.Clamp(config.FrozenLakeRadii.x, CellSize, maxRadius);
            texture = new Texture2D(size, size, TextureFormat.R8, false, true)
            {
                name = "Frozen lake shores",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            ink = new byte[size * size];
            // Keep a strip of ground between neighbouring lakes, even at the widest stretch of their shores.
            var rng = new System.Random(unchecked(seed * 53 + 7309));
            GrassScatterPattern lawn = config.ResolveGrassPattern();
            int grid = Mathf.FloorToInt(arenaSize / spacing);
            for (int z = 0; z < grid; z++)
            for (int x = 0; x < grid; x++)
            {
                Vector2 middle = new((x + 0.5f - grid * 0.5f) * spacing, (z + 0.5f - grid * 0.5f) * spacing);
                Vector2 center = middle + new Vector2(Range(-0.15f, 0.15f), Range(-0.15f, 0.15f)) * spacing;
                float radius = Range(minRadius, maxRadius);
                if (center.magnitude < config.SafeZoneRadius + radius ||
                    lawn.Acceptance(lawn.Noise(center.x, center.y, lawnOffset.x, lawnOffset.y)) < 0.37f)
                    continue;

                float angle = Range(0f, Mathf.PI * 2f);
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                float minor = radius * Range(0.62f, 0.86f);
                float reach = radius * 1.16f;
                int left = Mathf.Max(0, Index(center.x - reach));
                int bottom = Mathf.Max(0, Index(center.y - reach));
                int right = Mathf.Min(size - 1, Index(center.x + reach));
                int top = Mathf.Min(size - 1, Index(center.y + reach));
                float phase = Range(0f, 500f);
                for (int iy = bottom; iy <= top; iy++)
                for (int ix = left; ix <= right; ix++)
                {
                    float dx = (ix + 0.5f) / texelsPerMetre - halfSize - center.x;
                    float dz = (iy + 0.5f) / texelsPerMetre - halfSize - center.y;
                    float u = (dx * cos + dz * sin) / radius;
                    float v = (dz * cos - dx * sin) / minor;
                    float distance = Mathf.Sqrt(u * u + v * v);
                    float shore = 0.83f + Mathf.PerlinNoise(dx * 0.38f + phase, dz * 0.38f + phase) * 0.32f;
                    if (distance >= shore) continue;
                    byte value = (byte)Mathf.Clamp(Mathf.RoundToInt((shore - distance) * 2300f), 1, 255);
                    int at = ix + iy * size;
                    if (value > ink[at]) ink[at] = value;
                }
                Count++;
            }
            texture.SetPixelData(ink, 0);
            texture.Apply(false, true);
            Shader.SetGlobalTexture(MaskId, texture);
            Shader.SetGlobalVector(RectId, new Vector4(-halfSize, -halfSize, 1f / arenaSize, 1f / arenaSize));

            float Range(float min, float max) => Mathf.Lerp(min, max, (float)rng.NextDouble());
        }

        public bool Contains(float x, float z)
        {
            int px = Index(x);
            int pz = Index(z);
            return (uint)px < (uint)size && (uint)pz < (uint)size && ink[px + pz * size] != 0;
        }

        public bool Overlaps(float x, float z, float radius)
        {
            for (int iz = Mathf.Max(0, Index(z - radius)); iz <= Mathf.Min(size - 1, Index(z + radius)); iz++)
            for (int ix = Mathf.Max(0, Index(x - radius)); ix <= Mathf.Min(size - 1, Index(x + radius)); ix++)
            {
                if (ink[iz * size + ix] != 0) return true;
            }
            return false;
        }

        private int Index(float metres) => Mathf.FloorToInt((metres + halfSize) * texelsPerMetre);

        public void Dispose()
        {
            if (Shader.GetGlobalTexture(MaskId) == texture)
            {
                Shader.SetGlobalVector(RectId, Vector4.zero);
                Shader.SetGlobalTexture(MaskId, null);
            }
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
