using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.18: turns a <see cref="SurfaceShape"/> into discs (x, z, radius) that <see cref="SurfaceSystem"/>
    /// paints into cells with an organic edge. Pure functions with a caller-owned random state; no allocations.
    /// </summary>
    public static class SurfaceShapes
    {
        public const int MaxPieces = 24;

        /// <summary>
        /// Discs of a shape around <paramref name="center"/>, within <paramref name="radius"/>. A shape with an inner
        /// radius (22.4f) lays them in the ring outside it; none when the ring has no room. A ring blob stays one disc:
        /// <see cref="SurfaceSystem"/> leaves its middle bare when it paints.
        /// </summary>
        public static int Build(in SurfaceShape shape, Vector2 center, float radius, ref uint rng, Vector3[] discs,
            Vector2 direction = default)
        {
            if (discs == null || discs.Length == 0 || radius <= 0f) return 0;
            if (shape.kind == SurfaceShapeKind.Cone && !shape.IsUnset)
                return BuildCone(in shape, center, radius, direction, ref rng, discs);

            float inner = Mathf.Max(0f, shape.innerRadius);
            if (inner >= radius) return 0;
            if (shape.IsUnset || shape.kind == SurfaceShapeKind.Blob)
            {
                discs[0] = new Vector3(center.x, center.y, radius);
                return 1;
            }

            int count = BuildPieces(in shape, center, radius, ref rng, discs);
            if (inner > 0f) KeepOutOfMiddle(center, radius, inner, ref rng, discs, count);
            return count;
        }

        private static int BuildCone(in SurfaceShape shape, Vector2 origin, float length, Vector2 direction,
            ref uint rng, Vector3[] discs)
        {
            int count = Mathf.Clamp(Range(ref rng, shape.pieces.x, shape.pieces.y), 1,
                Mathf.Min(discs.Length, MaxPieces));
            Vector2 forward = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.up;
            Vector2 side = new Vector2(-forward.y, forward.x);
            float halfAngle = Mathf.Clamp(shape.coneAngle, 10f, 170f) * (0.5f * Mathf.Deg2Rad);
            float sin = Mathf.Sin(halfAngle);
            float cos = Mathf.Cos(halfAngle);

            for (int i = 0; i < count; i++)
            {
                // Order the drops from the mouth outwards. The gaps and radii increase toward the broad end.
                float t = count == 1 ? 0.5f : i / (count - 1f);
                float reach = Mathf.Lerp(0.12f, 1f, Mathf.Lerp(t, t * t, 0.6f)) * length;
                float radius = reach * Range(ref rng, shape.pieceScale.x, shape.pieceScale.y);
                radius = Mathf.Clamp(radius, reach * 0.01f, reach * sin / (1f + sin));
                float along = reach - radius;
                float across = (along * sin - radius) / cos;
                Vector2 offset = forward * along + side * (Mathf.Max(0f, across) * Range(ref rng, -0.8f, 0.8f));
                Vector2 point = origin + Vector2.ClampMagnitude(offset, length - radius);
                discs[i] = new Vector3(point.x, point.y, radius);
            }
            return count;
        }

        /// <summary>
        /// 22.4f: moves every piece out of the circle of <paramref name="inner"/> metres round the centre and keeps the
        /// layout. A piece's distance from the centre maps from [0, radius] onto the ring [inner + r, radius - r], so
        /// the pieces at the centre line its inner edge and the outer ones its outer edge; a piece wider than the ring
        /// shrinks to fit, a piece on the centre itself takes a random direction.
        /// </summary>
        private static void KeepOutOfMiddle(Vector2 center, float radius, float inner, ref uint rng, Vector3[] discs,
            int count)
        {
            float widest = (radius - inner) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                Vector3 d = discs[i];
                float r = Mathf.Min(d.z, widest);
                float dx = d.x - center.x;
                float dz = d.y - center.y;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance > 0.0001f)
                {
                    dx /= distance;
                    dz /= distance;
                }
                else
                {
                    float angle = Next01(ref rng) * Mathf.PI * 2f;
                    dx = Mathf.Cos(angle);
                    dz = Mathf.Sin(angle);
                }
                float placed = Mathf.Lerp(inner + r, radius - r, Mathf.Clamp01(distance / radius));
                discs[i] = new Vector3(center.x + dx * placed, center.y + dz * placed, r);
            }
        }

        private static int BuildPieces(in SurfaceShape shape, Vector2 center, float radius, ref uint rng, Vector3[] discs)
        {
            int max = Mathf.Min(discs.Length, MaxPieces);
            int pieces = Mathf.Clamp(Range(ref rng, shape.pieces.x, shape.pieces.y), 1, max);
            switch (shape.kind)
            {
                case SurfaceShapeKind.Scatter:
                {
                    // The biggest piece where it hit, the rest thrown around it: area-uniform spots inside the
                    // radius, a few tries each to land clear of the pieces already there. A shape growing from its
                    // centre keeps these to its spot, each overlapping the centre piece so the spot is one puddle at
                    // every level (the layout only scales with the spot), and throws small pieces round it afterwards.
                    bool joined = shape.growthMode == SurfaceGrowthMode.Core;
                    float spot = shape.coreShare > 0f ? radius * Mathf.Min(1f, shape.coreShare) : radius;
                    float centreRadius = radius * shape.pieceScale.y;
                    float extent = centreRadius; // how far the laid pieces reach from the centre
                    discs[0] = new Vector3(center.x, center.y, centreRadius);
                    for (int i = 1; i < pieces; i++)
                    {
                        float r = radius * Range(ref rng, shape.pieceScale.x, shape.pieceScale.y);
                        float reach = Mathf.Max(0f, spot - r);
                        Vector2 p = center;
                        for (int attempt = 0; attempt < ScatterAttempts; attempt++)
                        {
                            float distance = joined
                                ? Mathf.Min(reach, (centreRadius + r) * Mathf.Lerp(JoinNear, JoinFar, Next01(ref rng)))
                                : Mathf.Sqrt(Next01(ref rng)) * reach;
                            float angle = Next01(ref rng) * Mathf.PI * 2f;
                            p = new Vector2(center.x + Mathf.Cos(angle) * distance, center.y + Mathf.Sin(angle) * distance);
                            if (IsClear(p, r, discs, joined ? 1 : 0, i)) break;
                        }
                        discs[i] = new Vector3(p.x, p.y, r);
                        extent = Mathf.Max(extent, (p - center).magnitude + r);
                    }
                    // Small pieces start at the spot's real edge, not at its bound, so they stay round it.
                    return pieces + ScatterSmall(in shape, center, radius, Mathf.Min(spot, extent), rng, discs, pieces, max);
                }
                case SurfaceShapeKind.Splat:
                {
                    // The biggest blob at the centre, then blobs stepping out to both sides along a random axis,
                    // each overlapping the one before: one uneven stretched blot.
                    float angle = Next01(ref rng) * Mathf.PI * 2f;
                    Vector2 axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Vector2 side = new Vector2(-axis.y, axis.x);
                    float stretch = Mathf.Max(1f, shape.stretch);
                    float step = Mathf.Min(1.3f, 0.5f + 0.5f * stretch);
                    float core = radius * shape.pieceScale.y;
                    discs[0] = new Vector3(center.x, center.y, core);
                    Vector2 headA = Vector2.zero, headB = Vector2.zero; // (offset along, offset across) of each end
                    float radiusA = core, radiusB = core;
                    for (int i = 1; i < pieces; i++)
                    {
                        bool a = (i & 1) == 1;
                        int ring = (i + 1) >> 1;
                        float r = radius * Range(ref rng, shape.pieceScale.x, shape.pieceScale.y) * Mathf.Max(0.5f, 1f - 0.12f * ring);
                        Vector2 head = a ? headA : headB;
                        float last = a ? radiusA : radiusB;
                        float room = Mathf.Max(0f, radius - r);
                        float across = Mathf.Clamp(Range(ref rng, -1f, 1f) * r * 0.35f / stretch, -room, room);
                        float along = head.x + (last + r) * Range(ref rng, 0.25f, 0.45f) * step;
                        // The whole blob stays inside the radius.
                        along = Mathf.Min(along, Mathf.Sqrt(Mathf.Max(0f, room * room - across * across)));
                        Vector2 offset = new Vector2(along, across);
                        Vector2 p = center + axis * (a ? along : -along) + side * across;
                        discs[i] = new Vector3(p.x, p.y, r);
                        if (a) { headA = offset; radiusA = r; }
                        else { headB = offset; radiusB = r; }
                    }
                    return pieces;
                }
                case SurfaceShapeKind.Splash:
                {
                    // The body, then drops flung round it out to the radius, spread round the circle.
                    float body = radius * Mathf.Max(0.2f, shape.pieceScale.y);
                    discs[0] = new Vector3(center.x, center.y, body);
                    int drops = Mathf.Min(pieces, max - 1);
                    float start = Next01(ref rng) * Mathf.PI * 2f;
                    for (int i = 0; i < drops; i++)
                    {
                        float r = radius * Range(ref rng, shape.pieceScale.x * 0.35f, shape.pieceScale.x);
                        float distance = Mathf.Lerp(body, Mathf.Max(body, radius - r), Range(ref rng, 0.15f, 1f));
                        float angle = start + (i + Range(ref rng, -0.4f, 0.4f)) * (Mathf.PI * 2f / drops);
                        discs[i + 1] = new Vector3(center.x + Mathf.Cos(angle) * distance,
                            center.y + Mathf.Sin(angle) * distance, r);
                    }
                    return drops + 1;
                }
                default:
                    discs[0] = new Vector3(center.x, center.y, radius);
                    return 1;
            }
        }

        private const int ScatterAttempts = 4;

        /// <summary>
        /// The small pieces of a shape growing from its centre (<see cref="SurfaceGrowthMode.Core"/>): area-uniform
        /// in the ring between the spot (<paramref name="spot"/>) and the radius, a few tries each to land clear of
        /// every piece already there. Returns how many were added after the first <paramref name="count"/> discs.
        /// They draw from their own stream seeded by <paramref name="state"/> and leave the caller's state alone: the
        /// spot and its painted edge stay the level 1 ones, only scaled, whatever number of small pieces is added.
        /// </summary>
        private static int ScatterSmall(in SurfaceShape shape, Vector2 center, float radius, float spot, uint state,
            Vector3[] discs, int count, int max)
        {
            if (shape.smallPieces.y <= 0 || shape.smallShare.y <= 0f || count >= max) return 0;
            uint rng = state * 0x9E3779B1u + 0x7F4A7C15u;
            int small = Mathf.Min(Range(ref rng, shape.smallPieces.x, shape.smallPieces.y), max - count);
            for (int i = 0; i < small; i++)
            {
                float r = radius * Range(ref rng, shape.smallShare.x, shape.smallShare.y);
                float outer = Mathf.Max(0f, radius - r);
                float inner = Mathf.Min(spot, outer);
                Vector2 p = center;
                for (int attempt = 0; attempt < SmallAttempts; attempt++)
                {
                    float distance = Mathf.Sqrt(Mathf.Lerp(inner * inner, outer * outer, Next01(ref rng)));
                    float angle = Next01(ref rng) * Mathf.PI * 2f;
                    p = new Vector2(center.x + Mathf.Cos(angle) * distance, center.y + Mathf.Sin(angle) * distance);
                    if (IsApart(p, r, shape.smallGap, discs, count + i)) break;
                }
                discs[count + i] = new Vector3(p.x, p.y, r);
            }
            return small;
        }

        private const int SmallAttempts = 6;

        /// <summary>True when a piece at <paramref name="p"/> keeps <paramref name="gap"/> metres of ground from the first <paramref name="count"/> discs.</summary>
        private static bool IsApart(Vector2 p, float r, float gap, Vector3[] discs, int count)
        {
            for (int j = 0; j < count; j++)
            {
                Vector3 d = discs[j];
                float min = r + d.z + gap;
                float dx = p.x - d.x;
                float dz = p.y - d.y;
                if (dx * dx + dz * dz < min * min) return false;
            }
            return true;
        }

        /// <summary>
        /// A piece of a spot growing from its centre sits this far from the centre, as a share of the two radii summed:
        /// it always overlaps the centre piece, even where the painted edges wobble in.
        /// </summary>
        private const float JoinNear = 0.5f;
        private const float JoinFar = 0.72f;

        /// <summary>True when a piece at <paramref name="p"/> keeps most of its own ground among discs <paramref name="first"/> to <paramref name="count"/> - 1.</summary>
        private static bool IsClear(Vector2 p, float r, Vector3[] discs, int first, int count)
        {
            for (int j = first; j < count; j++)
            {
                Vector3 d = discs[j];
                float min = (r + d.z) * 0.85f;
                float dx = p.x - d.x;
                float dz = p.y - d.y;
                if (dx * dx + dz * dz < min * min) return false;
            }
            return true;
        }

        /// <summary>Drops of radius about <paramref name="dropRadius"/> along the line from one point to the other.</summary>
        public static int BuildTrail(in SurfaceShape shape, Vector2 from, Vector2 to, float dropRadius, ref uint rng,
            Vector3[] discs)
        {
            if (discs == null || discs.Length == 0 || dropRadius <= 0f) return 0;
            Vector2 delta = to - from;
            float length = delta.magnitude;
            int max = Mathf.Min(discs.Length, MaxPieces);
            int min = Mathf.Max(1, shape.IsUnset ? 1 : shape.pieces.x);
            int most = Mathf.Max(min, shape.IsUnset ? max : shape.pieces.y);
            int count = Mathf.Clamp(Mathf.RoundToInt(length / Mathf.Max(0.1f, dropRadius * 2.2f)) + 1, min, Mathf.Min(most, max));
            Vector2 dir = length > 0.001f ? delta / length : Vector2.right;
            Vector2 side = new Vector2(-dir.y, dir.x);
            float jitter = shape.IsUnset ? 0.5f : shape.stretch;
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0.5f : (i + Range(ref rng, -0.3f, 0.3f)) / (count - 1f);
                float scale = shape.IsUnset ? Range(ref rng, 0.7f, 1.1f) : Range(ref rng, shape.pieceScale.x, shape.pieceScale.y);
                float r = dropRadius * scale;
                Vector2 p = from + delta * Mathf.Clamp01(t) + side * (Range(ref rng, -1f, 1f) * dropRadius * jitter);
                discs[i] = new Vector3(p.x, p.y, r);
            }
            return count;
        }

        // ── Random (xorshift32, caller-owned state) ──────────────────────────────────────────

        public static uint NextUInt(ref uint state)
        {
            uint x = state == 0 ? 0x9E3779B9u : state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            state = x;
            return x;
        }

        public static float Next01(ref uint state) => (NextUInt(ref state) >> 8) * (1f / 16777216f);

        public static float Range(ref uint state, float min, float max) => min + (max - min) * Next01(ref state);

        public static int Range(ref uint state, int min, int maxInclusive)
        {
            if (maxInclusive <= min) return min;
            return min + (int)(NextUInt(ref state) % (uint)(maxInclusive - min + 1));
        }

        /// <summary>Smooth value noise in [0, 1] at world point <paramref name="p"/> (cells of 1/<paramref name="scale"/> metres).</summary>
        public static float Noise(Vector2 p, float scale, uint seed)
        {
            float x = p.x * scale + (seed & 1023) * 0.618f;
            float z = p.y * scale + ((seed >> 10) & 1023) * 0.414f;
            int ix = Mathf.FloorToInt(x);
            int iz = Mathf.FloorToInt(z);
            float fx = x - ix;
            float fz = z - iz;
            fx = fx * fx * (3f - 2f * fx);
            fz = fz * fz * (3f - 2f * fz);
            float a = Hash(ix, iz, seed);
            float b = Hash(ix + 1, iz, seed);
            float c = Hash(ix, iz + 1, seed);
            float d = Hash(ix + 1, iz + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }

        private static float Hash(int x, int z, uint seed)
        {
            uint h = (uint)x * 374761393u + (uint)z * 668265263u + seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) * (1f / 16777215f);
        }
    }
}
