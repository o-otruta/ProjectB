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
        [Min(1)] public int minWave = 1;
        [Tooltip("0 = no upper wave limit.")]
        [Min(0)] public int maxWave = 0;
        [Min(0f)] public float weight = 1f;

        [Tooltip("Count of enemies spawned in this formation as a function of wave number.")]
        public AnimationCurve countByWave = new AnimationCurve(
            new Keyframe(1f, 10f),
            new Keyframe(20f, 18f),
            new Keyframe(45f, 26f));

        [Header("Geometry")]
        [Range(15f, 180f)] public float arcAngleDegrees = 115f;
        [Min(0f)] public float spreadRadius = 1.6f;
        [Min(0f)] public float extraOffscreenMargin = 1.5f;

        [Header("Behavior")]
        [Min(0.2f)] public float closingSpeedMultiplier = 1f;
        [Min(1f)] public float stampedeDuration = 9f;

        [Tooltip("Optional explicit enemy override; otherwise SpawnDirector picks an eligible scheduled enemy for the tier.")]
        public EnemyData overrideEnemy;

        public bool IsActiveOnWave(int wave)
        {
            return wave >= Mathf.Max(1, minWave) && (maxWave <= 0 || wave <= maxWave);
        }

        public int EvaluateCount(int wave)
        {
            float raw = countByWave != null && countByWave.length > 0
                ? countByWave.Evaluate(Mathf.Max(1, wave))
                : 12f;
            return Mathf.Max(1, Mathf.RoundToInt(raw));
        }
    }
}
