using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Plan 22.4a, decision 26: how hard each element hits enemies, from one table. A puddle, a status or a reaction
    /// does not remember the hit that made it (as in Divinity: Original Sin 2): its power is the number of its kind
    /// here times the owner's factor — for the hero (1 + <see cref="growthPerHeroLevel"/> × (hero level − 1)) × the
    /// hero's ability damage × the hero's elemental damage, for enemies the run schedule's enemy damage at that moment.
    /// The numbers of level 1 are what the game dealt at the start of a run before the table (brief 22.4, section 14.2).
    /// Statuses without damage (Wet, Chilled, Frozen, Stunned, Tarred, Blinded) have no power; their durations and
    /// slows live in <see cref="ElementConfig"/>, the mechanics of reactions in <see cref="ReactionConfig"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Elements/Element Power Config", fileName = "ElementPowerConfig")]
    public sealed class ElementPowerConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "ElementPowerConfig";

        private static ElementPowerConfig fallback;

        public static ElementPowerConfig Default => fallback != null
            ? fallback
            : fallback = Resources.Load<ElementPowerConfig>(DEFAULT_RESOURCE_PATH) ?? CreateRuntimeDefault();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        public static ElementPowerConfig CreateRuntimeDefault()
        {
            var instance = CreateInstance<ElementPowerConfig>();
            instance.hideFlags = HideFlags.HideAndDontSave;
            return instance;
        }

        [Header("Power at hero level 1, without bonuses")]
        [Tooltip("Burning: fire damage per second, for ElementConfig.burningDuration after the last touch. Wildfire " +
                 "burns ReactionConfig.wildfireBurnMultiplier times as hard")]
        [Min(0f)] public float burningPerSecond = 2f;
        [Tooltip("Poisoned: poison damage per second, for ElementConfig.poisonedDuration")]
        [Min(0f)] public float poisonedPerSecond = 4.5f;
        [Tooltip("Water and steam under current: lightning damage per second, dealt every ReactionConfig.surfaceTickInterval " +
                 "while the enemy stands in it (rounded per tick)")]
        [Min(0f)] public float currentPerSecond = 10f;
        [Tooltip("Explosion: damage once to everyone next to an exploding poison cell, once per front")]
        [Min(0f)] public float explosionDamage = 25f;

        [Min(0f)] public float geyserDamage = 12f;
        [Min(0f)] public float hailDamage = 5f;

        [Header("Growth")]
        [Tooltip("Hero side: power grows by this share per hero level after the first, linearly, without a cap")]
        [Min(0f)] public float growthPerHeroLevel = 0.05f;
    }
}
