using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7: reaction strength, surfaces, clouds, chains and budgets. Reaction damage scales with the
    /// triggering hit and, for surfaces, with the potency of the puddle (the hit of the ability that made it) through
    /// these multipliers — there are no fixed damage numbers. Statuses themselves live in <see cref="ElementConfig"/>.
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

        [Header("Surfaces (21.7c)")]
        [Tooltip("Surfaces at once. A new one over the limit puts out the oldest hero surface")]
        [Range(1, 64)] public int maxSurfaces = 40;
        [Tooltip("Enemies inside a surface or cloud get its effect this often (and at once when they step into a new one)")]
        [Min(0.05f)] public float surfaceTickInterval = 0.5f;
        [Tooltip("Each enemy looks up the surface grid every N frames, staggered between enemies")]
        [Range(1, 8)] public int enemyPollFrames = 4;
        [Tooltip("Two surfaces of the same type and owner merge when their overlap covers this share of the smaller one")]
        [Range(0f, 1f)] public float mergeOverlap = 0.4f;
        [Tooltip("A merged surface grows to √(r1² + r2²), but at most this many times the larger radius")]
        [Min(1f)] public float mergeMaxGrowth = 1.5f;
        [Tooltip("Burning from a fire surface: the surface potency counts as an igniting hit of potency × this")]
        [Min(0f)] public float fireSurfaceStrength = 1f;
        [Tooltip("Poisoned from a poison surface: the surface potency counts as a poisoning hit of potency × this. Poison Flask has no other damage, so its puddle is strong")]
        [Min(0f)] public float poisonSurfaceStrength = 3.3f;
        [Tooltip("Lightning damage of electrified water and steam on each effect tick, as a fraction of the potency")]
        [Min(0f)] public float electrifiedDamageFactor = 0.35f;
        [Tooltip("Chance to slip when stepping onto ice: a short stun with the usual immunity. Bosses never slip")]
        [Range(0f, 1f)] public float iceSlipChance = 0.2f;
        [Min(0f)] public float iceSlipDuration = 0.5f;

        [Header("Explosion — fire touches a poison surface")]
        [Tooltip("The puddle explodes in its radius plus this many metres")]
        [Min(0f)] public float explosionExtraRadius = 1f;
        [Tooltip("Explosion damage = potency × this + triggering hit × explosionTriggerMultiplier")]
        [Min(0f)] public float explosionPotencyMultiplier = 4f;
        [Min(0f)] public float explosionTriggerMultiplier = 1f;
        [Tooltip("Knockback of the explosion hit")]
        [Min(0f)] public float explosionKnockback = 0.8f;
        [Tooltip("A fire surface burns where the puddle was for this long")]
        [Min(0f)] public float explosionFireDuration = 3f;
        [Tooltip("Poison surfaces caught by an explosion explode this much later")]
        [Min(0f)] public float explosionChainDelay = 0.12f;
        [Tooltip("Explosions per second at most; the rest wait in the queue")]
        [Range(1, 30)] public int explosionsPerSecond = 8;

        [Header("Wildfire — fire touches a tar surface")]
        [Min(1f)] public float wildfireDurationMultiplier = 1.5f;
        [Min(1f)] public float wildfirePotencyMultiplier = 1.5f;
        [Tooltip("The burning tar keeps at least this long")]
        [Min(0f)] public float wildfireMinDuration = 2f;
        [Tooltip("Tar surfaces touching a burning one catch fire this much later")]
        [Min(0f)] public float wildfireChainDelay = 0.15f;

        [Header("Steam and current")]
        [Tooltip("Fire and water: the surface turns into a steam cloud of the same radius for this long")]
        [Min(0f)] public float steamDuration = 4f;
        [Tooltip("Lightning on water or steam: electrified for this long, then plain water or steam again")]
        [Min(0f)] public float electrifyDuration = 4f;
        [Tooltip("The current jumps to touching water surfaces at most this many times")]
        [Range(0, 8)] public int electrifySteps = 4;
        [Min(0f)] public float electrifyStepDelay = 0.08f;

        [Header("Chains and budgets")]
        [Tooltip("Steps of one chain (Explosion → Explosion, Wildfire → Wildfire)")]
        [Range(0, 12)] public int maxChainDepth = 6;
        [Tooltip("Clouds at once. A new one over the limit replaces the oldest")]
        [Range(1, 32)] public int maxClouds = 10;

        [Header("Enemy surfaces on the hero")]
        [Tooltip("The hero is checked against enemy surfaces this often")]
        [Min(0.05f)] public float heroTickInterval = 0.15f;
        [Tooltip("Enemy fire, poison and electrified water hurt the hero this often (damage = potency)")]
        [Min(0.05f)] public float heroDamageInterval = 0.5f;
        [Tooltip("Hero speed factor on enemy ice, unless the ice sets its own")]
        [Range(0.25f, 1f)] public float enemyIceHeroSlow = 0.55f;
        [Tooltip("Hero speed factor on enemy tar")]
        [Range(0.25f, 1f)] public float enemyTarHeroSlow = 0.7f;
        [Min(0.05f)] public float heroSlowRefresh = 0.35f;

        [Header("Abilities (21.7d)")]
        [Tooltip("A hero projectile carrying an element touches surfaces this far around the point it hits")]
        [Min(0f)] public float projectileTouchRadius = 0.6f;
        [Tooltip("Orbital swords and Guardian Shields keep the element of a puddle they pass through this long")]
        [Min(0f)] public float orbitalImbueDuration = 3f;
        [Tooltip("A beam, an aura or a vortex touches surfaces at most this often")]
        [Min(0.05f)] public float continuousTouchInterval = 0.5f;
        [Tooltip("Totems (Laser Turret, Shadow Decoy) step onto a hero puddle this close to their usual spot")]
        [Min(0f)] public float totemPuddleSearchRadius = 5f;
        [Tooltip("Guardian Shield knockback bends towards a hero puddle this close to the enemy")]
        [Min(0f)] public float knockIntoPuddleRadius = 4f;

        [Header("Cloud look")]
        [Tooltip("Transparent particle material of steam puffs (vertex colour, alpha blended)")]
        public Material cloudParticleMaterial;
        [Min(16)] public int cloudParticleCapacity = 360;
        [Tooltip("Puffs per second per square metre of cloud")]
        [Min(0f)] public float cloudPuffsPerSquareMetre = 0.9f;
        [Tooltip("Puffs emitted per frame at most, over all clouds")]
        [Min(1)] public int cloudPuffsPerFrame = 10;
        public Vector2 cloudPuffSize = new(0.35f, 0.6f);
        public Vector2 cloudPuffLifetime = new(1.1f, 1.7f);
        public Color steamPuffColor = new(0.86f, 0.9f, 0.95f, 0.34f);
        public Color electrifiedPuffColor = new(0.74f, 0.7f, 1f, 0.42f);
        public Color cloudSparkColor = new(0.85f, 0.9f, 1f, 1f);
    }
}
