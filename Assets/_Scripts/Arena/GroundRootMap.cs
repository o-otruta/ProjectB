using System.Collections.Generic;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>Paints thin roots into a sparse atlas once, then the ground samples only occupied cells.</summary>
    internal sealed class GroundRootMap
    {
        private const int CellPixels = 64;
        private const int PagePixels = CellPixels + 2;
        private const float CellMetres = 2f;
        private const float TexelMetres = CellMetres / CellPixels;
        private static readonly int CellsId = Shader.PropertyToID("_GroundRootCells");
        private static readonly int AtlasId = Shader.PropertyToID("_GroundRootAtlas");
        private static readonly int LayoutId = Shader.PropertyToID("_GroundRootLayout");

        private readonly Dictionary<Vector2Int, byte[]> tiles = new();
        private readonly GroundDetailConfig config;
        private readonly System.Random random;
        private readonly float halfArena;
        private readonly int cellsPerSide;
        private Texture2D lookup;
        private Texture2D atlas;

        public GroundRootMap(GroundDetailConfig config, float arenaSize, int seed)
        {
            this.config = config;
            halfArena = arenaSize * 0.5f;
            cellsPerSide = Mathf.CeilToInt(arenaSize / CellMetres);
            random = new System.Random(unchecked(seed ^ 0x27F6A417));
        }

        public void Add(GameObject prefab, Vector3 world)
        {
            if (System.Array.IndexOf(config.RootPrefabs, prefab) < 0 || random.NextDouble() >= config.RootChance) return;

            Vector2 trunk = new(world.x + halfArena, world.z + halfArena);
            int count = random.Next(config.RootCount.x, config.RootCount.y + 1);
            float yaw = (float)random.NextDouble() * 2f * Mathf.PI;
            for (int i = 0; i < count; i++)
            {
                float angle = yaw + (i + ((float)random.NextDouble() - 0.5f) * 0.45f) * Mathf.PI * 2f / count;
                Vector2 forward = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 side = new(-forward.y, forward.x);
                float length = Mathf.Lerp(config.RootLength.x, config.RootLength.y, (float)random.NextDouble());
                float bend = config.RootBend * (2f * (float)random.NextDouble() - 1f);
                Vector2 start = trunk + forward * config.RootStart;
                Vector2 middle = start + forward * (length * 0.46f) + side * (bend * 0.24f);
                Vector2 tip = start + forward * length + side * bend;
                float halfWidth = config.RootWidth * 0.5f;
                PaintSegment(start, middle, halfWidth, halfWidth * 0.67f, 1f, 0.78f);
                PaintSegment(middle, tip, halfWidth * 0.67f, halfWidth * 0.18f, 0.78f, 0.16f);
            }
        }

        private void PaintSegment(Vector2 start, Vector2 end, float startRadius, float endRadius,
            float startOpacity, float endOpacity)
        {
            Vector2 edge = end - start;
            float inverseLengthSquared = 1f / Mathf.Max(edge.sqrMagnitude, 1e-6f);
            Vector2 pad = Vector2.one * (startRadius + TexelMetres);
            Vector2 min = (Vector2.Min(start, end) - pad) / TexelMetres;
            Vector2 max = (Vector2.Max(start, end) + pad) / TexelMetres;
            int last = cellsPerSide * CellPixels - 1;
            for (int y = Mathf.Max(0, Mathf.FloorToInt(min.y)); y <= Mathf.Min(last, Mathf.FloorToInt(max.y)); y++)
            {
                for (int x = Mathf.Max(0, Mathf.FloorToInt(min.x)); x <= Mathf.Min(last, Mathf.FloorToInt(max.x)); x++)
                {
                    Vector2 point = new((x + 0.5f) * TexelMetres, (y + 0.5f) * TexelMetres);
                    float t = Mathf.Clamp01(Vector2.Dot(point - start, edge) * inverseLengthSquared);
                    float distance = Vector2.Distance(point, start + edge * t);
                    float radius = Mathf.Lerp(startRadius, endRadius, t);
                    float coverage = Mathf.Clamp01((radius - distance) / TexelMetres + 0.5f);
                    byte ink = (byte)Mathf.RoundToInt(255f * coverage * Mathf.Lerp(startOpacity, endOpacity, t));
                    if (ink > 0) SetInk(x, y, ink);
                }
            }
        }

        private void SetInk(int x, int y, byte ink)
        {
            Vector2Int cell = new(x / CellPixels, y / CellPixels);
            if (!tiles.TryGetValue(cell, out byte[] page))
            {
                page = new byte[CellPixels * CellPixels];
                tiles.Add(cell, page);
            }
            int index = (y % CellPixels) * CellPixels + x % CellPixels;
            if (ink > page[index]) page[index] = ink;
        }

        private byte InkAt(int x, int y)
        {
            if (x < 0 || y < 0 || !tiles.TryGetValue(new Vector2Int(x / CellPixels, y / CellPixels), out byte[] page))
                return 0;
            return page[(y % CellPixels) * CellPixels + x % CellPixels];
        }

        public void Bind()
        {
            if (tiles.Count == 0) return;

            int maxPagesPerSide = Mathf.Min(255, SystemInfo.maxTextureSize / PagePixels);
            if (maxPagesPerSide == 0 || tiles.Count > maxPagesPerSide * maxPagesPerSide)
            {
                tiles.Clear();
                return;
            }
            int columns = Mathf.Min(maxPagesPerSide, Mathf.CeilToInt(Mathf.Sqrt(tiles.Count)));
            int rows = Mathf.CeilToInt(tiles.Count / (float)columns);
            int width = columns * PagePixels;
            int height = rows * PagePixels;
            var lookupPixels = new Color32[cellsPerSide * cellsPerSide];
            var atlasPixels = new byte[width * height];
            int index = 0;
            foreach (var entry in tiles)
            {
                int column = index % columns;
                int row = index / columns;
                lookupPixels[entry.Key.y * cellsPerSide + entry.Key.x] = new Color32((byte)(column + 1), (byte)row, 0, 0);
                CopyPage(entry.Key, entry.Value, atlasPixels, width, column * PagePixels, row * PagePixels);
                index++;
            }
            tiles.Clear();

            lookup = new Texture2D(cellsPerSide, cellsPerSide, TextureFormat.RGBA32, false, true)
                { name = "Arena Root Cells", filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            lookup.SetPixelData(lookupPixels, 0);
            lookup.Apply(false, true);
            atlas = new Texture2D(width, height, TextureFormat.R8, false, true)
                { name = "Arena Root Atlas", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            atlas.SetPixelData(atlasPixels, 0);
            atlas.Apply(false, true);
            Shader.SetGlobalTexture(CellsId, lookup);
            Shader.SetGlobalTexture(AtlasId, atlas);
            Shader.SetGlobalVector(LayoutId, new Vector4(halfArena, cellsPerSide, 1f / width, 1f / height));
        }

        private void CopyPage(Vector2Int cell, byte[] source, byte[] destination, int stride, int x, int y)
        {
            // A one-texel border borrows the neighbouring cell's ink so bilinear sampling can cross page boundaries.
            int worldX = cell.x * CellPixels;
            int worldY = cell.y * CellPixels;
            for (int line = 0; line < CellPixels; line++)
            {
                int output = (y + line + 1) * stride + x;
                System.Buffer.BlockCopy(source, line * CellPixels, destination, output + 1, CellPixels);
                destination[output] = InkAt(worldX - 1, worldY + line);
                destination[output + PagePixels - 1] = InkAt(worldX + CellPixels, worldY + line);
            }
            for (int column = 0; column < PagePixels; column++)
            {
                destination[y * stride + x + column] = InkAt(worldX + column - 1, worldY - 1);
                destination[(y + PagePixels - 1) * stride + x + column] = InkAt(worldX + column - 1, worldY + CellPixels);
            }
        }

        public void Release()
        {
            if (atlas == null) return;
            if (Shader.GetGlobalTexture(AtlasId) == atlas)
            {
                Shader.SetGlobalVector(LayoutId, Vector4.zero);
                Shader.SetGlobalTexture(CellsId, null);
                Shader.SetGlobalTexture(AtlasId, null);
            }
            if (Application.isPlaying)
            {
                Object.Destroy(lookup);
                Object.Destroy(atlas);
            }
            else
            {
                Object.DestroyImmediate(lookup);
                Object.DestroyImmediate(atlas);
            }
            lookup = null;
            atlas = null;
        }
    }
}
