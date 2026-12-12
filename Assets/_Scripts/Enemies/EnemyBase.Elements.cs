using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Sprint 21.7: element statuses on the enemy (DOS2-style). The rules are in <see cref="ElementRules"/>; the
    /// enemy keeps the state, deals its damage over time, shows the status tint and particles, and stops moving and
    /// attacking while Frozen or Stunned. Works without an <see cref="ElementalSystem"/> (EditMode tests): reactions
    /// still apply, only the run-wide side (events, shards, Damage Breakdown, particles) is skipped.
    /// </summary>
    public partial class EnemyBase
    {
        private static readonly int StatusTintPropertyId = Shader.PropertyToID("_StatusTint");
        private static readonly int StatusIcePropertyId = Shader.PropertyToID("_StatusIce");

        private ElementState elementState;
        private ElementalSystem elemental;
        private StatusFlags shownTintStatus;
        private float nextStatusParticleTime;
        private bool actionLockShown;
        private VoxelMeshAnimator[] lockAnimators;
        private bool[] lockAnimatorWasPlaying;
        private EnvironmentPoll environmentPoll;
        private static byte nextEnvironmentPhase;

        public void SetElementalSystem(ElementalSystem system) => elemental = system;

        /// <summary>The run's element system (21.7d: enemy attacks leave or touch surfaces). Null outside a run.</summary>
        protected ElementalSystem Elemental => elemental;

        protected ElementConfig ElementCfg => elemental != null ? elemental.ElementConfig : ElementConfig.Default;
        protected ReactionConfig ReactionCfg => elemental != null ? elemental.ReactionConfig : ReactionConfig.Default;

        /// <summary>Bosses and mini-bosses never freeze or stun (they Stagger); elites get shorter controls.</summary>
        public EnemyClass ElementClass => IsBoss || isMiniBoss ? EnemyClass.Boss : isElite ? EnemyClass.Elite : EnemyClass.Normal;

        public StatusFlags Statuses => isAlive ? elementState.Flags : StatusFlags.None;
        public bool HasStatus(StatusFlags status) => isAlive && (elementState.Flags & status) != 0;

        /// <summary>Frozen or Stunned: no movement, no contact damage, no shots, charges or summons.</summary>
        public bool IsActionLocked => isAlive && ElementRules.IsActionLocked(in elementState, ElementClass);

        /// <summary>Blinded by steam: shooters hold fire.</summary>
        public bool IsBlinded => isAlive && (elementState.Flags & StatusFlags.Blinded) != 0;

        /// <summary>Copy of the element state (tests, debug, telemetry).</summary>
        public ElementState ElementStateSnapshot => elementState;

        protected float ElementSpeedFactor => elementState.Active
            ? ElementRules.SpeedFactor(in elementState, ElementClass, ElementCfg)
            : 1f;

        private float ElementDamageTakenMultiplier => elementState.Active
            ? ElementRules.DamageTakenMultiplier(in elementState, ElementCfg)
            : 1f;

        /// <summary>
        /// Attack preparation was interrupted by Shock, Freeze or Stun (never on bosses). Override to cancel a
        /// windup, charge, summon or fuse in progress.
        /// </summary>
        protected virtual void OnElementInterrupted()
        {
        }

        /// <summary>Steam blinds: lasts while refreshed, then <paramref name="duration"/> (21.7c clouds).</summary>
        public void ApplyBlind(float duration)
        {
            if (!isAlive || duration <= 0f) return;
            bool had = (elementState.Flags & StatusFlags.Blinded) != 0;
            ElementRules.ApplyBlind(ref elementState, duration);
            if (!had) OnStatusesChanged();
        }

        /// <summary>
        /// True when the ground's <paramref name="element"/> (a puddle or cloud under the enemy) leaves this enemy alone:
        /// no status and no current damage. The goblin shaman channelling lightning from live water (22.3a4).
        /// </summary>
        public virtual bool IgnoresGroundElement(Element element) => false;

        /// <summary>
        /// Effect of a surface or cloud the enemy stands in (21.7c): the element's status without damage. Like damage
        /// over time, it is not a hit — no Shatter, no Thermal Shock, no escalation — but Wet reactions happen:
        /// water under current stuns a wet enemy, ice freezes it. How hard Burning and Poisoned hit comes from the
        /// element power table of the surface's <paramref name="owner"/> (22.4a), not from the puddle. Damage of a
        /// status only enemy puddles lit is not the hero's (22.4e, <see cref="ElementRules.NoteOwner"/>).
        /// </summary>
        public void ApplyEnvironmentElement(Element element, ElementOwner owner, HitTraits traits = HitTraits.None)
        {
            if (!isAlive || element == Element.None || IgnoresGroundElement(element)) return;
            float statusDps = ElementPowerSource.StatusDps(element, owner);
            HitOutcome outcome = ElementRules.ApplyHit(ref elementState, element, ElementSource.Surface,
                statusDps, ElementClass, traits, ElementCfg, ReactionCfg);
            ElementRules.NoteOwner(ref elementState, in outcome, element, owner);
            // Interrupt first: a subclass resetting its attack may restart animations that the lock then pauses.
            if (outcome.Interrupt) OnElementInterrupted();
            if (outcome.Added != StatusFlags.None || outcome.Removed != StatusFlags.None) OnStatusesChanged();
            if (outcome.Reaction != ReactionId.None) elemental?.OnHitResolved(this, in outcome, transform.position, 0, 0);
        }

        private ElementPower ElementPowerSource => elemental != null ? elemental.Power : ElementPower.Default;

        /// <summary>Slips on ice: a short Stun with the usual immunity. Bosses never slip.</summary>
        public bool TrySlip(float duration)
        {
            if (!isAlive || !ElementRules.TrySlip(ref elementState, ElementClass, duration, ElementCfg)) return false;
            OnElementInterrupted();
            OnStatusesChanged();
            return true;
        }

        /// <summary>Quiet damage of a surface (the jolt of electrified water): like damage over time.</summary>
        public int ApplyEnvironmentDamage(int amount, Element element = Element.None) =>
            isAlive && amount > 0 ? ApplyStatusDamage(amount, element) : 0;

        /// <summary>Copy of the surface look-up state (tests).</summary>
        public EnvironmentPoll EnvironmentPollSnapshot => environmentPoll;

        private void PollEnvironment()
        {
            if (elemental != null && isAlive) elemental.PollEnvironment(this, ref environmentPoll);
        }

        private int ApplyElementalHit(int amount, bool isCrit, Vector3 sourcePosition, bool isAoE, float? knockbackScale,
            bool useSourceForMitigation, Element element, int source, HitTraits traits, ElementOwner owner)
        {
            EnemyClass cls = ElementClass;
            // The hit only says which element; the table of its owner says how hard its status burns. Hits are the
            // hero's but for enemy Explosions reaching enemies (22.4e).
            float statusDps = ElementPowerSource.StatusDps(element, owner);
            HitOutcome outcome = ElementRules.ApplyHit(ref elementState, element, source, statusDps, cls, traits,
                ElementCfg, ReactionCfg);
            ElementRules.NoteOwner(ref elementState, in outcome, element, owner);

            int scaled = Mathf.Approximately(outcome.DamageMultiplier, 1f)
                ? amount
                : Mathf.Max(1, Mathf.RoundToInt(amount * outcome.DamageMultiplier));
            Vector3 position = transform.position;

            int dealt = ApplyIncomingDamage(scaled, isCrit, hasSourcePosition: true, sourcePosition: sourcePosition,
                isAoE: isAoE, knockbackScale: knockbackScale, useSourceForMitigation: useSourceForMitigation,
                element: element);

            int reactionDamage = outcome.ReactionShare > 0f ? Mathf.RoundToInt(dealt * outcome.ReactionShare) : 0;
            int executed = 0;
            if (outcome.ExecuteBelow > 0f && isAlive && cls != EnemyClass.Boss && currentHp <= maxHp * outcome.ExecuteBelow)
            {
                executed = ExecuteByReaction();
            }

            if (isAlive)
            {
                // Interrupt first: a subclass resetting its attack may restart animations that the lock then pauses.
                if (outcome.Interrupt) OnElementInterrupted();
                if (outcome.Added != StatusFlags.None || outcome.Removed != StatusFlags.None) OnStatusesChanged();
            }

            // Reaction damage of an enemy hit is not the hero's: no Damage Breakdown row for it.
            int credited = owner == ElementOwner.Hero ? reactionDamage + executed : 0;
            elemental?.OnHitResolved(this, in outcome, position, amount, credited);
            return dealt - reactionDamage;
        }

        /// <summary>Shatter breaks a weakened enemy apart. Returns the HP removed.</summary>
        private int ExecuteByReaction()
        {
            if (!isAlive || currentHp <= 0) return 0;
            int executed = currentHp;
            currentHp = 0;
            // Shatter breaks a frozen enemy: the number is frost-coloured.
            eventBus?.Publish(new EnemyDamagedEvent(transform.position, executed, false, true, false,
                DamageTargetId, maxHp, true, 0f) { Element = Element.Frost });
            Die();
            return executed;
        }

        private void TickElements(float deltaTime)
        {
            if (!elementState.Active) return;

            StatusTick tick = ElementRules.Tick(ref elementState, deltaTime, ElementClass, ElementCfg, ReactionCfg);
            if (tick.FlagsChanged) OnStatusesChanged();

            if (tick.BurnDamage > 0)
            {
                int dealt = ApplyStatusDamage(tick.BurnDamage, Element.Fire);
                // Burning only enemy puddles lit is not the hero's damage (22.4e).
                if (!tick.BurnFromEnemy) elemental?.RecordStatusDamage(dealt, StatusFlags.Burning, tick.BurnFromWildfire);
                if (!isAlive) return;
            }

            if (tick.PoisonDamage > 0)
            {
                int dealt = ApplyStatusDamage(tick.PoisonDamage, Element.Poison);
                if (!tick.PoisonFromEnemy) elemental?.RecordStatusDamage(dealt, StatusFlags.Poisoned, false);
                if (!isAlive) return;
            }

            if (elemental != null && (elementState.Flags & StatusParticles.EmittingStatuses) != 0 &&
                Time.time >= nextStatusParticleTime)
            {
                float interval = ElementCfg.particleInterval;
                nextStatusParticleTime = Time.time + interval * Random.Range(0.8f, 1.25f);
                float radius = BodyRadius;
                elemental.EmitStatusParticles(elementState.Flags, transform.position, StatusParticleHeight(radius), radius);
            }
        }

        private float StatusParticleHeight(float radius)
        {
            float scale = Mathf.Max(0.5f, transform.lossyScale.y);
            return Mathf.Clamp(radius * 2.4f, 0.6f, 2.4f) * Mathf.Min(scale, 1.6f);
        }

        /// <summary>Damage over time: no reactions, no knockback, no squash, no hit flash, no hit sound.</summary>
        private int ApplyStatusDamage(int amount, Element element)
        {
            return ApplyIncomingDamage(amount, isCrit: false, hasSourcePosition: false, sourcePosition: default,
                isAoE: true, knockbackScale: 0f, useSourceForMitigation: false, quiet: true, element: element);
        }

        private void OnStatusesChanged()
        {
            StatusFlags tint = ElementRules.DominantTint(elementState.Flags);
            if (tint != shownTintStatus)
            {
                shownTintStatus = tint;
                RefreshVisualState();
            }

            bool locked = IsActionLocked;
            if (locked != actionLockShown)
            {
                actionLockShown = locked;
                SetLockAnimatorsPaused(locked);
            }
        }

        private Color CurrentStatusTint => shownTintStatus == StatusFlags.None
            ? Color.clear
            : ElementCfg.GetStatusTint(shownTintStatus);

        /// <summary>VoxelLit _StatusIce: the frozen enemy is drawn as ice (21.11), not as a flat tinted silhouette.</summary>
        private float CurrentStatusIce => shownTintStatus == StatusFlags.Frozen ? 1f : 0f;

        /// <summary>
        /// Built with the other visual caches when the pool creates the enemy (<see cref="CacheVisuals"/>), so the
        /// first Freeze or Stun of a pooled enemy allocates nothing.
        /// </summary>
        private void CacheLockAnimators()
        {
            if (lockAnimators != null) return;
            lockAnimators = GetComponentsInChildren<VoxelMeshAnimator>(true);
            lockAnimatorWasPlaying = new bool[lockAnimators.Length];
        }

        private void SetLockAnimatorsPaused(bool paused)
        {
            if (lockAnimators == null)
            {
                if (!paused) return;
                CacheLockAnimators();
            }

            for (int i = 0; i < lockAnimators.Length; i++)
            {
                VoxelMeshAnimator animator = lockAnimators[i];
                if (animator == null) continue;
                if (paused)
                {
                    lockAnimatorWasPlaying[i] = animator.IsPlaying;
                    if (animator.IsPlaying) animator.Pause();
                }
                else if (lockAnimatorWasPlaying[i])
                {
                    lockAnimatorWasPlaying[i] = false;
                    animator.Resume();
                }
            }
        }

        private void ResetElements()
        {
            elementState = default;
            // Enemies look up the surface grid on different frames: each spawn takes the next phase.
            environmentPoll = new EnvironmentPoll { Phase = nextEnvironmentPhase++ };
            shownTintStatus = StatusFlags.None;
            nextStatusParticleTime = 0f;
            if (actionLockShown)
            {
                actionLockShown = false;
                SetLockAnimatorsPaused(false);
            }
        }
    }
}
