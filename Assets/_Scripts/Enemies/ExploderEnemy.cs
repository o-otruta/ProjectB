using UnityEngine;
using ProjectB.Visuals;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Suicide exploder enemy: stops near the hero, telegraphs a shrinking/growing danger ring,
    /// and detonates for AoE damage against both the hero and nearby enemies.
    /// Killing it before the fuse finishes cancels the explosion cleanly.
    /// </summary>
    public class ExploderEnemy : EnemyBase
    {
        private int groundHandle;

        private static readonly Color ArmingRedColor = new Color(1f, 0.18f, 0.12f, 1f);
        private static readonly Color ArmingFlashColor = new Color(1f, 0.9f, 0.85f, 1f);
        private static readonly Collider[] DetonateHitBuffer = new Collider[48];

        private ExploderEnemyData exploderData;
        private bool isArming;
        private float fuseElapsed;
        private float rearmTime;
        private bool hasDetonated;
        private readonly EnemyBase[] friendlyFireTargets = new EnemyBase[32];

        public bool IsArming => isArming;
        public float FuseProgress => exploderData != null && exploderData.fuseDuration > 0.001f
            ? Mathf.Clamp01(fuseElapsed / exploderData.fuseDuration)
            : 0f;

        public override void Initialize(
            EnemyData data,
            Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus,
            float difficultyMultiplier = 1f,
            float damageDifficultyMultiplier = -1f)
        {
            base.Initialize(data, heroTarget, enemyPool, bus, difficultyMultiplier, damageDifficultyMultiplier);

            exploderData = data as ExploderEnemyData;
            isArming = false;
            fuseElapsed = 0f;
            rearmTime = 0f;
            hasDetonated = false;

            groundFx?.Release(ref groundHandle);
        }

        protected override void RestoreBaseTint()
        {
            if (isArming)
            {
                ApplyTint(GetArmingTint());
                return;
            }
            base.RestoreBaseTint();
        }

        protected override void UpdateMovement()
        {
            if (isArming) return;
            base.UpdateMovement();
        }

        protected override void UpdateAttack()
        {
            if (exploderData == null)
            {
                base.UpdateAttack();
                return;
            }

            if (!isArming)
            {
                if (target == null || Time.time < rearmTime) return;
                Vector3 diff = target.position - transform.position;
                diff.y = 0f;
                float triggerDist = Mathf.Max(0.4f, exploderData.triggerDistance);
                if (diff.sqrMagnitude <= triggerDist * triggerDist)
                {
                    BeginArming();
                }
                return;
            }

            TickFuse(Time.deltaTime);
        }

        public void BeginArming()
        {
            if (!isAlive || isArming || hasDetonated) return;
            isArming = true;
            fuseElapsed = 0f;

            if (exploderData != null)
            {
                groundHandle = groundFx?.Spawn(new GroundFxRequest(transform, transform.position,
                    Mathf.Max(0.5f, exploderData.explosionRadius), GroundFxPalette.Danger, GroundFxMotion.Telegraph,
                    Mathf.Max(0.05f, exploderData.fuseDuration))) ?? 0;
            }

            ApplyTint(ArmingRedColor);
        }

        public void TickFuse(float deltaTime)
        {
            if (!isAlive || !isArming || hasDetonated || exploderData == null) return;

            fuseElapsed += Mathf.Max(0f, deltaTime);
            float duration = Mathf.Max(0.05f, exploderData.fuseDuration);
            float progress = Mathf.Clamp01(fuseElapsed / duration);

            groundFx?.Update(groundHandle, transform.position, Mathf.Max(0.5f, exploderData.explosionRadius));
            transform.localScale = baseLocalScale * activeScaleMultiplier * Mathf.Lerp(1f, 1.24f, progress);
            ApplyTint(GetArmingTint());

            if (fuseElapsed >= duration)
            {
                Detonate();
            }
        }

        public int Detonate()
        {
            if (!isAlive || hasDetonated || exploderData == null) return 0;

            hasDetonated = true;
            isArming = false;

            groundFx?.Impact(ref groundHandle);

            float radius = Mathf.Max(0.5f, exploderData.explosionRadius);
            float radiusSq = radius * radius;
            int baseExplosionDamage = Mathf.Max(1, Mathf.RoundToInt(exploderData.explosionDamage * currentDamageMultiplier));
            int damagedCount = 0;

            if (target != null && targetDamageable != null && !targetDamageable.IsDead)
            {
                Vector3 heroDiff = target.position - transform.position;
                heroDiff.y = 0f;
                if (heroDiff.sqrMagnitude <= radiusSq)
                {
                    if (targetDamageable is ProjectB.Player.HeroHealth heroHealth)
                    {
                        heroHealth.TakeDamage(baseExplosionDamage, HeroDamageSourceId);
                    }
                    else
                    {
                        targetDamageable.TakeDamage(baseExplosionDamage);
                    }
                    damagedCount++;
                }
            }

            if (exploderData.friendlyFireMultiplier > 0f)
            {
                int found = Physics.OverlapSphereNonAlloc(transform.position, radius, DetonateHitBuffer, EnemyMask);
                int targetCount = 0;
                for (int i = 0; i < found && targetCount < friendlyFireTargets.Length; i++)
                {
                    Collider col = DetonateHitBuffer[i];
                    if (col == null) continue;

                    EnemyBase ally = col.GetComponent<EnemyBase>();
                    if (ally == null) ally = col.GetComponentInParent<EnemyBase>();
                    if (ally == null || ally == this || ally.IsDead) continue;

                    Vector3 allyDiff = ally.transform.position - transform.position;
                    allyDiff.y = 0f;
                    if (allyDiff.sqrMagnitude > radiusSq) continue;

                    friendlyFireTargets[targetCount++] = ally;
                }

                int friendlyDamage = Mathf.Max(1, Mathf.RoundToInt(baseExplosionDamage * exploderData.friendlyFireMultiplier));
                for (int i = 0; i < targetCount; i++)
                {
                    EnemyBase ally = friendlyFireTargets[i];
                    friendlyFireTargets[i] = null;
                    if (ally != null && !ally.IsDead)
                    {
                        ally.TakeDamageFrom(friendlyDamage, false, transform.position, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale,
                            useSourceForMitigation: false);
                        damagedCount++;
                    }
                }
            }

            // Sprint 21.7d: the blast is enemy fire. It touches the surfaces around (boils water, melts ice) and can set
            // off the hero's poison — that explosion belongs to the hero and blows up the enemies around it.
            Elemental?.Surfaces.Touch(ProjectB.Elements.Element.Fire, transform.position, radius,
                ProjectB.Elements.ElementOwner.Enemy, baseExplosionDamage, baseExplosionDamage);

            eventBus?.Publish(new EnemyExplodedEvent(transform.position, radius));
            Die();
            return damagedCount;
        }

        /// <summary>Shock, Freeze or Stun (Sprint 21.7): the fuse goes out and the slime re-arms a little later.</summary>
        protected override void OnElementInterrupted()
        {
            rearmTime = Time.time + ElementCfg.shockInterruptDelay;
            if (!isArming || hasDetonated) return;
            isArming = false;
            fuseElapsed = 0f;
            groundFx?.Release(ref groundHandle);
            transform.localScale = baseLocalScale * activeScaleMultiplier;
            RefreshVisualState();
        }

        private Color GetArmingTint()
        {
            return (((int)(fuseElapsed * 14f)) & 1) == 0 ? ArmingRedColor : ArmingFlashColor;
        }

        protected override void Die()
        {
            isArming = false;
            groundFx?.Release(ref groundHandle);
            base.Die();
        }

        public override void Despawn()
        {
            isArming = false;
            groundFx?.Release(ref groundHandle);
            base.Despawn();
        }
    }
}
