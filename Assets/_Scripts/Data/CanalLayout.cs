using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>Sunken poison canals of a map (22.5a4): how many, how long, where the bridges go.</summary>
    [Serializable]
    public sealed class CanalSettings
    {
        [Tooltip("Sunken poison canals with bridges. The hero dies if he walks in; enemies go round by the bridges.")]
        public bool Enabled;
        [Tooltip("Canals the layout tries to place (each 1-3 straight legs). Fewer fit if the arena fills up.")]
        [Min(0)] public int Count = 120;
        [Tooltip("Canal width in floor tiles (1 m).")]
        [Min(1)] public int Width = 3;
        [Tooltip("Length of one straight leg in metres (min, max).")]
        public Vector2Int LegLength = new(8, 25);
        [Range(1, 4)] public int MaxLegs = 3;
        [Tooltip("Distance between two bridges along a leg in metres (min, max).")]
        public Vector2Int BridgeSpacing = new(8, 12);
        [Tooltip("Bridge width across the walking direction, in tiles.")]
        [Min(1)] public int BridgeWidth = 3;
        [Tooltip("Dry ground kept between two canals, in metres.")]
        [Min(1)] public int MinGap = 5;
        [Tooltip("No canal closer than this to the arena centre (the hero's start), in metres.")]
        [Min(0f)] public float SafeRadius = 14f;
        [Tooltip("No canal closer than this to the arena border, in metres.")]
        [Min(0)] public int BorderMargin = 6;
        [Tooltip("How far inside open liquid the hero's centre must be before he falls in, in metres.")]
        [Range(0f, 0.5f)] public float HeroFallMargin = 0.3f;
        [Tooltip("Ground this far from any canal counts as firm: Second Wind and revive put the hero back there.")]
        [Min(0.5f)] public float FirmGroundDistance = 1f;
        [Tooltip("Ground kept free of obstacles and lights beyond each end of a bridge, in metres: the way onto it stays open.")]
        [Min(0f)] public float BridgeApproach = 3f;
        [Tooltip("Bridge model, walked along z with its deck centred on the pivot; it must fit Width x BridgeWidth " +
                 "(its rail colliders keep the hero on the deck).")]
        public GameObject BridgePrefab;
    }

    public enum CanalCell : byte
    {
        None = 0,
        Bridge = 128,
        Water = 255
    }

    /// <summary>A bridge across one canal leg: its deck squares and the direction it is walked along.</summary>
    public readonly struct CanalBridge
    {
        public readonly RectInt Rect;
        /// <summary>True when the bridge is walked along x (it crosses a canal that runs along z).</summary>
        public readonly bool AlongX;

        public CanalBridge(RectInt rect, bool alongX)
        {
            Rect = rect;
            AlongX = alongX;
        }

        public Vector3 Center => new(Rect.center.x, 0f, Rect.center.y);
        /// <summary>Deck length along the walking direction: the canal width.</summary>
        public int Span => AlongX ? Rect.width : Rect.height;
        /// <summary>Deck width across the walking direction.</summary>
        public int Width => AlongX ? Rect.height : Rect.width;
    }

    /// <summary>
    /// The canal map of one arena on 1 m squares (world square [x, x + 1) x [z, z + 1) is one byte). The floor shader
    /// draws a tile as liquid when the square under the tile centre is canal (water or bridge), so canal edges follow
    /// the running-bond tiles (<see cref="CobblestoneGrid"/>). Bridges are models over the liquid: the deck covers its
    /// squares and overhangs the banks by half a metre at both ends, over the half tiles of the bond that the floor
    /// draws as canal there. <see cref="IsLiquid"/> tells where the hero falls: liquid is drawn there and no deck
    /// covers it.
    /// </summary>
    public sealed class CanalLayout
    {
        private readonly byte[] squares;
        private readonly List<RectInt> legs = new();
        private readonly List<CanalBridge> bridges = new();

        /// <summary>Squares per side; the map covers [-Size / 2, Size / 2) on both axes.</summary>
        public int Size { get; }
        public int Origin => -Size / 2;
        public IReadOnlyList<RectInt> Legs => legs;
        public IReadOnlyList<CanalBridge> Bridges => bridges;
        /// <summary>One byte per square, row by row from (Origin, Origin): the floor's canal texture.</summary>
        public byte[] Squares => squares;
        public bool IsEmpty => legs.Count == 0;

        private CanalLayout(int size)
        {
            Size = Mathf.Max(1, size);
            squares = new byte[Size * Size];
        }

        public CanalCell Square(int x, int z)
        {
            int ix = x - Origin;
            int iz = z - Origin;
            if (ix < 0 || iz < 0 || ix >= Size || iz >= Size) return CanalCell.None;
            return (CanalCell)squares[iz * Size + ix];
        }

        /// <summary>The canal kind of the floor tile under a world point (1 m tiles): what the floor draws there.</summary>
        public CanalCell AtTile(float x, float z)
        {
            int row = Mathf.FloorToInt(z);
            float offset = CobblestoneGrid.RowOffset(row);
            int column = Mathf.FloorToInt(x - offset);
            float centerX = column + offset + 0.5f;
            return Square(Mathf.FloorToInt(centerX), row);
        }

        /// <summary>True when the point lies on a bridge square (the deck's span over the canal).</summary>
        public bool OnBridge(float x, float z) => Square(Mathf.FloorToInt(x), Mathf.FloorToInt(z)) == CanalCell.Bridge;

        /// <summary>
        /// Open canal liquid under the point: the floor draws liquid there and no bridge deck covers it. A bridge tile
        /// reaching onto the bank is under the deck's overhang; a bridge tile reaching over the water beside the deck is
        /// liquid.
        /// </summary>
        public bool IsLiquid(float x, float z)
        {
            CanalCell own = Square(Mathf.FloorToInt(x), Mathf.FloorToInt(z));
            if (own == CanalCell.Bridge) return false;
            CanalCell tile = AtTile(x, z);
            return own == CanalCell.Water ? tile != CanalCell.None : tile == CanalCell.Water;
        }

        /// <summary>True when the point and the four points <paramref name="margin"/> around it are all open liquid.</summary>
        public bool IsLiquidAround(float x, float z, float margin)
        {
            return IsLiquid(x, z) && IsLiquid(x + margin, z) && IsLiquid(x - margin, z)
                && IsLiquid(x, z + margin) && IsLiquid(x, z - margin);
        }

        /// <summary>
        /// True when a circle of <paramref name="radius"/> metres touches a bridge or the ground <paramref name="approach"/>
        /// metres beyond either of its ends: obstacles there would block the way onto the bridge.
        /// </summary>
        public bool NearBridgeApproach(float x, float z, float radius, float approach)
        {
            for (int i = 0; i < bridges.Count; i++)
            {
                RectInt r = bridges[i].Rect;
                float minX = r.xMin, maxX = r.xMax, minZ = r.yMin, maxZ = r.yMax;
                if (bridges[i].AlongX)
                {
                    minX -= approach;
                    maxX += approach;
                }
                else
                {
                    minZ -= approach;
                    maxZ += approach;
                }
                float nx = Mathf.Clamp(x, minX, maxX);
                float nz = Mathf.Clamp(z, minZ, maxZ);
                if ((nx - x) * (nx - x) + (nz - z) * (nz - z) <= radius * radius) return true;
            }
            return false;
        }

        /// <summary>True when any square within <paramref name="radius"/> metres (square neighbourhood) is canal.</summary>
        public bool NearCanal(float x, float z, float radius)
        {
            int r = Mathf.CeilToInt(radius) + 1;
            int cx = Mathf.FloorToInt(x);
            int cz = Mathf.FloorToInt(z);
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Square(cx + dx, cz + dz) == CanalCell.None) continue;
                float nx = Mathf.Clamp(x, cx + dx, cx + dx + 1);
                float nz = Mathf.Clamp(z, cz + dz, cz + dz + 1);
                if ((nx - x) * (nx - x) + (nz - z) * (nz - z) <= radius * radius) return true;
            }
            return false;
        }

        public static CanalLayout Empty(float arenaSize) => new(Mathf.CeilToInt(arenaSize));

        public static CanalLayout Generate(CanalSettings settings, float arenaSize, int seed)
        {
            var layout = new CanalLayout(Mathf.CeilToInt(arenaSize));
            if (settings == null || !settings.Enabled || settings.Count <= 0) return layout;

            var rng = new System.Random(unchecked(seed * 7919 + 4111));
            int half = layout.Size / 2 - Mathf.Max(0, settings.BorderMargin) - settings.Width;
            int width = Mathf.Max(1, settings.Width);
            int expand = width / 2;
            int minLeg = Mathf.Max(width + 2, settings.LegLength.x);
            int maxLeg = Mathf.Max(minLeg, settings.LegLength.y);
            float safe = settings.SafeRadius + width;
            var candidate = new List<RectInt>(4);
            var turns = new List<Vector2Int>(5);

            int placed = 0;
            for (int attempt = 0; attempt < settings.Count * 12 && placed < settings.Count; attempt++)
            {
                candidate.Clear();
                turns.Clear();
                var point = new Vector2Int(rng.Next(-half, half + 1), rng.Next(-half, half + 1));
                turns.Add(point);
                bool alongX = rng.Next(2) == 0;
                int legCount = rng.Next(1, Mathf.Max(1, settings.MaxLegs) + 1);
                for (int i = 0; i < legCount; i++)
                {
                    int length = rng.Next(minLeg, maxLeg + 1) * (rng.Next(2) == 0 ? 1 : -1);
                    point += alongX ? new Vector2Int(length, 0) : new Vector2Int(0, length);
                    turns.Add(point);
                    alongX = !alongX;
                }

                bool fits = true;
                for (int i = 0; i + 1 < turns.Count && fits; i++)
                {
                    Vector2Int a = turns[i];
                    Vector2Int b = turns[i + 1];
                    int minX = Mathf.Min(a.x, b.x) - expand;
                    int minZ = Mathf.Min(a.y, b.y) - expand;
                    var rect = new RectInt(minX, minZ, Mathf.Abs(b.x - a.x) + width, Mathf.Abs(b.y - a.y) + width);
                    fits = Inside(rect, half) && !NearCircle(rect, safe) && layout.Clear(rect, settings.MinGap);
                    candidate.Add(rect);
                }
                if (!fits) continue;

                foreach (RectInt rect in candidate)
                {
                    layout.Fill(rect, CanalCell.Water);
                    layout.legs.Add(rect);
                }
                foreach (RectInt rect in candidate) layout.AddBridges(rect, width, settings, rng);
                placed++;
            }
            return layout;
        }

        private static bool Inside(RectInt rect, int half) =>
            rect.xMin >= -half && rect.yMin >= -half && rect.xMax <= half && rect.yMax <= half;

        private static bool NearCircle(RectInt rect, float radius)
        {
            float nx = Mathf.Clamp(0f, rect.xMin, rect.xMax);
            float nz = Mathf.Clamp(0f, rect.yMin, rect.yMax);
            return nx * nx + nz * nz < radius * radius;
        }

        private bool Clear(RectInt rect, int gap)
        {
            for (int z = rect.yMin - gap; z < rect.yMax + gap; z++)
            for (int x = rect.xMin - gap; x < rect.xMax + gap; x++)
                if (Square(x, z) != CanalCell.None) return false;
            return true;
        }

        private void Fill(RectInt rect, CanalCell kind)
        {
            for (int z = rect.yMin; z < rect.yMax; z++)
            for (int x = rect.xMin; x < rect.xMax; x++)
            {
                int ix = x - Origin;
                int iz = z - Origin;
                if (ix < 0 || iz < 0 || ix >= Size || iz >= Size) continue;
                squares[iz * Size + ix] = (byte)kind;
            }
        }

        /// <summary>Bridges across one leg, spaced along it and kept clear of its ends (corners of the next leg).</summary>
        private void AddBridges(RectInt leg, int width, CanalSettings settings, System.Random rng)
        {
            bool alongX = leg.width > leg.height;
            int length = alongX ? leg.width : leg.height;
            int bridge = Mathf.Clamp(settings.BridgeWidth, 1, Mathf.Max(1, length - 2 * width));
            int start = (alongX ? leg.xMin : leg.yMin) + width;
            int end = (alongX ? leg.xMax : leg.yMax) - width - bridge;
            if (end < start) return;

            int minSpacing = Mathf.Max(bridge + 2, settings.BridgeSpacing.x);
            int maxSpacing = Mathf.Max(minSpacing, settings.BridgeSpacing.y);
            int at = start + rng.Next(0, Mathf.Max(1, Mathf.Min(maxSpacing / 2, end - start + 1)));
            while (at <= end)
            {
                var rect = alongX
                    ? new RectInt(at, leg.yMin, bridge, leg.height)
                    : new RectInt(leg.xMin, at, leg.width, bridge);
                Fill(rect, CanalCell.Bridge);
                // A leg along x is crossed along z.
                bridges.Add(new CanalBridge(rect, !alongX));
                at += rng.Next(minSpacing, maxSpacing + 1);
            }
        }
    }
}
