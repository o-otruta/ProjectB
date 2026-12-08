using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Abilities
{
    public class AbilityProjectile : MonoBehaviour
    {
        protected IObjectPool<AbilityProjectile> pool;
        protected Transform target;
        protected IDamageable targetDamageable;
        protected float damage;
        protected float speed;
        protected LayerMask enemyLayer;
        protected HeroRuntimeStats runtimeStats;
        protected RunStatistics runStatistics;
        protected string sourceId;
        protected bool isReturned;
        protected float spawnTime;
        protected const float MAX_LIFETIME = 8f;

        protected Vector3 lastMoveDir = Vector3.forward;
        private AbilityVisualScale visualSize;

        public virtual void Initialize(
            float damage,
            float speed,
            Transform target,
            LayerMask enemyLayer,
            IObjectPool<AbilityProjectile> pool,
            HeroRuntimeStats runtimeStats = null)
        {
            visualSize.Apply(transform, 1f);

            this.damage = damage;
            this.speed = speed;
            this.target = target;
            this.targetDamageable = target != null ? target.GetComponent<IDamageable>() : null;
            this.enemyLayer = enemyLayer;
            this.pool = pool;
            this.runtimeStats = runtimeStats;
            this.isReturned = false;
            this.spawnTime = Time.time;

            this.runStatistics = null;
            this.sourceId = null;
            this.lastMoveDir = target != null
                ? (target.position - transform.position).normalized
                : transform.forward;
            if (this.lastMoveDir.sqrMagnitude < 0.0001f) this.lastMoveDir = Vector3.forward;
        }

        public void ConfigureCombatContext(
            RunStatistics runStatistics,
            string sourceId,
            float visualScale = 1f)
        {
            this.runStatistics = runStatistics;
            this.sourceId = sourceId;
            SetVisualSize(visualScale);
        }

        protected void SetVisualSize(float scale) => visualSize.Apply(transform, Mathf.Max(0.5f, scale));

        protected virtual void Update()
        {
            StepSimulation(Time.deltaTime);
        }

        public void StepSimulation(float dt)
        {
            if (isReturned || dt <= 0f) return;

            if (Time.time > spawnTime + MAX_LIFETIME)
            {
                ReturnToPool();
                return;
            }

            if (target == null || !target.gameObject.activeInHierarchy || (targetDamageable != null && targetDamageable.IsDead))
            {
                ReturnToPool();
                return;
            }

            Vector3 toTarget = target.position - transform.position;
            float distanceThisFrame = speed * dt;

            if (toTarget.sqrMagnitude > 0.0001f)
            {
                lastMoveDir = toTarget.normalized;
            }

            if (toTarget.sqrMagnitude <= distanceThisFrame * distanceThisFrame)
            {
                transform.position = target.position;
                HitTarget();
                return;
            }

            transform.position += lastMoveDir * distanceThisFrame;
            transform.rotation = Quaternion.LookRotation(lastMoveDir);
        }

        protected virtual void HitTarget()
        {
            if (targetDamageable != null && !targetDamageable.IsDead)
            {
                int finalDamage = RollHitDamage(damage, out bool isCrit);
                int dealt = DealDamage(targetDamageable, finalDamage, isCrit, transform.position - lastMoveDir * 2f, isAoE: false);
                if (targetDamageable is EnemyBase && !string.IsNullOrEmpty(sourceId) && dealt > 0)
                {
                    runStatistics?.RecordDamage(sourceId, dealt);
                }
            }

            ReturnToPool();
        }

        protected int RollHitDamage(float rawDamage, out bool isCrit)
        {
            if (runtimeStats != null)
            {
                return runtimeStats.RollDamage(rawDamage, out isCrit);
            }
            isCrit = false;
            return Mathf.RoundToInt(rawDamage);
        }

        protected static int DealDamage(IDamageable victim, int finalDamage, bool isCrit, Vector3? sourcePosition = null,
            bool isAoE = false, float? knockbackScale = null)
        {
            if (victim == null || victim.IsDead || finalDamage <= 0) return 0;
            if (victim is EnemyBase enemy)
            {
                return sourcePosition.HasValue
                    ? enemy.TakeDamageFrom(finalDamage, isCrit, sourcePosition.Value, isAoE, knockbackScale)
                    : enemy.TakeDamageFrom(finalDamage, isCrit, enemy.transform.position - Vector3.forward, isAoE, knockbackScale);
            }

            victim.TakeDamage(finalDamage);
            return finalDamage;
        }

        public virtual void ReturnToPool()
        {
            if (isReturned) return;
            isReturned = true;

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
