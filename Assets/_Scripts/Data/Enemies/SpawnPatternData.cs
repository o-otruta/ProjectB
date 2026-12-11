using UnityEngine;

namespace ProjectB.Data.Enemies
{
    public enum SpawnFormationType
    {
        Ring = 0,
        ArcWall = 1,
        Pincer = 2,
        Stampede = 3,
        Cluster = 4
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

        [Tooltip("Count of enemies spawned in this formation as a function of run minute.")]
        public AnimationCurve countByMinute = new AnimationCurve(
            new Keyframe(0f, 10f),
            new Keyframe(6f, 18f),
            new Keyframe(13f, 26f));

        [Header("Geometry")]
        [Range(15f, 180f)] public float arcAngleDegrees = 115f;
        [Min(0f)] public float spreadRadius = 1.6f;
        [Min(0f)] public float extraOffscreenMargin = 1.5f;

        [Header("Behavior")]
        [Min(0.2f)] public float closingSpeedMultiplier = 1f;
        [Min(1f)] public float stampedeDuration = 9f;

        [Tooltip("Optional explicit enemy override; otherwise SpawnDirector picks an eligible scheduled enemy for the tier.")]
        public EnemyData overrideEnemy;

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
