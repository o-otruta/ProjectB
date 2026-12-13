using System;
using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>How an ability lays its liquid on the ground (Sprint 21.18).</summary>
    public enum SurfaceShapeKind : byte
    {
        /// <summary>One puddle with an organic edge.</summary>
        Blob = 0,
        /// <summary>A puddle at the point and a few small ones thrown around it (an explosion, a meteor).</summary>
        Scatter = 1,
        /// <summary>An uneven stretched blot of overlapping blobs around the point (rain).</summary>
        Splat = 2,
        /// <summary>A puddle with small drops flung past its edge (a flask breaking).</summary>
        Splash = 3,
        /// <summary>Drops along a line (a beam, a wave).</summary>
        Trail = 4,
        /// <summary>An uneven fan of overlapping drops that get wider away from its origin.</summary>
        Cone = 5
    }

    /// <summary>How a shape grows with its ability (<see cref="SurfaceShape.GrownFor"/>).</summary>
    public enum SurfaceGrowthMode : byte
    {
        /// <summary>More pieces over a wider reach: the pieces of level 1 drift apart.</summary>
        Spread = 0,
        /// <summary>
        /// A scatter only: the spot where it hit (the level 1 pieces, kept together) grows, and small pieces land
        /// round it. The spot is never smaller than at level 1.
        /// </summary>
        Core = 1
    }

    /// <summary>
    /// Sprint 21.18: data of a shape, set on the ability data asset. Pieces and their size are random within the
    /// ranges, so no two spills look alike; the radius given to <c>SurfaceSystem.Create</c> bounds the whole shape.
    /// Radial shapes cover their centre unless they have an <see cref="innerRadius"/> (22.4f): then the shape is a
    /// ring round a bare middle. As an ability grows (level modifiers, area bonuses) its shape
    /// should get more pieces rather than bigger ones: see <see cref="GrownFor"/>. A fire scatter grows from its
    /// centre instead (<see cref="SurfaceGrowthMode.Core"/>): the spot where it hit grows a little, small fires are
    /// added round it.
    /// </summary>
    [Serializable]
    public struct SurfaceShape
    {
        public SurfaceShapeKind kind;
        [Tooltip("Number of pieces at level 1: drops, blobs or flung drops depending on the shape.")]
        public Vector2Int pieces;
        [Tooltip("Piece radius as a share of the spill radius. A trail uses the drop radius; a cone uses each drop's reach. For a splash, x is for the flung drops and y is for the body.")]
        public Vector2 pieceScale;
        [Tooltip("Splat: how far the blot stretches along a random direction (1 = round). Trail: sideways jitter as a share of the drop radius")]
        [Min(0f)] public float stretch;
        [Tooltip("Metres left bare at the centre of a radial shape (Glacial Shatter: no ice under the hero). Trails and cones ignore it.")]
        [Min(0f)] public float innerRadius;
        [Tooltip("Full angle of a cone in degrees.")]
        [Range(10f, 170f)] public float coneAngle;

        [Header("Growth (level modifiers, area bonuses)")]
        [Tooltip("Spread: more pieces over a wider reach, the level 1 pieces drift apart. Core (scatter only): the spot where it hit grows, small pieces land round it")]
        public SurfaceGrowthMode growthMode;
        [Tooltip("Pieces multiply by growth^this. 0 = as many as at level 1. Core: the pieces added are the small ones")]
        [Min(0f)] public float countGrowth;
        [Tooltip("One piece's radius in metres grows by growth^this. 1 = with the ability, 0 = stays the level 1 size. Core: the small pieces")]
        [Min(0f)] public float sizeGrowth;
        [Tooltip("The radius the pieces spread over grows by growth^this. 1 = the whole radius of the ability. Core: where the small pieces may land")]
        [Min(0f)] public float reachGrowth;
        [Tooltip("Core: the spot where it hit (the level 1 pieces, kept together) grows by growth^this; its area by growth^(2 x this)")]
        [Min(0f)] public float coreGrowth;
        [Tooltip("Core: radius of a small piece round the spot at level 1 size, as a share of the level 1 spill radius")]
        public Vector2 smallPieceScale;
        [Tooltip("Core: metres of bare ground a small piece tries to keep from the other pieces, so it stays its own puddle")]
        [Min(0f)] public float smallGap;

        // Resolved by GrownFor for the core growth; never authored. Zero = a plain shape.
        /// <summary>Share of the spill radius the level 1 pieces keep to (0 = all of it).</summary>
        [NonSerialized] public float coreShare;
        /// <summary>Small pieces thrown round the spot.</summary>
        [NonSerialized] public Vector2Int smallPieces;
        /// <summary>Radius of a small piece as a share of the spill radius.</summary>
        [NonSerialized] public Vector2 smallShare;

        public static SurfaceShape Blob => new SurfaceShape
        {
            kind = SurfaceShapeKind.Blob,
            pieces = new Vector2Int(1, 1),
            pieceScale = Vector2.one,
            stretch = 1f,
            countGrowth = 0f,
            sizeGrowth = 1f,
            reachGrowth = 1f
        };

        /// <summary>A shape; the growth defaults scale it with the ability like a plain puddle.</summary>
        public static SurfaceShape Make(SurfaceShapeKind kind, int minPieces, int maxPieces, float minScale,
            float maxScale, float stretch = 1f, float countGrowth = 0f, float sizeGrowth = 1f, float reachGrowth = 1f) =>
            new SurfaceShape
            {
                kind = kind,
                pieces = new Vector2Int(minPieces, maxPieces),
                pieceScale = new Vector2(minScale, maxScale),
                stretch = stretch,
                countGrowth = countGrowth,
                sizeGrowth = sizeGrowth,
                reachGrowth = reachGrowth
            };

        /// <summary>This shape growing from its centre (<see cref="SurfaceGrowthMode.Core"/>), for field defaults.</summary>
        public SurfaceShape GrowingFromCore(float coreGrowth, float minSmallScale, float maxSmallScale, float smallGap)
        {
            SurfaceShape shape = this;
            shape.growthMode = SurfaceGrowthMode.Core;
            shape.coreGrowth = coreGrowth;
            shape.smallPieceScale = new Vector2(minSmallScale, maxSmallScale);
            shape.smallGap = smallGap;
            return shape;
        }

        /// <summary>A shape left at its defaults in an old asset (no pieces) counts as a plain blob.</summary>
        public bool IsUnset => pieces.y <= 0 || pieceScale.y <= 0f;

        /// <summary>True when the shape grows from its centre: a scatter set to <see cref="SurfaceGrowthMode.Core"/>.</summary>
        public bool GrowsFromCore => growthMode == SurfaceGrowthMode.Core && kind == SurfaceShapeKind.Scatter && !IsUnset;

        /// <summary>
        /// The shape of an ability that has grown <paramref name="growth"/> times since level 1 (its radius now over
        /// the authored one), spilling over <paramref name="radius"/> now. Gives the radius to spill over
        /// (<paramref name="reach"/>) and the shape for it: more pieces rather than bigger ones, so a high level
        /// covers the ground with many small puddles instead of flooding it. A shape that grows from its centre
        /// keeps the level 1 pieces together as one spot that grows by growth^<see cref="coreGrowth"/> and throws
        /// the added pieces round it as small ones.
        /// </summary>
        public SurfaceShape GrownFor(float radius, float growth, out float reach)
        {
            reach = radius;
            if (IsUnset || kind == SurfaceShapeKind.Blob || radius <= 0f) return this;
            float g = Mathf.Max(0.25f, growth);
            if (Mathf.Abs(g - 1f) < 0.0001f) return this;
            if (GrowsFromCore) return GrownFromCore(radius / g, g, out reach);

            reach = radius * Mathf.Pow(g, reachGrowth - 1f);
            float share = Mathf.Pow(g, sizeGrowth - reachGrowth);
            float count = Mathf.Pow(g, countGrowth);
            SurfaceShape grown = this;
            grown.pieces = new Vector2Int(
                Mathf.Max(1, Mathf.RoundToInt(pieces.x * count)),
                Mathf.Max(1, Mathf.RoundToInt(pieces.y * count)));
            grown.pieceScale = new Vector2(Mathf.Min(1f, pieceScale.x * share), Mathf.Min(1f, pieceScale.y * share));
            return grown;
        }

        /// <summary>
        /// Core growth from <paramref name="levelOneRadius"/> (the spill radius at level 1): the level 1 pieces laid as
        /// at level 1, scaled by growth^coreGrowth, and the pieces <see cref="countGrowth"/> adds thrown round them
        /// as small ones over growth^reachGrowth of the level 1 radius (at least a ring two small pieces wide).
        /// </summary>
        private SurfaceShape GrownFromCore(float levelOneRadius, float g, out float reach)
        {
            float core = levelOneRadius * Mathf.Pow(g, coreGrowth);
            float smallGain = levelOneRadius * Mathf.Pow(g, sizeGrowth);
            float smallMin = Mathf.Max(0f, smallPieceScale.x) * smallGain;
            float smallMax = Mathf.Max(smallMin, smallPieceScale.y * smallGain);
            float added = Mathf.Max(0f, Mathf.Pow(g, countGrowth) - 1f);
            int fewest = Mathf.Max(0, Mathf.RoundToInt(pieces.x * added));
            int most = Mathf.Max(fewest, Mathf.RoundToInt(pieces.y * added));
            if (smallMax <= 0f) most = fewest = 0;

            reach = Mathf.Max(core, levelOneRadius * Mathf.Pow(g, reachGrowth));
            if (most > 0) reach = Mathf.Max(reach, core + 2f * smallMax);

            SurfaceShape grown = this;
            float share = core / reach;
            grown.coreShare = share;
            grown.pieceScale = new Vector2(Mathf.Min(1f, pieceScale.x * share), Mathf.Min(1f, pieceScale.y * share));
            grown.smallPieces = new Vector2Int(fewest, most);
            grown.smallShare = new Vector2(smallMin / reach, smallMax / reach);
            return grown;
        }
    }
}
