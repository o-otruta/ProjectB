using System.Collections.Generic;
using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    internal sealed class IceGeyserLayout
    {
        private readonly PlacementGrid grid;
        public IReadOnlyList<Vector3> Positions { get; }

        private IceGeyserLayout(PlacementGrid grid, List<Vector3> positions)
        {
            this.grid = grid;
            Positions = positions;
        }

        public bool Overlaps(Vector3 center, float radius) => grid.Overlaps(center, radius, 0f, Positions);

        public static IceGeyserLayout Generate(ArenaConfig arena, int seed, Vector2 lawnOffset,
            FrozenLakeMap lakes, IReadOnlyList<Vector3> props, IReadOnlyList<float> propRadii,
            IReadOnlyList<ExplosiveBarrel> barrels, ChallengeShrine shrine, Vector3 start)
        {
            GeyserSettings settings = arena.Geysers;
            if (settings == null || !settings.Enabled || settings.DensityPerHectare.y <= 0f) return null;

            float half = Mathf.Max(0f, arena.ArenaSize * 0.5f - settings.IceRadius);
            float safe = settings.SafeRadius + settings.VentClearance;
            float area = Mathf.Max(0f, 4f * half * half - Mathf.PI * safe * safe);
            var random = new System.Random(unchecked(seed * 197 + 22055));
            float density = Mathf.Lerp(settings.DensityPerHectare.x, settings.DensityPerHectare.y, (float)random.NextDouble());
            int count = Mathf.RoundToInt(area * Mathf.Max(0f, density) / 10000f);
            if (count == 0) return null;

            var positions = new List<Vector3>(count);
            var vents = new PlacementGrid(arena.ArenaSize, Mathf.Max(1f, settings.MinSpacing), count);
            float maxPropRadius = 0f;
            for (int i = 0; i < props.Count; i++) maxPropRadius = Mathf.Max(maxPropRadius, propRadii[i]);
            float rim = settings.VentClearance;
            var propGrid = new PlacementGrid(arena.ArenaSize, Mathf.Max(1f, maxPropRadius + rim), props.Count);
            for (int i = 0; i < props.Count; i++) propGrid.Add(props[i], i);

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
            for (int attempt = 0; attempt < count * 100 && positions.Count < count; attempt++)
            {
                Vector3 p = new(Mathf.Lerp(-half, half, (float)random.NextDouble()), 0f,
                    Mathf.Lerp(-half, half, (float)random.NextDouble()));
                if (DistanceSquared(p, start) < safe * safe) continue;
                if (vents.Overlaps(p, settings.MinSpacing, 0f, positions)) continue;
                if (propGrid.Overlaps(p, rim, maxPropRadius, props, propRadii)) continue;
                if (lakes != null && lakes.Overlaps(p.x, p.z, rim)) continue;
                if (snow.Enabled && !OnSnow(p, rim, snow, lawnOffset, snowThreshold, tileSize, pathScale, pathWidth)) continue;
                if (shrine != null && DistanceSquared(p, shrine.transform.position) < (rim + 2f) * (rim + 2f)) continue;

                bool nearBarrel = false;
                for (int i = 0; i < barrels.Count; i++)
                {
                    if (barrels[i] == null || DistanceSquared(p, barrels[i].transform.position) >= (rim + 1f) * (rim + 1f)) continue;
                    nearBarrel = true;
                    break;
                }
                if (nearBarrel) continue;
                vents.Add(p, positions.Count);
                positions.Add(p);
            }
            return new IceGeyserLayout(vents, positions);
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
