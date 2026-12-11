using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Visuals
{
    /// <summary>One hit fed into <see cref="DamageNumberAggregator"/>.</summary>
    public struct DamageHit
    {
        public int TargetId;
        public int Damage;
        public int TargetMaxHp;
        public bool IsBoss;
        public bool IsCrit;
        public bool IsBlocked;
        public bool IsKillingBlow;
        public float TargetRadius;
        public Vector3 Position;
        /// <summary>Sprint 21.11: element of the hit (None = physical).</summary>
        public Element Element;
    }

    /// <summary>A per-target sum emitted when its window closes (or at once on a killing blow).</summary>
    public struct AggregatedDamage
    {
        public int TargetId;
        public int Total;
        public int TargetMaxHp;
        public int HitCount;
        public bool IsBoss;
        /// <summary>At least one hit in the window was a crit ("sticky").</summary>
        public bool IsCrit;
        /// <summary>Every hit in the window was blocked.</summary>
        public bool IsBlocked;
        public bool IsKillingBlow;
        public float TargetRadius;
        /// <summary>Position of the latest hit.</summary>
        public Vector3 Position;
        /// <summary>Sprint 21.11: element of the largest hit in the window — it colours the number.</summary>
        public Element Element;
    }

    /// <summary>Receives flushed sums. Implemented by the display model; an interface call allocates nothing.</summary>
    public interface IAggregatedDamageSink
    {
        void OnAggregated(in AggregatedDamage damage);
    }

    /// <summary>
    /// Sprint 19.3: sums hits per target over a short window (0.25 s regular, 0.4 s bosses) so a stream of hits
    /// becomes one number. Fixed-capacity open-addressing table keyed by target id, dense entry array,
    /// no allocations after construction. A killing blow closes the window immediately.
    /// </summary>
    public sealed class DamageNumberAggregator
    {
        public const int DEFAULT_CAPACITY = 128;

        private const int EMPTY = -1;

        private readonly Entry[] entries;
        private readonly int[] table;
        private readonly int tableMask;
        private int count;

        private struct Entry
        {
            public AggregatedDamage Damage;
            public float Remaining;
            public int LargestHit;
        }

        public float NormalWindow { get; set; } = 0.25f;
        public float BossWindow { get; set; } = 0.4f;
        public IAggregatedDamageSink Sink { get; set; }

        /// <summary>Targets with an open window.</summary>
        public int OpenCount => count;
        public int Capacity => entries.Length;

        public DamageNumberAggregator(int capacity = DEFAULT_CAPACITY)
        {
            capacity = Mathf.Max(4, capacity);
            entries = new Entry[capacity];
            int size = Mathf.NextPowerOfTwo(capacity * 2);
            table = new int[size];
            tableMask = size - 1;
            for (int i = 0; i < table.Length; i++) table[i] = EMPTY;
        }

        public void Configure(DamageNumberConfig config)
        {
            if (config == null) return;
            NormalWindow = Mathf.Max(0.01f, config.normalWindow);
            BossWindow = Mathf.Max(0.01f, config.bossWindow);
        }

        public void AddHit(in DamageHit hit)
        {
            if (hit.Damage <= 0) return;

            int slot = FindSlot(hit.TargetId);
            int index = slot >= 0 ? table[slot] : EMPTY;
            if (index == EMPTY)
            {
                if (count >= entries.Length)
                {
                    FlushEntry(FindOldestEntry());
                }

                index = count++;
                ref Entry fresh = ref entries[index];
                fresh.Damage = new AggregatedDamage
                {
                    TargetId = hit.TargetId,
                    Total = 0,
                    TargetMaxHp = hit.TargetMaxHp,
                    HitCount = 0,
                    IsBoss = hit.IsBoss,
                    IsCrit = false,
                    IsBlocked = true,
                    IsKillingBlow = false,
                    TargetRadius = hit.TargetRadius,
                    Position = hit.Position,
                    Element = hit.Element
                };
                fresh.Remaining = hit.IsBoss ? BossWindow : NormalWindow;
                fresh.LargestHit = 0;
                Insert(hit.TargetId, index);
            }

            ref Entry e = ref entries[index];
            long total = (long)e.Damage.Total + hit.Damage;
            e.Damage.Total = total > int.MaxValue ? int.MaxValue : (int)total;
            e.Damage.HitCount++;
            if (hit.Damage > e.LargestHit)
            {
                e.LargestHit = hit.Damage;
                e.Damage.Element = hit.Element;
            }
            e.Damage.IsCrit |= hit.IsCrit;
            e.Damage.IsBlocked &= hit.IsBlocked;
            e.Damage.Position = hit.Position;
            if (hit.TargetMaxHp > 0) e.Damage.TargetMaxHp = hit.TargetMaxHp;
            if (hit.TargetRadius > 0f) e.Damage.TargetRadius = hit.TargetRadius;

            if (hit.IsKillingBlow)
            {
                e.Damage.IsKillingBlow = true;
                FlushEntry(index);
            }
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            // Backwards: FlushEntry swaps the last entry into the freed index, which was already visited.
            for (int i = count - 1; i >= 0; i--)
            {
                entries[i].Remaining -= deltaTime;
                if (entries[i].Remaining <= 0f)
                {
                    FlushEntry(i);
                }
            }
        }

        /// <summary>Emits every open window now (e.g. before hiding the numbers).</summary>
        public void FlushAll()
        {
            for (int i = count - 1; i >= 0; i--) FlushEntry(i);
        }

        /// <summary>Drops every open window without emitting.</summary>
        public void Clear()
        {
            count = 0;
            for (int i = 0; i < table.Length; i++) table[i] = EMPTY;
        }

        private void FlushEntry(int index)
        {
            if (index < 0 || index >= count) return;
            AggregatedDamage damage = entries[index].Damage;
            RemoveAt(index);
            Sink?.OnAggregated(in damage);
        }

        private int FindOldestEntry()
        {
            int best = 0;
            float bestRemaining = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (entries[i].Remaining < bestRemaining)
                {
                    bestRemaining = entries[i].Remaining;
                    best = i;
                }
            }
            return best;
        }

        private static int Hash(int key) => (int)((uint)key * 2654435769u >> 7);

        /// <summary>Table slot holding <paramref name="key"/>, or the first empty slot as ~slot (negative).</summary>
        private int FindSlot(int key)
        {
            int slot = Hash(key) & tableMask;
            while (true)
            {
                int index = table[slot];
                if (index == EMPTY) return -1 - slot;
                if (entries[index].Damage.TargetId == key) return slot;
                slot = (slot + 1) & tableMask;
            }
        }

        private void Insert(int key, int index)
        {
            int slot = Hash(key) & tableMask;
            while (table[slot] != EMPTY) slot = (slot + 1) & tableMask;
            table[slot] = index;
        }

        private void RemoveAt(int index)
        {
            int key = entries[index].Damage.TargetId;
            int slot = FindSlot(key);
            if (slot >= 0) DeleteSlot(slot);

            int last = count - 1;
            if (index != last)
            {
                entries[index] = entries[last];
                int movedSlot = FindSlot(entries[index].Damage.TargetId);
                if (movedSlot >= 0) table[movedSlot] = index;
            }
            count--;
        }

        /// <summary>Linear-probing delete with backward shift (no tombstones).</summary>
        private void DeleteSlot(int slot)
        {
            int hole = slot;
            int next = (hole + 1) & tableMask;
            while (table[next] != EMPTY)
            {
                int home = Hash(entries[table[next]].Damage.TargetId) & tableMask;
                // Move the entry back if its home is not cyclically within (hole, next].
                bool homeInRange = hole <= next
                    ? home > hole && home <= next
                    : home > hole || home <= next;
                if (!homeInRange)
                {
                    table[hole] = table[next];
                    hole = next;
                }
                next = (next + 1) & tableMask;
            }
            table[hole] = EMPTY;
        }
    }
}
