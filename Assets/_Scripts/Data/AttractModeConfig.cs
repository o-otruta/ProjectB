using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Data-driven configuration for the main-menu live attract battle (Sprint 21.4b).
    /// </summary>
    [CreateAssetMenu(fileName = "AttractModeConfig", menuName = "ProjectB/Platform/Attract Mode Config")]
    public class AttractModeConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "AttractModeConfig";

        [Header("Arena")]
        [Tooltip("Lightweight ArenaConfig used in Attract mode (smaller arena, fewer props & grass for fast Web load).")]
        public ArenaConfig attractArenaConfig;

        [Header("Population & Wave")]
        [Min(1)] public int attractWave = 14;
        [Min(10)] public int targetAliveMin = 65;
        [Min(10)] public int targetAliveMax = 110;
        [Min(10)] public int targetAlivePlateau = 85;

        [Header("Camera Framing")]
        [Range(0.8f, 1.8f)] public float cameraDistanceMultiplier = 1.15f;
        [Tooltip("Horizontal off-axis shift in Landscape so the hero sits right of the left navigation column.")]
        [Range(-0.5f, 0.5f)] public float landscapeHorizontalFrameShift = -0.22f;
        [Range(-0.5f, 0.5f)] public float portraitVerticalFrameShift = 0.04f;

        [Header("Showcase Build (no Black Hole)")]
        public string[] presetAbilityIds =
        {
            "orbital_small_sword",
            "Fireball",
            "ChainLightning",
            "Boomerang"
        };
        [Range(1, 20)] public int presetAbilityLevel = 7;

        [Header("Soft Cycle & Performance Guard")]
        [Min(15f)] public float cycleDurationSeconds = 105f;
        [Range(0.1f, 2f)] public float fadeDurationSeconds = 0.45f;
        [Min(0.1f)] public float perfWarmupSeconds = 0.5f;
        [Min(0.5f)] public float perfSampleWindowSeconds = 3.0f;
        [Min(10f)] public float perfFallbackAvgFrameMs = 25.0f;

        [Header("Static Fallback Backdrop")]
        public Sprite staticFallbackSprite;

        public static AttractModeConfig CreateRuntimeDefault()
        {
            var cfg = CreateInstance<AttractModeConfig>();
            cfg.hideFlags = HideFlags.HideAndDontSave;
            return cfg;
        }

        private void OnValidate()
        {
            attractWave = Mathf.Max(1, attractWave);
            targetAliveMin = Mathf.Max(10, targetAliveMin);
            targetAliveMax = Mathf.Max(targetAliveMin, targetAliveMax);
            targetAlivePlateau = Mathf.Clamp(targetAlivePlateau, targetAliveMin, targetAliveMax);
            presetAbilityLevel = Mathf.Clamp(presetAbilityLevel, 1, 20);
        }
    }
}
