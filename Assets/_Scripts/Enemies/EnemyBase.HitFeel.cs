using ProjectB.Arena;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Visuals;
using Unity.Profiling;
using UnityEngine;

namespace ProjectB.Enemies
{
    public partial class EnemyBase
    {
        private static readonly ProfilerMarker KnockbackMarker = new("HitFeel.Knockback");
        private static readonly ProfilerMarker SquashMarker = new("HitFeel.Squash");
        private static readonly ProfilerMarker AttackMotionMarker = new("HitFeel.AttackMotion");

        private HitFeelConfig hitFeel;
        private HitFeelOptions hitFeelOptions;
        private Vector3 knockbackVelocity;
        private float knockbackSpeed;
        private float knockbackRemaining;
        private float impulseWindow;
        private bool scriptedKnockback;

        private Transform hitVisuals;
        private Vector3 hitVisualScale;
        private float squashRemaining;
        private float squashCooldown;
        private float squashAmplitude;

        // Attack motion (22.3f): the lunge and the windup lean move the model only; the windup stretch is folded into
        // the squash scale so the model's scale keeps one writer.
        private readonly EnemyAttackMotion attackMotion = new EnemyAttackMotion();
        private bool attackStretchApplied;

        public EnemyAttackMotion AttackMotion => attackMotion;

        /// <summary>Size of this enemy's attack motion; bosses animate their own rigs.</summary>
        protected float AttackMotionScale => IsBoss || enemyData == null ? 0f : enemyData.attackMotionScale;

        internal void SetAttackMotion(AttackMotionConfig config) => attackMotion.SetConfig(config);

        private bool CanBeKnockedBack => isAlive && !IsBoss && !isMiniBoss &&
            (this is not ChargerEnemy charger || charger.CurrentState != ChargerEnemy.ChargeState.Charging);

        internal void SetHitFeel(HitFeelConfig config, HitFeelOptions options)
        {
            hitFeel = config ?? HitFeelConfig.Default;
            hitFeelOptions = options ?? HitFeelOptions.Current;
        }

        private void ApplyHitKnockback(Vector3 source, float scale, EnemyTier tier)
        {
            if (!hitFeelOptions.EffectsEnabled || !CanBeKnockedBack || scale <= 0f) return;
            float mass = tier switch
            {
                EnemyTier.Fodder => hitFeel.fodderMass,
                EnemyTier.Heavy => hitFeel.heavyMass,
                _ => hitFeel.regularMass
            };
            AddKnockback(KnockbackDirection(source, transform.forward) *
                         (hitFeel.directSpeed * scale / Mathf.Max(0.01f, mass)), scripted: false);
        }

        private EnemyTier KnockbackTier => eliteArchetype == EliteArchetype.Juggernaut ||
            (this is SiegeGolemiteEnemy siege && siege.IsShellIntact)
            ? EnemyTier.Heavy : enemyData != null ? enemyData.tier : EnemyTier.Regular;

        private Vector3 KnockbackDirection(Vector3 source, Vector3 fallback)
        {
            Vector3 direction = transform.position - source;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f && heroBodyTransform != null)
            {
                direction = transform.position - heroBodyTransform.position;
                direction.y = 0f;
            }
            if (direction.sqrMagnitude < 0.0001f) direction = new Vector3(fallback.x, 0f, fallback.z);
            return direction.normalized;
        }

        /// <summary>Applies a scripted push measured in metres before the enemy's pull resistance.</summary>
        public bool ApplyKnockbackDistance(Vector3 source, float distance, Vector3 fallback)
        {
            if (hitFeelOptions == null || !hitFeelOptions.EffectsEnabled ||
                !CanBeKnockedBack || distance <= 0f || pullResistance <= 0f) return false;

            Vector3 direction = KnockbackDirection(source, fallback);
            if (direction == Vector3.zero) return false;
            AddKnockback(direction * (2f * distance * pullResistance / hitFeel.knockbackDuration), scripted: true);
            return true;
        }

        /// <summary>
        /// Pushes the enemy straight away from <paramref name="source"/> by <paramref name="distance"/> metres
        /// before its pull resistance, over at least <paramref name="duration"/> seconds (longer when the scripted
        /// speed cap would cut the distance short). Replaces any knockback in progress, so the enemy lands where the
        /// push says (Repulse Wave clears its circle).
        /// </summary>
        public bool PushAway(Vector3 source, float distance, float duration, Vector3 fallback)
        {
            if (hitFeelOptions == null || !hitFeelOptions.EffectsEnabled ||
                !CanBeKnockedBack || distance <= 0f || pullResistance <= 0f) return false;

            Vector3 direction = KnockbackDirection(source, fallback);
            if (direction == Vector3.zero) return false;
            float travel = distance * pullResistance;
            float time = Mathf.Max(Mathf.Max(duration, 0.01f), 2f * travel / Mathf.Max(0.01f, hitFeel.maxScriptedSpeed));
            impulseWindow = hitFeel.impulseInterval;
            knockbackRemaining = time;
            knockbackVelocity = direction * (2f * travel / time);
            knockbackSpeed = 2f * travel / time;
            scriptedKnockback = true;
            return true;
        }

        private void AddKnockback(Vector3 velocity, bool scripted)
        {
            if (impulseWindow <= 0f || (scripted && !scriptedKnockback))
            {
                impulseWindow = hitFeel.impulseInterval;
                knockbackRemaining = hitFeel.knockbackDuration;
            }
            if (scripted && !scriptedKnockback) knockbackVelocity = Vector3.zero;
            scriptedKnockback |= scripted;
            float cap = scriptedKnockback ? hitFeel.maxScriptedSpeed : hitFeel.maxHitSpeed;
            knockbackVelocity += velocity;
            knockbackSpeed = knockbackVelocity.magnitude;
            if (knockbackSpeed > cap)
            {
                knockbackVelocity *= cap / knockbackSpeed;
                knockbackSpeed = cap;
            }
        }

