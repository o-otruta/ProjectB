using System.Collections.Generic;
using UnityEngine;
using ProjectB.Visuals;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Abilities
{
    public class PoisonPuddle : MonoBehaviour
    {
        private static readonly Collider[] hitBuffer = new Collider[128];
        private static readonly List<PoisonPuddle> activePuddles = new List<PoisonPuddle>(32);

        public static IReadOnlyList<PoisonPuddle> ActivePuddles => activePuddles;

        private float radius;
        private float tickInterval;
        private float damage;
        private float slowFactor;
        private LayerMask enemyLayer;
        private HeroRuntimeStats runtimeStats;
        private RunStatistics runStatistics;
        private string damageSourceId;
        private IObjectPool<PoisonPuddle> pool;
        private float expireTime;
        private float nextTickTime;
        private bool isReturned;
        private GroundFxSystem groundFx;
        private int groundHandle;

        public void SetGroundFx(GroundFxSystem system) => groundFx = system;

        public bool IsIgnited { get; private set; }
        public float Radius => radius;
        public float CurrentDamage => damage;

        public void Initialize(
            Vector3 position,
            float radius,
            float duration,
            float tickInterval,
            float damage,
            float slowFactor,
            LayerMask enemyLayer,
            HeroRuntimeStats runtimeStats,
            IObjectPool<PoisonPuddle> pool,
            RunStatistics runStatistics = null,
            string damageSourceId = "PoisonAlchemist")
        {
            this.radius = Mathf.Max(0.5f, radius);
            this.tickInterval = Mathf.Max(0.15f, tickInterval);
            this.damage = damage;
            this.slowFactor = Mathf.Clamp(slowFactor, 0.2f, 1f);
            this.enemyLayer = enemyLayer;
            this.runtimeStats = runtimeStats;
            this.runStatistics = runStatistics;
            this.damageSourceId = !string.IsNullOrEmpty(damageSourceId) ? damageSourceId : "PoisonAlchemist";
            this.pool = pool;
            this.isReturned = false;
            this.IsIgnited = false;

            if (!activePuddles.Contains(this)) activePuddles.Add(this);

            transform.position = new Vector3(position.x, 0.04f, position.z);
            groundFx?.Release(ref groundHandle);
            groundHandle = groundFx?.Spawn(new GroundFxRequest(transform, position, this.radius,
                GroundFxPalette.Poison, GroundFxMotion.SoftPuddle, Mathf.Max(0.25f, duration))) ?? 0;

            float now = Time.time;
            expireTime = now + Mathf.Max(0.25f, duration);
            nextTickTime = now;
            ApplyTick();
            nextTickTime = now + this.tickInterval;
        }

        private void OnDisable()
        {
            activePuddles.Remove(this);
            groundFx?.Release(ref groundHandle);
        }

        public int Ignite(float detonationDamage, GameEventBus bus = null, RunStatistics overrideStats = null)
        {
            if (IsIgnited || isReturned) return 0;

            IsIgnited = true;
            damage *= 2f;
            groundFx?.SetPalette(groundHandle, GroundFxPalette.Fire);

            RunStatistics stats = overrideStats ?? runStatistics;
            float detonationRadius = radius * 1.15f;
            int found = Physics.OverlapSphereNonAlloc(transform.position, detonationRadius, hitBuffer, enemyLayer);
            int hitCount = 0;

            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                if (!col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;

                bool isCrit = false;
                int finalDmg = runtimeStats != null
                    ? runtimeStats.RollDamage(detonationDamage, out isCrit)
                    : Mathf.Max(1, Mathf.RoundToInt(detonationDamage));

                if (damageable is EnemyBase enemy)
                {
                    int dealt = enemy.TakeDamageFrom(finalDmg, isCrit, transform.position, isAoE: true,
                        knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                    if (dealt > 0) stats?.RecordDamage(SynergyIds.ToxicInferno, dealt);
                }
                else
                {
                    damageable.TakeDamage(finalDmg);
                }
                hitCount++;
            }

            bus?.Publish(new SynergyReactionVfxEvent(SynergyReactionVfxType.ToxicInfernoIgnite, transform.position, detonationRadius));
            return hitCount;
        }

        private void Update()
        {
            if (isReturned || Time.deltaTime <= 0f) return;

            if (Time.time >= expireTime)
            {
                ReturnToPool();
                return;
            }

            if (Time.time >= nextTickTime)
            {
                ApplyTick();
                nextTickTime = Time.time + tickInterval;
            }
        }

        public void ApplyTick()
        {
            groundFx?.EmitBubble(groundHandle);
            int found = Physics.OverlapSphereNonAlloc(transform.position, radius, hitBuffer, enemyLayer);
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;

                if (col.TryGetComponent<IDamageable>(out var damageable) && !damageable.IsDead)
                {
                    bool isCrit = false;
                    int finalDmg = runtimeStats != null
                        ? runtimeStats.RollDamage(damage, out isCrit)
                        : Mathf.Max(1, Mathf.RoundToInt(damage));

                    if (damageable is EnemyBase enemy)
                    {
                        int dealt = enemy.TakeDamageFrom(finalDmg, isCrit, transform.position, isAoE: true);
                        if (dealt > 0)
                        {
                            if (IsIgnited && dealt > 1)
                            {
                                int bonusHalf = dealt / 2;
                                runStatistics?.RecordDamage(damageSourceId, dealt - bonusHalf);
                                runStatistics?.RecordDamage(SynergyIds.ToxicInferno, bonusHalf);
                            }
                            else
                            {
                                runStatistics?.RecordDamage(damageSourceId, dealt);
                            }
                        }
                    }
                    else
                    {
                        damageable.TakeDamage(finalDmg);
                    }
                }

                if (col.TryGetComponent<ISlowable>(out var slowable))
                {
                    slowable.ApplySlow(slowFactor, tickInterval + 0.15f);
                }
            }
        }

        public void ReturnToPool()
        {
            if (isReturned) return;
            isReturned = true;
            activePuddles.Remove(this);

            if (pool != null)
            {
                pool.Release(this);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }
    }
}
