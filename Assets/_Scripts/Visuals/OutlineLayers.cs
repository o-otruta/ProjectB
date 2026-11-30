using UnityEngine;

namespace ProjectB.Visuals
{
    public enum OutlineKind { None, Elite, Boss }

    /// <summary>
    /// Sprint 19.7.3: rendering-layer bits that opt enemy renderers into <see cref="VoxelOutlineFeature"/>.
    /// The hero is picked by its "Hero" layer; fodder and regular enemies never get a bit, so they cost nothing.
    /// </summary>
    public static class OutlineLayers
    {
        public const uint EliteBit = 1u << 8;
        public const uint BossBit = 1u << 9;
        private const uint Mask = EliteBit | BossBit;

        public static uint BitOf(OutlineKind kind) => kind switch
        {
            OutlineKind.Elite => EliteBit,
            OutlineKind.Boss => BossBit,
            _ => 0u
        };

        public static void Apply(Renderer[] renderers, OutlineKind kind)
        {
            if (renderers == null) return;
            uint bit = BitOf(kind);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                uint mask = (renderer.renderingLayerMask & ~Mask) | bit;
                if (renderer.renderingLayerMask != mask) renderer.renderingLayerMask = mask;
            }
        }
    }
}
