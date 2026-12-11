using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>What a spreading reaction does to the cells it runs through (Sprint 21.18).</summary>
    internal enum SpreadKind : byte
    {
        /// <summary>Fire in poison: every connected poison cell explodes and burns on.</summary>
        Explode = 0,
        /// <summary>Fire in tar: Wildfire runs through the connected tar.</summary>
        Ignite = 1,
        /// <summary>Lightning in water: the whole connected water is under current.</summary>
        Electrify = 2,
        /// <summary>Frost in water: the whole connected water freezes.</summary>
        Freeze = 3
    }

    /// <summary>
    /// Sprint 21.18: reactions that run through a whole connected puddle, as in DOS2 — a front that moves from cell to
    /// cell at the speed of its kind (<see cref="ReactionConfig"/>), so fire visibly races across tar and an explosion
    /// rolls through poison. There is no depth limit: the front stops where the puddle ends. Fronts are kept in one
    /// min-heap of cell steps ordered by due time; each front ("wave") shares one record for the result. This class
    /// only keeps the fronts; <see cref="SurfaceSystem"/> converts the cells.
    /// </summary>
    internal sealed class SurfaceSpread
    {
        public struct Wave
        {
            public bool Active;
            public SpreadKind Kind;
            /// <summary>Unique id, written into <see cref="SurfaceCellMap.Chunk.Stamp"/> of the cells it reached.</summary>
            public int Id;
            public ElementOwner Owner;
            public float Potency;
            public float BasePotency;
            public float Trigger;
            /// <summary>Record the converted cells join (made on the first conversion).</summary>
            public ushort Spill;
            public int Steps;
            public int Converted;
            public bool Recorded;
            /// <summary>Seconds per cell of the front.</summary>
            public float StepTime;
            // Cells converted since the last burst of visuals: centroid and extent.
            public float SumX;
            public float SumZ;
            public float MinX;
            public float MinZ;
            public float MaxX;
            public float MaxZ;
            public int Pending;
            public float NextBurst;
            // Explosions: the blast of this frame (for the damage pass).
            public int FrameBlasts;
            public float FrameMinX;
            public float FrameMinZ;
            public float FrameMaxX;
            public float FrameMaxZ;
            public int Damage;
            public int DamageDealt;
            /// <summary>Wildfire / explosion started by this wave in neighbouring tar / poison (one each).</summary>
            public int ChildIgnite;
            public int ChildExplode;
        }

        public struct Step
        {
            public float Due;
            public int Cell;
            public short Wave;
        }

        private Wave[] waves;
        private Step[] heap;
        private int nextId;

        public int StepCount { get; private set; }
        public int WaveCount { get; private set; }
        public int Capacity => waves.Length;

        public SurfaceSpread(int maxWaves, int stepCapacity)
        {
            waves = new Wave[Mathf.Clamp(maxWaves, 4, short.MaxValue)];
            heap = new Step[Mathf.Max(64, stepCapacity)];
        }

        public ref Wave Get(int index) => ref waves[index];

        public bool IsActive(int index) => index >= 0 && index < waves.Length && waves[index].Active;

        public static int Pack(int x, int z) => (z << 16) | x;

        public static void Unpack(int cell, out int x, out int z)
        {
            x = cell & 0xFFFF;
            z = cell >> 16;
        }

        /// <summary>A new front; −1 when every slot is busy (the caller converts at once instead).</summary>
        public int Begin(SpreadKind kind, ElementOwner owner, float potency, float trigger, float stepTime)
        {
            for (int i = 0; i < waves.Length; i++)
            {
                ref Wave w = ref waves[i];
                if (w.Active) continue;
                w = default;
                w.Active = true;
                w.Kind = kind;
                nextId = nextId >= int.MaxValue - 1 ? 1 : nextId + 1;
                w.Id = nextId;
                w.Owner = owner;
                w.Potency = potency;
                w.BasePotency = potency;
                w.Trigger = trigger;
                w.StepTime = Mathf.Max(0f, stepTime);
                w.ChildIgnite = -1;
                w.ChildExplode = -1;
                w.MinX = w.MinZ = float.MaxValue;
                w.MaxX = w.MaxZ = float.MinValue;
                w.FrameMinX = w.FrameMinZ = float.MaxValue;
                w.FrameMaxX = w.FrameMaxZ = float.MinValue;
                WaveCount++;
                return i;
            }
            return -1;
        }

        public void End(int index)
        {
            if (!IsActive(index)) return;
            waves[index].Active = false;
            WaveCount--;
        }

        /// <summary>
        /// Hard ceiling of queued cell steps (3 MB). Each wave visits a cell a bounded number of times, so a real fight
        /// stays far below it; it only guards the memory of the Web player if a rule ever feeds a front back into itself.
        /// </summary>
        public const int MaxSteps = 1 << 18;

        /// <summary>Queues a cell; false when the queue is at <see cref="MaxSteps"/> (the caller converts at once).</summary>
        public bool Push(int wave, int cell, float due)
        {
            if (StepCount == heap.Length)
            {
                if (heap.Length >= MaxSteps) return false;
                System.Array.Resize(ref heap, Mathf.Min(MaxSteps, heap.Length * 2));
            }
            int i = StepCount++;
            var step = new Step { Due = due, Cell = cell, Wave = (short)wave };
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (heap[parent].Due <= due) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = step;
            waves[wave].Steps++;
            return true;
        }

        public bool TryPeek(out Step step)
        {
            if (StepCount == 0)
            {
                step = default;
                return false;
            }
            step = heap[0];
            return true;
        }

        public Step Pop()
        {
            Step top = heap[0];
            Step last = heap[--StepCount];
            int i = 0;
            int count = StepCount;
            while (true)
            {
                int child = 2 * i + 1;
                if (child >= count) break;
                if (child + 1 < count && heap[child + 1].Due < heap[child].Due) child++;
                if (heap[child].Due >= last.Due) break;
                heap[i] = heap[child];
                i = child;
            }
            if (count > 0) heap[i] = last;
            waves[top.Wave].Steps--;
            return top;
        }

        public void Clear()
        {
            StepCount = 0;
            for (int i = 0; i < waves.Length; i++) waves[i].Active = false;
            WaveCount = 0;
        }
    }
}
