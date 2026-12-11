using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Abilities
{
    public class FireballProjectile : AbilityProjectile
    {
        private static readonly Collider[] explosionHits = new Collider[64];

        private float explosionRadius;
        private Vector3 lastKnownTargetPos;
        private GameEventBus eventBus;
        private HeroAbilities heroAbilities;
        private float puddleRadius;
        private float puddleDuration;
        private ProjectB.Elements.SurfaceShape puddleShape;

        /// <summary>
        /// Sprint 21.7d: the fire left where the fireball explodes (0 radius = none). Sprint 21.18: spilled in
        /// <paramref name="shape"/> over <paramref name="radius"/> (already grown with the ability).
        /// </summary>
        public void ConfigurePuddle(float radius, float duration, in ProjectB.Elements.SurfaceShape shape)
        {
            puddleRadius = radius;
            puddleDuration = duration;
            puddleShape = shape;
        }

        /// <summary>A plain round fire puddle.</summary>
        public void ConfigurePuddle(float radius, float duration)
        {
            ConfigurePuddle(radius, duration, ProjectB.Elements.SurfaceShape.Blob);
        }

        public void InitializeFireball(
            float damage,
            float speed,
            float explosionRadius,
            Transform target,
            LayerMask enemyLayer,
            UnityEngine.Pool.IObjectPool<AbilityProjectile> pool,
            GameEventBus eventBus = null,
            HeroRuntimeStats runtimeStats = null,
            HeroAbilities heroAbilities = null,
            RunStatistics runStatistics = null,
            string sourceId = "Fireball",
            float visualScale = 1f,
            ProjectB.Elements.Element element = ProjectB.Elements.Element.Fire)
        {
            base.Initialize(damage, speed, target, enemyLayer, pool, runtimeStats);
            ConfigureCombatContext(runStatistics, sourceId, visualScale, element);
            this.explosionRadius = explosionRadius;
            this.lastKnownTargetPos = target != null ? target.position : transform.position;
            this.eventBus = eventBus;
            this.heroAbilities = heroAbilities;
            puddleRadius = 0f;
            puddleDuration = 0f;
        }

        public void DetonateAtCurrentPosition()
        {
            HitTarget();
        }

        protected override void Update()
        {
            if (isReturned || Time.deltaTime <= 0f) return;

            if (Time.time > spawnTime + MAX_LIFETIME)
            {
                ReturnToPool();
                return;
            }

            // Если цель жива — обновляем точку взрыва; если умерла в полёте — долетаем до последней позиции и взрываемся
            if (target != null && target.gameObject.activeInHierarchy && (targetDamageable == null || !targetDamageable.IsDead))
            {
                lastKnownTargetPos = target.position;
            }

            Vector3 toTarget = lastKnownTargetPos - transform.position;
            float distanceThisFrame = speed * Time.deltaTime;

            if (toTarget.sqrMagnitude <= distanceThisFrame * distanceThisFrame)
            {
                transform.position = lastKnownTargetPos;
                HitTarget();
                return;
            }

            Vector3 moveDir = toTarget.normalized;
            transform.position += moveDir * distanceThisFrame;
            transform.rotation = Quaternion.LookRotation(moveDir);
        }

        protected override void HitTarget()
        {
            int hits = Physics.OverlapSphereNonAlloc(transform.position, explosionRadius, explosionHits, enemyLayer);
            for (int i = 0; i < hits; i++)
            {
                Collider col = explosionHits[i];
                if (col != null && col.TryGetComponent<IDamageable>(out var damageable) && !damageable.IsDead)
                {
                    EnemyBase enemy = damageable as EnemyBase;
                    int finalDamage = RollHitDamage(damage, out bool isCrit);
                    int dealt = DealDamage(damageable, finalDamage, isCrit, transform.position, isAoE: true,
                        knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                    if (enemy != null && !string.IsNullOrEmpty(sourceId) && dealt > 0)
                    {
                        runStatistics?.RecordDamage(sourceId, dealt);
                    }
                }
            }

            LeaveFire(transform.position);
            eventBus?.Publish(new FireballExplodedEvent(transform.position, explosionRadius));
            ReturnToPool();
        }

        /// <summary>
        /// Sprint 21.7d: the blast touches every surface in its radius with fire (poison explodes, tar catches, water
        /// boils), then leaves small fires unless it boiled water or melted ice.
        /// </summary>
        private void LeaveFire(Vector3 position)
        {
            if (elemental == null) return;
            ProjectB.Elements.SurfaceSystem surfaces = elemental.Surfaces;
            bool doused = surfaces.Touch(element, position, explosionRadius, ProjectB.Elements.ElementOwner.Hero, damage, damage);
            if (doused || element != ProjectB.Elements.Element.Fire || puddleRadius <= 0f || puddleDuration <= 0f) return;
            surfaces.Create(ProjectB.Elements.SurfaceType.Fire, position, puddleRadius, in puddleShape, puddleDuration,
                ProjectB.Elements.ElementOwner.Hero, damage, sourceId);
        }
    }
}
