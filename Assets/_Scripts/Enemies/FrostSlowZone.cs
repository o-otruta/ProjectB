using System;
using UnityEngine;
using ProjectB.Visuals;
using UnityEngine.Pool;
using ProjectB.Combat;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Pooled ground frost zone spawned by Frost Wisp on death.
    /// Slows the hero while standing inside without allocating in Update.
    /// </summary>
    public class FrostSlowZone : MonoBehaviour
    {
        private float radius = 2.6f;
        private float remainingDuration;
        private float slowFactor = 0.55f;
        private float slowRefreshDuration = 0.35f;
        private float tickInterval = 0.15f;
        private float tickTimer;
        private Transform heroTarget;
        private ISlowable heroSlowable;
        private IObjectPool<FrostSlowZone> pool;
        private Action<FrostSlowZone> onReleasedCallback;
        private GroundFxSystem groundFx;
        private int groundHandle;
        private bool isReturned;

        public float Radius => radius;
        public float RemainingDuration => remainingDuration;
        public bool IsActive => !isReturned && remainingDuration > 0f;

        public void Initialize(
            Vector3 position,
            float radius,
            float duration,
            float slowFactor,
            float slowRefreshDuration,
            float tickInterval,
            Transform heroTarget,
            ISlowable heroSlowable,
            IObjectPool<FrostSlowZone> pool,
            GroundFxSystem groundFx,
            GroundFxPalette palette,
            Action<FrostSlowZone> onReleased = null)
        {
            this.groundFx?.Release(ref groundHandle);
            this.groundFx = groundFx;
            this.radius = Mathf.Max(0.5f, radius);
            remainingDuration = Mathf.Max(0.25f, duration);
            this.slowFactor = Mathf.Clamp(slowFactor, 0.25f, 0.95f);
            this.slowRefreshDuration = Mathf.Max(0.1f, slowRefreshDuration);
            this.tickInterval = Mathf.Max(0.05f, tickInterval);
            tickTimer = 0f;
            this.heroTarget = heroTarget;
            this.heroSlowable = heroSlowable;
            this.pool = pool;
            onReleasedCallback = onReleased;
            isReturned = false;

            transform.position = new Vector3(position.x, 0.03f, position.z);
            gameObject.SetActive(true);
            groundHandle = groundFx?.Spawn(new GroundFxRequest(transform, position, this.radius, palette,
                GroundFxMotion.Puddle, remainingDuration)) ?? 0;
            CheckAndApplySlow();
        }

        private void OnDisable() => groundFx?.Release(ref groundHandle);

        private void Update()
        {
            if (isReturned || Time.deltaTime <= 0f) return;
            TickZone(Time.deltaTime);
        }

        public bool TickZone(float deltaTime)
        {
            if (isReturned) return false;
            if (deltaTime < 0f) return true;

            remainingDuration -= deltaTime;
            if (remainingDuration <= 0f)
            {
                ForceExpire();
                return false;
            }

            tickTimer -= deltaTime;
            if (tickTimer <= 0f)
            {
                tickTimer = tickInterval;
                CheckAndApplySlow();
            }

            return true;
        }

        public void ForceExpire()
        {
            if (isReturned) return;
            isReturned = true;
            remainingDuration = 0f;
            groundFx?.Release(ref groundHandle);
            onReleasedCallback?.Invoke(this);

            if (pool != null)
            {
                pool.Release(this);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private void CheckAndApplySlow()
        {
            if (heroTarget == null || heroSlowable == null) return;

            Vector3 diff = heroTarget.position - transform.position;
            diff.y = 0f;
            if (diff.sqrMagnitude <= radius * radius)
            {
                heroSlowable.ApplySlow(slowFactor, slowRefreshDuration);
            }
        }
    }
}
