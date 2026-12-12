using UnityEngine;

namespace ProjectB.Data.Enemies
{
    public enum GroundMarkKind { None, Scorch, Slime, Bones }

    [CreateAssetMenu(fileName = "EnemyData", menuName = "ProjectB/Data/Enemies/EnemyData")]
    public class EnemyData : ScriptableObject
    {
        [Header("Stats")]
        [Tooltip("Health points")]
        public int hp = 20;
        
        [Tooltip("Movement speed")]
        public float speed = 3f;
        
        [Tooltip("Damage dealt to the hero on contact")]
        public int contactDamage = 10;
        
        [Tooltip("Cooldown between contact damage (seconds)")]
        public float damageCooldown = 1f;

        [Tooltip("Spread of ranged / dash attack timing (seconds). Each cooldown varies by ±half of it, " +
                 "and the first attack after entering range waits up to the full value, so a pack does not fire in one volley")]
        [Min(0f)] public float attackTimingJitter = 1f;

        [Tooltip("Contact damage radius")]
        public float contactRadius = 1.0f;

        [Tooltip("Hero move speed multiplier applied by a landed contact bite (1 = no slow)")]
        [Range(0.25f, 1f)]
        public float biteSlowFactor = 0.85f;

        [Tooltip("Duration of the bite slow on the hero (seconds, 0 = no slow)")]
        [Min(0f)]
        public float biteSlowDuration = 0.4f;

        [Header("Rewards")]
        [Tooltip("Amount of XP dropped on death")]
        public int xpDrop = 1;

        [Tooltip("Chance to drop a coin on death (0.0 to 1.0)")]
        [Range(0f, 1f)]
        public float coinDropChance = 0.2f;

        [Tooltip("Amount of coins dropped on death")]
        public int coinDrop = 1;
        
        [Header("Tier (Sprint 19.2)")]
        public EnemyTier tier = EnemyTier.Regular;
        public bool bypassTierScaling;

        [Header("Visuals")]
        [Tooltip("Visual model prefab for this enemy")]
        public GameObject modelPrefab;

        [Tooltip("Cast a realtime shadow even without an elite or mini-boss promotion.")]
        public bool castRealShadow;
        public Color deathColor = Color.gray;
        public GroundMarkKind deathMark;

        [Tooltip("Size of the attack motion (lunge on a bite, lean on a windup; AttackMotionConfig): " +
                 "1 = as configured, heavy orcs more, small enemies less, 0 = none. Bosses never use it.")]
        [Min(0f)] public float attackMotionScale = 1f;

        [Header("UI")]
        [Tooltip("64x64 voxel collection icon")]
        public Sprite icon;
    }
}
