using System.Collections.Generic;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Paints roots at the base of trees and columns, and fallen sticks around them, into a sparse atlas once; the
    /// ground samples only occupied cells and shades the ink as a low relief (ArenaGround, RootInk).
    /// </summary>
    internal sealed class GroundRootMap
    {
        // One-metre cells of 24 texels (4.2 cm) keep the atlas to the inked ground: ~3 MB on the swamp.
        private const int CellPixels = 24;
        private const int PagePixels = CellPixels + 2;
        private const float CellMetres = 1f;
        private const float TexelMetres = CellMetres / CellPixels;
        private const float HalfTexel = TexelMetres * 0.5f;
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
            Vector2 pivot = new(world.x + halfArena, world.z + halfArena);
            if (config.Roots != null)
            {
                foreach (GroundDetailConfig.RootSource source in config.Roots)
                {
                    if (source?.Prefabs == null || System.Array.IndexOf(source.Prefabs, prefab) < 0) continue;
                    if (random.NextDouble() < source.Chance) AddRoots(source, pivot);
                }
            }
            if (config.Sticks != null)
            {
                foreach (GroundDetailConfig.StickSource source in config.Sticks)
                {
                    if (source?.Prefabs == null || System.Array.IndexOf(source.Prefabs, prefab) < 0) continue;
                    if (random.NextDouble() < source.Chance) AddSticks(source, pivot);
                }
            }
        }

        private float Range(Vector2 range) => Mathf.Lerp(range.x, range.y, (float)random.NextDouble());

        private float Signed() => 2f * (float)random.NextDouble() - 1f;

        private void AddRoots(GroundDetailConfig.RootSource source, Vector2 pivot)
        {
            int count = random.Next(source.Count.x, source.Count.y + 1);
            float yaw = (float)random.NextDouble() * 2f * Mathf.PI;
            for (int i = 0; i < count; i++)
            {
                float angle = yaw + (i + Signed() * 0.25f) * Mathf.PI * 2f / count;
                Vector2 forward = new(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 side = new(-forward.y, forward.x);
                float length = Range(source.Length);
                float bend = config.RootBend * Signed();
                float halfWidth = source.Width * 0.5f;

                // Three joints that wander a little, so a root reads as grown, not ruled.
                Vector2 a = pivot + forward * source.Start;
                Vector2 b = a + forward * (length * 0.34f) + side * (bend * 0.2f + Signed() * 0.03f);
                Vector2 c = a + forward * (length * 0.68f) + side * (bend * 0.62f + Signed() * 0.04f);
                Vector2 d = a + forward * length + side * bend;
                PaintSegment(a, b, halfWidth, halfWidth * 0.8f);
                PaintSegment(b, c, halfWidth * 0.8f, halfWidth * 0.55f);
                PaintSegment(c, d, halfWidth * 0.55f, halfWidth * 0.25f);

                if (random.NextDouble() < source.BranchChance)
                {
                    Vector2 from = random.NextDouble() < 0.5 ? b : c;
                    float turn = (0.5f + 0.4f * (float)random.NextDouble()) * (random.NextDouble() < 0.5 ? -1f : 1f);
                    Vector2 dir = new Vector2(
                        forward.x * Mathf.Cos(turn) - forward.y * Mathf.Sin(turn),
                        forward.x * Mathf.Sin(turn) + forward.y * Mathf.Cos(turn));
                    float twig = length * (0.25f + 0.2f * (float)random.NextDouble());
                    PaintSegment(from, from + dir * twig, halfWidth * 0.5f, halfWidth * 0.2f);
                }
            }
        }

        private void AddSticks(GroundDetailConfig.StickSource source, Vector2 pivot)
        {
            int count = random.Next(source.Count.x, source.Count.y + 1);
            for (int i = 0; i < count; i++)
            {
                float around = (float)random.NextDouble() * 2f * Mathf.PI;
                Vector2 centre = pivot + new Vector2(Mathf.Cos(around), Mathf.Sin(around)) * Range(source.Distance);
                float yaw = (float)random.NextDouble() * Mathf.PI;
                Vector2 dir = new(Mathf.Cos(yaw), Mathf.Sin(yaw));
                Vector2 half = dir * (Range(source.Length) * 0.5f);
                float halfWidth = source.Width * 0.5f;
                Vector2 kink = centre + new Vector2(-dir.y, dir.x) * (Signed() * 0.03f);
                PaintSegment(centre - half, kink, halfWidth, halfWidth * 0.9f);
                PaintSegment(kink, centre + half, halfWidth * 0.9f, halfWidth * 0.7f);
                // Some sticks keep a short side twig.
                if (random.NextDouble() < 0.5)
                {
                    Vector2 twigDir = (dir * 0.6f + new Vector2(-dir.y, dir.x) * (random.NextDouble() < 0.5 ? -0.8f : 0.8f)).normalized;
                    PaintSegment(kink, kink + twigDir * half.magnitude * 0.45f, halfWidth * 0.6f, halfWidth * 0.4f);
                }
            }
        }

        private void PaintSegment(Vector2 start, Vector2 end, float startRadius, float endRadius)
        {
            Vector2 edge = end - start;
            float inverseLengthSquared = 1f / Mathf.Max(edge.sqrMagnitude, 1e-6f);
            float radiusSpan = endRadius - startRadius;
            float slab = Mathf.Max(startRadius, endRadius) + TexelMetres;
            Vector2 pad = Vector2.one * slab;
            Vector2 min = (Vector2.Min(start, end) - pad) / TexelMetres;
            Vector2 max = (Vector2.Max(start, end) + pad) / TexelMetres;
            int last = cellsPerSide * CellPixels - 1;
            int minX = Mathf.Max(0, Mathf.FloorToInt(min.x));
            int maxX = Mathf.Min(last, Mathf.FloorToInt(max.x));
            for (int y = Mathf.Max(0, Mathf.FloorToInt(min.y)); y <= Mathf.Min(last, Mathf.FloorToInt(max.y)); y++)
            {
                // Only the stretch of the segment within `slab` of this row can ink it: a slanted root walks a
                // narrow band of each row instead of its whole bounding box.
                float rowY = (y + 0.5f) * TexelMetres;
                float t0 = 0f;
                float t1 = 1f;
                if (Mathf.Abs(edge.y) > 1e-6f)
                {
                    float a = (rowY - slab - start.y) / edge.y;
                    float b = (rowY + slab - start.y) / edge.y;
                    t0 = Mathf.Max(0f, Mathf.Min(a, b));
                    t1 = Mathf.Min(1f, Mathf.Max(a, b));
                    if (t0 > t1) continue;
                }
                else if (Mathf.Abs(rowY - start.y) > slab)
                {
                    continue;
                }
                float fromX = start.x + edge.x * t0;
                float toX = start.x + edge.x * t1;
                int rowMinX = Mathf.Max(minX, Mathf.FloorToInt((Mathf.Min(fromX, toX) - slab) / TexelMetres));
                int rowMaxX = Mathf.Min(maxX, Mathf.FloorToInt((Mathf.Max(fromX, toX) + slab) / TexelMetres));

                // A row crosses a cell every CellPixels texels: look its page up once, not per texel.
                byte[] page = null;
                int pageColumn = -1;
                int rowOffset = (y % CellPixels) * CellPixels;
                // Scalar maths in the hot loop (Mono does not inline Vector2 operators); same float order as
                // Vector2.Dot / Mathf.Lerp, so the ink is bit-identical.
                float rowDot = (rowY - start.y) * edge.y;
                for (int x = rowMinX; x <= rowMaxX; x++)
                {
                    float pointX = (x + 0.5f) * TexelMetres;
                    float t = ((pointX - start.x) * edge.x + rowDot) * inverseLengthSquared;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;
                    float dx = pointX - (start.x + edge.x * t);
                    float dy = rowY - (start.y + edge.y * t);
                    float distanceSquared = dx * dx + dy * dy;
                    float radius = startRadius + radiusSpan * t;
                    if (radius < HalfTexel) radius = HalfTexel;
                    // Most of the band is clear of the segment: no ink there, and no square root.
                    float reach = radius + HalfTexel;
                    if (distanceSquared >= reach * reach) continue;
                    float distance = Mathf.Sqrt(distanceSquared);
                    float coverage = Mathf.Clamp01((radius - distance) / TexelMetres + 0.5f);
                    byte ink = (byte)Mathf.RoundToInt(255f * coverage);
                    if (ink == 0) continue;
                    int column = x / CellPixels;
                    if (column != pageColumn)
                    {
                        page = Page(new Vector2Int(column, y / CellPixels));
                        pageColumn = column;
                    }
                    int index = rowOffset + x % CellPixels;
                    if (ink > page[index]) page[index] = ink;
                }
            }
        }

        private byte[] Page(Vector2Int cell)
        {
            if (!tiles.TryGetValue(cell, out byte[] page))
            {
                page = new byte[CellPixels * CellPixels];
                tiles.Add(cell, page);
            }
            return page;
        }

        private byte[] PageOrNull(int column, int row) =>
            column >= 0 && row >= 0 && tiles.TryGetValue(new Vector2Int(column, row), out byte[] page) ? page : null;

        private static byte Ink(byte[] page, int index) => page != null ? page[index] : (byte)0;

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
            var lookupPixels = new byte[cellsPerSide * cellsPerSide * 2];
            var atlasPixels = new byte[width * height];
            int index = 0;
            foreach (var entry in tiles)
            {
                int column = index % columns;
                int row = index / columns;
                int texel = (entry.Key.y * cellsPerSide + entry.Key.x) * 2;
                lookupPixels[texel] = (byte)(column + 1);
                lookupPixels[texel + 1] = (byte)row;
                CopyPage(entry.Key, entry.Value, atlasPixels, width, column * PagePixels, row * PagePixels);
                index++;
            }
            tiles.Clear();

            lookup = new Texture2D(cellsPerSide, cellsPerSide, TextureFormat.RG16, false, true)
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
            // The eight neighbours are looked up once per page, not once per border texel.
            const int lastLine = (CellPixels - 1) * CellPixels;
            byte[] left = PageOrNull(cell.x - 1, cell.y);
            byte[] right = PageOrNull(cell.x + 1, cell.y);
            byte[] below = PageOrNull(cell.x, cell.y - 1);
            byte[] above = PageOrNull(cell.x, cell.y + 1);
            for (int line = 0; line < CellPixels; line++)
            {
                int output = (y + line + 1) * stride + x;
                System.Buffer.BlockCopy(source, line * CellPixels, destination, output + 1, CellPixels);
                destination[output] = Ink(left, line * CellPixels + CellPixels - 1);
                destination[output + PagePixels - 1] = Ink(right, line * CellPixels);
            }

            int bottom = y * stride + x;
            int top = (y + PagePixels - 1) * stride + x;
            destination[bottom] = Ink(PageOrNull(cell.x - 1, cell.y - 1), lastLine + CellPixels - 1);
            destination[bottom + PagePixels - 1] = Ink(PageOrNull(cell.x + 1, cell.y - 1), lastLine);
            destination[top] = Ink(PageOrNull(cell.x - 1, cell.y + 1), CellPixels - 1);
            destination[top + PagePixels - 1] = Ink(PageOrNull(cell.x + 1, cell.y + 1), 0);
            for (int column = 0; column < CellPixels; column++)
            {
                destination[bottom + column + 1] = Ink(below, lastLine + column);
                destination[top + column + 1] = Ink(above, column);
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
