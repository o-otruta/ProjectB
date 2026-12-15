using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Player;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Elements
{
    /// <summary>
    /// Plan 22.4c: element statuses on the hero, on the same rules as enemies (<see cref="ElementRules"/> with
    /// <see cref="EnemyClass.Hero"/>). Burning, Poisoned, Wet, Chilled, Shocked and Tarred work as on an enemy; a Wet
    /// hero can be Frozen or Stunned, which is a strong slow, never a stop (<see cref="HeroStatusConfig"/>). The hero has
    /// no Blinded, no slipping and no Shatter. Water and steam put out Burning, fire on a Wet hero is a harmless puff,
    /// fire on a Tarred hero is Wildfire, fire on a Frozen hero is Thermal Shock.
    /// <list type="bullet">
    /// <item>Every <see cref="HeroStatusConfig.queryInterval"/> the hero looks up the puddle and the clouds at its feet;
    /// their effect lands every <see cref="ReactionConfig.surfaceTickInterval"/>, and at once on stepping into a new
    /// one. Which owners hurt the hero is one rule, <see cref="Hurts"/>: the enemy's always, the hero's own while
    /// <see cref="ElementalSystem.OwnSurfacesHurtHero"/> (22.4e). Own puddles hurt by the same numbers as enemy ones;
    /// the death cause of an own status carries <c>_self</c> (<see cref="BurningSelfSourceId"/> and the rest).</item>
    /// <item>Damage is health points × the enemy damage of the run time × (1 − elemental protection), the same for any
    /// puddle; it goes the quiet way (<see cref="HeroHealth.TakeStatusDamage"/>): no armour, no i-frames either way,
    /// blocked by Aegis and revive invulnerability, Second Wind still saves.</item>
    /// <item>Under Aegis or revive invulnerability no new status lands; running timers go on.</item>
    /// <item>Ticks of Burning, Poisoned and current are <see cref="HeroDamageKind.Status"/> damage and play the feedback of
    /// <see cref="HeroStatusConfig.statusFeedback"/> (22.4d, quiet by default); the Explosion is a hit and plays in full.
    /// The model, badges and sounds of the statuses — <see cref="HeroStatusPresenter"/>.</item>
    /// </list>
    /// Off in the attract fight (the hero there is in god mode and slows would spoil the menu's live background).
    /// No allocations in the frame.
    /// </summary>
    public sealed class HeroElementStatus : ITickable
    {
        /// <summary>Death cause of the current of electrified water or steam without a source of its own.</summary>
        public const string CurrentSourceId = "status_current";
        /// <summary>Death causes of statuses the hero's own puddles put on him (22.4e).</summary>
        public const string BurningSelfSourceId = "status_burning_self";
        public const string PoisonedSelfSourceId = "status_poisoned_self";
        public const string CurrentSelfSourceId = "status_current_self";
        public const string ExplosionSelfSourceId = "reaction_explosion_self";
        public const string WildfireSelfSourceId = "reaction_wildfire_self";
        private const int MaxContacts = 16;
        private static readonly string ExplosionSourceId = ReactionIds.DamageSourceId(ReactionId.Explosion);
        private static readonly string WildfireSourceId = ReactionIds.DamageSourceId(ReactionId.Wildfire);

        private readonly ElementalSystem elemental;
        private readonly HeroHealth hero;
        private readonly HeroMovement movement;
        private readonly HeroRuntimeStats stats;
        private readonly HeroStatusConfig config;
        private readonly EnvironmentContact[] contacts = new EnvironmentContact[MaxContacts];
        private ElementState state;
        private float clock;
        private float queryTimer;
        private float nextEffectTime;
        private int signature;
        private float appliedSpeed = 1f;
        // Who put the running Burning / Poisoned on the hero last: an enemy puddle (its source, if any) or his own.
        private string burningSource;
        private string poisonedSource;
        private bool burningSelf;
        private bool poisonedSelf;
        private int burningSign;
        private int poisonedSign;

        [Inject]
        public HeroElementStatus(ElementalSystem elemental, HeroHealth hero, HeroMovement movement,
            HeroRuntimeStats stats, HeroStatusConfig config, RunLaunchContext launchContext)
        {
            this.elemental = elemental;
            this.hero = hero;
            this.movement = movement;
            this.stats = stats;
            this.config = config;
            Enabled = elemental != null && hero != null && (launchContext == null || !launchContext.IsAttract);
            if (!Enabled) return;
            elemental.AttachHeroStatus(this);
            hero.StatusFeedback = Config.statusFeedback;
        }

        /// <summary>False in the attract fight and without a hero: nothing happens to the hero.</summary>
        public bool Enabled { get; }

        public HeroHealth Hero => hero;

        /// <summary>The hero's statuses now.</summary>
        public StatusFlags Flags => state.Flags;

        /// <summary>Copy of the whole status state (tests, DEV menu).</summary>
        public ElementState State => state;

        /// <summary>Speed multiplier the statuses give the hero now (1 = none).</summary>
        public float SpeedFactor => appliedSpeed;

        /// <summary>Health the hero lost to element statuses, current and Explosions this run (22.4h, telemetry).</summary>
        public int DamageTaken { get; private set; }

        /// <summary>The part of <see cref="DamageTaken"/> that came from his own puddles, clouds and fronts.</summary>
        public int OwnDamageTaken { get; private set; }

        /// <summary>Health restored by elements whose resistance exceeded 100% this run (21.20d).</summary>
        public int HealedTotal { get; private set; }

        /// <summary>Seconds of the run the statuses slowed the hero (Chilled, Tarred, Frozen, Stunned).</summary>
        public float SlowedSeconds { get; private set; }

        public HeroStatusConfig Config => config != null ? config : HeroStatusConfig.Default;

        private ElementConfig ElementCfg => elemental.ElementConfig;
        private ReactionConfig ReactionCfg => elemental.ReactionConfig;

        /// <summary>
        /// Whose puddles, clouds and explosions hurt the hero: the enemy's, and his own while
        /// <see cref="ElementalSystem.OwnSurfacesHurtHero"/> (22.4e, <c>ReactionConfig.ownSurfacesHurtHero</c>).
        /// Direct hits of own abilities never reach the hero: only what lies on the ground.
        /// </summary>
        public bool Hurts(ElementOwner owner) => owner == ElementOwner.Enemy || elemental.OwnSurfacesHurtHero;

        /// <summary>The enemy damage of the run time the hero's element damage is multiplied by.</summary>
        public float EnemyFactor => elemental.Power.Factor(ElementOwner.Enemy);

        /// <summary>Share of element damage and of Freeze / Stun time the hero still takes (elemental protection).</summary>
        public float TakenMultiplier => stats != null ? stats.ElementalDamageTakenMultiplier : 1f;

        public float ElementResistance(Element element) => stats != null ? stats.GetElementResistance(element) : 0f;
        public float ElementDamageMultiplier(Element element) => stats != null ? stats.GetElementDamageMultiplier(element) : 1f;
        public float ControlDurationMultiplier(Element element) => stats != null ? stats.GetElementControlDurationMultiplier(element) : 1f;

        /// <summary>Signed damage (&gt; 0) or heal (&lt; 0) per second of Burning (fire resistance).</summary>
        public float SignedBurningPerSecond => SignedHealthDamage(Config.burningPerSecond, EnemyFactor, ElementDamageMultiplier(Element.Fire));

        /// <summary>Signed damage (&gt; 0) or heal (&lt; 0) per second of Poisoned (poison resistance).</summary>
        public float SignedPoisonedPerSecond => SignedHealthDamage(Config.poisonedPerSecond, EnemyFactor, ElementDamageMultiplier(Element.Poison));

        /// <summary>Signed damage (&gt; 0) or heal (&lt; 0) of one tick of electric current (lightning resistance).</summary>
        public int SignedCurrentPerTick => RoundSignedDamage(SignedHealthDamage(Config.currentPerTick, EnemyFactor, ElementDamageMultiplier(Element.Lightning)));

        /// <summary>Signed damage (&gt; 0) or heal (&lt; 0) of one Explosion (fire resistance).</summary>
        public int SignedExplosionDamage => RoundSignedDamage(SignedHealthDamage(Config.explosionDamage, EnemyFactor, ElementDamageMultiplier(Element.Fire)));

        public float BurningPerSecond => Mathf.Max(0f, SignedBurningPerSecond);

        public float PoisonedPerSecond => Mathf.Max(0f, SignedPoisonedPerSecond);

        /// <summary>Damage of one tick of current; at least 1 when it has power and resistance &lt; 100%.</summary>
        public int CurrentPerTick => Mathf.Max(0, SignedCurrentPerTick);

        /// <summary>Damage of one Explosion; at least 1 when it has power and resistance &lt; 100%.</summary>
        public int ExplosionDamage => Mathf.Max(0, SignedExplosionDamage);

        void ITickable.Tick() => Tick(Time.deltaTime);

        /// <summary>Look-up of the ground, status timers and damage over time, the speed of the hero.</summary>
        public void Tick(float deltaTime)
        {
            if (!Enabled || deltaTime <= 0f) return;
            if (hero.IsDead)
            {
                if (state.Active || state.Flags != StatusFlags.None) ClearStatuses();
                return;
            }

            clock += deltaTime;
            queryTimer -= deltaTime;
            if (queryTimer <= 0f)
            {
                queryTimer = Mathf.Max(0.02f, Config.queryInterval);
                Poll();
            }

            if (state.Active && !hero.IsDead)
            {
                SyncActiveStatusDps();
                StatusTick tick = ElementRules.Tick(ref state, deltaTime, EnemyClass.Hero, ElementCfg, ReactionCfg, config);
                if (tick.BurnDamage > 0)
                    ResolveElementTick(Element.Fire, tick.BurnDamage, BurningSource(tick.BurnFromWildfire), burningSelf);
                if (tick.PoisonDamage > 0 && !hero.IsDead)
                {
                    ResolveElementTick(Element.Poison, tick.PoisonDamage,
                        poisonedSelf ? PoisonedSelfSourceId : poisonedSource ?? StatusDamageIds.Poisoned, poisonedSelf);
                }
            }
            RefreshSpeed();
            if (appliedSpeed < 0.999f) SlowedSeconds += deltaTime;
        }

        /// <summary>The ground under the hero changed (a new puddle that hurts him): look it up on the next tick.</summary>
        public void RequestPoll() => queryTimer = 0f;

        /// <summary>
        /// An elemental hit from an enemy (22.4i: projectiles of the goblin shaman): the status by the rules, the hit
        /// itself through <see cref="HeroHealth.TakeDamage"/> (armour, i-frames) with the reaction's multiplier
        /// (Wet + frost or lightning +25 %, Thermal Shock). Returns the outcome on the hero.
        /// </summary>
        public HitOutcome ApplyElementHit(Element element, int hitDamage, string sourceId, bool fromBoss = false)
        {
            HitOutcome outcome = HitOutcome.None;
            if (!Enabled || hero.IsDead) return outcome;
            if (element != Element.None && !hero.IsStatusImmune)
                outcome = Apply(element, ElementSource.Enemy, HitTraits.None, sourceId, ElementOwner.Enemy);
            if (hitDamage > 0)
            {
                int damage = Mathf.Approximately(outcome.DamageMultiplier, 1f)
                    ? hitDamage
                    : Mathf.Max(1, Mathf.RoundToInt(hitDamage * outcome.DamageMultiplier));
                hero.TakeDamage(damage, sourceId, fromBoss);
            }
            RefreshSpeed();
            return outcome;
        }

        internal void ApplyColdHazard(float scaledDamage, bool freeze, string sourceId)
        {
            if (!Enabled || hero.IsDead || hero.IsStatusImmune) return;
            HitOutcome outcome = HitOutcome.None;
            if (freeze)
            {
                float duration = Config.frozenDuration * ControlDurationMultiplier(Element.Frost);
                ElementRules.FreezeHeroFromGeyser(ref state, duration);
            }
            else
            {
                outcome = Apply(Element.Frost, ElementSource.Enemy, HitTraits.None, sourceId, ElementOwner.Enemy);
            }

            int signed = RoundSignedDamage(scaledDamage * ElementDamageMultiplier(Element.Frost) * outcome.DamageMultiplier);
            if (signed > 0) Deal(signed, sourceId, own: false, HeroDamageKind.Hit);
            else if (signed < 0) HealFromElement(Element.Frost, -signed);
            RefreshSpeed();
        }

        /// <summary>
        /// An Explosion front reached the hero: <see cref="SignedExplosionDamage"/> once (× Thermal Shock on a Frozen hero),
        /// then the fire of the blast (Burning, or a puff on a Wet hero). When fire resistance exceeds 100%, the blast
        /// heals instead of hurting. Returns the damage dealt (0 when immune or healed).
        /// </summary>
        public int ApplyExplosion(ElementOwner owner = ElementOwner.Enemy)
        {
            if (!Enabled || hero.IsDead || hero.IsStatusImmune) return 0;
            HitOutcome outcome = Apply(Element.Fire, ElementSource.Enemy, HitTraits.None, null, owner);
            int signed = SignedExplosionDamage;
            if (signed == 0)
            {
                RefreshSpeed();
                return 0;
            }

            int magnitude = Mathf.Abs(signed);
            if (!Mathf.Approximately(outcome.DamageMultiplier, 1f))
                magnitude = Mathf.Max(1, Mathf.RoundToInt(magnitude * outcome.DamageMultiplier));

            int dealt = 0;
            if (signed > 0)
            {
                bool own = owner == ElementOwner.Hero;
                dealt = Deal(magnitude, own ? ExplosionSelfSourceId : ExplosionSourceId, own, HeroDamageKind.Hit);
            }
            else
            {
                HealFromElement(Element.Fire, magnitude);
            }
            RefreshSpeed();
            return dealt;
        }

        /// <summary>All statuses end at once (death, revive).</summary>
        public void ClearStatuses()
        {
            state = default;
            signature = 0;
            burningSource = null;
            poisonedSource = null;
            burningSelf = false;
            poisonedSelf = false;
            burningSign = 0;
            poisonedSign = 0;
            RefreshSpeed();
        }

        private void Poll()
        {
            if (!elemental.HasEnvironment)
            {
                signature = 0;
                return;
            }

            Vector3 position = hero.transform.position;
            int count = elemental.Surfaces.Query(position, contacts, 0);
            count += elemental.Clouds.Query(position, contacts, count);

            int hurting = 0;
            int next = 0;
            for (int i = 0; i < count; i++)
            {
                if (!Hurts(contacts[i].Owner)) continue;
                hurting++;
                next ^= contacts[i].Key * -1640531535;
            }

            bool changed = next != signature;
            signature = next;
            if (hurting == 0) return;
            if (!changed && clock < nextEffectTime) return;
            nextEffectTime = clock + ReactionCfg.surfaceTickInterval;
            if (hero.IsStatusImmune) return;

            for (int i = 0; i < count; i++)
            {
                if (!Hurts(contacts[i].Owner)) continue;
                ApplyContact(in contacts[i]);
                if (hero.IsDead) return;
            }
        }

        private void ApplyContact(in EnvironmentContact contact)
        {
            ElementOwner owner = contact.Owner;
            // An own puddle's source is the id of the ability that made it: not a death cause (the _self ids are).
            string source = owner == ElementOwner.Hero || string.IsNullOrEmpty(contact.SourceId) ? null : contact.SourceId;
            switch (contact.Surface)
            {
                case SurfaceType.Fire:
                    Apply(Element.Fire, ElementSource.Surface, contact.Wildfire ? HitTraits.Wildfire : HitTraits.None,
                        source, owner);
                    return;
                case SurfaceType.Water:
                    Apply(Element.Water, ElementSource.Surface, HitTraits.None, null, owner);
                    return;
                case SurfaceType.Ice:
                    Apply(Element.Frost, ElementSource.Surface, HitTraits.None, null, owner);
                    return;
                case SurfaceType.ElectrifiedWater:
                    ApplyCurrent(source, owner);
                    return;
                case SurfaceType.Poison:
                    Apply(Element.Poison, ElementSource.Surface, HitTraits.None, source, owner);
                    return;
                case SurfaceType.Tar:
                    Apply(Element.Tar, ElementSource.Surface, HitTraits.None, null, owner);
                    return;
            }

            switch (contact.Cloud)
            {
                case CloudType.Steam:
                    // Steam only wets the hero and puts out burning: the hero is never Blinded.
                    Apply(Element.Water, ElementSource.Surface, HitTraits.None, null, owner);
                    break;
                case CloudType.ElectrifiedSteam:
                    ApplyCurrent(source, owner);
                    break;
            }
        }

        /// <summary>Water and steam under current: Wet, then lightning on the Wet hero (Stun), and the jolt (or heal above 100%).</summary>
        private void ApplyCurrent(string sourceId, ElementOwner owner)
        {
            Apply(Element.Water, ElementSource.Surface, HitTraits.None, null, owner);
            Apply(Element.Lightning, ElementSource.Surface, HitTraits.None, null, owner);
            int signed = SignedCurrentPerTick;
            if (signed == 0 || hero.IsDead) return;
            if (signed > 0)
            {
                bool own = owner == ElementOwner.Hero;
                Deal(signed, own ? CurrentSelfSourceId : sourceId ?? CurrentSourceId, own);
            }
            else
            {
                HealFromElement(Element.Lightning, -signed);
            }
        }

        /// <summary>Element damage the quiet way; counts the health the hero actually lost. Returns it.</summary>
        private int Deal(int damage, string sourceId, bool own, HeroDamageKind kind = HeroDamageKind.Status)
        {
            int before = hero.CurrentHp;
            hero.TakeStatusDamage(damage, sourceId, kind);
            int dealt = Mathf.Max(0, before - hero.CurrentHp);
            DamageTaken += dealt;
            if (own) OwnDamageTaken += dealt;
            return dealt;
        }

        private int HealFromElement(Element element, int amount)
        {
            if (hero.IsStatusImmune || amount <= 0) return 0;
            int healed = hero.HealFromElement(amount, element);
            HealedTotal += healed;
            return healed;
        }

        private void ResolveElementTick(Element element, int magnitude, string sourceId, bool own)
        {
            float mult = ElementDamageMultiplier(element);
            if (mult > 0f)
            {
                Deal(magnitude, sourceId, own);
            }
            else if (mult < 0f)
            {
                HealFromElement(element, magnitude);
            }
        }

        private void SyncActiveStatusDps()
        {
            if (state.Has(StatusFlags.Burning))
            {
                float signed = SignedBurningPerSecond;
                int sign = signed > 0f ? 1 : signed < 0f ? -1 : 0;
                if (sign != burningSign)
                {
                    state.BurnCarry = 0f;
                    burningSign = sign;
                }
                state.BurningBaseDps = Mathf.Abs(signed);
            }
            else
            {
                burningSign = 0;
            }

            if (state.Has(StatusFlags.Poisoned))
            {
                float signed = SignedPoisonedPerSecond;
                int sign = signed > 0f ? 1 : signed < 0f ? -1 : 0;
                if (sign != poisonedSign)
                {
                    state.PoisonCarry = 0f;
                    poisonedSign = sign;
                }
                state.PoisonedDps = Mathf.Abs(signed);
            }
            else
            {
                poisonedSign = 0;
            }
        }

        private HitOutcome Apply(Element element, int source, HitTraits traits, string sourceId, ElementOwner owner)
        {
            float signedDps = element switch
            {
                Element.Fire => SignedBurningPerSecond,
                Element.Poison => SignedPoisonedPerSecond,
                _ => 0f
            };
            HitOutcome outcome = ElementRules.ApplyHit(ref state, element, source, Mathf.Abs(signedDps), EnemyClass.Hero, traits,
                ElementCfg, ReactionCfg, config);
            if (!outcome.Applied) return outcome;

            // The last owner to put a status on the hero names its death cause.
            bool self = owner == ElementOwner.Hero;
            if (element == Element.Fire && state.Has(StatusFlags.Burning))
            {
                burningSource = self ? null : sourceId;
                burningSelf = self;
                int sign = signedDps > 0f ? 1 : signedDps < 0f ? -1 : 0;
                if (sign != burningSign)
                {
                    state.BurnCarry = 0f;
                    burningSign = sign;
                }
                state.BurningBaseDps = Mathf.Abs(signedDps);
            }
            if (element == Element.Poison)
            {
                poisonedSource = self ? null : sourceId;
                poisonedSelf = self;
                int sign = signedDps > 0f ? 1 : signedDps < 0f ? -1 : 0;
                if (sign != poisonedSign)
                {
                    state.PoisonCarry = 0f;
                    poisonedSign = sign;
                }
                state.PoisonedDps = Mathf.Abs(signedDps);
            }

            // Elemental protection shortens the strong slows of Freeze and Stun as it cuts the damage.
            if ((outcome.Added & StatusFlags.Frozen) != 0)
            {
                float frostMult = ControlDurationMultiplier(Element.Frost);
                if (frostMult < 1f) state.FrozenTime *= frostMult;
            }
            if ((outcome.Added & StatusFlags.Stunned) != 0)
            {
                float lightningMult = ControlDurationMultiplier(Element.Lightning);
                if (lightningMult < 1f) state.StunnedTime *= lightningMult;
            }
            return outcome;
        }

        /// <summary>Death cause of a Burning tick: own fire or Wildfire, the enemy puddle's source, or the plain ids.</summary>
        private string BurningSource(bool wildfire)
        {
            if (burningSelf) return wildfire ? WildfireSelfSourceId : BurningSelfSourceId;
            return burningSource ?? (wildfire ? WildfireSourceId : StatusDamageIds.Burning);
        }

        private void RefreshSpeed()
        {
            float factor = state.Active ? ElementRules.SpeedFactor(in state, EnemyClass.Hero, ElementCfg, config) : 1f;
            if (Mathf.Approximately(factor, appliedSpeed)) return;
            appliedSpeed = factor;
            if (movement != null) movement.SetStatusSpeedFactor(factor);
        }

        private float Amount(float healthAtStart) => HealthDamage(healthAtStart, EnemyFactor, TakenMultiplier);

        private static int Round(float raw) => RoundDamage(raw);

        /// <summary>
        /// Element damage on the hero in health points: the number at 0:00 × the enemy damage of the run time × the share
        /// the hero takes (elemental protection). The reaction codex shows the same numbers (22.4b).
        /// </summary>
        public static float HealthDamage(float healthAtStart, float enemyFactor, float takenMultiplier) =>
            Mathf.Max(0f, healthAtStart) * Mathf.Max(0f, enemyFactor) * Mathf.Max(0f, takenMultiplier);

        /// <summary>Signed element damage (&gt; 0) or healing (&lt; 0) when resistance exceeds 100% (21.20d).</summary>
        public static float SignedHealthDamage(float healthAtStart, float enemyFactor, float multiplier) =>
            Mathf.Max(0f, healthAtStart) * Mathf.Max(0f, enemyFactor) * multiplier;

        /// <summary>Whole damage of one tick or one blast: at least 1 when it has power.</summary>
        public static int RoundDamage(float raw) => raw > 0f ? Mathf.Max(1, Mathf.RoundToInt(raw)) : 0;

        /// <summary>Whole damage (&gt; 0) or healing (&lt; 0) of one tick or one blast: at least 1 in magnitude when non-zero.</summary>
        public static int RoundSignedDamage(float raw) =>
            raw > 0f ? Mathf.Max(1, Mathf.RoundToInt(raw)) :
            raw < 0f ? -Mathf.Max(1, Mathf.RoundToInt(-raw)) : 0;
    }
}
