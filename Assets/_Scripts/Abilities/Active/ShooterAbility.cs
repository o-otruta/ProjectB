using UnityEngine;

namespace ProjectB.Abilities
{
    public class ShooterAbility : ProjectileAbilityBase<ShooterAbilityData>
    {
        private int ricochetCount;

        protected override void LoadBaseStats()
        {
            currentDamage = ProjectileData.baseDamage;
            currentCooldown = ProjectileData.baseCooldown;
            currentCount = ProjectileData.projectileCount;
            currentSpeed = ProjectileData.projectileSpeed;
            currentRange = ProjectileData.searchRadius;
            ricochetCount = 0;
        }

        protected override void ApplySpecificModifier(ModifierType type, float value)
        {
            if (type != ModifierType.RicochetCount) return;

            ricochetCount += Mathf.RoundToInt(value);
            if (projectileContainer == null) return;

            // In-flight shots keep their remaining bounces and hit history.
            foreach (ShooterProjectile shot in projectileContainer.GetComponentsInChildren<ShooterProjectile>(true))
            {
                shot.ReserveHitHistory(ricochetCount);
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentSpeed *= 1.2f;
                currentRange *= 1.2f;
            }
            else if (tier == 2)
            {
                currentCount += 1;
                PrewarmPools();
            }
        }

        protected override AbilityProjectile CreateProjectilePrefab()
        {
            GameObject obj;
            if (ProjectileData.projectilePrefab != null)
            {
                obj = Instantiate(ProjectileData.projectilePrefab, projectileContainer);
            }
            else
            {
                obj = AbilityVisualScale.CreatePlaceholder("ShooterProjectile", projectileContainer,
                    PrimitiveType.Sphere, Vector3.one * 0.3f);
            }
            var p = obj.GetComponent<ShooterProjectile>();
            if (p == null)
            {
                if (obj.TryGetComponent<AbilityProjectile>(out var oldProjectile))
                {
                    oldProjectile.enabled = false;
                }
                p = obj.AddComponent<ShooterProjectile>();
            }
            p.ReserveHitHistory(ricochetCount);
            p.PrewarmElementTint();
            return p;
        }

        protected override void Fire()
        {
            int foundCount = FindClosestTargets(currentRange, ProjectileData.targetLayer, currentCount, targetBuffer);
            if (foundCount == 0) return;

            for (int i = 0; i < currentCount; i++)
            {
                var p = (ShooterProjectile)projectilePool.Get();
                if (p == null) continue;

                Transform chosenTarget = targetBuffer[i % foundCount];
                Vector3 offset = Random.insideUnitSphere * 0.2f;
                offset.y = 0;
                p.transform.position = transform.position + offset;
                
                p.Initialize(GetScaledDamage(currentDamage), currentSpeed, chosenTarget, ProjectileData.targetLayer, projectilePool, runtimeStats);
                p.ConfigureCombatContext(runStatistics, cachedAbilityId, VisualScaleMultiplier * VisualConfig.shooterBoltSize, Element);
                p.AttachElements(elemental);
                p.ConfigureRicochets(ricochetCount, ProjectileData.ricochetRadius, heroAbilities?.EnemyRegistry);
            }
        }
    }
}
