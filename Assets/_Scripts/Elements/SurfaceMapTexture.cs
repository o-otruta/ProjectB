using System;
using Unity.Collections;
using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.18: the cells around the camera as a small RGBA texture the puddle shader reads (one texel per
    /// 0.5 m cell; <c>ProjectB/ElementSurface</c>). The window snaps to whole chunks and moves with the camera; texels
    /// are addressed by world cell modulo the size, so a chunk always lands on the same 16 × 16 block. Per texel:
    /// R — kind (bits 0–2), enemy side (bit 3), "outside, nearest edge" (bit 4), previous kind (bits 5–7);
    /// G — signed distance to the edge (128 = edge, 1.6 cm a step); B — splash and drying (0…1.1); A — cross-fade into
    /// the current kind. Also keeps, per 2 × 2 m tile, which kinds reach into it (the meshes cover only those tiles).
    /// Uploads only when a texel changed.
    /// </summary>
    internal sealed class SurfaceMapTexture : IDisposable
    {
        public const int TileCells = 4;
        /// <summary>B channel of a settled cell: presence 1 (the channel holds presence / 1.1, room for the splash overshoot).</summary>
        public const byte PresenceFull = 232;
        private const int ChunkCells = SurfaceCellMap.ChunkSize;

        private readonly int width;
        private readonly int height;
        private readonly int chunksX;
        private readonly int chunksZ;
        private Texture2D texture;
        private readonly byte[] tileKinds;
        private readonly int[] writtenChunk;
        private readonly int[] writtenVersion;
        private readonly bool[] writtenAnimating;
        private readonly bool[] visited;
        private int windowX = int.MinValue;
        private int windowZ = int.MinValue;
        private bool textureDirty;

        public int Width => width;
        public int Height => height;
        public int TilesX => width / TileCells;
        public int TilesZ => height / TileCells;
        /// <summary>World cell of the window corner (multiples of the chunk size).</summary>
        public int WindowX => windowX;
        public int WindowZ => windowZ;
        public Texture2D Texture => texture;
        /// <summary>Set when the tile coverage changed this update (the meshes rebuild).</summary>
        public bool TilesChanged { get; private set; }
        public int Uploads { get; private set; }

        public SurfaceMapTexture(int widthCells, int heightCells)
        {
            width = Mathf.Max(ChunkCells, widthCells / ChunkCells * ChunkCells);
            height = Mathf.Max(ChunkCells, heightCells / ChunkCells * ChunkCells);
            chunksX = width / ChunkCells;
            chunksZ = height / ChunkCells;
            tileKinds = new byte[TilesX * TilesZ];
            writtenChunk = new int[chunksX * chunksZ];
            writtenVersion = new int[chunksX * chunksZ];
            writtenAnimating = new bool[chunksX * chunksZ];
            visited = new bool[chunksX * chunksZ];
            for (int i = 0; i < writtenChunk.Length; i++) writtenChunk[i] = -1;
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = "Surface Map",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                anisoLevel = 0,
                hideFlags = HideFlags.DontSave
            };
            NativeArray<byte> pixels = texture.GetPixelData<byte>(0);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 0;
            texture.Apply(false, false);
        }

        /// <summary>Kinds (bit per <see cref="SurfaceType"/>) reaching into a tile of the window.</summary>
        public byte TileKinds(int tx, int tz) => tileKinds[tz * TilesX + tx];

        /// <summary>
        /// The window corner for a view centred on <paramref name="center"/> (world XZ), snapped to chunks. The window
        /// stays put until the centre drifts more than a chunk from its middle, so a hero pacing on a chunk border
        /// does not make it jump back and forth (every jump rewrites the whole texture).
        /// </summary>
        public void WindowFor(Vector2 center, out int x, out int z)
        {
            float rawX = SurfaceCellMap.CellOfUnclamped(center.x) - width * 0.5f;
            float rawZ = SurfaceCellMap.CellOfUnclamped(center.y) - height * 0.5f;
            x = windowX;
            z = windowZ;
            if (windowX == int.MinValue || Mathf.Abs(rawX - windowX) > ChunkCells)
                x = Mathf.RoundToInt(rawX / ChunkCells) * ChunkCells;
            if (windowZ == int.MinValue || Mathf.Abs(rawZ - windowZ) > ChunkCells)
                z = Mathf.RoundToInt(rawZ / ChunkCells) * ChunkCells;
        }

        /// <summary>Forgets the window: the next update rewrites everything (after the map was cleared).</summary>
        public void Reset()
        {
            windowX = int.MinValue;
            windowZ = int.MinValue;
        }

        /// <summary>
        /// Writes the cells of the window that may have changed: chunks whose cells changed, chunks still splashing,
        /// cross-fading or drying out, and once more when they settle. Returns true when the texture was uploaded.
        /// </summary>
        public bool Update(SurfaceCellMap map, SurfaceSpills spills, SurfaceVisualConfig config, float now, Vector2 center)
        {
            TilesChanged = false;
            WindowFor(center, out int wx, out int wz);
            NativeArray<byte> pixels = texture.GetPixelData<byte>(0);
            if (wx != windowX || wz != windowZ)
            {
                windowX = wx;
                windowZ = wz;
                for (int i = 0; i < pixels.Length; i++) pixels[i] = 0;
                Array.Clear(tileKinds, 0, tileKinds.Length);
                for (int i = 0; i < writtenChunk.Length; i++) writtenChunk[i] = -1;
                textureDirty = true;
                TilesChanged = true;
            }

            Array.Clear(visited, 0, visited.Length);
            int cx0 = windowX / ChunkCells;
            int cz0 = windowZ / ChunkCells;
            float grow = Mathf.Max(0.01f, config.growSeconds);
            float fade = Mathf.Max(0.01f, config.fadeSeconds);
            float restyle = Mathf.Max(0.01f, config.restyleSeconds);
            float settle = Mathf.Max(grow, restyle);
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                int lx = chunk.X - cx0;
                int lz = chunk.Z - cz0;
                if ((uint)lx >= chunksX || (uint)lz >= chunksZ) continue;
                int slot = lz * chunksX + lx;
                visited[slot] = true;
                bool animating = chunk.Occupied > 0 && (now - chunk.LastChange < settle || now >= chunk.NextEvent - fade);
                if (writtenChunk[slot] == chunk.PoolIndex && writtenVersion[slot] == chunk.Version && !animating
                    && !writtenAnimating[slot]) continue;
                writtenChunk[slot] = chunk.PoolIndex;
                writtenVersion[slot] = chunk.Version;
                writtenAnimating[slot] = animating;
                WriteChunk(chunk, pixels, spills, now, grow, fade, restyle);
            }

            // Chunks drawn before that went back to the pool: clear their block.
            for (int slot = 0; slot < writtenChunk.Length; slot++)
            {
                if (writtenChunk[slot] < 0 || visited[slot]) continue;
                writtenChunk[slot] = -1;
                writtenAnimating[slot] = false;
                ClearBlock(pixels, cx0 + slot % chunksX, cz0 + slot / chunksX);
            }

            if (!textureDirty) return false;
            texture.Apply(false, false);
            textureDirty = false;
            Uploads++;
            return true;
        }

        private void WriteChunk(SurfaceCellMap.Chunk chunk, NativeArray<byte> pixels, SurfaceSpills spills, float now,
            float grow, float fade, float restyle)
        {
            int gx0 = chunk.X * ChunkCells;
            int gz0 = chunk.Z * ChunkCells;
            int tx0 = Mod(gx0, width);
            int tz0 = Mod(gz0, height);
            int tileX0 = (gx0 - windowX) / TileCells;
            int tileZ0 = (gz0 - windowZ) / TileCells;
            const int tilesPerChunk = ChunkCells / TileCells;
            Span<byte> tiles = stackalloc byte[tilesPerChunk * tilesPerChunk];
            tiles.Clear();

            for (int lz = 0; lz < ChunkCells; lz++)
            {
                int row = ((tz0 + lz) * width + tx0) * 4;
                for (int lx = 0; lx < ChunkCells; lx++)
                {
                    int local = (lz << SurfaceCellMap.ChunkShift) | lx;
                    byte type = chunk.Type[local];
                    byte label = chunk.Label[local];
                    byte r, g, b, a;
                    byte kinds = 0;
                    if (type != 0)
                    {
                        byte prev = chunk.PrevType[local];
                        float splash = GrowCurve(Mathf.Clamp01((now - chunk.Born[local]) / grow));
                        float left = Mathf.Clamp01((chunk.Expire[local] - now) / fade);
                        float gone = 1f - left;
                        float presence = splash * (1f - gone * gone);
                        float cross = Mathf.Clamp01((now - chunk.Changed[local]) / restyle);
                        bool danger = (label & 8) != 0;
                        r = (byte)(type | (danger ? 8 : 0) | (prev << 5));
                        g = chunk.Distance[local];
                        b = (byte)Mathf.Clamp(Mathf.RoundToInt(presence / 1.1f * 255f), 0, 255);
                        a = (byte)Mathf.RoundToInt(cross * 255f);
                        kinds = (byte)(1 << type);
                        if (prev != 0 && prev != type && cross < 1f) kinds |= (byte)(1 << prev);
                    }
                    else if (label != 0)
                    {
                        r = (byte)((label & 15) | 16);
                        g = chunk.Distance[local];
                        b = PresenceFull;
                        a = 255;
                        kinds = (byte)(1 << (label & 7));
                    }
                    else
                    {
                        r = g = b = a = 0;
                    }

                    int p = row + lx * 4;
                    if (pixels[p] != r || pixels[p + 1] != g || pixels[p + 2] != b || pixels[p + 3] != a)
                    {
                        pixels[p] = r;
                        pixels[p + 1] = g;
                        pixels[p + 2] = b;
                        pixels[p + 3] = a;
                        textureDirty = true;
                    }
                    if (kinds != 0) tiles[(lz / TileCells) * tilesPerChunk + lx / TileCells] |= kinds;
                }
            }

            for (int tz = 0; tz < tilesPerChunk; tz++)
            {
                for (int tx = 0; tx < tilesPerChunk; tx++)
                {
                    int index = (tileZ0 + tz) * TilesX + tileX0 + tx;
                    byte value = tiles[tz * tilesPerChunk + tx];
                    if (tileKinds[index] == value) continue;
                    tileKinds[index] = value;
                    TilesChanged = true;
                }
            }
        }

        private void ClearBlock(NativeArray<byte> pixels, int chunkX, int chunkZ)
        {
            int tx0 = Mod(chunkX * ChunkCells, width);
            int tz0 = Mod(chunkZ * ChunkCells, height);
            for (int lz = 0; lz < ChunkCells; lz++)
            {
                int row = ((tz0 + lz) * width + tx0) * 4;
                for (int i = 0; i < ChunkCells * 4; i++) pixels[row + i] = 0;
            }
            int tileX0 = (chunkX * ChunkCells - windowX) / TileCells;
            int tileZ0 = (chunkZ * ChunkCells - windowZ) / TileCells;
            const int tilesPerChunk = ChunkCells / TileCells;
            for (int tz = 0; tz < tilesPerChunk; tz++)
            {
                for (int tx = 0; tx < tilesPerChunk; tx++) tileKinds[(tileZ0 + tz) * TilesX + tileX0 + tx] = 0;
            }
            textureDirty = true;
            TilesChanged = true;
        }

        /// <summary>The texel of a world cell (tests, debug); false outside the window.</summary>
        public bool TryGetTexel(int gx, int gz, out Color32 texel)
        {
            texel = default;
            if (gx < windowX || gz < windowZ || gx >= windowX + width || gz >= windowZ + height) return false;
            NativeArray<byte> pixels = texture.GetPixelData<byte>(0);
            int p = (Mod(gz, height) * width + Mod(gx, width)) * 4;
            texel = new Color32(pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]);
            return true;
        }

        /// <summary>Splash: from a third of the size with a small overshoot (ease-out back), as before 21.18.</summary>
        private static float GrowCurve(float x)
        {
            if (x >= 1f) return 1f;
            const float c1 = 1.4f;
            const float c3 = c1 + 1f;
            float u = x - 1f;
            float back = 1f + c3 * u * u * u + c1 * u * u;
            return 0.35f + 0.65f * back;
        }

        private static int Mod(int value, int size)
        {
            int m = value % size;
            return m < 0 ? m + size : m;
        }

        public void Dispose()
        {
            if (texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
            texture = null;
        }
    }
}