        protected float PursuitMoveSpeed => knockbackRemaining > 0f
            ? EffectiveMoveSpeed * (1f - Mathf.Clamp01(knockbackSpeed / hitFeel.pursuitSuppressionSpeed))
            : EffectiveMoveSpeed;

        private void TickKnockback(float dt)
        {
            impulseWindow -= dt;
            if (knockbackRemaining <= 0f) return;
            using var sample = KnockbackMarker.Auto();
            if (!hitFeelOptions.EffectsEnabled || !CanBeKnockedBack)
            {
                ClearKnockback();
                return;
            }

            // Integrate the linearly decaying speed exactly, including the final partial tick.
            float time = Mathf.Min(dt, knockbackRemaining);
            float fraction = time / knockbackRemaining;
            float length = knockbackSpeed * time * (1f - 0.5f * fraction);
            if (length > 0.00001f)
            {
                Vector3 direction = knockbackVelocity / knockbackSpeed;
                Transform body = transform;
                Vector3 position = body.position;
                float step = ClampKnockbackStep(position, direction, length, MovementObstacleGrid);
                if (step > 0f) body.position = position + direction * step;
                if (step < length - 0.00001f)
                {
                    // The obstacle has absorbed the impulse. Avoid repeated casts into its face.
                    ClearKnockback();
                    return;
                }
            }
            knockbackRemaining -= time;
            knockbackVelocity *= 1f - fraction;
            knockbackSpeed *= 1f - fraction;
            if (knockbackRemaining <= 0f) ClearKnockback();
        }

        internal float ClampKnockbackStep(Vector3 position, Vector3 direction, float length, ObstacleGrid grid)
        {
            float margin = hitFeel.obstacleMargin;
            if (grid != null) return grid.ClampStep(position, direction, length, margin);
            if (Physics.SphereCast(position + Vector3.up * 0.5f, Mathf.Max(0.01f, BodyRadius),
                direction, out RaycastHit hit, length + margin, ObstacleMask, QueryTriggerInteraction.Ignore))
                return Mathf.Max(0f, hit.distance - margin);
            return length;
        }

        private void ClearKnockback()
        {
            knockbackVelocity = Vector3.zero;
            knockbackSpeed = 0f;
            knockbackRemaining = 0f;
            scriptedKnockback = false;
        }

        private void TrySquash(bool critical)
        {
            if (hitVisuals == null || squashCooldown > 0f || !hitFeelOptions.EffectsEnabled) return;
            squashAmplitude = (critical ? hitFeel.critSquash : hitFeel.hitSquash) *
                              (IsBoss || isMiniBoss ? hitFeel.bossSquashScale : 1f);
            squashCooldown = hitFeel.squashInterval;
            squashRemaining = hitFeel.squashDuration;
            SetSquash(squashAmplitude);
        }

        private void TickSquash(float dt)
        {
            squashCooldown -= dt;
            if (squashRemaining <= 0f) return;
            using var sample = SquashMarker.Auto();
            squashRemaining -= dt;
            if (squashRemaining <= 0f || !hitFeelOptions.EffectsEnabled)
            {
                ResetSquash();
                return;
            }

            float progress = squashRemaining / hitFeel.squashDuration;
            float recovery = 1f - hitFeel.squashRecoveryStart;
            if (progress >= recovery)
            {
                float compression = (progress - recovery) / (1f - recovery);
                SetSquash(squashAmplitude * compression * compression * (3f - 2f * compression));
            }
            else
            {
                float stretch = progress / recovery;
                SetSquash(-squashAmplitude * hitFeel.squashOvershoot * 4f * stretch * (1f - stretch));
            }
        }

        private void SetSquash(float amount)
        {
            float stretch = attackMotion.HeightStretch;
            float y = (1f - amount) * (1f + stretch);
            float xz = 1f / Mathf.Sqrt(y);
            hitVisuals.localScale = new Vector3(hitVisualScale.x * xz, hitVisualScale.y * y, hitVisualScale.z * xz);
            attackStretchApplied = stretch > 0f;
        }

        private void ResetSquash()
        {
            if (hitVisuals != null) hitVisuals.localScale = hitVisualScale;
            squashRemaining = 0f;
            attackStretchApplied = false;
        }

        private void ResetHitFeel()
        {
            ClearKnockback();
            impulseWindow = 0f;
            squashCooldown = 0f;
            attackMotion.Stop();
            ResetSquash();
        }

        private void TickAttackMotion(float dt)
        {
            if (!attackMotion.IsPlaying && !attackStretchApplied) return;
            using var sample = AttackMotionMarker.Auto();
            if (attackMotion.IsPlaying)
            {
                // A frozen or stunned enemy stands still in its pose; the attack does not finish on its own.
                if (!isAlive || IsActionLocked) attackMotion.Stop();
                else attackMotion.Tick(dt);
            }
            // A running squash writes the scale itself, the stretch included.
            if (hitVisuals != null && squashRemaining <= 0f && (attackStretchApplied || attackMotion.HeightStretch > 0f))
                SetSquash(0f);
        }

        /// <summary>Drops the attack motion at once, for a pose that takes the model over (the orc's charge).</summary>
        protected void StopAttackMotion()
        {
            attackMotion.Stop();
            if (hitVisuals != null && squashRemaining <= 0f && attackStretchApplied) SetSquash(0f);
        }
    }
}
