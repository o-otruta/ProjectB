using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Plan 22.1e: the victory beat after the map's boss dies, before the victory screen. All times are unscaled
    /// seconds from the victory moment. The coin reward multiplier lives with the map (<c>RunScheduleConfig</c>).
    /// Loaded from <c>Resources/RunVictoryConfig</c> and injected through <c>GameLifetimeScope</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "RunVictoryConfig", menuName = "ProjectB/Data/RunVictoryConfig")]
    public sealed class RunVictoryConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "RunVictoryConfig";

        [Header("Time")]
        [Tooltip("World time scale while the boss crumbles and the arena empties.")]
        [Range(0.05f, 1f)] public float slowMotionScale = 0.35f;
        [Tooltip("The victory screen appears this long after the victory moment.")]
        [Min(0.1f)] public float panelDelaySeconds = 2.5f;

        [Header("Arena")]
        [Tooltip("Speed the coins and crystals left on the arena fly to the hero at (m/s of world time).")]
        [Min(1f)] public float pickupPullSpeed = 40f;

        [Header("Sound")]
        [Range(0f, 1f)] public float fanfareVolume = 0.8f;

        /// <summary>Defaults for tests and scenes without the asset.</summary>
        public static RunVictoryConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<RunVictoryConfig>();
            config.hideFlags = HideFlags.DontSave;
            return config;
        }
    }
}
