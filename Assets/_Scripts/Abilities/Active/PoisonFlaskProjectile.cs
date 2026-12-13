using System;
using UnityEngine;
using UnityEngine.Pool;

namespace ProjectB.Abilities
{
    public class PoisonFlaskProjectile : MonoBehaviour
    {
        internal const float MinFlightDuration = 0.05f;
        private Vector3 startPos;
        private Vector3 endPos;
        private float flightDuration;
        private float elapsed;
        private bool isReturned;
        private AbilityVisualScale visualSize;

        // Touches the transforms while the pool is built (see AbilityVisualScale.Bind).
        private void Awake() => visualSize.Bind(transform);

        private Action<Vector3> onLanded;
        private IObjectPool<PoisonFlaskProjectile> pool;

        public void Initialize(
            Vector3 startPos,
            Vector3 targetPos,
            float flightDuration,
            Action<Vector3> onLanded,
            IObjectPool<PoisonFlaskProjectile> pool,
            float visualScale = 1f)
        {
            this.startPos = startPos;
            this.endPos = new Vector3(targetPos.x, 0.05f, targetPos.z);
            this.flightDuration = Mathf.Max(MinFlightDuration, flightDuration);
            this.elapsed = 0f;
            this.onLanded = onLanded;
            this.pool = pool;
            this.isReturned = false;

            visualSize.Apply(transform, visualScale);
            transform.position = startPos;
        }

        private void Update()
        {
            if (isReturned || Time.deltaTime <= 0f) return;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / flightDuration);

            Vector3 pos = Vector3.Lerp(startPos, endPos, t);
            float arcHeight = 2.4f * 4f * t * (1f - t);
            pos.y += arcHeight;
            transform.position = pos;
            transform.Rotate(360f * Time.deltaTime, 180f * Time.deltaTime, 0f);

            if (t >= 1f)
            {
                Land();
            }
        }

        public void ForceLand()
        {
            if (isReturned) return;
            Land();
        }

        private void Land()
        {
            var cb = onLanded;
            onLanded = null;
            cb?.Invoke(endPos);
            ReturnToPool();
        }

        public void ReturnToPool()
        {
            if (isReturned) return;
            isReturned = true;

            if (pool != null)
            {
                pool.Release(this);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }
    }
}
