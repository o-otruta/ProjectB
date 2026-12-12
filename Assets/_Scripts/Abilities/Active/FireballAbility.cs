using UnityEngine;

namespace ProjectB.Abilities
{
    public class FireballAbility : ProjectileAbilityBase<FireballAbilityData>
    {
        private float currentExplosionRadius;
        protected override float ReadoutRadius => ScaleArea(currentExplosionRadius);
        protected override bool ReadoutRadiusIsRange => false;

        protected override void LoadBaseStats()
        {
            currentDamage = ProjectileData.baseDamage;
            currentCooldown = ProjectileData.baseCooldown;
            currentCount = ProjectileData.projectileCount;
            currentSpeed = ProjectileData.projectileSpeed;
            currentRange = ProjectileData.searchRadius;
            currentExplosionRadius = ProjectileData.explosionRadius;
        }

        protected override void ApplySpecificModifier(ModifierType type, float value)
        {
            if (type == ModifierType.Area)
            {
                currentExplosionRadius += value;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentExplosionRadius *= 1.2f;
                currentSpeed *= 1.2f;
            }
            else if (tier == 2)
            {
                currentCount += 1;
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
                obj = AbilityVisualScale.CreatePlaceholder("FireballProjectile", projectileContainer,
                    PrimitiveType.Sphere, Vector3.one * 0.5f);
            }
            var p = obj.GetComponent<FireballProjectile>();
            if (p == null) p = obj.AddComponent<FireballProjectile>();
            return p;
        }

        private readonly System.Collections.Generic.List<Transform> targetBuffer = new System.Collections.Generic.List<Transform>(8);

        /// <summary>
        /// The enemies the next volley flies at: the nearest ones at least
        /// <see cref="FireballAbilityData.preferredMinTargetDistance"/> from the hero, else the nearest (22.4f).
        /// Returns how many; read them with <see cref="ChosenTarget"/>.
        /// </summary>
        public int ChooseTargets() => FindClosestTargets(currentRange, ProjectileData.targetLayer, currentCount,
            targetBuffer, ProjectileData.preferredMinTargetDistance);

        /// <summary>A target chosen by the last <see cref="ChooseTargets"/>.</summary>
        public Transform ChosenTarget(int index) =>
            index >= 0 && index < targetBuffer.Count ? targetBuffer[index] : null;

        protected override void Fire()
        {
            int foundCount = ChooseTargets();
            if (foundCount == 0) return;

            ProjectB.Elements.SurfaceShape fireShape = FireShape(out float fireRadius);

            for (int i = 0; i < currentCount; i++)
            {
                var p = projectilePool.Get() as FireballProjectile;
                if (p == null) continue;

                Transform chosenTarget = targetBuffer[i % foundCount];
                Vector3 offset = Random.insideUnitSphere * 0.2f;
                offset.y = 0;
                p.transform.position = transform.position + offset;
                
                p.InitializeFireball(
                    GetScaledDamage(currentDamage),
                    currentSpeed,
                    ReadoutRadius,
                    chosenTarget,
                    ProjectileData.targetLayer,
                    projectilePool,
                    eventBus,
                    runtimeStats,
                    heroAbilities,
                    runStatistics,
                    cachedAbilityId,
                    VisualScaleMultiplier,
                    Element);
                p.AttachElements(elemental);
                p.ConfigurePuddle(fireRadius, ProjectileData.firePuddleDuration, in fireShape);
            }
        }

        /// <summary>
        /// Sprint 21.18: the fire grows with the blast (modifiers, Overdrive, area) as more small fires, not one big one.
        /// </summary>
        private ProjectB.Elements.SurfaceShape FireShape(out float reach)
        {
            float growth = ProjectileData.explosionRadius > 0f ? ReadoutRadius / ProjectileData.explosionRadius : AreaMultiplier;
            return ProjectileData.firePuddleShape.GrownFor(ProjectileData.firePuddleRadius * growth, growth, out reach);
        }

        /// <summary>
        /// The small fires one blast of the current level leaves at <paramref name="position"/>, without a projectile
        /// (Visual Benchmark and tests). Returns the cells placed.
        /// </summary>
        public int SpillFireAt(Vector3 position)
        {
            ProjectB.Elements.SurfaceSystem surfaces = Surfaces;
            if (surfaces == null || ProjectileData.firePuddleRadius <= 0f || ProjectileData.firePuddleDuration <= 0f) return 0;
            ProjectB.Elements.SurfaceShape shape = FireShape(out float reach);
            return surfaces.Create(ProjectB.Elements.SurfaceType.Fire, position, reach, in shape,
                ProjectileData.firePuddleDuration, ProjectB.Elements.ElementOwner.Hero, cachedAbilityId);
        }
    }
}
