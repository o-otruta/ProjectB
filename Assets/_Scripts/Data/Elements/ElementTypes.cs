using System;

namespace ProjectB.Elements
{
    /// <summary>
    /// Element of a hit, surface or cloud (Sprint 21.7). <see cref="None"/> is a physical hit.
    /// Values are stable: assets store them as numbers.
    /// </summary>
    public enum Element : byte
    {
        None = 0,
        Fire = 1,
        Water = 2,
        Frost = 3,
        Lightning = 4,
        Poison = 5,
        Tar = 6
    }

    /// <summary>Enemy statuses (Sprint 21.7). One enemy can carry several at once.</summary>
    [Flags]
    public enum StatusFlags : ushort
    {
        None = 0,
        Burning = 1 << 0,
        Wet = 1 << 1,
        Chilled = 1 << 2,
        Frozen = 1 << 3,
        Shocked = 1 << 4,
        Stunned = 1 << 5,
        Poisoned = 1 << 6,
        Tarred = 1 << 7,
        Blinded = 1 << 8,
        /// <summary>Bosses and mini-bosses instead of Freeze / Stun: more damage taken, short slow.</summary>
        Staggered = 1 << 9
    }

    /// <summary>
    /// Labelled reactions (Sprint 21.7). Values are stable; saves and achievements use the string ids from
    /// <see cref="ReactionIds"/>.
    /// </summary>
    public enum ReactionId : byte
    {
        None = 0,
        Explosion = 1,
        Wildfire = 2,
        Steam = 3,
        Thaw = 4,
        Freeze = 5,
        Ice = 6,
        Stun = 7,
        Electrify = 8,
        ThermalShock = 9,
        Shatter = 10,
        Vortex = 11
    }

    /// <summary>
    /// A puddle on the ground (Sprint 21.7c). Values are stable. Anyone standing in a surface gets its status every
    /// <see cref="ReactionConfig.surfaceTickInterval"/>, whoever owns it (22.4e, the switches in <see cref="ReactionConfig"/>).
    /// </summary>
    public enum SurfaceType : byte
    {
        None = 0,
        Fire = 1,
        Water = 2,
        Ice = 3,
        /// <summary>Water under current for a while (Electrify): Wet + Shocked, that is Stun.</summary>
        ElectrifiedWater = 4,
        Poison = 5,
        Tar = 6
    }

    /// <summary>A cloud above the floor (Sprint 21.7c). Values are stable.</summary>
    public enum CloudType : byte
    {
        None = 0,
        /// <summary>Fire meets water: Wet and Blinded, puts out burning.</summary>
        Steam = 1,
        /// <summary>Steam under current: Wet + Shocked, that is Stun.</summary>
        ElectrifiedSteam = 2
    }

    /// <summary>
    /// Who a surface or cloud belongs to. Since 22.4e a puddle hurts anyone in it, as in DOS2; the owner picks the power
    /// table (<see cref="ElementPower"/>), the death cause and whether the damage counts in the hero's Damage Breakdown.
    /// The old split stays as two switches: <see cref="ReactionConfig.ownSurfacesHurtHero"/> and
    /// <see cref="ReactionConfig.enemySurfacesHurtEnemies"/>. A reaction with anything from the hero belongs to the hero.
    /// </summary>
    public enum ElementOwner : byte
    {
        Hero = 0,
        Enemy = 1
    }

    /// <summary>Per-hit rule tweaks used by a few abilities.</summary>
    [Flags]
    public enum HitTraits : byte
    {
        None = 0,
        /// <summary>Counts as two frost hits from different sources: freezes normal enemies at once, chills elites and bosses.</summary>
        DoubleFrost = 1 << 0,
        /// <summary>Frost that never puts out fire (Ice Aura): a burning enemy is left as it is.</summary>
        NoExtinguish = 1 << 1,
        /// <summary>
        /// Fire from a Wildfire puddle (burning tar): the burning it lights is the Wildfire burning, stronger by
        /// <see cref="ReactionConfig.wildfireBurnMultiplier"/>.
        /// </summary>
        Wildfire = 1 << 2
    }

