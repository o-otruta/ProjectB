using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// One run event (22.13: events and mutators are one kind of thing): Gold Goblin, Blood Moon, Hail, Fog, Elite Surge.
    /// For its seconds it changes the horde and the rewards by its multipliers and the look of the arena; Gold Goblin
    /// and Hail also put their actor on the arena (<c>RunEventService</c>). A map's run schedule lists the events it can
    /// pick (<see cref="RunScheduleConfig.eventPool"/>).
    /// </summary>
    [CreateAssetMenu(fileName = "RunEvent", menuName = "ProjectB/Data/Enemies/RunEvent")]
    public class RunEventData : ScriptableObject
    {
        [Header("Identity & Localization")]
        [FormerlySerializedAs("mutatorId")]
        public string eventId;
        public RunEventType type = RunEventType.None;
        public string titleFallback;
        [Tooltip("{0} in the subtitle shows the event's seconds")]
        public string subtitleFallback;
        public string titleKey;
        public string subtitleKey;

        [Min(1f)]
        [Tooltip("Combat seconds the event lasts. Gold Goblin escapes when they run out; Hail lasts its HailConfig.duration.")]
        public float durationSeconds = 18f;

        [Header("Horde & Rewards While It Runs")]
        [Min(0.1f)]
        public float enemySpeedMultiplier = 1f;

        [Min(0.1f)]
        public float enemyHpMultiplier = 1f;

        [Min(0.1f)]
        public float enemyCountMultiplier = 1f;

        [Min(0f)]
        public float eliteChanceMultiplier = 1f;

        [Min(0.1f)]
        public float xpMultiplier = 1f;

        [Min(0.1f)]
        public float coinMultiplier = 1f;

        [Min(1)]
        [Tooltip("Shards of a mini-boss killed while the event runs are multiplied by this")]
        public int miniBossShardMultiplier = 1;

        [Header("Look")]
        [Tooltip("Tints the key light red (Blood Moon)")]
        public bool enableBloodMoonLight;

        public bool enableFogVisuals;
        public Color fogColor = new Color(0.10f, 0.13f, 0.22f, 1f);
        [Min(1f)] public float fogStartDistance = 12f;
        [Min(2f)] public float fogEndDistance = 26f;
        [Range(0f, 1f)] public float fogOverlayAlpha = 0.88f;
        public Color directionalLightTint = new Color(0.68f, 0.78f, 0.96f, 1f);
        [Range(0.2f, 1.2f)] public float directionalLightIntensityScale = 0.68f;
    }
}
