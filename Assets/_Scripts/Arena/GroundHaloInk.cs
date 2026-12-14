using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// 22.3g3: the byte the ground detail map keeps per 25 cm cell. 0 is empty, 1-4 are bone and stone stamps (5-8 are
    /// spare), 9-131 a halo of the floor's main colour and 132-254 one of its second colour, brighter the higher.
    /// ArenaGround.shader (GroundHalo) decodes the same ranges.
    /// </summary>
    public static class GroundHaloInk
    {
        public const int Levels = 123;
        public const int MainBase = 8;
        public const int SecondBase = MainBase + Levels;

        /// <summary>The ink of a halo of <paramref name="glow"/> (0..1); 0 when it rounds to nothing.</summary>
        public static byte Encode(GroundDetailConfig.HaloTint tint, float glow)
        {
            int level = Mathf.RoundToInt(Mathf.Clamp01(glow) * Levels);
            if (level <= 0) return 0;
            return (byte)((tint == GroundDetailConfig.HaloTint.Second ? SecondBase : MainBase) + level);
        }

        /// <summary>Glow 0..1 of an ink and its colour; 0 for empty cells and stamps.</summary>
        public static float Decode(byte ink, out GroundDetailConfig.HaloTint tint)
        {
            tint = ink > SecondBase ? GroundDetailConfig.HaloTint.Second : GroundDetailConfig.HaloTint.Main;
            return Level(ink) / (float)Levels;
        }

        /// <summary>A halo painted over a cell: stamps stay, and of two halos the brighter one keeps the cell.</summary>
        public static byte Merge(byte existing, byte ink)
        {
            if (ink == 0) return existing;
            if (existing != 0 && existing <= MainBase) return existing;
            return Level(existing) >= Level(ink) ? existing : ink;
        }

        private static int Level(byte ink) => ink <= MainBase ? 0 : ink <= SecondBase ? ink - MainBase : ink - SecondBase;
    }
}
