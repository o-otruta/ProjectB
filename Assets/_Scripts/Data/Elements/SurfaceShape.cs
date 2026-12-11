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
        Trail = 4
    }

    /// <summary>
    /// Sprint 21.18: data of a shape, set on the ability data asset. Pieces and their size are random within the
    /// ranges, so no two spills look alike; the radius given to <c>SurfaceSystem.Create</c> bounds the whole shape.
    /// Every shape but a trail covers its centre. As an ability grows (level modifiers, area bonuses) its shape
    /// should get more pieces rather than bigger ones: see <see cref="GrownFor"/>.
    /// </summary>
    [Serializable]
    public struct SurfaceShape
    {
        public SurfaceShapeKind kind;
        [Tooltip("Pieces at level 1: drops of a scatter, blobs of a splat, flung drops of a splash, drops along a trail")]
        public Vector2Int pieces;
        [Tooltip("Radius of one piece at level 1 as a share of the spill radius (a trail: of the drop radius). A splash: x = flung drops, y = the body")]
        public Vector2 pieceScale;
        [Tooltip("Splat: how far the blot stretches along a random direction (1 = round). Trail: sideways jitter as a share of the drop radius")]
        [Min(0f)] public float stretch;

        [Header("Growth (level modifiers, area bonuses)")]
        [Tooltip("Pieces multiply by growth^this. 0 = as many as at level 1")]
        [Min(0f)] public float countGrowth;
        [Tooltip("One piece's radius in metres grows by growth^this. 1 = with the ability, 0 = stays the level 1 size")]
        [Min(0f)] public float sizeGrowth;
        [Tooltip("The radius the pieces spread over grows by growth^this. 1 = the whole radius of the ability")]
        [Min(0f)] public float reachGrowth;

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

        /// <summary>A shape left at its defaults in an old asset (no pieces) counts as a plain blob.</summary>
        public bool IsUnset => pieces.y <= 0 || pieceScale.y <= 0f;

        /// <summary>
        /// The shape of an ability that has grown <paramref name="growth"/> times since level 1 (its radius now over
        /// the authored one), spilling over <paramref name="radius"/> now. Gives the radius to spill over
        /// (<paramref name="reach"/>) and the shape for it: more pieces rather than bigger ones, so a high level
        /// covers the ground with many small puddles instead of flooding it.
        /// </summary>
        public SurfaceShape GrownFor(float radius, float growth, out float reach)
        {
            reach = radius;
            if (IsUnset || kind == SurfaceShapeKind.Blob || radius <= 0f) return this;
            float g = Mathf.Max(0.25f, growth);
            if (Mathf.Abs(g - 1f) < 0.0001f) return this;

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
    }
}
