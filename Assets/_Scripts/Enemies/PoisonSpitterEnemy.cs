using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Pool;

namespace ProjectB.Enemies
{
    /// <summary>A melee enemy that stops to spit a directional puddle of enemy poison when its spit is ready.</summary>
    public sealed class PoisonSpitterEnemy : EnemyBase
    {
        private const string SpitSourceId = "BloatedCorpse_Spit";

        private PoisonSpitterEnemyData spitterData;
        private float nextSpitTime;
        private float windupRemaining;
        private Vector3 spitDirection;
        private int telegraph;

        public bool IsWindingUp => windupRemaining > 0f;
        private Vector3 MouthOnGround => transform.position + spitDirection * spitterData.mouthOffset;

        public override void Initialize(EnemyData data, Transform heroTarget, IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus, float difficultyMultiplier = 1f, float damageDifficultyMultiplier = -1f)
        {
            base.Initialize(data, heroTarget, enemyPool, bus, difficultyMultiplier, damageDifficultyMultiplier);
            spitterData = data as PoisonSpitterEnemyData;
            windupRemaining = 0f;
            nextSpitTime = Time.time + RandomAttackDelay();
            groundFx?.Release(ref telegraph);
        }

        protected override void UpdateMovement()
        {
            if (!IsWindingUp) base.UpdateMovement();
        }

        protected override void UpdateAttack()
        {
            if (IsWindingUp) TickWindup(Time.deltaTime);
            else if (!TryBeginSpit()) base.UpdateAttack();
        }

        internal bool TryBeginSpit()
        {
            if (!isAlive || spitterData == null || target == null || IsTargetDead() || Time.time < nextSpitTime ||
                IsWindingUp || IsActionLocked || IsBlinded) return false;

            Vector3 aim = target.position - transform.position;
            aim.y = 0f;
            if (aim.sqrMagnitude > spitterData.spitRange * spitterData.spitRange) return false;

            spitDirection = aim.sqrMagnitude > 0.0001f ? aim.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(spitDirection);
            windupRemaining = Mathf.Max(0.01f, spitterData.windupSeconds);
            nextSpitTime = Time.time + spitterData.spitCooldown;
            AttackMotion.BeginWindup(transform, transform.position + spitDirection, windupRemaining,
                AttackMotionScale, secondary: true);
            telegraph = groundFx?.Spawn(new GroundFxRequest(transform, MouthOnGround, spitterData.puddleLength,
                GroundFxPalette.Danger, GroundFxMotion.Telegraph, windupRemaining)
            {
                Shape = GroundFxShape.Sector,
                AngleDegrees = spitterData.puddleShape.coneAngle,
                YawDegrees = Mathf.Atan2(spitDirection.x, spitDirection.z) * Mathf.Rad2Deg
            }) ?? 0;
            return true;
        }

        internal void TickWindup(float deltaTime)
        {
            if (!isAlive || !IsWindingUp || deltaTime <= 0f) return;
            groundFx?.Update(telegraph, MouthOnGround, spitterData.puddleLength);
            windupRemaining -= deltaTime;
            if (windupRemaining > 0f) return;
            if (IsBlinded)
            {
                CancelSpit();
                return;
            }

            nextSpitTime = Time.time + spitterData.spitCooldown;
            groundFx?.Impact(ref telegraph);
            AttackMotion.Release();
            Elemental?.Surfaces.CreateGrowingCone(SurfaceType.Poison, MouthOnGround, spitDirection,
                spitterData.puddleLength, in spitterData.puddleShape, spitterData.puddleGrowthSeconds,
                spitterData.puddleDuration, ElementOwner.Enemy, SpitSourceId);
        }

        protected override void OnElementInterrupted()
        {
            if (IsWindingUp) CancelSpit();
            nextSpitTime = Mathf.Max(nextSpitTime, Time.time + ElementCfg.shockInterruptDelay + RandomAttackDelay());
        }

        protected override void Die()
        {
            if (IsWindingUp) CancelSpit();
            base.Die();
        }

        public override void Despawn()
        {
            if (IsWindingUp) CancelSpit();
            base.Despawn();
        }

        private void CancelSpit()
        {
            windupRemaining = 0f;
            groundFx?.Release(ref telegraph);
            AttackMotion.Cancel();
        }
    }
}
