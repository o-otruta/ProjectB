using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>What an element does to a surface or cloud it touches (Sprint 21.7c).</summary>
    public enum SurfaceChange : byte
    {
        None = 0,
        /// <summary>Fire on water, or water / frost on fire: the surface turns into a steam cloud.</summary>
        Steam = 1,
        /// <summary>Fire on ice: the ice melts into water.</summary>
        Thaw = 2,
        /// <summary>Frost on water: the water freezes into ice.</summary>
        Freeze = 3,
        /// <summary>Lightning on water or steam: electrified for a while; the current jumps to touching water.</summary>
        Electrify = 4,
        /// <summary>Fire on poison: the whole puddle explodes.</summary>
        Explode = 5,
        /// <summary>Fire on tar: the tar catches fire and sets touching tar alight.</summary>
        Wildfire = 6
    }

    /// <summary>
    /// Sprint 21.7c: pure surface and cloud rules — "surface + touching element → change", the owner rule and the
    /// disc geometry used for merging. No Unity objects, no allocations (<c>SurfaceSystemTests</c>).
    /// Pairs without a reaction follow DOS2: water, frost and lightning ignore poison and tar, lightning ignores fire.
    /// </summary>
    public static class SurfaceRules
    {
        public static SurfaceChange Resolve(SurfaceType surface, Element element)
        {
            switch (surface)
            {
                case SurfaceType.Fire:
                    return element == Element.Water || element == Element.Frost ? SurfaceChange.Steam : SurfaceChange.None;
                case SurfaceType.Water:
                case SurfaceType.ElectrifiedWater:
                    return element switch
                    {
                        Element.Fire => SurfaceChange.Steam,
                        Element.Frost => SurfaceChange.Freeze,
                        Element.Lightning => SurfaceChange.Electrify,
                        _ => SurfaceChange.None
                    };
                case SurfaceType.Ice:
                    return element == Element.Fire ? SurfaceChange.Thaw : SurfaceChange.None;
                case SurfaceType.Poison:
                    return element == Element.Fire ? SurfaceChange.Explode : SurfaceChange.None;
                case SurfaceType.Tar:
                    return element == Element.Fire ? SurfaceChange.Wildfire : SurfaceChange.None;
                default:
                    return SurfaceChange.None;
            }
        }

        public static SurfaceChange ResolveCloud(CloudType cloud, Element element) =>
            element == Element.Lightning && (cloud == CloudType.Steam || cloud == CloudType.ElectrifiedSteam)
                ? SurfaceChange.Electrify
                : SurfaceChange.None;

        /// <summary>
        /// A new surface is not placed when its own element turned what it landed on into steam or water: fire
        /// landing on water or ice, water or ice landing on fire. The next one lands on the steam-free ground.
        /// </summary>
        public static bool ConsumesNewSurface(SurfaceChange change) =>
            change == SurfaceChange.Steam || change == SurfaceChange.Thaw;

        /// <summary>Element a surface lends to a projectile flying through it (21.7d) and to its own touch.</summary>
        public static Element ElementOf(SurfaceType type) => type switch
        {
            SurfaceType.Fire => Element.Fire,
            SurfaceType.Water => Element.Water,
            SurfaceType.Ice => Element.Frost,
            SurfaceType.ElectrifiedWater => Element.Lightning,
            SurfaceType.Poison => Element.Poison,
            SurfaceType.Tar => Element.Tar,
            _ => Element.None
        };

        public static Element ElementOf(CloudType type) => type switch
        {
            CloudType.Steam => Element.Water,
            CloudType.ElectrifiedSteam => Element.Lightning,
            _ => Element.None
        };

        /// <summary>The labelled reaction behind a change (Freeze of a surface is the "Ice" reaction).</summary>
        public static ReactionId ReactionOf(SurfaceChange change) => change switch
        {
            SurfaceChange.Steam => ReactionId.Steam,
            SurfaceChange.Thaw => ReactionId.Thaw,
            SurfaceChange.Freeze => ReactionId.Ice,
            SurfaceChange.Electrify => ReactionId.Electrify,
            SurfaceChange.Explode => ReactionId.Explosion,
            SurfaceChange.Wildfire => ReactionId.Wildfire,
            _ => ReactionId.None
        };

        /// <summary>If anything in a reaction comes from the hero, the result belongs to the hero.</summary>
        public static ElementOwner Combine(ElementOwner a, ElementOwner b) =>
            a == ElementOwner.Hero || b == ElementOwner.Hero ? ElementOwner.Hero : ElementOwner.Enemy;

        /// <summary>Two discs touch when they overlap at all.</summary>
        public static bool Touches(Vector2 a, float ra, Vector2 b, float rb)
        {
            float reach = ra + rb;
            return (a - b).sqrMagnitude < reach * reach;
        }

        public static bool Contains(Vector2 center, float radius, Vector2 point) =>
            (point - center).sqrMagnitude <= radius * radius;

        /// <summary>Area of the lens where two discs overlap, in square metres.</summary>
        public static float OverlapArea(Vector2 a, float ra, Vector2 b, float rb)
        {
            ra = Mathf.Max(0f, ra);
            rb = Mathf.Max(0f, rb);
            float small = Mathf.Min(ra, rb);
            if (small <= 0f) return 0f;

            float d = Vector2.Distance(a, b);
            if (d >= ra + rb) return 0f;
            if (d <= Mathf.Abs(ra - rb)) return Mathf.PI * small * small;

            float ra2 = ra * ra;
            float rb2 = rb * rb;
            float alpha = Mathf.Acos(Mathf.Clamp((d * d + ra2 - rb2) / (2f * d * ra), -1f, 1f));
            float beta = Mathf.Acos(Mathf.Clamp((d * d + rb2 - ra2) / (2f * d * rb), -1f, 1f));
            return ra2 * (alpha - Mathf.Sin(2f * alpha) * 0.5f) + rb2 * (beta - Mathf.Sin(2f * beta) * 0.5f);
        }

        /// <summary>Area where two discs overlap, as a share of the smaller disc (0…1).</summary>
        public static float OverlapFraction(Vector2 a, float ra, Vector2 b, float rb)
        {
            float small = Mathf.Min(Mathf.Max(0f, ra), Mathf.Max(0f, rb));
            if (small <= 0f) return 0f;
            return Mathf.Clamp01(OverlapArea(a, ra, b, rb) / (Mathf.PI * small * small));
        }

        /// <summary>
        /// Radius of two merged surfaces: the disc with the area of their union, √(r1² + r2² − overlap / π), at
        /// least the larger radius and at most <paramref name="maxGrowth"/> times it. Without subtracting the
        /// overlap, a puddle refreshed in place (rain) would grow by √2 on every refresh.
        /// </summary>
        public static float MergedRadius(float ra, float rb, float overlapArea, float maxGrowth)
        {
            float larger = Mathf.Max(ra, rb);
            float union = Mathf.Max(0f, ra * ra + rb * rb - Mathf.Max(0f, overlapArea) / Mathf.PI);
            return Mathf.Clamp(Mathf.Sqrt(union), larger, Mathf.Max(1f, maxGrowth) * larger);
        }

        /// <summary>Centre of two merged surfaces, weighted by area.</summary>
        public static Vector2 MergedCenter(Vector2 a, float ra, Vector2 b, float rb)
        {
            float wa = ra * ra;
            float wb = rb * rb;
            float total = wa + wb;
            return total > 0f ? (a * wa + b * wb) / total : (a + b) * 0.5f;
        }
    }
}
