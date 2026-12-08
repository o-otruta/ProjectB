using System;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Enemies;
using ProjectB.Player;
using Unity.Profiling;
using UnityEngine;
using VContainer;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7: run-scoped side of the element system. Every elemental hit on an enemy goes through
    /// <c>EnemyBase.TakeDamageFrom</c> → <see cref="ElementRules.ApplyHit"/> (statuses live on the enemy); this service
    /// handles what reaches beyond one enemy: reaction events and Damage Breakdown, Shatter shards, damage over time
    /// accounting and the shared status particles.
    /// </summary>
    public sealed class ElementalSystem : IDisposable
    {
        private static readonly ProfilerMarker ShatterMarker = new("Elements.Shatter");
        private static readonly ProfilerMarker ParticlesMarker = new("Elements.Particles");
        private const int MaxShardCandidates = 48;
        private const int MaxShards = 8;
        private const float ShardKnockback = 0.35f;

        public ElementConfig ElementConfig { get; }
        public ReactionConfig ReactionConfig { get; }

        private readonly GameEventBus eventBus;
        private readonly RunStatistics runStatistics;
        private readonly HeroRuntimeStats heroStats;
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
            HeroRuntimeStats heroStats = null)
        {
            ElementConfig = elementConfig != null ? elementConfig : ElementConfig.Default;
            ReactionConfig = reactionConfig != null ? reactionConfig : ReactionConfig.Default;
            this.eventBus = eventBus;
            this.runStatistics = runStatistics;
            this.heroStats = heroStats;
        }

        private int EnemyMask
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

            int index = (int)outcome.Reaction;
            if (index > 0 && index < reactionCounts.Length) reactionCounts[index]++;
            TotalReactions++;
            runStatistics?.AddReaction(outcome.Reaction);
            if (reactionDamage > 0) runStatistics?.RecordDamage(ReactionIds.DamageSourceId(outcome.Reaction), reactionDamage);
            eventBus?.Publish(new ReactionTriggeredEvent(outcome.Reaction, position, outcome.Staggered));

            if (outcome.ShatterShards > 0) ThrowShards(enemy, position, triggerDamage, outcome.ShatterShards);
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
            particles?.Dispose();
            particles = null;
            particlesCreated = false;
        }
    }
}
