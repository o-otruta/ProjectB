using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7: reaction strength. Reaction damage scales with the triggering hit (and, for surfaces, with the
    /// potency of the puddle) through these multipliers — there are no fixed damage numbers.
    /// Statuses themselves live in <see cref="ElementConfig"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Elements/Reaction Config", fileName = "ReactionConfig")]
    public sealed class ReactionConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "ReactionConfig";

        private static ReactionConfig fallback;

        public static ReactionConfig Default => fallback != null
            ? fallback
            : fallback = Resources.Load<ReactionConfig>(DEFAULT_RESOURCE_PATH) ?? CreateRuntimeDefault();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        public static ReactionConfig CreateRuntimeDefault()
        {
            var instance = CreateInstance<ReactionConfig>();
            instance.hideFlags = HideFlags.HideAndDontSave;
            return instance;
        }

        [Header("Thermal Shock — fire hits a Frozen enemy")]
        [Tooltip("Extra damage on the fire hit: 1.5 = +150%. The freeze is removed and the enemy becomes Wet")]
        [Min(0f)] public float thermalShockBonus = 1.5f;

        [Header("Shatter — physical hit on a Frozen enemy")]
        [Tooltip("Damage multiplier of the shattering hit. The freeze is removed")]
        [Min(1f)] public float shatterMultiplier = 2.5f;
        [Tooltip("Ice shards thrown at the nearest enemies")]
        [Min(0)] public int shatterShards = 4;
        [Tooltip("Shard search radius in metres, scaled by the hero's area bonus")]
        [Min(0f)] public float shatterShardRadius = 3.2f;
        [Tooltip("Shard damage as a fraction of the triggering hit")]
        [Min(0f)] public float shatterShardFactor = 0.6f;
        [Tooltip("A non-boss below this HP fraction after the shattering hit breaks apart")]
        [Range(0f, 1f)] public float shatterExecuteBelow = 0.15f;
        [Tooltip("Shatter visual bursts per frame at most")]
        [Min(0)] public int shatterVfxPerFrame = 6;

        [Header("Wildfire — fire on a Tarred enemy, or tar on a burning one")]
        [Tooltip("Burning damage multiplier while the fire feeds on tar")]
        [Min(1f)] public float wildfireBurnMultiplier = 2f;
    }
}
