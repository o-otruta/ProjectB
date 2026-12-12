using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Plan 22.4c: element statuses on the hero. The hero goes through the same <see cref="ElementRules"/> as enemies
    /// (<see cref="EnemyClass.Hero"/>); only what a status does to the hero's body lives here.
    /// <list type="bullet">
    /// <item>Damage is in health points at 0:00, times the enemy damage of the run time
    /// (<see cref="ElementPower.Factor"/> of <see cref="ElementOwner.Enemy"/>: ×1 at 0:00, ×2.2 at 15:00) — the same
    /// for any puddle. Armour does not reduce it; the hero's elemental protection does.</item>
    /// <item>Freeze and Stun never stop the hero: they are a strong slow, and only a Wet hero gets them.</item>
    /// </list>
    /// Burning and Poisoned last <see cref="ElementConfig.burningDuration"/> / <see cref="ElementConfig.poisonedDuration"/>
    /// like on enemies, Wildfire burns <see cref="ReactionConfig.wildfireBurnMultiplier"/> times as hard, Chilled and
    /// Tarred slow by <see cref="ElementConfig.chilledSlow"/> / <see cref="ElementConfig.tarredSlow"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Elements/Hero Status Config", fileName = "HeroStatusConfig")]
    public sealed class HeroStatusConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "HeroStatusConfig";

        private static HeroStatusConfig fallback;

        public static HeroStatusConfig Default => fallback != null
            ? fallback
            : fallback = Resources.Load<HeroStatusConfig>(DEFAULT_RESOURCE_PATH) ?? CreateRuntimeDefault();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        public static HeroStatusConfig CreateRuntimeDefault()
        {
            var instance = CreateInstance<HeroStatusConfig>();
            instance.hideFlags = HideFlags.HideAndDontSave;
            return instance;
        }

        [Header("Damage on the hero: health points at 0:00, × enemy damage of the run time")]
        [Tooltip("Burning: per second, for ElementConfig.burningDuration after the last touch of fire. Water and steam put it out")]
        [Min(0f)] public float burningPerSecond = 3f;
        [Tooltip("Poisoned: per second, for ElementConfig.poisonedDuration")]
        [Min(0f)] public float poisonedPerSecond = 2f;
        [Tooltip("Water or steam under current: on every ReactionConfig.surfaceTickInterval while the hero stands in it")]
        [Min(0f)] public float currentPerTick = 3f;
        [Tooltip("Explosion of a poison puddle next to the hero: once per front")]
        [Min(0f)] public float explosionDamage = 15f;

        [Header("Freeze and Stun: a strong slow instead of a stop (only on a Wet hero)")]
        [Tooltip("Speed multiplier while Frozen")]
        [Range(0.1f, 1f)] public float frozenSpeed = 0.3f;
        [Min(0f)] public float frozenDuration = 0.8f;
        [Tooltip("Speed multiplier while Stunned")]
        [Range(0.1f, 1f)] public float stunnedSpeed = 0.4f;
        [Min(0f)] public float stunnedDuration = 0.6f;
        [Tooltip("After Freeze or Stun ends, the hero ignores the same control for this long. Other statuses still land")]
        [Min(0f)] public float controlImmunity = 4f;

        [Header("Look-up")]
        [Tooltip("The hero looks up puddles and clouds at its feet this often; their effect lands every " +
                 "ReactionConfig.surfaceTickInterval and at once on stepping into a new one")]
        [Min(0.02f)] public float queryInterval = 0.15f;

        [Header("Feedback of status damage (22.4d)")]
        [Tooltip("Full: a status tick plays like a hit (sound, shake, red vignette, white flash). Quiet: none of that, " +
                 "a soft glow of the status colour at the screen edges instead. Badge only: the badge and the health bar. " +
                 "Enemy hits and the Explosion always play in full")]
        public HeroStatusFeedback statusFeedback = HeroStatusFeedback.Quiet;
        [Tooltip("Quiet: opacity of the glow at the screen edges while Burning, Poisoned or current hurt the hero. " +
                 "A hint at the edges (author, 12.12.2026: 0.1 washed the edges of the screen)")]
        [Range(0f, 0.5f)] public float glowAlpha = 0.03f;
        [Tooltip("Quiet: seconds for the glow to come in and to go")]
        [Min(0.01f)] public float glowFadeSeconds = 0.3f;
        [Tooltip("Catching fire, and being Frozen or Stunned, sound at most this often (each kind on its own)")]
        [Min(0f)] public float statusSoundInterval = 1f;
        [Range(0f, 1f)] public float statusSoundVolume = 0.7f;
        [Tooltip("Status particles on the hero: height of the body centre and spread around it, metres")]
        [Min(0f)] public float particleHeight = 1.4f;
        [Min(0f)] public float particleRadius = 0.45f;
    }

    /// <summary>How loud status damage on the hero is (22.4d, <see cref="HeroStatusConfig.statusFeedback"/>).</summary>
    public enum HeroStatusFeedback : byte
    {
        /// <summary>A status tick plays like a hit: sound, camera shake, red vignette, white flash, a number.</summary>
        Full = 0,
        /// <summary>No sound, shake, vignette or flash on a tick; a soft edge glow of the status colour while it hurts.</summary>
        Quiet = 1,
        /// <summary>Only the status badge and the health bar.</summary>
        BadgeOnly = 2
    }
}
