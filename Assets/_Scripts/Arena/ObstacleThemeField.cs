using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Sprint 22.3g2: two obstacle themes that take turns over the arena, like the night forest's groves and ruins.
    /// A slow noise field gives every spot a theme value: 1 where theme 1 rules, 0 where theme 2 does, a short blend
    /// between. A prefab's weight is scaled by how much its theme rules the spot (<see cref="WeightFactor"/>); theme 0
    /// prefabs stand anywhere. The field has its own offset from the seed and draws nothing from the arena's RNG.
    /// </summary>
    public readonly struct ObstacleThemeField
    {
        // Noise values from 0.5 - Band to 0.5 + Band blend the two themes; outside it one theme rules.
        private const float Band = 0.07f;

        private readonly float _scale;
        private readonly Vector2 _offset;
        private readonly float _leak;

        public bool Enabled { get; }

        private ObstacleThemeField(float scale, Vector2 offset, float leak)
        {
            _scale = Mathf.Max(1f, scale);
            _offset = offset;
            _leak = Mathf.Clamp01(leak);
            Enabled = true;
        }

        /// <summary>Disabled unless every prefab has a theme and at least one is themed.</summary>
        public static ObstacleThemeField Create(int[] themes, int prefabCount, float scale, float leak, int seed)
        {
            if (themes == null || themes.Length != prefabCount) return default;
            bool any = false;
            for (int i = 0; i < themes.Length; i++) any |= themes[i] == 1 || themes[i] == 2;
            if (!any) return default;
            var rng = new System.Random(unchecked(seed * 59 + 2232));
            var offset = new Vector2((float)rng.NextDouble() * 1000f, (float)rng.NextDouble() * 1000f);
            return new ObstacleThemeField(scale, offset, leak);
        }

        /// <summary>0..1: 1 where theme 1 rules the spot, 0 where theme 2 does.</summary>
        public float Theme(float x, float z)
        {
            float n = Mathf.PerlinNoise(x / _scale + _offset.x, z / _scale + _offset.y);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f - Band, 0.5f + Band, n));
        }

        /// <summary>Multiplier of a prefab's weight at a spot with the given theme value.</summary>
        public float WeightFactor(int theme, float themeValue)
        {
            return theme switch
            {
                1 => Mathf.Lerp(_leak, 1f, themeValue),
                2 => Mathf.Lerp(_leak, 1f, 1f - themeValue),
                _ => 1f,
            };
        }
    }
}
