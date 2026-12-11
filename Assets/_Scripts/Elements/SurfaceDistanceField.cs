using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.18: for every cell near a puddle, the kind of the nearest puddle edge and the signed distance to it
    /// (positive inside, negative outside, within <see cref="Reach"/> cells). The look draws smooth organic borders,
    /// soft edges and depth from it, so puddles never show their square cells. Recomputed only around cells that
    /// changed, with a two-pass chamfer transform in a fixed scratch block (no allocations).
    /// </summary>
    internal sealed class SurfaceDistanceField
    {
        /// <summary>Cells past an edge that still get a distance: the soft fade and the halo reach this far.</summary>
        public const int Reach = 4;
        private const int Margin = Reach + 1;
        private const int Block = 96;
        private const int Span = Block + 2 * Margin;
        private const float Far = 1e6f;
        private const float Diagonal = 1.41421356f;

        private readonly float[] dist = new float[Span * Span];
        private readonly byte[] classes = new byte[Span * Span];
        private readonly byte[] labels = new byte[Span * Span];
        private readonly float[] depths = new float[Span * Span];

        /// <summary>Class of a cell: its kind, plus 8 for an enemy surface (enemy and hero puddles have separate edges).</summary>
        public static byte ClassOf(SurfaceCellMap.Chunk chunk, int local, SurfaceSpills spills)
        {
            byte type = chunk.Type[local];
            if (type == 0) return 0;
            return spills.Get(chunk.Spill[local]).Owner == ElementOwner.Enemy ? (byte)(type | 8) : type;
        }

        private static void Touch(byte neighbour, byte own, ref bool dryEdge, ref bool kindEdge)
        {
            if (neighbour == own) return;
            if (neighbour == 0) dryEdge = true;
            else kindEdge = true;
        }

        /// <summary>A dry cell next to puddle cell <paramref name="n"/>: outside by what is left of the cell step.</summary>
        private void Outside(int n, ref float d, ref byte label)
        {
            byte c = classes[n];
            if (c == 0) return;
            float rest = Mathf.Max(0f, 1f - depths[n]);
            if (rest >= d) return;
            d = rest;
            label = c;
        }

        /// <summary>Recomputes every cell whose distance may depend on the cells in the inclusive rectangle.</summary>
        public void Recompute(SurfaceCellMap map, SurfaceSpills spills, int x0, int z0, int x1, int z1)
        {
            int ax0 = Mathf.Max(0, x0 - Margin);
            int az0 = Mathf.Max(0, z0 - Margin);
            int ax1 = Mathf.Min(SurfaceCellMap.Cells - 1, x1 + Margin);
            int az1 = Mathf.Min(SurfaceCellMap.Cells - 1, z1 + Margin);
            if (ax1 < ax0 || az1 < az0) return;
            for (int bz = az0; bz <= az1; bz += Block)
            {
                for (int bx = ax0; bx <= ax1; bx += Block)
                {
                    ProcessBlock(map, spills, bx, bz, Mathf.Min(bx + Block - 1, ax1), Mathf.Min(bz + Block - 1, az1));
                }
            }
        }

        private void ProcessBlock(SurfaceCellMap map, SurfaceSpills spills, int ix0, int iz0, int ix1, int iz1)
        {
            int ox = ix0 - Margin;
            int oz = iz0 - Margin;
            int w = ix1 - ix0 + 1 + 2 * Margin;
            int h = iz1 - iz0 + 1 + 2 * Margin;

            // Classes, one chunk lookup per row run of a chunk.
            for (int lz = 0; lz < h; lz++)
            {
                int gz = oz + lz;
                int row = lz * w;
                int lx = 0;
                while (lx < w)
                {
                    int gx = ox + lx;
                    int runEnd = Mathf.Min(w, lx + (SurfaceCellMap.ChunkSize - (gx & SurfaceCellMap.ChunkMask)));
                    if (gx < 0) runEnd = Mathf.Min(w, lx - gx);
                    SurfaceCellMap.Chunk chunk = map.Find(gx, gz);
                    for (int i = lx; i < runEnd; i++)
                    {
                        if (chunk == null)
                        {
                            classes[row + i] = 0;
                            continue;
                        }
                        int local = SurfaceCellMap.Local(ox + i, gz);
                        classes[row + i] = ClassOf(chunk, local, spills);
                        depths[row + i] = SurfaceCellMap.DecodeDepth(chunk.Depth[local]);
                    }
                    lx = runEnd;
                }
            }

            // Seeds. A puddle cell next to dry ground lies as deep inside the edge as the painted shape said; a dry
            // cell next to puddle cells lies outside by the rest of the cell step from the deepest of them. So the edge
            // runs between the cell centres where the shape put it, not along the cell borders. Two kinds (or sides)
            // meet half way.
            for (int lz = 0; lz < h; lz++)
            {
                for (int lx = 0; lx < w; lx++)
                {
                    int i = lz * w + lx;
                    byte c = classes[i];
                    float d = Far;
                    byte label = c;
                    if (c != 0)
                    {
                        bool dryEdge = false;
                        bool kindEdge = false;
                        if (lx > 0) Touch(classes[i - 1], c, ref dryEdge, ref kindEdge);
                        if (lx < w - 1) Touch(classes[i + 1], c, ref dryEdge, ref kindEdge);
                        if (lz > 0) Touch(classes[i - w], c, ref dryEdge, ref kindEdge);
                        if (lz < h - 1) Touch(classes[i + w], c, ref dryEdge, ref kindEdge);
                        if (dryEdge) d = Mathf.Max(0.05f, depths[i]);
                        if (kindEdge && d > 0.5f) d = 0.5f;
                    }
                    else
                    {
                        if (lx > 0) Outside(i - 1, ref d, ref label);
                        if (lx < w - 1) Outside(i + 1, ref d, ref label);
                        if (lz > 0) Outside(i - w, ref d, ref label);
                        if (lz < h - 1) Outside(i + w, ref d, ref label);
                    }
                    dist[i] = d;
                    labels[i] = label;
                }
            }

            // Forward and backward chamfer passes; dry cells take the label of the edge they are nearest to.
            for (int lz = 0; lz < h; lz++)
            {
                for (int lx = 0; lx < w; lx++)
                {
                    int i = lz * w + lx;
                    float d = dist[i];
                    int from = -1;
                    if (lx > 0 && dist[i - 1] + 1f < d) { d = dist[i - 1] + 1f; from = i - 1; }
                    if (lz > 0)
                    {
                        int up = i - w;
                        if (dist[up] + 1f < d) { d = dist[up] + 1f; from = up; }
                        if (lx > 0 && dist[up - 1] + Diagonal < d) { d = dist[up - 1] + Diagonal; from = up - 1; }
                        if (lx < w - 1 && dist[up + 1] + Diagonal < d) { d = dist[up + 1] + Diagonal; from = up + 1; }
                    }
                    if (from < 0) continue;
                    dist[i] = d;
                    if (classes[i] == 0) labels[i] = labels[from];
                }
            }
            for (int lz = h - 1; lz >= 0; lz--)
            {
                for (int lx = w - 1; lx >= 0; lx--)
                {
                    int i = lz * w + lx;
                    float d = dist[i];
                    int from = -1;
                    if (lx < w - 1 && dist[i + 1] + 1f < d) { d = dist[i + 1] + 1f; from = i + 1; }
                    if (lz < h - 1)
                    {
                        int down = i + w;
                        if (dist[down] + 1f < d) { d = dist[down] + 1f; from = down; }
                        if (lx < w - 1 && dist[down + 1] + Diagonal < d) { d = dist[down + 1] + Diagonal; from = down + 1; }
                        if (lx > 0 && dist[down - 1] + Diagonal < d) { d = dist[down - 1] + Diagonal; from = down - 1; }
                    }
                    if (from < 0) continue;
                    dist[i] = d;
                    if (classes[i] == 0) labels[i] = labels[from];
                }
            }

            // Write the inner block back; dry cells out of reach lose their label.
            float maxOutside = Reach + 0.5f;
            for (int gz = iz0; gz <= iz1; gz++)
            {
                int lz = gz - oz;
                for (int gx = ix0; gx <= ix1; gx++)
                {
                    int i = lz * w + (gx - ox);
                    byte c = classes[i];
                    byte label;
                    byte encoded;
                    if (c != 0)
                    {
                        label = c;
                        encoded = SurfaceCellMap.EncodeDistance(dist[i] * SurfaceCellMap.CellSize);
                    }
                    else if (labels[i] != 0 && dist[i] <= maxOutside)
                    {
                        label = labels[i];
                        encoded = SurfaceCellMap.EncodeDistance(-dist[i] * SurfaceCellMap.CellSize);
                    }
                    else
                    {
                        label = 0;
                        encoded = SurfaceCellMap.FarOutside;
                    }

                    SurfaceCellMap.Chunk chunk = label != 0 ? map.Obtain(gx, gz) : map.Find(gx, gz);
                    if (chunk != null) map.SetEdge(chunk, SurfaceCellMap.Local(gx, gz), label, encoded);
                }
            }

            // Chunks left with nothing in them go back to the pool.
            for (int cz = iz0 >> SurfaceCellMap.ChunkShift; cz <= iz1 >> SurfaceCellMap.ChunkShift; cz++)
            {
                for (int cx = ix0 >> SurfaceCellMap.ChunkShift; cx <= ix1 >> SurfaceCellMap.ChunkShift; cx++)
                {
                    map.ReleaseIfEmpty(map.Find(cx << SurfaceCellMap.ChunkShift, cz << SurfaceCellMap.ChunkShift));
                }
            }
        }
    }
}
