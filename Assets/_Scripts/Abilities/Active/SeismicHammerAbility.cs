using UnityEngine;
using ProjectB.Visuals;
using ProjectB.Combat;
using ProjectB.Core.Events;

namespace ProjectB.Abilities
{
    public class SeismicHammerAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 0.8f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, radius: EffectiveRadius);

        private SeismicHammerAbilityData HammerData => Data as SeismicHammerAbilityData;

        private const float WAVE_ANIM_DURATION = 0.28f;
        private readonly Collider[] hitBuffer = new Collider[128];

        public override void SimulateFrameTick()
        {
            Update();
        }

        private float currentDamage;
        private float currentCooldown;
        private float currentRadius;
        public float EffectiveRadius => ScaleArea(currentRadius);
        private float currentSlowFactor;
        private float currentSlowDuration;

        private float nextFireTime;
        private int waveHandle;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            if (HammerData != null)
            {
                currentDamage = HammerData.baseDamage;
                currentCooldown = HammerData.baseCooldown;
                currentRadius = HammerData.slamRadius;
                currentSlowFactor = HammerData.slowFactor;
                currentSlowDuration = HammerData.slowDuration;
            }

        }

        private void OnDisable() => groundFx?.Release(ref waveHandle);

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Radius:
                case ModifierType.Area:
                    currentRadius += value;
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(0.8f, currentCooldown - value);
                    break;
                case ModifierType.Duration:
                    currentSlowDuration += value;
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentRadius *= 1.2f;
            }
            else if (tier == 2)
            {
                currentCooldown = Mathf.Max(0.8f, currentCooldown * 0.8f);
                currentRadius *= 1.15f;
            }
        }

        public const float SHATTER_NOVA_DAMAGE_MULTIPLIER = 2.5f;
        public const int SHATTER_NOVA_SHARDS = 4;
        public const float SHATTER_NOVA_SHARD_RADIUS = 3.2f;
        public const float SHATTER_NOVA_SHARD_DAMAGE_FACTOR = 0.6f;
        private readonly Collider[] shatterBuffer = new Collider[32];
        private readonly ProjectB.Enemies.EnemyBase[] shardTargets = new ProjectB.Enemies.EnemyBase[SHATTER_NOVA_SHARDS];

        public int ShatterNovaCount { get; private set; }

        /// <summary>
        /// Shatter Nova reaction (Glacial Shatter + Seismic Hammer): a slam on a frozen enemy deals 2.5x damage,
        /// consumes the freeze and bursts the target into 4 ice shards that strike the nearest neighbours.
        /// Returns the number of neighbours hit by shards.
        /// </summary>
        public int TriggerShatterNova(ProjectB.Enemies.EnemyBase frozenEnemy, LayerMask layer)
        {
            if (frozenEnemy == null || frozenEnemy.IsDead) return 0;

            Vector3 pos = frozenEnemy.transform.position;
            frozenEnemy.ClearFreeze();
            int novaDamage = RollScaledDamage(currentDamage * SHATTER_NOVA_DAMAGE_MULTIPLIER, out bool novaCrit);
            DealDamage(frozenEnemy, novaDamage, novaCrit, SynergyIds.ShatterNova, isAoE: true, sourcePosition: pos, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
            ShatterNovaCount++;

            int found = Physics.OverlapSphereNonAlloc(pos, ScaleArea(SHATTER_NOVA_SHARD_RADIUS), shatterBuffer, layer);
            int picked = 0;
            for (int s = 0; s < SHATTER_NOVA_SHARDS; s++)
            {
                ProjectB.Enemies.EnemyBase best = null;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < found; i++)
                {
                    if (shatterBuffer[i] == null || !shatterBuffer[i].TryGetComponent<ProjectB.Enemies.EnemyBase>(out var e)) continue;
                    if (e == frozenEnemy || e.IsDead) continue;
                    bool used = false;
                    for (int u = 0; u < picked; u++) if (shardTargets[u] == e) { used = true; break; }
                    if (used) continue;
                    float d = (e.transform.position - pos).sqrMagnitude;
                    if (d < bestSqr) { bestSqr = d; best = e; }
                }
                if (best == null) break;
                shardTargets[picked++] = best;
            }

            for (int i = 0; i < picked; i++)
            {
                int dmg = RollScaledDamage(currentDamage * SHATTER_NOVA_SHARD_DAMAGE_FACTOR, out bool crit);
                DealDamage(shardTargets[i], dmg, crit, SynergyIds.ShatterNova, isAoE: true, sourcePosition: pos, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                shardTargets[i] = null;
            }

            eventBus?.Publish(new SynergyReactionVfxEvent(SynergyReactionVfxType.ShatterNova, pos, SHATTER_NOVA_SHARD_RADIUS));
            return picked;
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            if (Time.time >= nextFireTime)
            {
                TriggerSlam();
                nextFireTime = Time.time + FireInterval;
            }
        }

        public int TriggerSlam()
        {
            if (HammerData == null) return 0;

            int found = Physics.OverlapSphereNonAlloc(transform.position, EffectiveRadius, hitBuffer, HammerData.targetLayer);
            int enemiesHit = 0;

            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;

                if (col.TryGetComponent<IDamageable>(out var damageable) && !damageable.IsDead)
                {
                    if (damageable is ProjectB.Enemies.EnemyBase frozenEnemy && frozenEnemy.IsFrozen && HasSynergy(SynergyIds.ShatterNova))
                    {
                        TriggerShatterNova(frozenEnemy, HammerData.targetLayer);
                    }
                    else
                    {
                        int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                        DealDamage(damageable, dmg, isCrit, isAoE: true, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                    }
                    enemiesHit++;
                }

                if (col.TryGetComponent<ISlowable>(out var slowable))
                {
                    slowable.ApplySlow(currentSlowFactor, currentSlowDuration);
                }
            }

            groundFx?.Release(ref waveHandle);
            waveHandle = groundFx?.SpawnWave(transform.position, EffectiveRadius, GroundFxPalette.Earth,
                WAVE_ANIM_DURATION, transform) ?? 0;

            eventBus?.Publish(new SeismicSlamEvent(transform.position, EffectiveRadius));
            return enemiesHit;
        }
    }
}
