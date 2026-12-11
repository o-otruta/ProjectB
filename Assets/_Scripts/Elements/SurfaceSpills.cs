using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.18: what a group of cells shares — who spilled it, how strong it is and its key. Every placement and
    /// every reaction makes one record; the cells it covers point at it (<see cref="SurfaceCellMap.Chunk.Spill"/>),
    /// and it is freed when the last cell lets go. An enemy walking through one spill keeps seeing the same key, so
    /// its effect ticks on the usual interval rather than on every cell.
    /// </summary>
    internal sealed class SurfaceSpills
    {
        public struct Record
        {
            public bool Active;
            public ElementOwner Owner;
            /// <summary>Hit of the ability that made it: reactions and statuses scale from it.</summary>
            public float Potency;
            /// <summary>Potency before the Wildfire boost: what burning tar passes on, so chains do not compound.</summary>
            public float BasePotency;
            public int Key;
            public int Refs;
            public string SourceId;
            /// <summary>Enemy ice: hero speed factor (0 = the config's).</summary>
            public float HeroSlow;
            public float HeroSlowRefresh;
        }

        private Record[] records;
        private int[] free;
        private int freeCount;
        private int nextKey;

        public int ActiveCount { get; private set; }

        public SurfaceSpills(int capacity)
        {
            capacity = Mathf.Clamp(capacity, 16, ushort.MaxValue);
            records = new Record[capacity];
            free = new int[capacity];
            // Index 0 means "no record".
            for (int i = capacity - 1; i >= 1; i--) free[freeCount++] = i;
        }

        public ref Record Get(int index) => ref records[index];

        public bool IsActive(int index) => index > 0 && index < records.Length && records[index].Active;

        /// <summary>A new record with no cells yet (release it with <see cref="ReleaseIfUnused"/> if none join).</summary>
        public ushort Allocate(ElementOwner owner, float potency, string sourceId = null, float heroSlow = 0f,
            float heroSlowRefresh = 0f)
        {
            if (freeCount == 0) GrowRecords();
            if (freeCount == 0) return 0;
            int index = free[--freeCount];
            ref Record r = ref records[index];
            r.Active = true;
            r.Owner = owner;
            r.Potency = Mathf.Max(0f, potency);
            r.BasePotency = r.Potency;
            r.Key = NextKey();
            r.Refs = 0;
            r.SourceId = sourceId;
            r.HeroSlow = heroSlow;
            r.HeroSlowRefresh = heroSlowRefresh;
            ActiveCount++;
            return (ushort)index;
        }

        public void AddRef(int index)
        {
            if (index > 0) records[index].Refs++;
        }

        public void Release(int index)
        {
            if (index <= 0) return;
            ref Record r = ref records[index];
            if (!r.Active) return;
            if (--r.Refs <= 0) Free(index);
        }

        public void ReleaseIfUnused(int index)
        {
            if (index > 0 && records[index].Active && records[index].Refs <= 0) Free(index);
        }

        public void Clear()
        {
            for (int i = 1; i < records.Length; i++)
            {
                if (records[i].Active) Free(i);
            }
        }

        private void Free(int index)
        {
            records[index] = default;
            free[freeCount++] = index;
            ActiveCount--;
        }

        /// <summary>Keys step by 16, so the low bits can carry the cell's kind (a contact key per kind).</summary>
        private int NextKey()
        {
            nextKey = nextKey >= int.MaxValue - 32 ? 16 : nextKey + 16;
            return nextKey;
        }

        private void GrowRecords()
        {
            // Rare: tens of thousands of separate spills at once. Doubling keeps the record ids (ushort) valid.
            int old = records.Length;
            int size = Mathf.Min(ushort.MaxValue, old * 2);
            if (size <= old) return;
            System.Array.Resize(ref records, size);
            System.Array.Resize(ref free, size);
            for (int i = size - 1; i >= old; i--) free[freeCount++] = i;
        }
    }
}
