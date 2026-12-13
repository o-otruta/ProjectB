using System;
using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>Releases the drops of a cone in order, even after the source enemy dies or returns to its pool.</summary>
    internal sealed class SurfaceConeSpreads
    {
        private const int Capacity = 64;

        private struct Front
        {
            public int Count;
            public int Placed;
            public float Started;
            public float GrowthSeconds;
            public float Expires;
            public SurfaceType Type;
            public ElementOwner Owner;
            public string SourceId;
        }

        private readonly Front[] fronts = new Front[Capacity];
        private readonly Vector3[] pieces = new Vector3[Capacity * SurfaceShapes.MaxPieces];
        private int active;

        public bool TryAdd(Vector3[] drops, int count, float now, float growth, float duration,
            SurfaceType type, ElementOwner owner, string sourceId)
        {
            if (active == Capacity) return false;
            for (int i = 0; i < fronts.Length; i++)
            {
                if (fronts[i].Count != 0) continue;
                Array.Copy(drops, 0, pieces, i * SurfaceShapes.MaxPieces, count);
                fronts[i] = new Front
                {
                    Count = count,
                    Placed = 1,
                    Started = now,
                    GrowthSeconds = growth,
                    Expires = now + duration,
                    Type = type,
                    Owner = owner,
                    SourceId = sourceId
                };
                active++;
                return true;
            }
            return false;
        }

        public void Tick(float now, SurfaceSystem surfaces)
        {
            if (active == 0) return;
            for (int i = 0; i < fronts.Length; i++)
            {
                ref Front front = ref fronts[i];
                if (front.Count == 0) continue;

                if (front.Expires <= now)
                {
                    Remove(i);
                    continue;
                }

                float progress = Mathf.Clamp01((now - front.Started) / front.GrowthSeconds);
                int placed = 1 + Mathf.FloorToInt((front.Count - 1) * progress);
                if (placed <= front.Placed) continue;

                int first = i * SurfaceShapes.MaxPieces + front.Placed;
                int count = placed - front.Placed;
                Front spill = front;
                front.Placed = placed;
                if (placed == front.Count) Remove(i);
                surfaces.PaintConeDrops(spill.Type, pieces, first, count, spill.Expires - now, spill.Owner, spill.SourceId);
            }
        }

        public void Clear()
        {
            if (active == 0) return;
            Array.Clear(fronts, 0, fronts.Length);
            active = 0;
        }

        public void ClearOwner(ElementOwner owner)
        {
            if (active == 0) return;
            for (int i = 0; i < fronts.Length; i++)
            {
                if (fronts[i].Count != 0 && fronts[i].Owner == owner) Remove(i);
            }
        }

        private void Remove(int index)
        {
            fronts[index] = default;
            active--;
        }
    }
}
