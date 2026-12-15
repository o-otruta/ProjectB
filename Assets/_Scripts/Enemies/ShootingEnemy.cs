using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Data.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;

namespace ProjectB.Enemies
{
    public class ShootingEnemy : EnemyBase
    {
        private ShootingEnemyData shootingData;
        private EnemyProjectilePool sharedProjectilePool;
        private float nextFireTime;
        private bool wasInRange;
        // 22.3a3: seconds left of the windup before the shot (the Goblin Shooter's throw); below zero — not winding up.
        private float windupRemaining = -1f;

        protected override bool UsesFlankApproach => false;

        /// <summary>Raised when a shot actually spawns (never on an interrupted windup or blind hold); passes seconds until the next shot cooldown elapses.</summary>
        public event System.Action<float> ShotFired;

        /// <summary>Raised when the shooter is initialized for a new life (pool reuse).</summary>
        public event System.Action Initialized;

        /// <summary>The enemy stands winding up a shot (<see cref="ShootingEnemyData.windupSeconds"/>).</summary>
        public bool IsWindingUp => windupRemaining >= 0f;

        /// <summary>
        /// Element of the next shot (22.4i): the weapon's own (<see cref="EnemyWeaponData.element"/>). A shooter that picks
        /// the element when it fires (the goblin shaman, 22.3a4) overrides it.
        /// </summary>
        protected virtual Element ShotElement => EnemyWeaponData.ElementOf(shootingData != null ? shootingData.weaponData : null);

        public void SetProjectilePool(EnemyProjectilePool pool)
        {
            sharedProjectilePool = pool;
        }

        /// <summary>Walks at the hero like a melee enemy (the goblin shaman away from puddles, 22.3a4).</summary>
        protected void ChaseHero() => base.UpdateMovement();

        /// <summary>Bites on contact like a melee enemy (the goblin shaman away from puddles, 22.3a4).</summary>
        protected void ContactAttack() => base.UpdateAttack();

        /// <summary>Drops the shot being wound up without delaying the next one (the shaman left its puddle).</summary>
        protected void CancelShot()
        {
            windupRemaining = -1f;
            AttackMotion.Cancel();
        }

        public override void Initialize(EnemyData data, Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool, GameEventBus bus, float difficultyMultiplier = 1f, float damageDifficultyMultiplier = -1f)
        {
            base.Initialize(data, heroTarget, enemyPool, bus, difficultyMultiplier, damageDifficultyMultiplier);

            shootingData = data as ShootingEnemyData;
            nextFireTime = Time.time + RandomAttackDelay(); // Рассинхронизация
            wasInRange = false;
            windupRemaining = -1f;
            Initialized?.Invoke();
        }

        protected override void UpdateMovement()
        {
            // Стрелок останавливается на stopDistance
            if (shootingData == null) { base.UpdateMovement(); return; }

            Vector3 direction = (target.position - transform.position);
            direction.y = 0;
            float distSqr = direction.sqrMagnitude;
            float stopDist = shootingData.stopDistance;

            // Winding up a throw: stands and faces the hero.
            if (!IsWindingUp && distSqr > stopDist * stopDist)
            {
                // Далеко — идти к герою (используем базовую логику движения)
                base.UpdateMovement();
            }
            else if (direction.sqrMagnitude > 0.01f)
            {
                // В пределах дистанции — поворачиваемся лицом к герою, но не двигаемся
                transform.rotation = Quaternion.LookRotation(direction.normalized);
            }
        }

        protected override void UpdateAttack()
        {
            // Стрелок НЕ использует контактный урон — он стреляет
            if (shootingData == null || shootingData.weaponData == null)
            {
                base.UpdateAttack();
                return;
            }

            if (IsWindingUp)
            {
                TickWindup(Time.deltaTime);
                return;
            }

            Vector3 direction = (target.position - transform.position);
            direction.y = 0;
            float distSqr = direction.sqrMagnitude;
            float range = shootingData.weaponData.range;

            bool inRange = distSqr <= range * range;
            if (inRange && !wasInRange && Time.time >= nextFireTime)
            {
                // Стая входит в радиус одновременно, а перезарядка у всех уже прошла — без задержки был бы общий залп.
                nextFireTime = Time.time + RandomAttackDelay();
            }
            wasInRange = inRange;

            // Blinded by steam (Sprint 21.7): the shooter holds fire, the shot waits for clear sight.
            if (inRange && Time.time >= nextFireTime && !IsBlinded)
            {
                // The cooldown runs from the start of the windup, so the windup does not slow the rate of fire.
                nextFireTime = Time.time + JitterCooldown(shootingData.weaponData.attackCooldown, 0.1f);
                if (shootingData.windupSeconds > 0f)
                {
                    windupRemaining = shootingData.windupSeconds;
                    AttackMotion.BeginWindup(transform, target.position, shootingData.windupSeconds, AttackMotionScale);
                }
                else Fire();
            }
        }

        /// <summary>
        /// Runs the windup of a shot (22.3a3) and throws when it ends. A throw begun is thrown even if the hero steps out
        /// of range; steam that blinds the shooter meanwhile loses the throw.
        /// </summary>
        public void TickWindup(float deltaTime)
        {
            if (!isAlive || !IsWindingUp || deltaTime < 0f) return;
            windupRemaining -= deltaTime;
            if (windupRemaining > 0f) return;
            windupRemaining = -1f;
            if (IsBlinded)
            {
                AttackMotion.Cancel();
                return;
            }
            Fire();
            AttackMotion.Release();
        }

        /// <summary>Shock, Freeze or Stun (Sprint 21.7): the shot being lined up (or wound up) is lost and comes later.</summary>
        protected override void OnElementInterrupted()
        {
            windupRemaining = -1f;
            // A shock eases the model back; a freeze or stun drops it (EnemyBase.TickAttackMotion).
            AttackMotion.Cancel();
            nextFireTime = Mathf.Max(nextFireTime, Time.time + ElementCfg.shockInterruptDelay + RandomAttackDelay());
        }

        private void Fire()
        {
            if (sharedProjectilePool == null || target == null || shootingData == null || shootingData.weaponData == null)
            {
                return;
            }

            // Направление выстрела: в точку упреждения (позиция + скорость × время полёта × leadFactor) в плоскости XZ
            Vector3 aimPoint = GetLeadAimPoint(shootingData.weaponData.leadFactor, shootingData.weaponData.projectileSpeed);
            Vector3 shootDirection = aimPoint - transform.position;
            shootDirection.y = 0;
            if (shootDirection.sqrMagnitude > 0.001f)
            {
                shootDirection.Normalize();
            }
            else
            {
                shootDirection = transform.forward;
            }

            // Спавним на высоте цели (Y игрока), чуть впереди моба
            float shootHeight = target.position.y;
            Vector3 spawnPos = new Vector3(transform.position.x, shootHeight, transform.position.z) + shootDirection * 0.5f;

            int finalDamage = Mathf.Max(1, Mathf.RoundToInt(shootingData.weaponData.damage * currentDamageMultiplier));

            EnemyProjectile spawned = sharedProjectilePool.Spawn(
                shootingData.weaponData,
                spawnPos,
                shootDirection,
                finalDamage,
                target,
                targetDamageable,
                HeroDamageSourceId,
                ShotElement,
                fromBoss: IsBossOrMiniBoss);
            if (spawned != null)
            {
                float cooldown = nextFireTime > Time.time
                    ? nextFireTime - Time.time
                    : shootingData.weaponData.attackCooldown;
                ShotFired?.Invoke(cooldown);
            }
        }
    }
}
