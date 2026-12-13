using System.Collections.Generic;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.Abilities
{
    public sealed class ShooterProjectile : AbilityProjectile
    {
        private readonly HashSet<(EntityId, uint)> hitEnemies = new();
        private EnemyRegistry enemies;
        private int remainingRicochets;
        private float ricochetRadiusSquared;
        private int hitDamage;
        private bool hitIsCrit;
        private bool hasHit;

        internal void ReserveHitHistory(int count) => hitEnemies.EnsureCapacity(Mathf.Max(0, count));

        internal void ConfigureRicochets(int count, float radius, EnemyRegistry enemies)
        {
            this.enemies = enemies;
            remainingRicochets = Mathf.Max(0, count);
            ricochetRadiusSquared = radius * radius;
            hitEnemies.Clear();
            hasHit = false;
        }

        protected override void HitTarget()
        {
            if (targetDamageable == null || targetDamageable.IsDead)
            {
                ReturnToPool();
                return;
            }

            if (!hasHit)
            {
                hitDamage = RollHitDamage(damage, out hitIsCrit);
                hasHit = true;
            }

            if (remainingRicochets > 0 && targetDamageable is EnemyBase enemy)
            {
                hitEnemies.Add((enemy.GetEntityId(), enemy.SpawnGeneration));
            }
            DamageTarget(hitDamage, hitIsCrit);

            EnemyBase next = remainingRicochets > 0 ? FindRicochetTarget(transform.position) : null;
            if (next == null)
            {
                ReturnToPool();
                return;
            }

            remainingRicochets--;
            target = next.transform;
            targetDamageable = next;
            if (element != Element.None) canImbue = false;
        }

        internal EnemyBase FindRicochetTarget(Vector3 origin)
        {
            if (enemies == null || ricochetRadiusSquared <= 0f) return null;

            EnemyBase closest = null;
            float bestDistance = ricochetRadiusSquared;
            foreach (EnemyBase candidate in enemies)
            {
                if (candidate == null || candidate.IsDead || !candidate.isActiveAndEnabled) continue;
                float distance = (candidate.transform.position - origin).sqrMagnitude;
                if (distance > bestDistance || (closest != null && distance == bestDistance)) continue;
                if ((enemyLayer.value & (1 << candidate.gameObject.layer)) == 0 ||
                    hitEnemies.Contains((candidate.GetEntityId(), candidate.SpawnGeneration))) continue;

                closest = candidate;
                bestDistance = distance;
            }
            return closest;
        }
    }
}
