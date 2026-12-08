using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7: element statuses on enemies — real-time rules, durations, slows, damage over time, colours and the
    /// status particles. Reactions (multipliers, radii, budgets) live in <see cref="ReactionConfig"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Elements/Element Config", fileName = "ElementConfig")]
    public sealed class ElementConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "ElementConfig";

        private static ElementConfig fallback;

        public static ElementConfig Default => fallback != null
            ? fallback
            : fallback = Resources.Load<ElementConfig>(DEFAULT_RESOURCE_PATH) ?? CreateRuntimeDefault();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        public static ElementConfig CreateRuntimeDefault()
        {
            var instance = CreateInstance<ElementConfig>();
            instance.hideFlags = HideFlags.HideAndDontSave;
            return instance;
        }

        [Header("Real-time rules")]
        [Tooltip("One element applies its status (or reaction) to an enemy at most this often, from any source. Damage always lands (internal cooldown, as in Genshin Impact)")]
        [Min(0f)] public float applyInterval = 0.35f;
        [Tooltip("Burning and Poisoned deal damage at this interval")]
        [Min(0.05f)] public float dotTickInterval = 0.5f;
        [Tooltip("After Freeze or Stun ends, the enemy ignores the same control for this long. Statuses and damage still land")]
        [Min(0f)] public float controlImmunity = 2.5f;
        [Min(0f)] public float eliteControlImmunity = 4f;
        [Tooltip("Slows from statuses on bosses and mini-bosses are scaled by this")]
        [Range(0f, 1f)] public float bossSlowScale = 0.5f;

        [Header("Burning")]
        [Min(0f)] public float burningDuration = 3f;
        [Tooltip("Fire damage per second as a fraction of the igniting hit")]
        [Min(0f)] public float burningDpsFraction = 0.2f;

        [Header("Wet")]
        [Min(0f)] public float wetDuration = 5f;
        [Tooltip("Extra damage from lightning and frost hits on a Wet enemy")]
        [Min(0f)] public float wetDamageBonus = 0.25f;

        [Header("Chilled")]
        [Min(0f)] public float chilledDuration = 2.5f;
        [Range(0f, 0.95f)] public float chilledSlow = 0.35f;

        [Header("Frozen")]
        [Min(0f)] public float frozenDuration = 1.6f;
        [Min(0f)] public float eliteFrozenDuration = 0.8f;

        [Header("Shocked")]
        [Min(0f)] public float shockedDuration = 2.5f;
        [Tooltip("Shock interrupts a shot, charge, summon or fuse in preparation and delays the next one by this long")]
        [Min(0f)] public float shockInterruptDelay = 0.6f;

        [Header("Stunned")]
        [Min(0f)] public float stunnedDuration = 1f;
        [Min(0f)] public float eliteStunnedDuration = 0.5f;

        [Header("Poisoned")]
        [Min(0f)] public float poisonedDuration = 4f;
        [Tooltip("Poison damage per second as a fraction of the poisoning hit")]
        [Min(0f)] public float poisonedDpsFraction = 0.25f;

        [Header("Tarred")]
        [Min(0f)] public float tarredDuration = 4f;
        [Range(0f, 0.95f)] public float tarredSlow = 0.3f;

        [Header("Blinded")]
        [Tooltip("Blinded lasts while the enemy stays in steam, plus this long")]
        [Min(0f)] public float blindedLinger = 0.5f;
        [Range(0f, 0.95f)] public float blindedSlow = 0.25f;

        [Header("Staggered — bosses and mini-bosses instead of Freeze / Stun")]
        [Min(0f)] public float staggerDuration = 2f;
        [Tooltip("Extra damage taken while Staggered")]
        [Min(0f)] public float staggerDamageBonus = 0.2f;
        [Min(0f)] public float staggerSlowDuration = 1f;
        [Range(0f, 0.95f)] public float staggerSlow = 0.25f;
        [Tooltip("After Stagger ends, the boss cannot be staggered again for this long")]
        [Min(0f)] public float staggerImmunity = 2.5f;

        [Header("Element colours (CONTEXT §7.4)")]
        public Color fireColor = new(1f, 0.64f, 0.19f, 1f);
        public Color waterColor = new(0.24f, 0.56f, 0.98f, 1f);
        public Color frostColor = new(0.55f, 0.91f, 1f, 1f);
        public Color lightningColor = new(0.72f, 0.78f, 1f, 1f);
        public Color poisonColor = new(0.55f, 0.88f, 0.22f, 1f);
        public Color tarColor = new(0.55f, 0.35f, 0.12f, 1f);
        public Color physicalColor = new(0.84f, 0.86f, 0.9f, 1f);
        public Color airColor = new(0.78f, 0.92f, 0.86f, 1f);
        [Tooltip("\"Any puddle\" in the Elemental Vortex formula")]
        public Color surfaceColor = new(0.62f, 0.7f, 0.86f, 1f);

        [Header("Element icons (21.7e, white pixel icons tinted with the colours above)")]
        public Sprite physicalIcon;
        public Sprite fireIcon;
        public Sprite waterIcon;
        public Sprite frostIcon;
        public Sprite lightningIcon;
        public Sprite poisonIcon;
        public Sprite tarIcon;
        public Sprite airIcon;
        public Sprite surfaceIcon;

        [Header("Status tint on enemies (VoxelLit _StatusTint, alpha = strength)")]
        public Color frozenTint = new(0.82f, 0.96f, 1f, 0.78f);
        public Color stunnedTint = new(1f, 0.88f, 0.35f, 0.5f);
        public Color burningTint = new(1f, 0.5f, 0.12f, 0.5f);
        public Color shockedTint = new(0.68f, 0.5f, 1f, 0.55f);
        public Color poisonedTint = new(0.5f, 0.9f, 0.25f, 0.42f);
        public Color chilledTint = new(0.6f, 0.9f, 1f, 0.42f);
        public Color tarredTint = new(0.12f, 0.08f, 0.04f, 0.65f);
        public Color wetTint = new(0.22f, 0.4f, 0.85f, 0.45f);

        [Header("Status particles (one shared particle system)")]
        public Material particleMaterial;
        [Min(1)] public int particleCapacity = 600;
        [Tooltip("Particles emitted per frame at most, over all enemies")]
        [Min(1)] public int particlesPerFrame = 24;
        [Tooltip("Each enemy emits one particle per particle-bearing status this often")]
        [Min(0.05f)] public float particleInterval = 0.16f;
        public Vector2 particleSize = new(0.12f, 0.2f);
        public Vector2 particleLifetime = new(0.35f, 0.6f);
        public Color burningParticle = new(1f, 0.58f, 0.14f, 1f);
        public Color shockedParticle = new(0.78f, 0.86f, 1f, 1f);
        public Color stunnedParticle = new(1f, 0.92f, 0.4f, 1f);
        public Color wetParticle = new(0.4f, 0.65f, 1f, 1f);

        [Header("Imbued projectiles (21.7d)")]
        [Tooltip("How strongly a projectile or an orbital takes the colour of the element it carries")]
        [Range(0f, 1f)] public float imbueTintStrength = 0.65f;
        [Tooltip("Glow of the emissive parts of an imbued projectile (element colour × this)")]
        [Min(0f)] public float imbueEmission = 2.2f;

        public Color GetElementColor(Element element) => element switch
        {
            Element.Fire => fireColor,
            Element.Water => waterColor,
            Element.Frost => frostColor,
            Element.Lightning => lightningColor,
            Element.Poison => poisonColor,
            Element.Tar => tarColor,
            _ => physicalColor
        };

        public Color GetGlyphColor(ElementGlyph glyph) => glyph switch
        {
            ElementGlyph.Air => airColor,
            ElementGlyph.Surface => surfaceColor,
            _ => GetElementColor((Element)(byte)glyph)
        };

        public Sprite GetGlyphIcon(ElementGlyph glyph) => glyph switch
        {
            ElementGlyph.Fire => fireIcon,
            ElementGlyph.Water => waterIcon,
            ElementGlyph.Frost => frostIcon,
            ElementGlyph.Lightning => lightningIcon,
            ElementGlyph.Poison => poisonIcon,
            ElementGlyph.Tar => tarIcon,
            ElementGlyph.Air => airIcon,
            ElementGlyph.Surface => surfaceIcon,
            _ => physicalIcon
        };

        public Sprite GetElementIcon(Element element) => GetGlyphIcon(ElementGlyphs.Of(element));

        /// <summary>Tint colour of one status (alpha = strength); transparent for statuses without a tint.</summary>
        public Color GetStatusTint(StatusFlags status) => status switch
        {
            StatusFlags.Frozen => frozenTint,
            StatusFlags.Stunned => stunnedTint,
            StatusFlags.Burning => burningTint,
            StatusFlags.Shocked => shockedTint,
            StatusFlags.Poisoned => poisonedTint,
            StatusFlags.Chilled => chilledTint,
            StatusFlags.Tarred => tarredTint,
            StatusFlags.Wet => wetTint,
            _ => Color.clear
        };
    }
}
