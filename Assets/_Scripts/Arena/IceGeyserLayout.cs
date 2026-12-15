using System;
using System.Collections.Generic;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    internal static class IceGeyserLayout
    {
        public static Vector3[] Generate(ArenaConfig arena, int seed, Vector2 lawnOffset,
            FrozenLakeMap lakes, IReadOnlyList<Vector3> props, IReadOnlyList<float> propRadii,
            IReadOnlyList<ExplosiveBarrel> barrels, ChallengeShrine shrine, Vector3 start)
        {
            GeyserSettings settings = arena.Geysers;
            if (settings == null || !settings.Enabled || settings.Count.y <= 0) return Array.Empty<Vector3>();

            var random = new System.Random(unchecked(seed * 197 + 22055));
            int count = random.Next(Mathf.Max(0, settings.Count.x), Mathf.Max(settings.Count.x, settings.Count.y) + 1);
            var positions = new List<Vector3>(count);
            GrassScatterPattern snow = arena.ResolveGrassPattern();
            Material floor = arena.FloorMaterial;
            float pathWidth = floor != null ? floor.GetFloat("_PathWidth") : 0f;
            float pathScale = floor != null ? floor.GetFloat("_PathScale") : 1f;
            float tileSize = floor != null ? Mathf.Max(0.1f, floor.GetFloat("_TileSize")) : 1f;
            // Keep a full vent on deep snow. The floor separately carves paths through those snow fields.
            float snowThreshold = floor != null
                ? Mathf.Lerp(arena.LawnEdgeStart, arena.LawnEdgeEnd,
                    floor.GetFloat("_MosaicStart") + floor.GetFloat("_MosaicEdgeJitter") * 0.5f)
                : arena.LawnEdgeEnd;
            float half = arena.ArenaSize * 0.5f - settings.IceRadius;
            float reach = Mathf.Min(half, settings.MaxDistanceFromStart);
            float rim = settings.VentClearance;

            for (int attempt = 0; attempt < count * 100 && positions.Count < count; attempt++)
            {
                float angle = (float)random.NextDouble() * (2f * Mathf.PI);
                float distance = Mathf.Sqrt((float)random.NextDouble()) * reach;
                Vector3 p = new(start.x + Mathf.Cos(angle) * distance, 0f, start.z + Mathf.Sin(angle) * distance);
                if (distance < settings.SafeRadius + rim || Mathf.Abs(p.x) > half || Mathf.Abs(p.z) > half) continue;
                if (lakes != null && lakes.Overlaps(p.x, p.z, rim)) continue;
                if (snow.Enabled && !OnSnow(p, rim, snow, lawnOffset, snowThreshold, tileSize, pathScale, pathWidth)) continue;
                if (Near(positions, p, settings.MinSpacing)) continue;
                if (Near(props, p, rim, propRadii)) continue;
                if (shrine != null && DistanceSquared(p, shrine.transform.position) < (rim + 2f) * (rim + 2f)) continue;

                bool nearBarrel = false;
                for (int i = 0; i < barrels.Count; i++)
                {
                    if (barrels[i] == null || DistanceSquared(p, barrels[i].transform.position) >= (rim + 1f) * (rim + 1f)) continue;
                    nearBarrel = true;
                    break;
                }
                if (!nearBarrel) positions.Add(p);
            }
            return positions.ToArray();
        }

        internal static bool Near(IReadOnlyList<Vector3> points, Vector3 center, float padding,
            IReadOnlyList<float> radii = null)
        {
            for (int i = 0; i < points.Count; i++)
            {
                float radius = padding + (radii == null ? 0f : radii[i]);
                if (DistanceSquared(center, points[i]) < radius * radius) return true;
            }
            return false;
        }

        internal static float DistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x;
            float z = a.z - b.z;
            return x * x + z * z;
        }

        private static bool OnSnow(Vector3 p, float radius, GrassScatterPattern snow, Vector2 offset,
            float threshold, float tileSize, float pathScale, float pathWidth)
        {
            if (snow.Acceptance(snow.Noise(p.x, p.z, offset.x, offset.y)) < threshold) return false;
            for (int z = Mathf.FloorToInt((p.z - radius) / tileSize); z <= Mathf.FloorToInt((p.z + radius) / tileSize); z++)
            {
                float rowOffset = CobblestoneGrid.RowOffset(z);
                int left = Mathf.FloorToInt((p.x - radius) / tileSize - rowOffset);
                int right = Mathf.FloorToInt((p.x + radius) / tileSize - rowOffset);
                for (int x = left; x <= right; x++)
                {
                    Vector2 tile = CobblestoneGrid.CellCenter(x, z, tileSize);
                    if (snow.Acceptance(snow.Noise(tile.x, tile.y, offset.x, offset.y)) < threshold) return false;
                    // TilePath in ArenaGround.shader, sampled at the same tile centre.
                    float noise = Noise(tile / Mathf.Max(1f, pathScale) + Vector2.one * 41.7f) * 0.8f
                        + Noise(tile / Mathf.Max(1f, pathScale * 0.31f) + Vector2.one * 5.1f) * 0.2f;
                    if (Mathf.Abs(noise - 0.5f) < pathWidth) return false;
                }
            }
            return true;
        }

        private static float Noise(Vector2 p)
        {
            var cell = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));
            Vector2 t = p - cell;
            float x = t.x * t.x * (3f - 2f * t.x);
            float z = t.y * t.y * (3f - 2f * t.y);
            return Mathf.Lerp(Mathf.Lerp(Hash(cell), Hash(cell + Vector2.right), x),
                Mathf.Lerp(Hash(cell + Vector2.up), Hash(cell + Vector2.one), x), z);
        }

        private static float Hash(Vector2 p)
        {
            float value = p.x * 0.06711056f + p.y * 0.00583715f;
            value = 52.9829189f * (value - Mathf.Floor(value));
            return value - Mathf.Floor(value);
        }
    }
}
