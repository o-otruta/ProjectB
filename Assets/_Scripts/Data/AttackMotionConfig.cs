using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Procedural enemy attack motion (22.3f): the lunge of a biting enemy and the lean / kick of a ranged windup.
    /// Distances are in the enemy root's local units, so elites and mini-bosses lunge in proportion to their size;
    /// each enemy type scales them with <see cref="Enemies.EnemyData.attackMotionScale"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Rendering/Attack Motion Config", fileName = "AttackMotionConfig")]
    public sealed class AttackMotionConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "AttackMotionConfig";
        private static AttackMotionConfig fallback;
        public static AttackMotionConfig Default => fallback != null ? fallback :
            fallback = Resources.Load<AttackMotionConfig>(DEFAULT_RESOURCE_PATH) ?? CreateInstance<AttackMotionConfig>();

        [Tooltip("Off: enemies bite and throw without moving the model")]
        public bool enabled = true;

        [Header("Lunge (bite)")]
        [Tooltip("How far the model moves towards the target when a bite lands")]
        [Min(0f)] public float lungeDistance = 0.35f;
        [Tooltip("Time to reach the lunge, fast out")]
        [Min(0.01f)] public float lungeOut = 0.06f;
        [Tooltip("Time to come back, soft; the release kick of a throw uses it too")]
        [Min(0.01f)] public float lungeBack = 0.14f;

        [Header("Windup (throw, cast)")]
        [Tooltip("How far the model leans back over the windup")]
        [Min(0f)] public float windupLean = 0.15f;
        [Tooltip("Extra model height at the end of the windup (0.06 = +6 %)")]
        [Range(0f, 0.3f)] public float windupStretch = 0.06f;
        [Tooltip("How far the model kicks forward when the shot leaves")]
        [Min(0f)] public float releaseKick = 0.2f;

        [Header("Frames")]
        [Tooltip("Show the attack frames of the model (wind-up, then strike) during the motion, where the model has them")]
        public bool playActionFrames = true;
    }
}
