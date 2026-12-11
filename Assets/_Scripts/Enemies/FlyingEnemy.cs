using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// An enemy that flies over ground obstacles (22.3a1): it heads for the hero with the flank approach of the walkers,
    /// but steers past nothing — trees, rocks and ruins stay under it. It stops at the hero's body like a walker and
    /// bites on contact. The Bat and the Frost Wisp fly this way.
    /// </summary>
    public class FlyingEnemy : EnemyBase
    {
        protected override void UpdateMovement()
        {
            if (target == null) return;

            Vector3 position = transform.position;
            Vector3 direction;
            if (IsStampeding)
            {
                direction = StampedeDirection;
                if (direction.sqrMagnitude <= 1e-5f) return;
            }
            else if (UsesFlankApproach && IsTargetingHero && Mathf.Abs(FlankAngleDeg) > 0.01f)
            {
                direction = ComputeFlankApproachDirection(position, target.position, FlankAngleDeg, FlankDirectRadius);
                if (direction.sqrMagnitude <= 1e-5f) return;
            }
            else
            {
                direction = target.position - position;
                direction.y = 0f;
                if (direction.sqrMagnitude <= 0.01f) return;
                direction.Normalize();
            }

            FlyAlong(position, direction, PursuitMoveSpeed * Time.deltaTime);
        }

        /// <summary>A step of up to <paramref name="distance"/> along <paramref name="direction"/> (normalized, XZ), straight over obstacles.</summary>
        protected void FlyAlong(Vector3 position, Vector3 direction, float distance)
        {
            float step = ClampStepToHeroBody(position, direction, distance);
            if (step > 0f) transform.position = position + direction * step;
            transform.rotation = Quaternion.LookRotation(direction);
        }
    }
}
