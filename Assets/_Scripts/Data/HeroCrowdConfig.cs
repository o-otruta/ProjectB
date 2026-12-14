using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Tuning for <see cref="ProjectB.Player.HeroCrowdContact"/> (22.12b): how easily the hero pushes past each
    /// enemy tier, when sustained pushing escalates into a surge, and how overlapping bodies separate without snapping.
    /// </summary>
    [CreateAssetMenu(fileName = "HeroCrowdConfig", menuName = "ProjectB/Player/Hero Crowd Config")]
    public sealed class HeroCrowdConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "HeroCrowdConfig";

        private static HeroCrowdConfig fallback;

        public static HeroCrowdConfig Default => fallback != null
            ? fallback
            : fallback = Resources.Load<HeroCrowdConfig>(DEFAULT_RESOURCE_PATH) ?? CreateRuntimeDefault();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        public static HeroCrowdConfig CreateRuntimeDefault()
        {
            var instance = CreateInstance<HeroCrowdConfig>();
            instance.hideFlags = HideFlags.HideAndDontSave;
            return instance;
        }

        [Header("Contact")]
        [Tooltip("Extra reach beyond HeroContactDistance where soft crowd contact starts engaging (metres).")]
        [Min(0f)] public float contactPadding = 0.05f;

        [Header("Pass Share Toward Enemy (0 = solid wall, 1 = full speed)")]
        [Range(0f, 1f)] public float fodderPass = 0.6f;
        [Range(0f, 1f)] public float regularPass = 0.4f;
        [Range(0f, 1f)] public float heavyPass = 0.2f;
        [Range(0f, 1f)] public float elitePass = 0.2f;
        [Range(0f, 1f)] public float bossPass = 0f;

        [Header("Crowd Surge (pushing out of dense non-boss encirclement)")]
        [Tooltip("Forward progress below this share of desired speed counts as blocked.")]
        [Range(0.05f, 0.9f)] public float surgeBlockedThreshold = 0.3f;
        [Tooltip("Seconds of pushing against the crowd before pass begins ramping to 1.")]
        [Min(0f)] public float surgeDelaySeconds = 0.25f;
        [Tooltip("Seconds for pass to ramp from its tier base up to 1 after the delay.")]
        [Min(0.01f)] public float surgeRampSeconds = 0.5f;
        [Tooltip("Minimum dot product between consecutive input directions to keep the same surge direction.")]
        [Range(-1f, 1f)] public float surgeSameDirectionDot = 0.5f;

        [Header("Overlap Separation")]
        [Tooltip("Maximum depenetration speed when bodies already overlap (m/s).")]
        [Min(0.1f)] public float maxDepenetrationSpeed = 4f;
        [Tooltip("Share of overlap separation applied to pushable enemies (rest moves the hero).")]
        [Range(0.5f, 1f)] public float enemySeparationShare = 0.75f;
        [Tooltip("Proportional depenetration speed per metre of overlap (1/s).")]
        [Min(0.1f)] public float depenetrationRate = 12f;
        [Tooltip("Padding passed to ObstacleGrid.ClampStep when displacing an enemy sideways or separating.")]
        [Min(0f)] public float enemyObstaclePadding = 0.15f;
    }
}
