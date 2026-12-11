using System.Collections.Generic;
using ProjectB.Data;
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
        [Min(1f)] public float wildfireBurnMultiplier = 3f;

        [Header("Surfaces (21.7c; cells since 21.18)")]
        [Tooltip("Chunks of 16 × 16 cells (8 × 8 m) the ground map may use at once; a fight needs a few dozen")]
        [Range(16, 4624)] public int maxSurfaceChunks = 768;
        [Tooltip("How far the edge of a new puddle wanders in and out of its round shape, metres (smaller drops wander less)")]
        [Min(0f)] public float surfaceEdgeWobble = 0.4f;
        [Tooltip("Size of the bulges of that edge: cells of noise per metre")]
        [Min(0.05f)] public float surfaceEdgeNoiseScale = 0.8f;
        [Tooltip("A tornado draws in the puddle cells this far around it, metres")]
        [Min(0f)] public float vortexAbsorbRadius = 1.8f;
        [Tooltip("Enemies inside a surface or cloud get its effect this often (and at once when they step into a new one)")]
        [Min(0.05f)] public float surfaceTickInterval = 0.5f;
        [Tooltip("Each enemy looks up the surface grid every N frames, staggered between enemies")]
        [Range(1, 8)] public int enemyPollFrames = 4;
        [Tooltip("Two clouds of the same type and owner merge when their overlap covers this share of the smaller one")]
        [Range(0f, 1f)] public float mergeOverlap = 0.4f;
        [Tooltip("A merged cloud grows to √(r1² + r2²), but at most this many times the larger radius")]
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
        [Tooltip("Enemies this close to an exploding poison cell are hit, metres")]
        [Min(0f)] public float explosionExtraRadius = 1f;
        [Tooltip("Explosion damage = potency × this + triggering hit × explosionTriggerMultiplier")]
        [Min(0f)] public float explosionPotencyMultiplier = 4f;
        [Min(0f)] public float explosionTriggerMultiplier = 1f;
        [Tooltip("Knockback of the explosion hit")]
        [Min(0f)] public float explosionKnockback = 0.8f;
        [Tooltip("A fire surface burns where the puddle was for this long")]
        [Min(0f)] public float explosionFireDuration = 3f;
        [Tooltip("The explosion rolls through connected poison this fast, metres per second")]
        [Min(0.5f)] public float explosionSpreadSpeed = 16f;
        [Tooltip("Explosion bursts (rings, shockwave, scorch) per second at most along all fronts; the cells still explode")]
        [Range(1, 30)] public int explosionsPerSecond = 8;

        [Header("Wildfire — fire touches a tar surface")]
        [Min(1f)] public float wildfireDurationMultiplier = 1.5f;
        [Min(1f)] public float wildfirePotencyMultiplier = 2.5f;
        [Tooltip("The burning tar keeps at least this long")]
        [Min(0f)] public float wildfireMinDuration = 2f;
        [Tooltip("Fire races across connected tar this fast, metres per second")]
        [Min(0.5f)] public float wildfireSpreadSpeed = 8f;

        [Header("Steam and current")]
        [Tooltip("Fire and water: the touched cells turn into a steam cloud for this long")]
        [Min(0f)] public float steamDuration = 4f;
        [Tooltip("Lightning on water or steam: electrified for this long, then plain water or steam again")]
        [Min(0f)] public float electrifyDuration = 4f;
        [Tooltip("The current runs through connected water this fast, metres per second")]
        [Min(0.5f)] public float electrifySpreadSpeed = 30f;
        [Tooltip("Lightning on water already under current renews the touched cells; the current runs on through the " +
                 "sheet only where less than this share of electrifyDuration is left, so lightning striking a live sheet " +
                 "again and again does not walk the whole sheet each time")]
        [Range(0f, 1f)] public float electrifyRenewBelow = 0.5f;
        [Tooltip("Frost freezes connected water this fast, metres per second")]
        [Min(0.5f)] public float freezeSpreadSpeed = 14f;
        [Tooltip("A front shows a burst of visuals (and a ground mark) at most this often")]
        [Min(0.02f)] public float spreadBurstInterval = 0.15f;
        [Tooltip("Cells all fronts may convert in one frame; the rest wait for the next frame (the front lags a little " +
                 "instead of the frame stretching)")]
        [Min(64)] public int spreadStepsPerFrame = 2048;

        [Header("Budgets")]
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
        [Tooltip("A totem walks this far past the near edge into the puddle it found: edge cells dry and change first")]
        [Min(0f)] public float totemPuddleInset = 1f;
        [Tooltip("Guardian Shield knockback bends towards a hero puddle this close to the enemy")]
        [Min(0f)] public float knockIntoPuddleRadius = 4f;

        [Header("Cloud look (21.7g: soft puffs and lightning instead of voxel cubes)")]
        [Tooltip("Steam puffs: alpha-blended billboards of a soft round puff texture (vertex colour)")]
        public Material cloudParticleMaterial;
        [Tooltip("Sparks crackling in electrified steam: additive glow dots stretched along their flight")]
        public Material cloudSparkMaterial;
        [Tooltip("Lightning flashing inside electrified steam: additive sheet of forked bolts, one frame per flash")]
        public Material cloudBoltMaterial;
        [Min(1)] public int cloudBoltSheetFrames = 4;
        [Min(16)] public int cloudParticleCapacity = 360;
        [Tooltip("Puffs per second per square metre of cloud")]
        [Min(0f)] public float cloudPuffsPerSquareMetre = 0.3f;
        [Tooltip("Puffs emitted per frame at most, over all clouds")]
        [Min(1)] public int cloudPuffsPerFrame = 10;
        [Tooltip("Puff size, metres: soft wisps that swell as they rise")]
        public Vector2 cloudPuffSize = new(1.5f, 2.5f);
        public Vector2 cloudPuffLifetime = new(1.4f, 2.2f);
        [Tooltip("Spin of a puff, degrees per second either way")]
        [Min(0f)] public float cloudPuffSpin = 20f;
        public Color steamPuffColor = new(0.86f, 0.9f, 0.95f, 0.32f);
        public Color electrifiedPuffColor = new(0.72f, 0.74f, 1f, 0.34f);
        public Color cloudSparkColor = new(0.85f, 0.9f, 1f, 1f);
        [Tooltip("Seconds between lightning flashes in an electrified cloud of about 15 m² (bigger clouds flash more often)")]
        public Vector2 cloudBoltInterval = new(0.1f, 0.28f);
        [Tooltip("Size of a lightning flash, metres")]
        public Vector2 cloudBoltSize = new(1.1f, 1.9f);
        public Vector2 cloudBoltLifetime = new(0.07f, 0.13f);
        public Color cloudBoltColor = new(0.85f, 0.92f, 1f, 1f);

        [Header("Labels in the world (21.7e)")]
        [Tooltip("Reaction labels on screen at once; a new one over the limit is skipped")]
        [Range(1, 8)] public int labelMaxOnScreen = 4;
        [Tooltip("The same label shows at most this often within labelRepeatRadius")]
        [Min(0f)] public float labelRepeatInterval = 1.2f;
        [Min(0f)] public float labelRepeatRadius = 8f;
        [Min(0.2f)] public float labelLifetime = 0.9f;
        [Tooltip("Pop-in time of a label (scale up from small)")]
        [Min(0.01f)] public float labelScaleInTime = 0.15f;
        [Tooltip("A label rises this far over its life, in metres")]
        [Min(0f)] public float labelRise = 0.6f;
        [Tooltip("A label starts this high above the reaction point, in metres")]
        [Min(0f)] public float labelHeight = 1.5f;
        [Tooltip("Font size on the popup canvas (portrait reference 1080 × 1920)")]
        [Min(8f)] public float labelFontSize = 40f;

        [Header("New reaction toast (21.7e)")]
        [Min(0.5f)] public float discoveryToastDuration = 2.5f;

        [Header("Reaction look (21.7e)")]
        [Tooltip("Colour of the label, toast and codex name; formula glyphs; sound. Red stays for danger only")]
        public List<ReactionLook> looks = DefaultLooks();

        [System.NonSerialized] private ReactionLook[] lookByReaction;

        private void OnValidate() => lookByReaction = null;

        /// <summary>Look of a reaction; a neutral look when the list has no entry for it.</summary>
        public ReactionLook GetLook(ReactionId reaction)
        {
            if (lookByReaction == null) BuildLookup();
            int index = (int)reaction;
            return index > 0 && index < lookByReaction.Length ? lookByReaction[index] : default;
        }

        private void BuildLookup()
        {
            var table = new ReactionLook[ReactionIds.Count];
            List<ReactionLook> source = looks != null && looks.Count > 0 ? looks : DefaultLooks();
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = new ReactionLook { reaction = (ReactionId)i, color = Color.white, soundVolume = 0f };
            }
            for (int i = 0; i < source.Count; i++)
            {
                int index = (int)source[i].reaction;
                if (index > 0 && index < table.Length) table[index] = source[i];
            }
            lookByReaction = table;
        }

        public static List<ReactionLook> DefaultLooks() => new List<ReactionLook>
        {
            Look(ReactionId.Explosion, new Color(1f, 0.7f, 0.22f), ElementGlyph.Fire, ElementGlyph.Poison, SfxType.ReactionExplosion, 0.8f),
            Look(ReactionId.Wildfire, new Color(1f, 0.52f, 0.16f), ElementGlyph.Fire, ElementGlyph.Tar, SfxType.ReactionWildfire, 0.7f),
            Look(ReactionId.Steam, new Color(0.9f, 0.93f, 0.97f), ElementGlyph.Fire, ElementGlyph.Water, SfxType.ReactionSteam, 0.55f),
            Look(ReactionId.Thaw, new Color(0.56f, 0.8f, 1f), ElementGlyph.Fire, ElementGlyph.Frost, SfxType.ReactionThaw, 0.55f),
            Look(ReactionId.Freeze, new Color(0.62f, 0.94f, 1f), ElementGlyph.Water, ElementGlyph.Frost, SfxType.ReactionFreeze, 0.6f),
            Look(ReactionId.Ice, new Color(0.78f, 0.96f, 1f), ElementGlyph.Frost, ElementGlyph.Water, SfxType.ReactionFreeze, 0.5f),
            Look(ReactionId.Stun, new Color(1f, 0.88f, 0.36f), ElementGlyph.Lightning, ElementGlyph.Water, SfxType.ReactionShock, 0.55f),
            Look(ReactionId.Electrify, new Color(0.76f, 0.64f, 1f), ElementGlyph.Lightning, ElementGlyph.Water, SfxType.ReactionShock, 0.5f),
            Look(ReactionId.ThermalShock, new Color(1f, 0.8f, 0.52f), ElementGlyph.Fire, ElementGlyph.Frost, SfxType.ReactionThermalShock, 0.65f),
            Look(ReactionId.Shatter, new Color(0.86f, 0.97f, 1f), ElementGlyph.Physical, ElementGlyph.Frost, SfxType.IceShatter, 0.55f),
            Look(ReactionId.Vortex, new Color(0.7f, 1f, 0.86f), ElementGlyph.Air, ElementGlyph.Surface, SfxType.ReactionVortex, 0.6f)
        };

        private static ReactionLook Look(ReactionId reaction, Color color, ElementGlyph first, ElementGlyph second,
            SfxType sound, float volume) => new ReactionLook
        {
            reaction = reaction, color = color, first = first, second = second, sound = sound, soundVolume = volume
        };
    }

    /// <summary>How one reaction looks and sounds (21.7e).</summary>
    [System.Serializable]
    public struct ReactionLook
    {
        public ReactionId reaction;
        public Color color;
        [Tooltip("Formula of the reaction: first + second (codex, toast)")]
        public ElementGlyph first;
        public ElementGlyph second;
        public SfxType sound;
        [Range(0f, 1.5f)] public float soundVolume;
    }
}
