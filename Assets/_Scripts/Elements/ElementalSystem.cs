using System;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.Combat;
using ProjectB.Player;
using ProjectB.Visuals;
using Unity.Profiling;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Elements
{
    /// <summary>
    /// Per-enemy bookkeeping of <see cref="ElementalSystem.PollEnvironment"/>: when the next surface effect is due,
    /// which surfaces and clouds the enemy stood in at the last look-up, and the ice it last stepped onto.
    /// </summary>
    public struct EnvironmentPoll
    {
        public float NextEffectTime;
        public int Signature;
        public int IceKey;
        public byte Phase;
    }

    /// <summary>
    /// Sprint 21.7: run-scoped side of the element system. Every elemental hit on an enemy goes through
    /// <c>EnemyBase.TakeDamageFrom</c> → <see cref="ElementRules.ApplyHit"/> (statuses live on the enemy); this service
    /// handles what reaches beyond one enemy: reaction events and Damage Breakdown, Shatter shards, damage over time
    /// accounting, the shared status particles, and (21.7c) the surfaces and clouds on the ground
    /// (<see cref="Surfaces"/>, <see cref="Clouds"/>) with their effect on enemies standing in them.
    /// </summary>
    public sealed class ElementalSystem : ITickable, IDisposable
    {
        private static readonly ProfilerMarker ShatterMarker = new("Elements.Shatter");
        private static readonly ProfilerMarker ParticlesMarker = new("Elements.Particles");
        private static readonly ProfilerMarker PollMarker = new("Elements.Poll");
        private const int MaxContacts = 16;
        private const int MaxShardCandidates = 48;
        private const int MaxShards = 8;
        private const float ShardKnockback = 0.35f;

        public ElementConfig ElementConfig { get; }
        public ReactionConfig ReactionConfig { get; }
        /// <summary>Puddles on the ground (21.7c).</summary>
        public SurfaceSystem Surfaces { get; }
        /// <summary>Steam clouds (21.7c).</summary>
        public CloudSystem Clouds { get; }

        private readonly GameEventBus eventBus;
        private readonly RunStatistics runStatistics;
        private readonly HeroRuntimeStats heroStats;
        private readonly HeroHealth heroHealth;
        private readonly ArenaGenerator arena;
        private CanalLayout canalsOverride;
        private readonly EnvironmentContact[] contacts = new EnvironmentContact[MaxContacts];
        private float environmentTime;
        private int environmentFrame;
        private readonly Collider[] shardHits = new Collider[MaxShardCandidates];
        private readonly EnemyBase[] shardTargets = new EnemyBase[MaxShards];
        private readonly float[] shardDistances = new float[MaxShards];
        private readonly int[] reactionCounts = new int[ReactionIds.Count];
        private StatusParticles particles;
        private bool particlesCreated;
        private int enemyMask = -1;
        private int shatterDepth;
        private int vfxFrame = -1;
        private int vfxThisFrame;

        public int TotalReactions { get; private set; }

        public int GetReactionCount(ReactionId reaction)
        {
            int index = (int)reaction;
            return index > 0 && index < reactionCounts.Length ? reactionCounts[index] : 0;
        }

        internal int ParticlesEmittedThisFrame => particles != null ? particles.EmittedThisFrame : 0;

        [Inject]
        public ElementalSystem(
            ElementConfig elementConfig = null,
            ReactionConfig reactionConfig = null,
            GameEventBus eventBus = null,
            RunStatistics runStatistics = null,
            HeroRuntimeStats heroStats = null,
            GroundFxSystem groundFx = null,
            HeroHealth heroHealth = null,
            SurfaceVisualConfig surfaceVisualConfig = null,
            EffectLightBuffer effectLights = null,
            ElementPower power = null,
            ArenaGenerator arena = null)
        {
            this.arena = arena;
            ElementConfig = elementConfig != null ? elementConfig : ElementConfig.Default;
            ReactionConfig = reactionConfig != null ? reactionConfig : ReactionConfig.Default;
            // Tests without a container get the table at hero level 1 with this run's hero stats.
            Power = power ?? new ElementPower(null, ReactionConfig, heroStats, null, null);
            this.eventBus = eventBus;
            this.runStatistics = runStatistics;
            this.heroStats = heroStats;
            this.heroHealth = heroHealth;
            // Puddles draw themselves only when the run gives a look (tests without one stay headless).
            if (surfaceVisualConfig != null)
            {
                SurfaceVisuals = new SurfaceVisuals(surfaceVisualConfig, effectLights);
                SurfaceVisuals.SetFocus(heroHealth != null ? heroHealth.transform : null);
            }
            Clouds = new CloudSystem(this, ReactionConfig, groundFx);
            Surfaces = new SurfaceSystem(this, Clouds, ReactionConfig, SurfaceVisuals);
        }

        /// <summary>How hard puddles, statuses and reactions hit, by hero level (22.4a).</summary>
        public ElementPower Power { get; }

        /// <summary>How the surfaces look (21.7g); null without a <see cref="SurfaceVisualConfig"/>.</summary>
        public SurfaceVisuals SurfaceVisuals { get; }

        /// <summary>The hero; null in tests without one.</summary>
        internal HeroHealth Hero => heroHealth;

        /// <summary>
        /// The arena's poison canals (22.5a4): puddles are not spilled over open canal liquid. The current arena's
        /// layout, or the one a test set; null without either.
        /// </summary>
        public CanalLayout Canals
        {
            get => canalsOverride ?? (arena != null ? arena.Canals : null);
            set => canalsOverride = value;
        }

        /// <summary>
        /// The hero's element statuses (22.4c): puddles, clouds and explosions reach the hero through it. Null in the
        /// attract fight and in tests without one — then nothing on the ground touches the hero.
        /// </summary>
        public HeroElementStatus HeroStatus { get; private set; }

        internal void AttachHeroStatus(HeroElementStatus status) => HeroStatus = status;

        /// <summary>
        /// Queue of puddle searches for enemies that walk to a puddle (22.3a4). Null in tests without one — then such an
        /// enemy searches at once (<see cref="PuddleFinder.Answer"/>).
        /// </summary>
        public PuddleFinder PuddleFinder { get; private set; }

        internal void AttachPuddleFinder(PuddleFinder finder) => PuddleFinder = finder;

        private bool? ownSurfacesHurtHeroOverride;
        private bool? enemySurfacesHurtEnemiesOverride;

        /// <summary>
        /// 22.4e: the hero's own puddles, clouds and fronts act on the hero (<see cref="ReactionConfig.ownSurfacesHurtHero"/>).
        /// Read from the config live; setting it (DEV menu, tests) overrides the config for this run only.
        /// </summary>
        public bool OwnSurfacesHurtHero
        {
            get => ownSurfacesHurtHeroOverride ?? ReactionConfig.ownSurfacesHurtHero;
            set => ownSurfacesHurtHeroOverride = value;
        }

        /// <summary>
        /// 22.4e: enemy puddles, clouds and Explosions act on enemies (<see cref="ReactionConfig.enemySurfacesHurtEnemies"/>).
        /// Read from the config live; setting it (DEV menu, tests) overrides the config for this run only.
        /// </summary>
        public bool EnemySurfacesHurtEnemies
        {
            get => enemySurfacesHurtEnemiesOverride ?? ReactionConfig.enemySurfacesHurtEnemies;
            set => enemySurfacesHurtEnemiesOverride = value;
        }

        /// <summary>Whether puddles, clouds and fronts of this owner act on enemies: the hero's always.</summary>
        public bool ActsOnEnemies(ElementOwner owner) => owner == ElementOwner.Hero || EnemySurfacesHurtEnemies;

        /// <summary>True while any surface or cloud exists: enemies skip the look-up otherwise.</summary>
        public bool HasEnvironment => Surfaces.ActiveCount > 0 || Clouds.ActiveCount > 0;

        void ITickable.Tick() => TickEnvironment(Time.deltaTime);

        /// <summary>Surfaces and clouds: timers, chain steps, steam puffs (the hero's side is HeroElementStatus).</summary>
        public void TickEnvironment(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            environmentTime += deltaTime;
            environmentFrame++;
            Surfaces.Tick(deltaTime);
            Clouds.Tick(deltaTime);
            SurfaceVisuals?.Tick(deltaTime);
        }

        internal int EnemyMask
        {
            get
            {
                if (enemyMask == -1)
                {
                    enemyMask = LayerMask.GetMask("Enemy");
                    if (enemyMask == 0) enemyMask = 1 << 8;
                }
                return enemyMask;
            }
        }

        /// <summary>
        /// Called by the enemy after an elemental hit landed. <paramref name="triggerDamage"/> is the hit before
        /// reactions (shards scale from it), <paramref name="reactionDamage"/> the part of the dealt damage that
        /// belongs to the reaction.
        /// </summary>
        public void OnHitResolved(EnemyBase enemy, in HitOutcome outcome, Vector3 position, int triggerDamage, int reactionDamage)
        {
            if (outcome.Reaction == ReactionId.None) return;

            RecordReaction(outcome.Reaction, position, 0f, outcome.Staggered);
            RecordReactionDamage(outcome.Reaction, reactionDamage);

            if (outcome.ShatterShards > 0) ThrowShards(enemy, position, triggerDamage, outcome.ShatterShards);
        }

        /// <summary>
        /// Counts a reaction, feeds run statistics and achievements and publishes <see cref="ReactionTriggeredEvent"/>.
        /// <paramref name="radius"/> is the size of a surface or cloud reaction; 0 for a reaction on one enemy.
        /// </summary>
        internal void RecordReaction(ReactionId reaction, Vector3 position, float radius, bool staggered = false)
        {
            if (reaction == ReactionId.None) return;
            int index = (int)reaction;
            if (index > 0 && index < reactionCounts.Length) reactionCounts[index]++;
            TotalReactions++;
            runStatistics?.AddReaction(reaction);
            eventBus?.Publish(new ReactionTriggeredEvent(reaction, position, staggered, radius));
        }

        /// <summary>Visuals of a reaction front reaching more cells (21.18); nothing is counted.</summary>
        internal void PublishSurfaceBurst(ReactionId reaction, Vector3 position, float radius)
        {
            if (reaction != ReactionId.None) eventBus?.Publish(new SurfaceReactionBurstEvent(reaction, position, radius));
        }

        /// <summary>Damage Breakdown row of a reaction (<c>reaction_*</c>).</summary>
        internal void RecordReactionDamage(ReactionId reaction, int damage)
        {
            if (damage > 0 && reaction != ReactionId.None)
                runStatistics?.RecordDamage(ReactionIds.DamageSourceId(reaction), damage);
        }

        /// <summary>
        /// Called by every enemy each frame. Every <see cref="ReactionConfig.enemyPollFrames"/> frames (staggered by
        /// <see cref="EnvironmentPoll.Phase"/>) the enemy looks up the surface grid and the clouds at its feet. Hero
        /// surfaces and clouds — and enemy ones while <see cref="EnemySurfacesHurtEnemies"/> (22.4e) — apply their
        /// effect every <see cref="ReactionConfig.surfaceTickInterval"/>, and at once when the enemy steps into a new
        /// one or the one it stands in transforms. No physics queries: the owner only filters the same look-up.
        /// </summary>
        public void PollEnvironment(EnemyBase enemy, ref EnvironmentPoll poll)
        {
            if (!HasEnvironment)
            {
                poll.Signature = 0;
                poll.IceKey = 0;
                return;
            }

            ReactionConfig rc = ReactionConfig;
            int frames = Mathf.Max(1, rc.enemyPollFrames);
            if ((environmentFrame + poll.Phase) % frames != 0) return;
            using var sample = PollMarker.Auto();

            Vector3 position = enemy.transform.position;
            int count = Surfaces.Query(position, contacts, 0);
            count += Clouds.Query(position, contacts, count);

            int signature = 0;
            int acting = 0;
            bool onIce = false;
            bool enemyOwned = EnemySurfacesHurtEnemies;
            for (int i = 0; i < count; i++)
            {
                if (contacts[i].Owner != ElementOwner.Hero && !enemyOwned) continue;
                acting++;
                signature ^= contacts[i].Key * -1640531535;
                if (contacts[i].Surface == SurfaceType.Ice) onIce = true;
            }

            bool changed = signature != poll.Signature;
            poll.Signature = signature;
            if (!onIce) poll.IceKey = 0;
            if (acting == 0) return;
            if (!changed && environmentTime < poll.NextEffectTime) return;
            poll.NextEffectTime = environmentTime + rc.surfaceTickInterval;

            for (int i = 0; i < count; i++)
            {
                if (contacts[i].Owner != ElementOwner.Hero && !enemyOwned) continue;
                ApplyContact(enemy, in contacts[i], ref poll, rc);
                if (enemy.IsDead) return;
            }
        }

        private void ApplyContact(EnemyBase enemy, in EnvironmentContact contact, ref EnvironmentPoll poll, ReactionConfig rc)
        {
            switch (contact.Surface)
            {
                case SurfaceType.Fire:
                    enemy.ApplyEnvironmentElement(Element.Fire, contact.Owner,
                        contact.Wildfire ? HitTraits.Wildfire : HitTraits.None);
                    return;
                case SurfaceType.Water:
                    enemy.ApplyEnvironmentElement(Element.Water, contact.Owner);
                    return;
                case SurfaceType.Ice:
                    enemy.ApplyEnvironmentElement(Element.Frost, contact.Owner);
                    if (contact.Key != poll.IceKey)
                    {
                        // Stepping onto ice: a chance to slip, once per patch of ice.
                        poll.IceKey = contact.Key;
                        if (rc.iceSlipChance > 0f && UnityEngine.Random.value < rc.iceSlipChance) enemy.TrySlip(rc.iceSlipDuration);
                    }
                    return;
                case SurfaceType.ElectrifiedWater:
                    ApplyCurrent(enemy, contact.Owner);
                    return;
                case SurfaceType.Poison:
                    enemy.ApplyEnvironmentElement(Element.Poison, contact.Owner);
                    return;
                case SurfaceType.Tar:
                    enemy.ApplyEnvironmentElement(Element.Tar, contact.Owner);
                    return;
            }

            float blind = rc.surfaceTickInterval + ElementConfig.blindedLinger;
            switch (contact.Cloud)
            {
                case CloudType.Steam:
                    // Water puts out burning; steam blinds while the enemy stays in it, then lingers.
                    enemy.ApplyEnvironmentElement(Element.Water, contact.Owner);
                    enemy.ApplyBlind(blind);
                    break;
                case CloudType.ElectrifiedSteam:
                    enemy.ApplyBlind(blind);
                    ApplyCurrent(enemy, contact.Owner);
                    break;
            }
        }

        /// <summary>
        /// Water and steam under current: Wet, then lightning on the wet enemy (Stun), and the current's damage per
        /// tick from the element power table of its owner. Enemy current is not the hero's damage (22.4e).
        /// </summary>
        private void ApplyCurrent(EnemyBase enemy, ElementOwner owner)
        {
            enemy.ApplyEnvironmentElement(Element.Water, owner);
            if (enemy.IsDead) return;
            enemy.ApplyEnvironmentElement(Element.Lightning, owner);
            if (enemy.IgnoresGroundElement(Element.Lightning)) return;
            int damage = Power.CurrentPerTick(owner);
            if (damage <= 0 || enemy.IsDead) return;
            int dealt = enemy.ApplyEnvironmentDamage(damage, Element.Lightning);
            if (owner == ElementOwner.Hero) RecordReactionDamage(ReactionId.Electrify, dealt);
        }

        /// <summary>Damage Breakdown for damage over time: Burning, Wildfire-fed burning, Poisoned.</summary>
        public void RecordStatusDamage(int amount, StatusFlags status, bool wildfire)
        {
            if (amount <= 0 || runStatistics == null) return;
            string source = status == StatusFlags.Poisoned
                ? StatusDamageIds.Poisoned
                : wildfire ? ReactionIds.DamageSourceId(ReactionId.Wildfire) : StatusDamageIds.Burning;
            runStatistics.RecordDamage(source, amount);
        }

        /// <summary>Embers, sparks, stars and drips for one enemy, within the frame budget.</summary>
        public int EmitStatusParticles(StatusFlags statuses, Vector3 position, float height, float radius)
        {
            if ((statuses & StatusParticles.EmittingStatuses) == 0) return 0;
            using var sample = ParticlesMarker.Auto();
            if (!particlesCreated)
            {
                particlesCreated = true;
                particles = new StatusParticles(ElementConfig);
            }
            return particles.IsReady ? particles.Emit(statuses, position, height, radius) : 0;
        }

        /// <summary>
        /// Shatter: ice shards hit the nearest living enemies around the broken one with a frost hit
        /// (<see cref="ElementSource.Shatter"/>). Shards never throw more shards.
        /// </summary>
        private void ThrowShards(EnemyBase origin, Vector3 position, int triggerDamage, int shards)
        {
            if (shatterDepth > 0) return;
            using var sample = ShatterMarker.Auto();

            ReactionConfig rc = ReactionConfig;
            float area = heroStats != null ? heroStats.GlobalAreaMultiplier : 1f;
            float radius = Mathf.Max(0f, rc.shatterShardRadius) * area;
            int damage = Mathf.Max(1, Mathf.RoundToInt(triggerDamage * rc.shatterShardFactor));
            int max = Mathf.Min(shards, MaxShards);
            int count = 0;

            if (radius > 0f && max > 0)
            {
                int found = Physics.OverlapSphereNonAlloc(position, radius, shardHits, EnemyMask);
                for (int i = 0; i < found; i++)
                {
                    Collider col = shardHits[i];
                    shardHits[i] = null;
                    if (col == null) continue;
                    if (!col.TryGetComponent(out EnemyBase enemy)) enemy = col.GetComponentInParent<EnemyBase>();
                    if (enemy == null || enemy.IsDead || ReferenceEquals(enemy, origin)) continue;
                    if (Contains(enemy, count)) continue;

                    Vector3 delta = enemy.transform.position - position;
                    delta.y = 0f;
                    float distance = delta.sqrMagnitude;
                    count = InsertNearest(enemy, distance, count, max);
                }
            }

            shatterDepth++;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    EnemyBase target = shardTargets[i];
                    shardTargets[i] = null;
                    if (target == null || target.IsDead) continue;
                    int dealt = target.TakeDamageFrom(damage, false, position, isAoE: true, knockbackScale: ShardKnockback,
                        element: Element.Frost, elementSource: ElementSource.Shatter);
                    if (dealt > 0) runStatistics?.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Shatter), dealt);
                }
            }
            finally
            {
                shatterDepth--;
            }

            if (TryConsumeShatterVfx())
            {
                eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.GlacialShatter, position, radius));
            }
        }

        private bool TryConsumeShatterVfx()
        {
            if (vfxFrame != Time.frameCount)
            {
                vfxFrame = Time.frameCount;
                vfxThisFrame = 0;
            }
            if (vfxThisFrame >= ReactionConfig.shatterVfxPerFrame) return false;
            vfxThisFrame++;
            return true;
        }

        private bool Contains(EnemyBase enemy, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(shardTargets[i], enemy)) return true;
            }
            return false;
        }

        // Keeps the `max` nearest candidates sorted by distance (insertion into a tiny array).
        private int InsertNearest(EnemyBase enemy, float distance, int count, int max)
        {
            int slot = count;
            while (slot > 0 && shardDistances[slot - 1] > distance) slot--;
            if (slot >= max) return count;

            int last = Mathf.Min(count, max - 1);
            for (int i = last; i > slot; i--)
            {
                shardTargets[i] = shardTargets[i - 1];
                shardDistances[i] = shardDistances[i - 1];
            }
            shardTargets[slot] = enemy;
            shardDistances[slot] = distance;
            return Mathf.Min(count + 1, max);
        }

        public void Dispose()
        {
            Surfaces.Dispose();
            Clouds.Dispose();
            SurfaceVisuals?.Dispose();
            particles?.Dispose();
            particles = null;
            particlesCreated = false;
        }
    }
}
