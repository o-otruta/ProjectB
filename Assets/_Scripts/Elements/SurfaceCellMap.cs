using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.18: the ground of the arena as a map of 0.5 m cells, the way Divinity: Original Sin 2 keeps its
    /// surfaces. Each cell holds at most one surface kind; neighbouring cells of one kind are one puddle, whatever its
    /// shape. Storage is sparse: 16 × 16 cell chunks are taken from a pool only where something lies (or where a
    /// puddle's soft edge reaches), so a 544 m square costs a few dozen chunks in a fight. This class only stores
    /// cells and maps coordinates; the rules live in <see cref="SurfaceSystem"/>, the edge distances in
    /// <see cref="SurfaceDistanceField"/>. Zero allocations once the pool has grown.
    /// </summary>
    internal sealed class SurfaceCellMap
    {
        public const float CellSize = 0.5f;
        public const float InvCellSize = 1f / CellSize;
        public const int ChunkShift = 4;
        public const int ChunkSize = 1 << ChunkShift;
        public const int ChunkMask = ChunkSize - 1;
        public const int ChunkCells = ChunkSize * ChunkSize;
        /// <summary>Cells along one side of the map (544 m, the 500 m arena with a margin).</summary>
        public const int Cells = 1088;
        public const int Chunks = Cells / ChunkSize;
        /// <summary>World X and Z of the corner of cell (0, 0); the map is centred on the world origin.</summary>
        public const float Origin = -Cells * CellSize * 0.5f;
        /// <summary>Encoded signed distance of "nothing within reach" (see <see cref="EncodeDistance"/>).</summary>
        public const byte FarOutside = 0;
        public const float DistanceRange = 2f;
        private const int GrowChunk = 16;

        /// <summary>One 16 × 16 block of cells (struct of arrays).</summary>
        public sealed class Chunk
        {
            public int X;
            public int Z;
            public int PoolIndex;
            public bool InUse;
            /// <summary>Surface kind of each cell (<see cref="SurfaceType.None"/> = dry ground).</summary>
            public readonly byte[] Type = new byte[ChunkCells];
            /// <summary>The kind the cell had before its last change (cross-fade of the look).</summary>
            public readonly byte[] PrevType = new byte[ChunkCells];
            /// <summary>Record in <see cref="SurfaceSpills"/>: owner, potency, key.</summary>
            public readonly ushort[] Spill = new ushort[ChunkCells];
            /// <summary>Time the cell dries up (seconds of the system clock).</summary>
            public readonly float[] Expire = new float[ChunkCells];
            /// <summary>Electrified water: time the current runs out.</summary>
            public readonly float[] TimerEnd = new float[ChunkCells];
            /// <summary>Time the cell got its liquid (the splash of a new puddle).</summary>
            public readonly float[] Born = new float[ChunkCells];
            /// <summary>Time the cell last changed kind (cross-fade and flare).</summary>
            public readonly float[] Changed = new float[ChunkCells];
            /// <summary>Last spreading reaction that reached the cell (<see cref="SurfaceSpread"/>).</summary>
            public readonly int[] Stamp = new int[ChunkCells];
            /// <summary>Last explosion that went off in the cell.</summary>
            public readonly int[] Blast = new int[ChunkCells];
            /// <summary>
            /// How deep the cell centre lies inside the shape that was painted (0–255 = 0–1 cell), so the edge between
            /// it and dry ground can sit anywhere between the cell centres instead of on the cell border (no staircase).
            /// </summary>
            public readonly byte[] Depth = new byte[ChunkCells];
            /// <summary>Kind and side of the nearest puddle edge (<see cref="SurfaceDistanceField"/>); 0 = none in reach.</summary>
            public readonly byte[] Label = new byte[ChunkCells];
            /// <summary>Signed distance to that edge, encoded (<see cref="EncodeDistance"/>).</summary>
            public readonly byte[] Distance = new byte[ChunkCells];
            /// <summary>Cells per surface kind (index = <see cref="SurfaceType"/>).</summary>
            public readonly int[] KindCount = new int[8];
            public int Occupied;
            public int Labelled;
            /// <summary>Earliest <see cref="Expire"/> or <see cref="TimerEnd"/> of the chunk: nothing to do before it.</summary>
            public float NextEvent = float.MaxValue;
            /// <summary>Latest <see cref="Changed"/> or <see cref="Born"/> of the chunk (its look animates after it).</summary>
            public float LastChange = -1000f;
            /// <summary>Bumped on every change of a cell's kind or edge in this chunk (the look rewrites it).</summary>
            public int Version;

            public void Reset(int x, int z)
            {
                X = x;
                Z = z;
                System.Array.Clear(Type, 0, ChunkCells);
                System.Array.Clear(PrevType, 0, ChunkCells);
                System.Array.Clear(Spill, 0, ChunkCells);
                System.Array.Clear(Depth, 0, ChunkCells);
                System.Array.Clear(Stamp, 0, ChunkCells);
                System.Array.Clear(Blast, 0, ChunkCells);
                System.Array.Clear(Label, 0, ChunkCells);
                System.Array.Clear(Distance, 0, ChunkCells);
                System.Array.Clear(KindCount, 0, KindCount.Length);
                Occupied = 0;
                Labelled = 0;
                NextEvent = float.MaxValue;
                LastChange = -1000f;
                Version++;
            }
        }

        private readonly int[] lookup = new int[Chunks * Chunks];
        private Chunk[] pool;
        private int created;
        private readonly int[] free;
        private int freeCount;
        private readonly int[] active;
        private readonly int[] activeSlot;
        private readonly int[] kindTotals = new int[8];

        /// <summary>Chunks in use (iterate with <see cref="GetActive"/>).</summary>
        public int ActiveChunks { get; private set; }
        /// <summary>Cells holding a surface.</summary>
        public int OccupiedCells { get; private set; }
        public int MaxChunks { get; }
        /// <summary>Bumped on every change of a cell's kind, side or edge distance (the look rebuilds).</summary>
        public int Version { get; private set; }

        public SurfaceCellMap(int maxChunks, int prewarm)
        {
            MaxChunks = Mathf.Clamp(maxChunks, 1, Chunks * Chunks);
            pool = new Chunk[MaxChunks];
            free = new int[MaxChunks];
            active = new int[MaxChunks];
            activeSlot = new int[MaxChunks];
            for (int i = 0; i < lookup.Length; i++) lookup[i] = -1;
            Grow(Mathf.Clamp(prewarm, 0, MaxChunks));
        }

        // ── Coordinates ──────────────────────────────────────────────────────────────────────

        /// <summary>Cell column or row of a world coordinate, clamped to the map.</summary>
        public static int CellOf(float world)
        {
            int c = Mathf.FloorToInt((world - Origin) * InvCellSize);
            return c < 0 ? 0 : c >= Cells ? Cells - 1 : c;
        }

        /// <summary>Unclamped cell coordinate (for rectangles that may stick out of the map).</summary>
        public static int CellOfUnclamped(float world) => Mathf.FloorToInt((world - Origin) * InvCellSize);

        public static float CellCenter(int cell) => Origin + (cell + 0.5f) * CellSize;

        public static Vector2 CellCenter(int x, int z) => new Vector2(CellCenter(x), CellCenter(z));

        public static bool InMap(int x, int z) => (uint)x < Cells && (uint)z < Cells;

        /// <summary>Signed distance in metres (positive inside a puddle) to a byte: 128 is the edge, 1.6 cm a step.</summary>
        public static byte EncodeDistance(float metres)
        {
            int v = Mathf.RoundToInt(128f + metres * (127f / DistanceRange));
            return (byte)(v < 1 ? 1 : v > 255 ? 255 : v);
        }

        /// <summary>Depth inside the painted shape in cells (0..1) to a byte.</summary>
        public static byte EncodeDepth(float cells) => (byte)Mathf.Clamp(Mathf.RoundToInt(cells * 255f), 13, 255);

        public static float DecodeDepth(byte value) => value * (1f / 255f);

        public static float DecodeDistance(byte value) =>
            value == FarOutside ? -DistanceRange : (value - 128f) * (DistanceRange / 127f);

        // ── Chunks ───────────────────────────────────────────────────────────────────────────

        public Chunk GetActive(int index) => pool[active[index]];

        /// <summary>The chunk holding cell (x, z), or null when nothing lies there.</summary>
        public Chunk Find(int x, int z)
        {
            if (!InMap(x, z)) return null;
            int index = lookup[(z >> ChunkShift) * Chunks + (x >> ChunkShift)];
            return index >= 0 ? pool[index] : null;
        }

        /// <summary>The chunk holding cell (x, z), taken from the pool if needed; null outside the map or when full.</summary>
        public Chunk Obtain(int x, int z)
        {
            if (!InMap(x, z)) return null;
            int key = (z >> ChunkShift) * Chunks + (x >> ChunkShift);
            int index = lookup[key];
            if (index >= 0) return pool[index];
            if (freeCount == 0)
            {
                if (created >= MaxChunks) return null;
                Grow(Mathf.Min(MaxChunks, created + GrowChunk));
            }
            index = free[--freeCount];
            Chunk chunk = pool[index];
            chunk.Reset(x >> ChunkShift, z >> ChunkShift);
            chunk.InUse = true;
            lookup[key] = index;
            activeSlot[index] = ActiveChunks;
            active[ActiveChunks++] = index;
            return chunk;
        }

        /// <summary>Returns a chunk with nothing in it (no surface, no edge in reach) to the pool.</summary>
        public void ReleaseIfEmpty(Chunk chunk)
        {
            if (chunk == null || !chunk.InUse || chunk.Occupied > 0 || chunk.Labelled > 0) return;
            int index = chunk.PoolIndex;
            lookup[chunk.Z * Chunks + chunk.X] = -1;
            chunk.InUse = false;
            int slot = activeSlot[index];
            int last = active[--ActiveChunks];
            active[slot] = last;
            activeSlot[last] = slot;
            free[freeCount++] = index;
            Version++;
        }

        private void Grow(int target)
        {
            for (int i = created; i < target; i++)
            {
                pool[i] = new Chunk { PoolIndex = i };
                free[freeCount++] = i;
            }
            created = target;
        }

        // ── Cells ────────────────────────────────────────────────────────────────────────────

        public static int Local(int x, int z) => ((z & ChunkMask) << ChunkShift) | (x & ChunkMask);

        public SurfaceType TypeAt(int x, int z)
        {
            Chunk c = Find(x, z);
            return c != null ? (SurfaceType)c.Type[Local(x, z)] : SurfaceType.None;
        }

        /// <summary>Sets a cell's kind and keeps the counters; the caller fills the other fields.</summary>
        public void SetType(Chunk chunk, int local, SurfaceType type)
        {
            byte old = chunk.Type[local];
            byte value = (byte)type;
            if (old == value) return;
            if (old != 0)
            {
                chunk.KindCount[old]--;
                kindTotals[old]--;
                chunk.Occupied--;
                OccupiedCells--;
            }
            if (value != 0)
            {
                chunk.KindCount[value]++;
                kindTotals[value]++;
                chunk.Occupied++;
                OccupiedCells++;
            }
            chunk.Type[local] = value;
            chunk.Version++;
            Version++;
        }

        /// <summary>Cells of this kind on the whole map.</summary>
        public int CountKind(SurfaceType type) => kindTotals[(int)type];

        public void SetEdge(Chunk chunk, int local, byte label, byte distance)
        {
            byte oldLabel = chunk.Label[local];
            if (oldLabel == label && chunk.Distance[local] == distance) return;
            if (oldLabel == 0 && label != 0) chunk.Labelled++;
            else if (oldLabel != 0 && label == 0) chunk.Labelled--;
            chunk.Label[local] = label;
            chunk.Distance[local] = distance;
            chunk.Version++;
            Version++;
        }

        public void MarkChanged() => Version++;

        /// <summary>After every chunk went back to the pool (<see cref="SurfaceSystem.Clear"/>).</summary>
        public void ResetCounters()
        {
            System.Array.Clear(kindTotals, 0, kindTotals.Length);
            OccupiedCells = 0;
            Version++;
        }
    }
}
