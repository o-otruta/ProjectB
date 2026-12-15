using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Placed obstacles bucketed by position: a candidate is tested only against the buckets its clearance can
    /// reach. The same answer as testing every placed obstacle.
    /// </summary>
    internal sealed class PlacementGrid
    {
        private readonly float half;
        private readonly float cell;
        private readonly int dim;
        private readonly int[] heads;
        private readonly List<int> next;

        public PlacementGrid(float arenaSize, float cellSize, int capacity)
        {
            half = arenaSize * 0.5f;
            cell = cellSize;
            dim = Mathf.Max(1, Mathf.CeilToInt(arenaSize / cellSize));
            heads = new int[dim * dim];
            for (int i = 0; i < heads.Length; i++) heads[i] = -1;
            next = new List<int>(capacity);
        }

        private int Cell(float metres) => Mathf.Clamp(Mathf.FloorToInt((metres + half) / cell), 0, dim - 1);

        public void Add(Vector3 position, int index)
        {
            int bucket = Cell(position.z) * dim + Cell(position.x);
            while (next.Count <= index) next.Add(-1);
            next[index] = heads[bucket];
            heads[bucket] = index;
        }

        /// <summary>Some placed obstacle is closer than radius + its radius + <paramref name="extra"/>.</summary>
        public bool Overlaps(Vector3 position, float radius, float maxPlacedRadius, IReadOnlyList<Vector3> positions,
            IReadOnlyList<float> radii = null, float extra = 0f)
        {
            float reach = radius + maxPlacedRadius + extra;
            int minX = Cell(position.x - reach), maxX = Cell(position.x + reach);
            int minZ = Cell(position.z - reach), maxZ = Cell(position.z + reach);
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    for (int i = heads[z * dim + x]; i >= 0; i = next[i])
                    {
                        float minSep = radius + (radii == null ? 0f : radii[i]) + extra;
                        float dx = positions[i].x - position.x;
                        float dz = positions[i].z - position.z;
                        if (dx * dx + dz * dz < minSep * minSep) return true;
                    }
                }
            }
            return false;
        }
    }
}
