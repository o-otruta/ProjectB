using UnityEngine;

namespace ProjectB.Data.Enemies
{
    public enum SpawnFormationType
    {
        Ring = 0,
        ArcWall = 1,
        Pincer = 2,
        Stampede = 3,
        Cluster = 4,
        /// <summary>A stream along one corridor over time (22.3b); FormationStreamRunner feeds it in batches.</summary>
        Corridor = 5
    }

    [CreateAssetMenu(fileName = "SpawnPatternData", menuName = "ProjectB/Data/SpawnPatternData")]
    public class SpawnPatternData : ScriptableObject
    {
        [Header("Identity")]
        public string patternId;
        public SpawnFormationType formationType = SpawnFormationType.Ring;
        public EnemyTier enemyTier = EnemyTier.Fodder;

        [Header("Schedule & Weight")]
        [Tooltip("Run minute from which this formation can appear.")]
        [Min(0f)] public float minMinute = 0f;
        [Tooltip("Run minute after which this formation no longer appears (0 = no upper limit).")]
        [Min(0f)] public float maxMinute = 0f;
        [Min(0f)] public float weight = 1f;
        [Tooltip("After it fires, the scheduler skips this formation for this many seconds (0 = no pause), so a big formation stays a moment.")]
        [Min(0f)] public float cooldownSeconds = 0f;

        [Tooltip("Count of enemies spawned in this formation as a function of run minute (a stream: ignored, see Stream).")]
        public AnimationCurve countByMinute = new AnimationCurve(
            new Keyframe(0f, 10f),
            new Keyframe(6f, 18f),
            new Keyframe(13f, 26f));

        [Header("Geometry")]
        [Range(15f, 180f)] public float arcAngleDegrees = 115f;
        [Min(0f)] public float spreadRadius = 1.6f;
        [Min(0f)] public float extraOffscreenMargin = 1.5f;
        [Tooltip("Smallest distance from the hero in metres (0 = just off-screen).")]
        [Min(0f)] public float minRadius = 0f;

        [Header("Behavior")]
        [Min(0.2f)] public float closingSpeedMultiplier = 1f;
        [Min(1f)] public float stampedeDuration = 9f;

        [Header("Enemies")]
        [Tooltip("Optional explicit enemy; the formation appears only once it is in the map's roster (its debut). Otherwise SpawnDirector picks an eligible scheduled enemy for the tier.")]
        public EnemyData overrideEnemy;
        [Tooltip("Skip the tier's HP and damage multipliers (DensityCurveConfig): the enemies come with their own numbers.")]
        public bool ignoreTierMultipliers;
        [Tooltip("HP multiplier on top of the run's scaling.")]
        [Range(0.2f, 1f)] public float hpScale = 1f;
        [Tooltip("At most one elite per formation when true.")]
        public bool allowElite = true;

        [Header("Stream (Corridor)")]
        [Tooltip("Seconds the stream keeps coming.")]
        [Min(0.5f)] public float streamDuration = 12f;
        [Tooltip("Seconds between batches.")]
        [Min(0.05f)] public float streamBatchInterval = 0.3f;
        [Min(1)] public int streamBatchSize = 2;
        [Tooltip("Half-width of the corridor in metres; it keeps the batch off-screen at its sides.")]
        [Min(0f)] public float corridorHalfWidth = 3.5f;

        public bool IsStream => formationType == SpawnFormationType.Corridor;

        public bool IsActiveAt(float minutes)
        {
            return minutes >= minMinute && (maxMinute <= 0f || minutes <= maxMinute);
        }

        public int EvaluateCount(float minutes)
        {
            float raw = countByMinute != null && countByMinute.length > 0
                ? countByMinute.Evaluate(Mathf.Max(0f, minutes))
                : 12f;
            return Mathf.Max(1, Mathf.RoundToInt(raw));
        }
    }
}
