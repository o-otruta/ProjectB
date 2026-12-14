using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Centralized arena layer masks (22.12a): solid geometry that blocks movement and shots
    /// (<see cref="Solid"/>: arena walls and bridge rails, plus props only when
    /// <see cref="ProjectB.Data.ArenaConfig.PropsBlockMovement"/> is enabled) vs. all placed geometry
    /// (<see cref="Placement"/>: walls, bridge rails and decorative props) that new spawns must avoid.
    /// </summary>
    public static class ArenaLayers
    {
        public const string SolidLayerName = "Obstacles";
        public const string PropsLayerName = "Props";

        private static int solidLayer = -1;
        private static bool solidLayerCached;
        private static int propsLayer = -1;
        private static bool propsLayerCached;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            solidLayer = -1;
            solidLayerCached = false;
            propsLayer = -1;
            propsLayerCached = false;
        }

        public static int SolidLayer
        {
            get
            {
                if (!solidLayerCached)
                {
                    solidLayer = LayerMask.NameToLayer(SolidLayerName);
                    solidLayerCached = true;
                }
                return solidLayer;
            }
        }

        public static int PropsLayer
        {
            get
            {
                if (!propsLayerCached)
                {
                    propsLayer = LayerMask.NameToLayer(PropsLayerName);
                    propsLayerCached = true;
                }
                return propsLayer;
            }
        }

        /// <summary>Layers that physically block hero, enemy and projectile movement (walls and bridge rails).</summary>
        public static int Solid => SolidLayer >= 0 ? (1 << SolidLayer) : 0;

        /// <summary>Layers avoided when placing props, interactables, enemies, boss landings and secrets.</summary>
        public static int Placement => Solid | (PropsLayer >= 0 ? (1 << PropsLayer) : 0);

        /// <summary>Layer assigned to spawned arena props and lights.</summary>
        public static int ResolvePropLayer(bool propsBlockMovement)
        {
            if (propsBlockMovement || PropsLayer < 0) return SolidLayer;
            return PropsLayer;
        }
    }
}
