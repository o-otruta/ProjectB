namespace ProjectB.Elements
{
    /// <summary>
    /// How a target takes control effects. Bosses and mini-bosses are <see cref="Boss"/>: they never freeze or stun.
    /// The hero (22.4c) is <see cref="Hero"/>: Freeze and Stun are strong slows with its own durations
    /// (<see cref="HeroStatusConfig"/>), never a stop; no Stagger, no slipping, no Shatter.
    /// </summary>
    public enum EnemyClass : byte
    {
        Normal = 0,
        Elite = 1,
        Boss = 2,
        Hero = 3
    }

    /// <summary>
    /// Sprint 21.7: element statuses of one enemy — flags, timers, damage over time, escalation sources, control
    /// immunity and the per-element internal cooldown. A plain struct kept inside <c>EnemyBase</c>; all rules are in
    /// <see cref="ElementRules"/>.
    /// </summary>
    public struct ElementState
    {
        public StatusFlags Flags;

        public float BurningTime;
        public float WetTime;
        public float ChilledTime;
        public float FrozenTime;
        public float ShockedTime;
        public float StunnedTime;
        public float PoisonedTime;
        public float TarredTime;
        public float BlindedTime;
        public float StaggerTime;
        public float StaggerSlowTime;

        /// <summary>Burning damage per second before the Wildfire multiplier.</summary>
        public float BurningBaseDps;
        /// <summary>The fire feeds on tar: burning damage uses the Wildfire multiplier and counts as Wildfire damage.</summary>
        public bool BurnFromWildfire;
        public float PoisonedDps;

        /// <summary>
        /// 22.4e: the running Burning / Poisoned was lit by enemy puddles only (<see cref="ElementRules.NoteOwner"/>);
        /// its damage is not the hero's and stays out of Damage Breakdown.
        /// </summary>
        public bool BurningFromEnemy;
        public bool PoisonedFromEnemy;

        /// <summary>Who applied the current Chilled / Shocked — a second one from another source escalates.</summary>
        public int ChillSource;
        public int ShockSource;

        public float FreezeImmunity;
        public float StunImmunity;
        public float StaggerImmunity;

        public float FireCooldown;
        public float WaterCooldown;
        public float FrostCooldown;
        public float LightningCooldown;
        public float PoisonCooldown;
        public float TarCooldown;

        public float DotTimer;
        public float BurnCarry;
        public float PoisonCarry;

        /// <summary>False when no status, timer, immunity or cooldown is running: the tick can be skipped.</summary>
        public bool Active;

        public readonly bool Has(StatusFlags status) => (Flags & status) != 0;
    }

    /// <summary>Result of one elemental hit, see <see cref="ElementRules.ApplyHit"/>.</summary>
    public struct HitOutcome
    {
        public ReactionId Reaction;
        /// <summary>A boss got Staggered instead of Freeze / Stun (the reaction is still Freeze / Stun).</summary>
        public bool Staggered;
        /// <summary>Multiplier for the hit damage: Wet bonus, Thermal Shock, Shatter.</summary>
        public float DamageMultiplier;
        /// <summary>Part of the multiplied damage that belongs to the reaction (Damage Breakdown).</summary>
        public float ReactionShare;
        /// <summary>Shatter: a surviving non-boss below this HP fraction breaks apart.</summary>
        public float ExecuteBelow;
        /// <summary>Shatter: ice shards to throw at neighbours.</summary>
        public int ShatterShards;
        /// <summary>The element passed the internal cooldown.</summary>
        public bool Applied;
        /// <summary>Burning was put out (water or frost).</summary>
        public bool Extinguished;
        /// <summary>Fire hit a Wet enemy: a small steam puff without damage, no burning.</summary>
        public bool SteamPuff;
        /// <summary>Attack preparation must be interrupted (Shock, Freeze, Stun on a non-boss).</summary>
        public bool Interrupt;
        public StatusFlags Added;
        public StatusFlags Removed;

        public static HitOutcome None => new HitOutcome { DamageMultiplier = 1f };

        public readonly bool HasReaction => Reaction != ReactionId.None;
    }

    /// <summary>Result of one status tick, see <see cref="ElementRules.Tick"/>.</summary>
    public struct StatusTick
    {
        public int BurnDamage;
        public bool BurnFromWildfire;
        /// <summary>22.4e: the burning of this tick was lit by enemy puddles only: not the hero's damage.</summary>
        public bool BurnFromEnemy;
        public int PoisonDamage;
        public bool PoisonFromEnemy;
        /// <summary>Some status started or ended: the enemy refreshes its look.</summary>
        public bool FlagsChanged;
    }
}