    /// <summary>
    /// Who a hit comes from. Positive values are hero sources (each ability, the weapon and the ultimate get their
    /// own id); escalation (second Chill → Freeze, second Shock → Stun) needs two different sources.
    /// </summary>
    public static class ElementSource
    {
        /// <summary>Not an elemental hit at all: no statuses, no reactions (enemy friendly fire, debug kills).</summary>
        public const int None = 0;
        /// <summary>Surface or cloud tick: applies statuses and Wet reactions, never escalates.</summary>
        public const int Surface = -1;
        /// <summary>Ice shards thrown by Shatter.</summary>
        public const int Shatter = -2;
        /// <summary>Damage dealt by a reaction itself (Explosion, Wildfire).</summary>
        public const int Reaction = -3;
        /// <summary>World objects such as explosive barrels.</summary>
        public const int World = -4;
        /// <summary>
        /// Any enemy hitting the hero with an element (22.4c): one source for all of them, so a second Chill or Shock
        /// never escalates on the hero — only a Wet hero can be frozen or stunned.
        /// </summary>
        public const int Enemy = -5;

        /// <summary>Hero auto-attack (<see cref="ProjectB.Data.DamageSourceIds.Weapon"/>).</summary>
        public static readonly int HeroWeapon = FromId(ProjectB.Data.DamageSourceIds.Weapon);
        /// <summary>Hero ultimate (<see cref="ProjectB.Data.DamageSourceIds.Ultimate"/>).</summary>
        public static readonly int HeroUltimate = FromId(ProjectB.Data.DamageSourceIds.Ultimate);

        public static bool IsElemental(int source) => source != None;

        /// <summary>A second Chill / Shock escalates only when it comes from another source and neither side is a surface.</summary>
        public static bool Escalates(int previous, int current) =>
            previous != None && current != None && previous != current && previous != Surface && current != Surface;

        /// <summary>Stable positive id for a hero object (ability, weapon, ultimate).</summary>
        public static int FromHash(int hash)
        {
            int id = hash & 0x7FFFFFFF;
            return id == 0 ? 1 : id;
        }

