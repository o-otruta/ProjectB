using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Visuals;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Boss 2: Necromancer — teleports around the hero, fires fan volleys of projectiles, and summons minions.
    /// </summary>
    public class NecromancerBoss : BossBase
    {

        private float nextVolleyTime;
        private float nextTeleportTime;

        // Necromancer v2 (19.6.2) is a 6 m part rig: a thin, faint rim keeps the robe and bone colours readable.
        protected override Color GetBossRimColor() => new Color(0.74f, 0.24f, 1.0f, 0.35f);
        protected override float BossRimPower => 4.5f;

        public override void InitializeBoss(
            BossData data,
            Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus,
            EnemyProjectilePool projectilePool,
            System.Action<EnemyData, Vector3> onSummonMinion,
            System.Func<Vector3, float, float, float, Vector3?> safePositionProvider,
            float difficultyMultiplier = 1f,
            float damageDifficultyMultiplier = -1f)
        {
            base.InitializeBoss(data, heroTarget, enemyPool, bus, projectilePool, onSummonMinion, safePositionProvider, difficultyMultiplier, damageDifficultyMultiplier);

            nextVolleyTime = Time.time + (data != null ? data.volleyCooldown * 0.5f : 1.5f);
            nextTeleportTime = Time.time + (data != null ? data.teleportCooldown : 7f);
        }

        protected override void UpdateMovement()
        {
            if (bossData == null)
            {
                base.UpdateMovement();
                return;
            }

            Vector3 direction = target.position - transform.position;
            direction.y = 0f;
            float stopDist = bossData.stopDistance;

            if (direction.sqrMagnitude > stopDist * stopDist)
            {
                base.UpdateMovement();
            }
            else
            {
                if (direction.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(direction.normalized);
                }
            }
        }

        protected override void UpdateAttack()
        {
            base.UpdateAttack();

            if (bossData == null || target == null) return;

            if (Time.time >= nextTeleportTime)
            {
                nextTeleportTime = Time.time + (PerformTeleport()
                    ? Mathf.Max(2.5f, bossData.teleportCooldown)
                    : bossData.teleportBlockedRetry);
            }

            if (Time.time >= nextVolleyTime)
            {
                FireVolley();
                nextVolleyTime = Time.time + Mathf.Max(1f, bossData.volleyCooldown);
            }
        }

        private bool PerformTeleport()
        {
            if (target == null) return false;

            Vector3 dest;
            if (getSafePositionNearTarget != null)
            {
                var safePosition = getSafePositionNearTarget(target.position, bossData.teleportMinDistance,
                    bossData.teleportMaxDistance, BodyRadius);
                if (!safePosition.HasValue) return false;
                dest = safePosition.Value;
            }
            else
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(bossData.teleportMinDistance, bossData.teleportMaxDistance);
                dest = target.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * dist;
                dest.y = 0f;
                if (EnemySpawner.IsBossLandingBlocked(dest, BodyRadius, ObstacleMask, MovementCanals)) return false;
            }

            Teleport(dest);
            TriggerCastPose();
            return true;
        }

        private void FireVolley()
        {
            if (sharedProjectilePool == null || bossData.volleyWeaponData == null || target == null) return;

            Vector3 baseDir = target.position - transform.position;
            baseDir.y = 0f;
            if (baseDir.sqrMagnitude > 0.001f)
            {
                baseDir.Normalize();
            }
            else
            {
                baseDir = transform.forward;
            }

            int count = Mathf.Max(1, bossData.volleyProjectileCount);
            float spread = bossData.volleySpreadAngle;
            float startAngle = count > 1 ? -spread * 0.5f : 0f;
            float step = count > 1 ? spread / (count - 1) : 0f;

            float shootHeight = target.position.y;
            // Bolts leave from the edge of the body, as with the old 0.85 m body and its 0.8 m offset (19.6.2).
            float spawnOffset = BodyRadius;
            int finalDamage = Mathf.Max(1, Mathf.RoundToInt(bossData.volleyWeaponData.damage * currentDamageMultiplier));

            for (int i = 0; i < count; i++)
            {
                float angle = startAngle + step * i;
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * baseDir;
                Vector3 spawnPos = new Vector3(transform.position.x, shootHeight, transform.position.z) + dir * spawnOffset;

                sharedProjectilePool.Spawn(
                    bossData.volleyWeaponData,
                    spawnPos,
                    dir,
                    finalDamage,
                    target,
                    targetDamageable,
                    "Necromancer_Volley",
                    fromBoss: IsBossOrMiniBoss);
            }

            TriggerCastPose();
        }

        private void TriggerCastPose()
        {
            rig?.PlayCast();
        }
    }
}
