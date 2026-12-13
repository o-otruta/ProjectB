using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Plan 22.7: retention without ads — offline income now, playtime gifts, the lucky wheel and quests next.
    /// Every coin reward here scales with the player's best run (<c>SaveData.bestRunCoins</c>) and has a floor, so a new
    /// player with a small best run still gets a useful reward. Starting numbers; tuned by Basic Launch metrics.
    /// Loaded from <c>Resources/RetentionConfig</c> and injected through <c>RootLifetimeScope</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "RetentionConfig", menuName = "ProjectB/Data/RetentionConfig")]
    public sealed class RetentionConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "RetentionConfig";

        [Header("Offline income (22.7a)")]
        [Tooltip("Coins per hour away, as a percent of the best run's coins. The Constellation star adds its percent on top.")]
        [Min(0f)] public float offlineRatePercentPerHour = 60f;
        [Tooltip("The hourly rate never drops below this while the player has a best run.")]
        [Min(0)] public int offlineMinCoinsPerHour = 50;
        [Tooltip("Hours the income piles up for without the star; the star adds its hours on top.")]
        [Min(0.1f)] public float offlineBaseCapHours = 2f;
        [Tooltip("Shorter absences earn nothing and open no window.")]
        [Min(0f)] public float offlineMinAwayMinutes = 5f;

        /// <summary>Defaults for tests and scenes without the asset.</summary>
        public static RetentionConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<RetentionConfig>();
            config.hideFlags = HideFlags.DontSave;
            return config;
        }
    }
}