        /// <summary>
        /// Stable positive id from a damage source id ("Fireball", "weapon", "ultimate"): FNV-1a, the same on every
        /// platform and every run. Cache it — it walks the string.
        /// </summary>
        public static int FromId(string id)
        {
            if (string.IsNullOrEmpty(id)) return 1;
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < id.Length; i++)
                {
                    hash ^= id[i];
                    hash *= 16777619u;
                }
                return FromHash((int)hash);
            }
        }
    }

    /// <summary>String ids for reactions: saves, achievements, damage breakdown and localisation keys.</summary>
    public static class ReactionIds
    {
        public const int Count = 12;

        private static readonly string[] Ids =
        {
            "", "explosion", "wildfire", "steam", "thaw", "freeze", "ice", "stun", "electrify", "thermal_shock", "shatter", "vortex"
        };

        private static readonly string[] DamageSources =
        {
            "", "reaction_explosion", "reaction_wildfire", "reaction_steam", "reaction_thaw", "reaction_freeze", "reaction_ice",
            "reaction_stun", "reaction_electrify", "reaction_thermal_shock", "reaction_shatter", "reaction_vortex"
        };

        private static readonly string[] NameKeys =
        {
            "", "reaction.explosion.name", "reaction.wildfire.name", "reaction.steam.name", "reaction.thaw.name",
            "reaction.freeze.name", "reaction.ice.name", "reaction.stun.name", "reaction.electrify.name",
            "reaction.thermal_shock.name", "reaction.shatter.name", "reaction.vortex.name"
        };

        private static readonly string[] DescKeys =
        {
            "", "reaction.explosion.desc", "reaction.wildfire.desc", "reaction.steam.desc", "reaction.thaw.desc",
            "reaction.freeze.desc", "reaction.ice.desc", "reaction.stun.desc", "reaction.electrify.desc",
            "reaction.thermal_shock.desc", "reaction.shatter.desc", "reaction.vortex.desc"
        };

        private static readonly string[] LabelKeys =
        {
            "", "reaction.explosion.label", "reaction.wildfire.label", "reaction.steam.label", "reaction.thaw.label",
            "reaction.freeze.label", "reaction.ice.label", "reaction.stun.label", "reaction.electrify.label",
            "reaction.thermal_shock.label", "reaction.shatter.label", "reaction.vortex.label"
        };

        /// <summary>The 11 labelled reactions in codex order (21.7e).</summary>
        public static readonly ReactionId[] All =
        {
            ReactionId.Explosion, ReactionId.Wildfire, ReactionId.Steam, ReactionId.Thaw, ReactionId.Freeze,
            ReactionId.Ice, ReactionId.Stun, ReactionId.Electrify, ReactionId.ThermalShock, ReactionId.Shatter,
            ReactionId.Vortex
        };

        public static string Id(ReactionId reaction) => Ids[Index(reaction)];

        /// <summary>One line of what the reaction does (codex, toast).</summary>
        public static string DescKey(ReactionId reaction) => DescKeys[Index(reaction)];

        /// <summary>Short upper-case word shown in the world where the reaction happens.</summary>
        public static string LabelKey(ReactionId reaction) => LabelKeys[Index(reaction)];

        /// <summary>Reaction of a <c>reaction_*</c> Damage Breakdown source id; None for any other id.</summary>
        public static ReactionId FromDamageSourceId(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId)) return ReactionId.None;
            for (int i = 1; i < DamageSources.Length; i++)
            {
                if (string.Equals(DamageSources[i], sourceId, StringComparison.Ordinal)) return (ReactionId)i;
            }
            return ReactionId.None;
        }

        /// <summary>Damage Breakdown source id (<c>reaction_*</c>).</summary>
        public static string DamageSourceId(ReactionId reaction) => DamageSources[Index(reaction)];

        public static string NameKey(ReactionId reaction) => NameKeys[Index(reaction)];

        public static bool TryParse(string id, out ReactionId reaction)
        {
            for (int i = 1; i < Ids.Length; i++)
            {
                if (string.Equals(Ids[i], id, StringComparison.Ordinal))
                {
                    reaction = (ReactionId)i;
                    return true;
                }
            }
            reaction = ReactionId.None;
            return false;
        }

        private static int Index(ReactionId reaction)
        {
            int i = (int)reaction;
            return i >= 0 && i < Ids.Length ? i : 0;
        }
    }

    /// <summary>
    /// Picture of an element in the UI (21.7e): the seven elements keep their <see cref="Element"/> values, plus air
    /// (Elemental Vortex) and "any puddle" for the vortex formula. Values are stable: assets store them as numbers.
    /// </summary>
    public enum ElementGlyph : byte
    {
        Physical = 0,
        Fire = 1,
        Water = 2,
        Frost = 3,
        Lightning = 4,
        Poison = 5,
        Tar = 6,
        Air = 7,
        Surface = 8
    }

    /// <summary>Names of element glyphs: inline TMP sprites (<c>UiIconSheet</c>) and localisation keys.</summary>
    public static class ElementGlyphs
    {
        public const int Count = 9;

        private static readonly string[] SpriteNames =
        {
            "el_physical", "el_fire", "el_water", "el_frost", "el_lightning", "el_poison", "el_tar", "el_air", "el_surface"
        };

        private static readonly string[] NameKeys =
        {
            "element.physical.name", "element.fire.name", "element.water.name", "element.frost.name",
            "element.lightning.name", "element.poison.name", "element.tar.name", "element.air.name",
            "element.surface.name"
        };

        public static ElementGlyph Of(Element element) => (ElementGlyph)(byte)element;

        /// <summary>Sprite name in the inline sprite sheet: <c>&lt;sprite name="el_fire"&gt;</c>.</summary>
        public static string SpriteName(ElementGlyph glyph) => SpriteNames[Index(glyph)];

        public static string NameKey(ElementGlyph glyph) => NameKeys[Index(glyph)];

        private static int Index(ElementGlyph glyph)
        {
            int i = (int)glyph;
            return i >= 0 && i < SpriteNames.Length ? i : 0;
        }
    }

    /// <summary>Damage Breakdown source ids for damage over time.</summary>
    public static class StatusDamageIds
    {
        public const string Burning = "status_burning";
        public const string Poisoned = "status_poisoned";

        /// <summary>Localised name key of a status damage row; null for any other source id.</summary>
        public static string NameKey(string sourceId) => sourceId switch
        {
            Burning => "status.burning.name",
            Poisoned => "status.poisoned.name",
            _ => null
        };

        /// <summary>Element of a status damage row (Burning → fire, Poisoned → poison).</summary>
        public static Element ElementOf(string sourceId) => sourceId switch
        {
            Burning => Element.Fire,
            Poisoned => Element.Poison,
            _ => Element.None
        };
    }
}
