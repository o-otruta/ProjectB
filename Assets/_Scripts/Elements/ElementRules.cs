using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7: pure element rules in the spirit of Divinity: Original Sin 2, moved to real time.
    /// "Statuses + element + source → new statuses + reaction". No Unity objects, no allocations: EditMode tests
    /// drive these functions directly (<c>ElementRulesTests</c>).
    /// <list type="bullet">
    /// <item>One element applies its status at most every <see cref="ElementConfig.applyInterval"/>; damage always lands.</item>
    /// <item>A second Chill / Shock escalates to Freeze / Stun only from another source; surfaces never escalate.</item>
    /// <item>Reactions spend statuses: Freeze and Stun remove Wet, Shatter and Thermal Shock remove Frozen,
    /// Wildfire removes Tarred.</item>
    /// <item>After Freeze or Stun the same control is ignored for a while; bosses get Staggered instead.</item>
    /// </list>
    /// </summary>
    public static class ElementRules
    {
        private const StatusFlags ControlFlags = StatusFlags.Frozen | StatusFlags.Stunned;

        // Tint priority (brief "Вид статусов на врагах"): one colour per enemy.
        private static readonly StatusFlags[] TintPriority =
        {
            StatusFlags.Frozen, StatusFlags.Stunned, StatusFlags.Burning, StatusFlags.Shocked,
            StatusFlags.Poisoned, StatusFlags.Chilled, StatusFlags.Tarred, StatusFlags.Wet
        };

        /// <summary>
        /// Applies one hit. <paramref name="statusDps"/> is the damage per second of the Burning or Poisoned this
        /// hit lights, taken from the element power table (<see cref="ElementPower.StatusDps"/>), not from the hit
        /// (22.4a). <paramref name="source"/> is an <see cref="ElementSource"/> id; <see cref="ElementSource.None"/>
        /// means "not an elemental hit" and changes nothing. <paramref name="hero"/> gives the control durations of
        /// <see cref="EnemyClass.Hero"/> (22.4c; <see cref="HeroStatusConfig.Default"/> when null) and is not read for
        /// any other class.
        /// </summary>
        public static HitOutcome ApplyHit(ref ElementState s, Element element, int source, float statusDps,
            EnemyClass cls, HitTraits traits, ElementConfig cfg, ReactionConfig rc, HeroStatusConfig hero = null)
        {
            HitOutcome o = HitOutcome.None;
            if (source == ElementSource.None || cfg == null || rc == null) return o;

            StatusFlags before = s.Flags;
            // Surface and cloud ticks are not "hits" for Shatter, Thermal Shock and escalation.
            bool direct = source != ElementSource.Surface;

            if (element == Element.None)
            {
                // Physical hits never shatter the hero: enemy bites do not go through the element rules.
                if (direct && cls != EnemyClass.Boss && cls != EnemyClass.Hero && s.Has(StatusFlags.Frozen))
                {
                    RemoveFrozen(ref s, cls, cfg);
                    o.Reaction = ReactionId.Shatter;
                    o.Applied = true;
                    o.DamageMultiplier = Mathf.Max(1f, rc.shatterMultiplier);
                    o.ReactionShare = 1f - 1f / o.DamageMultiplier;
                    o.ExecuteBelow = rc.shatterExecuteBelow;
                    o.ShatterShards = rc.shatterShards;
                }
                return Finish(ref s, ref o, before);
            }

            // The Wet bonus is a property of the status, not of the internal cooldown: it always applies.
            if ((element == Element.Lightning || element == Element.Frost) && s.Has(StatusFlags.Wet))
            {
                o.DamageMultiplier = 1f + Mathf.Max(0f, cfg.wetDamageBonus);
            }

            if (GetCooldown(in s, element) > 0f) return Finish(ref s, ref o, before);
            SetCooldown(ref s, element, cfg.applyInterval);
            s.Active = true;
            o.Applied = true;

            switch (element)
            {
                case Element.Fire: ApplyFire(ref s, ref o, direct, statusDps, cls, traits, cfg, rc, hero); break;
                case Element.Water: ApplyWater(ref s, ref o, cfg); break;
                case Element.Frost: ApplyFrost(ref s, ref o, source, cls, traits, cfg, hero); break;
                case Element.Lightning: ApplyLightning(ref s, ref o, source, cls, cfg, hero); break;
                case Element.Poison: Poison(ref s, statusDps, cfg); break;
                case Element.Tar: ApplyTar(ref s, ref o, cfg); break;
            }
            return Finish(ref s, ref o, before);
        }

        /// <summary>
        /// Advances timers, damage over time, immunities and cooldowns. Damage is returned, not dealt: the enemy
        /// deals it through its quiet damage path (no reactions, no knockback). <paramref name="hero"/> gives the control
        /// immunity of <see cref="EnemyClass.Hero"/> (22.4c).
        /// </summary>
        public static StatusTick Tick(ref ElementState s, float dt, EnemyClass cls, ElementConfig cfg, ReactionConfig rc,
            HeroStatusConfig hero = null)
        {
            StatusTick t = default;
            if (!s.Active || dt <= 0f || cfg == null) return t;

            StatusFlags before = s.Flags;

            // Damage over time first, so a status that ends this frame still deals its last tick.
            bool burning = s.Has(StatusFlags.Burning);
            bool poisoned = s.Has(StatusFlags.Poisoned);
            if (burning || poisoned)
            {
                float interval = Mathf.Max(0.05f, cfg.dotTickInterval);
                s.DotTimer += dt;
                if (s.DotTimer >= interval)
                {
                    s.DotTimer -= interval;
                    // A long frame hitch drops the extra ticks instead of dealing them all at once.
                    if (s.DotTimer >= interval) s.DotTimer = 0f;
                    if (burning)
                    {
                        float mult = s.BurnFromWildfire && rc != null ? Mathf.Max(1f, rc.wildfireBurnMultiplier) : 1f;
                        float raw = s.BurningBaseDps * mult * interval + s.BurnCarry;
                        t.BurnDamage = (int)raw;
                        s.BurnCarry = raw - t.BurnDamage;
                        t.BurnFromWildfire = s.BurnFromWildfire;
                        t.BurnFromEnemy = s.BurningFromEnemy;
                    }
                    if (poisoned)
                    {
                        float raw = s.PoisonedDps * interval + s.PoisonCarry;
                        t.PoisonDamage = (int)raw;
                        s.PoisonCarry = raw - t.PoisonDamage;
                        t.PoisonFromEnemy = s.PoisonedFromEnemy;
                    }
                }
            }
            else
            {
                s.DotTimer = 0f;
            }

            if (s.Has(StatusFlags.Burning) && Expire(ref s.BurningTime, dt)) ClearBurning(ref s);
            if (s.Has(StatusFlags.Wet) && Expire(ref s.WetTime, dt)) s.Flags &= ~StatusFlags.Wet;
            if (s.Has(StatusFlags.Chilled) && Expire(ref s.ChilledTime, dt)) s.Flags &= ~StatusFlags.Chilled;
            if (s.Has(StatusFlags.Frozen) && Expire(ref s.FrozenTime, dt)) RemoveFrozen(ref s, cls, cfg, hero);
            if (s.Has(StatusFlags.Shocked) && Expire(ref s.ShockedTime, dt)) s.Flags &= ~StatusFlags.Shocked;
            if (s.Has(StatusFlags.Stunned) && Expire(ref s.StunnedTime, dt)) RemoveStunned(ref s, cls, cfg, hero);
            if (s.Has(StatusFlags.Poisoned) && Expire(ref s.PoisonedTime, dt))
            {
                s.Flags &= ~StatusFlags.Poisoned;
                s.PoisonedDps = 0f;
                s.PoisonCarry = 0f;
                s.PoisonedFromEnemy = false;
            }
            if (s.Has(StatusFlags.Tarred) && Expire(ref s.TarredTime, dt)) s.Flags &= ~StatusFlags.Tarred;
            if (s.Has(StatusFlags.Blinded) && Expire(ref s.BlindedTime, dt)) s.Flags &= ~StatusFlags.Blinded;
            if (s.Has(StatusFlags.Staggered) && Expire(ref s.StaggerTime, dt))
            {
                s.Flags &= ~StatusFlags.Staggered;
                s.StaggerImmunity = cfg.staggerImmunity;
            }

            Decay(ref s.StaggerSlowTime, dt);
            Decay(ref s.FreezeImmunity, dt);
            Decay(ref s.StunImmunity, dt);
            Decay(ref s.StaggerImmunity, dt);
            Decay(ref s.FireCooldown, dt);
            Decay(ref s.WaterCooldown, dt);
            Decay(ref s.FrostCooldown, dt);
            Decay(ref s.LightningCooldown, dt);
            Decay(ref s.PoisonCooldown, dt);
            Decay(ref s.TarCooldown, dt);

            t.FlagsChanged = s.Flags != before;
            s.Active = s.Flags != StatusFlags.None || s.StaggerSlowTime > 0f || s.FreezeImmunity > 0f ||
                       s.StunImmunity > 0f || s.StaggerImmunity > 0f || s.FireCooldown > 0f ||
                       s.WaterCooldown > 0f || s.FrostCooldown > 0f || s.LightningCooldown > 0f ||
                       s.PoisonCooldown > 0f || s.TarCooldown > 0f;
            return t;
        }

        /// <summary>
        /// Movement multiplier from statuses: the strongest slow wins (no stacking to zero). 0 when locked. The hero is
        /// never locked: Frozen and Stunned are its strongest slows (<see cref="HeroStatusConfig.frozenSpeed"/>,
        /// <see cref="HeroStatusConfig.stunnedSpeed"/>).
        /// </summary>
        public static float SpeedFactor(in ElementState s, EnemyClass cls, ElementConfig cfg, HeroStatusConfig hero = null)
        {
            if (cfg == null) return 1f;
            if (IsActionLocked(in s, cls)) return 0f;

            float slow = 0f;
            if (s.Has(StatusFlags.Chilled)) slow = Mathf.Max(slow, cfg.chilledSlow);
            if (s.Has(StatusFlags.Tarred)) slow = Mathf.Max(slow, cfg.tarredSlow);
            if (s.Has(StatusFlags.Blinded)) slow = Mathf.Max(slow, cfg.blindedSlow);
            if (cls == EnemyClass.Boss) slow *= cfg.bossSlowScale;
            if (cls == EnemyClass.Hero)
            {
                HeroStatusConfig h = HeroCfg(hero);
                if (s.Has(StatusFlags.Frozen)) slow = Mathf.Max(slow, 1f - h.frozenSpeed);
                if (s.Has(StatusFlags.Stunned)) slow = Mathf.Max(slow, 1f - h.stunnedSpeed);
            }
            // Stagger is the boss reaction itself, so its slow is not scaled down.
            if (s.StaggerSlowTime > 0f) slow = Mathf.Max(slow, cfg.staggerSlow);
            return 1f - Mathf.Clamp01(slow);
        }

        /// <summary>
        /// 22.4e: whose the Burning / Poisoned is after <paramref name="o"/> (the outcome of an <see cref="ApplyHit"/>
        /// of <paramref name="element"/>). A status lit by an enemy puddle is the enemies' until a hero source feeds it;
        /// one the hero lit or fed stays the hero's (the higher damage of the two is kept either way). Damage of an
        /// enemies' status is not the hero's: it stays out of Damage Breakdown.
        /// </summary>
        public static void NoteOwner(ref ElementState s, in HitOutcome o, Element element, ElementOwner owner)
        {
            if (!o.Applied) return;
            bool enemy = owner == ElementOwner.Enemy;
            if (element == Element.Fire && s.Has(StatusFlags.Burning))
                s.BurningFromEnemy = enemy && ((o.Added & StatusFlags.Burning) != 0 || s.BurningFromEnemy);
            else if (element == Element.Poison && s.Has(StatusFlags.Poisoned))
                s.PoisonedFromEnemy = enemy && ((o.Added & StatusFlags.Poisoned) != 0 || s.PoisonedFromEnemy);
        }

        /// <summary>Damage taken multiplier from statuses (Staggered).</summary>
        public static float DamageTakenMultiplier(in ElementState s, ElementConfig cfg) =>
            cfg != null && s.Has(StatusFlags.Staggered) ? 1f + Mathf.Max(0f, cfg.staggerDamageBonus) : 1f;

        /// <summary>Frozen and Stunned enemies do not move and do not attack. Bosses and the hero are never locked.</summary>
        public static bool IsActionLocked(in ElementState s, EnemyClass cls) =>
            cls != EnemyClass.Boss && cls != EnemyClass.Hero && (s.Flags & ControlFlags) != 0;

        /// <summary>The one status that colours the enemy, by priority; <see cref="StatusFlags.None"/> if none.</summary>
        public static StatusFlags DominantTint(StatusFlags flags)
        {
            if (flags == StatusFlags.None) return StatusFlags.None;
            for (int i = 0; i < TintPriority.Length; i++)
            {
                if ((flags & TintPriority[i]) != 0) return TintPriority[i];
            }
            return StatusFlags.None;
        }

        /// <summary>Blinded by steam: lasts while refreshed, then <paramref name="duration"/>.</summary>
        public static void ApplyBlind(ref ElementState s, float duration)
        {
            if (duration <= 0f) return;
            s.Flags |= StatusFlags.Blinded;
            s.BlindedTime = Mathf.Max(s.BlindedTime, duration);
            s.Active = true;
        }

        /// <summary>
        /// Slipping on ice (21.7c): a short Stun that respects and starts the stun immunity. Bosses never slip, a
        /// frozen or stunned enemy does not slip again. The hero never slips.
        /// </summary>
        public static bool TrySlip(ref ElementState s, EnemyClass cls, float duration, ElementConfig cfg)
        {
            if (cls == EnemyClass.Boss || cls == EnemyClass.Hero || duration <= 0f || cfg == null) return false;
            if (s.StunImmunity > 0f || (s.Flags & ControlFlags) != 0) return false;
            s.Flags |= StatusFlags.Stunned;
            s.StunnedTime = cls == EnemyClass.Elite ? Mathf.Min(duration, cfg.eliteStunnedDuration) : duration;
            s.Active = true;
            return true;
        }

        /// <summary>Enemy freeze that bypasses escalation and immunity (legacy <c>EnemyBase.ApplyFreeze</c>).</summary>
        public static bool ForceFreeze(ref ElementState s, EnemyClass cls, float duration)
        {
            if (cls == EnemyClass.Boss || cls == EnemyClass.Hero || duration <= 0f) return false;
            SetForcedFreeze(ref s, duration);
            return true;
        }

        internal static void FreezeHeroFromGeyser(ref ElementState s, float duration)
        {
            if (duration > 0f && s.FreezeImmunity <= 0f) SetForcedFreeze(ref s, duration);
        }

        private static void SetForcedFreeze(ref ElementState s, float duration)
        {
            s.Flags &= ~StatusFlags.Chilled;
            s.ChilledTime = 0f;
            s.Flags |= StatusFlags.Frozen;
            s.FrozenTime = Mathf.Max(s.FrozenTime, duration);
            s.Active = true;
        }

        /// <summary>Ends Frozen and starts the freeze immunity.</summary>
        public static void RemoveFrozen(ref ElementState s, EnemyClass cls, ElementConfig cfg, HeroStatusConfig hero = null)
        {
            if (!s.Has(StatusFlags.Frozen)) return;
            s.Flags &= ~StatusFlags.Frozen;
            s.FrozenTime = 0f;
            s.FreezeImmunity = ControlImmunity(cls, cfg, hero);
            s.Active = true;
        }

        /// <summary>
        /// The reaction two elements can produce on an enemy or a surface (unordered), for card hints and the
        /// auto-pick bonus. Same-element pairs mean two different abilities of that element (escalation).
        /// </summary>
        public static ReactionId ReactionBetween(Element a, Element b)
        {
            if (a > b) (a, b) = (b, a);
            switch (a)
            {
                case Element.None:
                    return b == Element.Frost ? ReactionId.Shatter : ReactionId.None;
                case Element.Fire:
                    return b switch
                    {
                        Element.Water => ReactionId.Steam,
                        Element.Frost => ReactionId.ThermalShock,
                        Element.Poison => ReactionId.Explosion,
                        Element.Tar => ReactionId.Wildfire,
                        _ => ReactionId.None
                    };
                case Element.Water:
                    return b switch
                    {
                        Element.Frost => ReactionId.Freeze,
                        Element.Lightning => ReactionId.Stun,
                        _ => ReactionId.None
                    };
                case Element.Frost:
                    return b == Element.Frost ? ReactionId.Freeze : ReactionId.None;
                case Element.Lightning:
                    return b == Element.Lightning ? ReactionId.Stun : ReactionId.None;
                default:
                    return ReactionId.None;
            }
        }

        public static bool Reacts(Element a, Element b) => ReactionBetween(a, b) != ReactionId.None;

        private static void ApplyFire(ref ElementState s, ref HitOutcome o, bool direct, float statusDps,
            EnemyClass cls, HitTraits traits, ElementConfig cfg, ReactionConfig rc, HeroStatusConfig hero)
        {
            if (s.Has(StatusFlags.Frozen))
            {
                // Fire on ice: Thermal Shock. Surface fire does not crack the ice — the freeze runs out first.
                if (!direct || cls == EnemyClass.Boss) return;
                RemoveFrozen(ref s, cls, cfg, hero);
                AddWet(ref s, cfg);
                float bonus = Mathf.Max(0f, rc.thermalShockBonus);
                o.Reaction = ReactionId.ThermalShock;
                o.DamageMultiplier *= 1f + bonus;
                o.ReactionShare = bonus / (1f + bonus);
                return;
            }

            if (s.Has(StatusFlags.Wet))
            {
                // A wet enemy does not catch fire: the water boils off in a harmless puff of steam.
                s.Flags &= ~StatusFlags.Wet;
                s.WetTime = 0f;
                o.SteamPuff = true;
                return;
            }

            if (s.Has(StatusFlags.Tarred))
            {
                s.Flags &= ~StatusFlags.Tarred;
                s.TarredTime = 0f;
                Ignite(ref s, statusDps, cfg);
                s.BurnFromWildfire = true;
                o.Reaction = ReactionId.Wildfire;
                return;
            }

            // Fire thaws a chilled enemy and sets it alight (DOS2).
            s.Flags &= ~StatusFlags.Chilled;
            s.ChilledTime = 0f;
            Ignite(ref s, statusDps, cfg);
            // Fire of a Wildfire puddle lights the Wildfire burning itself; the reaction was the puddle's.
            if ((traits & HitTraits.Wildfire) != 0) s.BurnFromWildfire = true;
        }

        private static void ApplyWater(ref ElementState s, ref HitOutcome o, ElementConfig cfg)
        {
            if (s.Has(StatusFlags.Burning))
            {
                ClearBurning(ref s);
                o.Extinguished = true;
            }
            AddWet(ref s, cfg);
        }

        private static void ApplyFrost(ref ElementState s, ref HitOutcome o, int source, EnemyClass cls,
            HitTraits traits, ElementConfig cfg, HeroStatusConfig hero)
        {
            if (s.Has(StatusFlags.Burning))
            {
                // Frost puts the fire out instead of chilling. Ice Aura (NoExtinguish) leaves burning enemies alone.
                if ((traits & HitTraits.NoExtinguish) == 0)
                {
                    ClearBurning(ref s);
                    o.Extinguished = true;
                }
                return;
            }

            if (s.Has(StatusFlags.Frozen)) return;

            if (s.Has(StatusFlags.Wet))
            {
                if (TryFreeze(ref s, ref o, cls, cfg, hero))
                {
                    s.Flags &= ~StatusFlags.Wet;
                    s.WetTime = 0f;
                    o.Reaction = ReactionId.Freeze;
                    return;
                }
                Chill(ref s, source, cfg);
                return;
            }

            bool escalate = s.Has(StatusFlags.Chilled) && ElementSource.Escalates(s.ChillSource, source);
            if ((traits & HitTraits.DoubleFrost) != 0 && cls == EnemyClass.Normal) escalate = true;
            if (escalate && TryFreeze(ref s, ref o, cls, cfg, hero))
            {
                o.Reaction = ReactionId.Freeze;
                return;
            }
            Chill(ref s, source, cfg);
        }

        private static void ApplyLightning(ref ElementState s, ref HitOutcome o, int source, EnemyClass cls,
            ElementConfig cfg, HeroStatusConfig hero)
        {
            bool wet = s.Has(StatusFlags.Wet);
            bool escalate = wet || (s.Has(StatusFlags.Shocked) && ElementSource.Escalates(s.ShockSource, source));
            if (escalate && TryStun(ref s, ref o, cls, cfg, hero))
            {
                s.Flags &= ~(StatusFlags.Wet | StatusFlags.Shocked);
                s.WetTime = 0f;
                s.ShockedTime = 0f;
                o.Reaction = ReactionId.Stun;
                return;
            }
            Shock(ref s, ref o, source, cls, cfg);
        }

        private static void ApplyTar(ref ElementState s, ref HitOutcome o, ElementConfig cfg)
        {
            if (s.Has(StatusFlags.Burning))
            {
                // Tar on a burning enemy feeds the fire (Wildfire) instead of sticking.
                s.BurningTime = cfg.burningDuration;
                if (!s.BurnFromWildfire)
                {
                    s.BurnFromWildfire = true;
                    o.Reaction = ReactionId.Wildfire;
                }
                return;
            }
            s.Flags |= StatusFlags.Tarred;
            s.TarredTime = cfg.tarredDuration;
        }

        private static bool TryFreeze(ref ElementState s, ref HitOutcome o, EnemyClass cls, ElementConfig cfg,
            HeroStatusConfig hero)
        {
            if (cls == EnemyClass.Boss) return TryStagger(ref s, ref o, cfg);
            if (s.FreezeImmunity > 0f) return false;
            s.Flags &= ~StatusFlags.Chilled;
            s.ChilledTime = 0f;
            s.Flags |= StatusFlags.Frozen;
            s.FrozenTime = cls switch
            {
                EnemyClass.Elite => cfg.eliteFrozenDuration,
                EnemyClass.Hero => HeroCfg(hero).frozenDuration,
                _ => cfg.frozenDuration
            };
            o.Interrupt = true;
            return true;
        }

        private static bool TryStun(ref ElementState s, ref HitOutcome o, EnemyClass cls, ElementConfig cfg,
            HeroStatusConfig hero)
        {
            if (cls == EnemyClass.Boss) return TryStagger(ref s, ref o, cfg);
            if (s.StunImmunity > 0f) return false;
            s.Flags |= StatusFlags.Stunned;
            s.StunnedTime = cls switch
            {
                EnemyClass.Elite => cfg.eliteStunnedDuration,
                EnemyClass.Hero => HeroCfg(hero).stunnedDuration,
                _ => cfg.stunnedDuration
            };
            o.Interrupt = true;
            return true;
        }

        private static bool TryStagger(ref ElementState s, ref HitOutcome o, ElementConfig cfg)
        {
            if (s.Has(StatusFlags.Staggered) || s.StaggerImmunity > 0f) return false;
            s.Flags |= StatusFlags.Staggered;
            s.StaggerTime = cfg.staggerDuration;
            s.StaggerSlowTime = cfg.staggerSlowDuration;
            o.Staggered = true;
            return true;
        }

        private static void RemoveStunned(ref ElementState s, EnemyClass cls, ElementConfig cfg, HeroStatusConfig hero)
        {
            s.Flags &= ~StatusFlags.Stunned;
            s.StunnedTime = 0f;
            s.StunImmunity = ControlImmunity(cls, cfg, hero);
        }

        private static void Chill(ref ElementState s, int source, ElementConfig cfg)
        {
            // A surface keeps an ability's chill as the escalation source, so ice underfoot never blocks a freeze.
            if (source != ElementSource.Surface || !s.Has(StatusFlags.Chilled)) s.ChillSource = source;
            s.Flags |= StatusFlags.Chilled;
            s.ChilledTime = cfg.chilledDuration;
        }

        private static void Shock(ref ElementState s, ref HitOutcome o, int source, EnemyClass cls, ElementConfig cfg)
        {
            if (source != ElementSource.Surface || !s.Has(StatusFlags.Shocked)) s.ShockSource = source;
            s.Flags |= StatusFlags.Shocked;
            s.ShockedTime = cfg.shockedDuration;
            if (cls != EnemyClass.Boss) o.Interrupt = true;
        }

        private static void Ignite(ref ElementState s, float statusDps, ElementConfig cfg)
        {
            float dps = Mathf.Max(0f, statusDps);
            if (s.Has(StatusFlags.Burning))
            {
                s.BurningBaseDps = Mathf.Max(s.BurningBaseDps, dps);
            }
            else
            {
                s.BurningBaseDps = dps;
                s.BurnFromWildfire = false;
                s.BurnCarry = 0f;
            }
            s.Flags |= StatusFlags.Burning;
            s.BurningTime = cfg.burningDuration;
        }

        private static void Poison(ref ElementState s, float statusDps, ElementConfig cfg)
        {
            float dps = Mathf.Max(0f, statusDps);
            if (s.Has(StatusFlags.Poisoned))
            {
                s.PoisonedDps = Mathf.Max(s.PoisonedDps, dps);
            }
            else
            {
                s.PoisonedDps = dps;
                s.PoisonCarry = 0f;
            }
            s.Flags |= StatusFlags.Poisoned;
            s.PoisonedTime = cfg.poisonedDuration;
        }

        private static void AddWet(ref ElementState s, ElementConfig cfg)
        {
            s.Flags |= StatusFlags.Wet;
            s.WetTime = cfg.wetDuration;
        }

        private static void ClearBurning(ref ElementState s)
        {
            s.Flags &= ~StatusFlags.Burning;
            s.BurningTime = 0f;
            s.BurningBaseDps = 0f;
            s.BurnFromWildfire = false;
            s.BurningFromEnemy = false;
            s.BurnCarry = 0f;
        }

        private static float ControlImmunity(EnemyClass cls, ElementConfig cfg, HeroStatusConfig hero) => cfg == null ? 0f : cls switch
        {
            EnemyClass.Elite => cfg.eliteControlImmunity,
            EnemyClass.Hero => HeroCfg(hero).controlImmunity,
            _ => cfg.controlImmunity
        };

        private static HeroStatusConfig HeroCfg(HeroStatusConfig hero) => hero != null ? hero : HeroStatusConfig.Default;

        private static HitOutcome Finish(ref ElementState s, ref HitOutcome o, StatusFlags before)
        {
            o.Added = s.Flags & ~before;
            o.Removed = before & ~s.Flags;
            if (s.Flags != StatusFlags.None) s.Active = true;
            return o;
        }

        private static float GetCooldown(in ElementState s, Element element) => element switch
        {
            Element.Fire => s.FireCooldown,
            Element.Water => s.WaterCooldown,
            Element.Frost => s.FrostCooldown,
            Element.Lightning => s.LightningCooldown,
            Element.Poison => s.PoisonCooldown,
            Element.Tar => s.TarCooldown,
            _ => 0f
        };

        private static void SetCooldown(ref ElementState s, Element element, float value)
        {
            switch (element)
            {
                case Element.Fire: s.FireCooldown = value; break;
                case Element.Water: s.WaterCooldown = value; break;
                case Element.Frost: s.FrostCooldown = value; break;
                case Element.Lightning: s.LightningCooldown = value; break;
                case Element.Poison: s.PoisonCooldown = value; break;
                case Element.Tar: s.TarCooldown = value; break;
            }
        }

        // A status flag whose timer is already zero ends on the next tick instead of sticking forever.
        private static bool Expire(ref float timer, float dt)
        {
            timer -= dt;
            if (timer > 0f) return false;
            timer = 0f;
            return true;
        }

        private static void Decay(ref float timer, float dt)
        {
            if (timer > 0f) timer = Mathf.Max(0f, timer - dt);
        }
    }
}
