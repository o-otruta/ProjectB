using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>Static XZ obstacle occupancy. Four samples per cell keep steering precise at narrow corners.</summary>
    public sealed class ObstacleGrid
    {
        private const float EdgeInset = 0.001f;
        private static readonly Vector3[] Directions =
        {
            Vector3.right, new Vector3(1f, 0f, 1f).normalized, Vector3.forward,
            new Vector3(-1f, 0f, 1f).normalized, Vector3.left, new Vector3(-1f, 0f, -1f).normalized,
            Vector3.back, new Vector3(1f, 0f, -1f).normalized
        };

        private readonly int width;
        private readonly int samplesPerSide;
        private readonly float sampleSize;
        private readonly float inverseSampleSize;
        private readonly float origin;
        private readonly byte[] occupied;
        private readonly ushort[] outwardDirections;

        private ObstacleGrid(float arenaSize, float cellSize)
        {
            width = Mathf.Max(1, Mathf.CeilToInt(arenaSize / cellSize));
            samplesPerSide = width * 2;
            sampleSize = arenaSize / samplesPerSide;
            inverseSampleSize = 1f / sampleSize;
            origin = -arenaSize * 0.5f;
            occupied = new byte[width * width];
            outwardDirections = new ushort[occupied.Length];
        }

        public static ObstacleGrid Bake(
            float arenaSize, float cellSize, float clearance, IReadOnlyList<GameObject> obstacles, int obstacleMask)
        {
            var grid = new ObstacleGrid(arenaSize, cellSize);
            Physics.SyncTransforms();
            for (int i = 0; i < obstacles.Count; i++)
            {
                var colliders = obstacles[i].GetComponentsInChildren<Collider>();
                for (int j = 0; j < colliders.Length; j++)
                {
                    var collider = colliders[j];
                    if (!collider.enabled || collider.isTrigger || (obstacleMask & (1 << collider.gameObject.layer)) == 0) continue;
                    grid.BakeBounds(collider.bounds, clearance, obstacleMask);
                }
            }
            grid.BakeDirections();
            return grid;
        }

        private void BakeBounds(Bounds bounds, float clearance, int obstacleMask)
        {
            int minX = Mathf.Max(0, ToSample(bounds.min.x - clearance));
            int maxX = Mathf.Min(samplesPerSide - 1, ToSample(bounds.max.x + clearance));
            int minZ = Mathf.Max(0, ToSample(bounds.min.z - clearance));
            int maxZ = Mathf.Min(samplesPerSide - 1, ToSample(bounds.max.z + clearance));
            float extent = sampleSize * 0.5f + clearance;
            // Match the height band used by the ground enemy casts.
            var halfExtents = new Vector3(extent, clearance, extent);
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    int cell = CellIndex(x, z);
                    int flag = 1 << SampleIndex(x, z);
                    if ((occupied[cell] & flag) != 0) continue;
                    if (Physics.CheckBox(SampleCenter(x, z, 0.5f), halfExtents, Quaternion.identity, obstacleMask, QueryTriggerInteraction.Ignore))
                    {
                        occupied[cell] |= (byte)flag;
                    }
                }
            }
        }

        private void BakeDirections()
        {
            for (int cell = 0; cell < occupied.Length; cell++)
            {
                if (occupied[cell] == 0) continue;
                int startX = (cell % width) * 2;
                int startZ = (cell / width) * 2;
                for (int z = Mathf.Max(0, startZ - 1); z < Mathf.Min(samplesPerSide, startZ + 3); z++)
                {
                    for (int x = Mathf.Max(0, startX - 1); x < Mathf.Min(samplesPerSide, startX + 3); x++)
                    {
                        if (Blocked(x, z) || ReadDirection(x, z) != Vector3.zero) continue;
                        var normal = Vector3.zero;
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (!Blocked(x + dx, z + dz)) continue;
                                normal.x -= dx;
                                normal.z -= dz;
                            }
                        }
                        if (normal == Vector3.zero) continue;

                        int direction = 0;
                        for (int i = 1; i < Directions.Length; i++)
                        {
                            if (Vector3.Dot(normal, Directions[i]) > Vector3.Dot(normal, Directions[direction])) direction = i;
                        }
                        outwardDirections[CellIndex(x, z)] |= (ushort)((direction + 1) << (SampleIndex(x, z) * 4));
                    }
                }
            }
        }

        /// <summary>
        /// Marks the canal water of an arena as occupied (22.5a4): enemies stop at the curb and slide along it, bridges
        /// stay open. A sample is blocked when open liquid lies under its centre.
        /// </summary>
        public void BlockCanals(ProjectB.Data.CanalLayout canals)
        {
            if (canals == null || canals.IsEmpty) return;
            var legs = canals.Legs;
            for (int i = 0; i < legs.Count; i++)
            {
                RectInt leg = legs[i];
                int minX = Mathf.Max(0, ToSample(leg.xMin - 1f));
                int maxX = Mathf.Min(samplesPerSide - 1, ToSample(leg.xMax + 1f));
                int minZ = Mathf.Max(0, ToSample(leg.yMin - 1f));
                int maxZ = Mathf.Min(samplesPerSide - 1, ToSample(leg.yMax + 1f));
                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        Vector3 center = SampleCenter(x, z, 0f);
                        if (canals.IsLiquid(center.x, center.z)) occupied[CellIndex(x, z)] |= (byte)(1 << SampleIndex(x, z));
                    }
                }
            }
            BakeDirections();
        }

        public bool IsBlocked(Vector3 position) => Blocked(ToSample(position.x), ToSample(position.z));

        public bool TrySlide(Vector3 position, Vector3 direction, float probe, out Vector3 slidDirection)
        {
            slidDirection = direction;
            if (Sweep(position, direction, probe, out Vector3 normal, out _) >= probe) return false;

            Vector3 tangent = Vector3.Cross(normal, Vector3.up);
            if (Vector3.Dot(tangent, direction) < 0f) tangent = -tangent;
            float forward = ClampStep(position, tangent, probe);
            if (forward < probe)
            {
                float backward = ClampStep(position, -tangent, probe);
                if (backward > forward) tangent = -tangent;
                forward = Mathf.Max(forward, backward);
            }
            slidDirection = forward > EdgeInset ? tangent : normal;
            return true;
        }

        // An external teleport or pull can start steering inside rasterized occupancy.
        public bool TryGetEscapeDirection(Vector3 position, out Vector3 direction)
        {
            int x = ToSample(position.x);
            int z = ToSample(position.z);
            direction = Vector3.zero;
            if (!Blocked(x, z)) return false;

            x = Mathf.Clamp(x, 0, samplesPerSide - 1);
            z = Mathf.Clamp(z, 0, samplesPerSide - 1);
            float bestDistance = float.PositiveInfinity;
            for (int radius = 0; radius < samplesPerSide && direction == Vector3.zero; radius++)
            {
                for (int dz = -radius; dz <= radius; dz++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) != radius || Blocked(x + dx, z + dz)) continue;
                        Vector3 offset = SampleCenter(x + dx, z + dz, position.y) - position;
                        if (offset.sqrMagnitude >= bestDistance) continue;
                        bestDistance = offset.sqrMagnitude;
                        direction = offset;
                    }
                }
            }
            direction.Normalize();
            return true;
        }

        public float ClampStep(Vector3 position, Vector3 direction, float distance, float padding = 0f)
        {
            if (distance <= 0f) return 0f;
            float probe = distance + padding;
            float clearDistance = Sweep(position, direction, probe, out _, out bool hit);
            return hit ? Mathf.Max(0f, clearDistance - padding - EdgeInset) : distance;
        }

        private float Sweep(Vector3 position, Vector3 direction, float distance, out Vector3 normal, out bool hit)
        {
            int x = ToSample(position.x);
            int z = ToSample(position.z);
            hit = Blocked(x, z);
            normal = Vector3.zero;
            if (hit) return 0f;
            if (x == ToSample(position.x + direction.x * distance) &&
                z == ToSample(position.z + direction.z * distance)) return distance;

            int stepX = direction.x > 0f ? 1 : -1;
            int stepZ = direction.z > 0f ? 1 : -1;
            float deltaX = direction.x == 0f ? float.PositiveInfinity : sampleSize / Mathf.Abs(direction.x);
            float deltaZ = direction.z == 0f ? float.PositiveInfinity : sampleSize / Mathf.Abs(direction.z);
            float nextX = direction.x == 0f ? float.PositiveInfinity :
                (origin + (x + (stepX > 0 ? 1 : 0)) * sampleSize - position.x) / direction.x;
            float nextZ = direction.z == 0f ? float.PositiveInfinity :
                (origin + (z + (stepZ > 0 ? 1 : 0)) * sampleSize - position.z) / direction.z;
            while (Mathf.Min(nextX, nextZ) <= distance)
            {
                bool crossX = nextX <= nextZ;
                bool crossZ = nextZ <= nextX;
                int acrossX = x + (crossX ? stepX : 0);
                int acrossZ = z + (crossZ ? stepZ : 0);
                if (Blocked(acrossX, acrossZ) || (crossX && crossZ && (Blocked(acrossX, z) || Blocked(x, acrossZ))))
                {
                    hit = true;
                    normal = ReadDirection(x, z);
                    if (Vector3.Dot(normal, direction) >= -0.1f)
                        normal = new Vector3(crossX ? -stepX : 0f, 0f, crossZ ? -stepZ : 0f).normalized;
                    return Mathf.Max(0f, Mathf.Min(nextX, nextZ));
                }
                x = acrossX;
                z = acrossZ;
                if (crossX) nextX += deltaX;
                if (crossZ) nextZ += deltaZ;
            }
            return distance;
        }

        private bool Blocked(int x, int z) =>
            (uint)x >= (uint)samplesPerSide || (uint)z >= (uint)samplesPerSide ||
            (occupied[CellIndex(x, z)] & (1 << SampleIndex(x, z))) != 0;

        private Vector3 ReadDirection(int x, int z)
        {
            int code = (outwardDirections[CellIndex(x, z)] >> (SampleIndex(x, z) * 4)) & 15;
            return code == 0 ? Vector3.zero : Directions[code - 1];
        }

        private int CellIndex(int x, int z) => (z >> 1) * width + (x >> 1);
        private static int SampleIndex(int x, int z) => ((z & 1) << 1) | (x & 1);
        private int ToSample(float coordinate) => Mathf.FloorToInt((coordinate - origin) * inverseSampleSize);
        private Vector3 SampleCenter(int x, int z, float y) =>
            new Vector3(origin + (x + 0.5f) * sampleSize, y, origin + (z + 0.5f) * sampleSize);
    }
}
