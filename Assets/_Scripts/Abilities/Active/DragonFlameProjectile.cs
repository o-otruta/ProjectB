using System;
using UnityEngine;
using UnityEngine.Pool;

namespace ProjectB.Abilities
{
    public sealed class DragonFlameProjectile : MonoBehaviour
    {
        private Vector3 origin;
        private Vector3 landing;
        private float elapsed;
        private float duration;
        private float damage;
        private Action<Vector3, float> onLanded;
        private IObjectPool<DragonFlameProjectile> pool;
        private AbilityVisualScale visualSize;

        private void Awake() => visualSize.Bind(transform);

        public void Initialize(Vector3 start, Vector3 end, float travelTime, float rawDamage,
            Action<Vector3, float> onImpact, IObjectPool<DragonFlameProjectile> owner, float visualScale)
        {
            origin = start;
            landing = end;
            duration = travelTime;
            elapsed = 0f;
            damage = rawDamage;
            onLanded = onImpact;
            pool = owner;
            visualSize.Apply(transform, visualScale);
            transform.SetPositionAndRotation(start, Quaternion.LookRotation(end - start));
        }

        private void Update() => StepSimulation(Time.deltaTime);

        public void StepSimulation(float dt)
        {
            if (pool == null || dt <= 0f) return;

            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 next = Vector3.LerpUnclamped(origin, landing, t);
            next.y = Mathf.LerpUnclamped(origin.y, landing.y, t * t);
            Vector3 movement = next - transform.position;
            if (movement.sqrMagnitude > 0.000001f) transform.rotation = Quaternion.LookRotation(movement);
            transform.position = next;

            if (t < 1f) return;
            onLanded(landing, damage);
            ReturnToPool();
        }

        public void ReturnToPool()
        {
            if (pool == null) return;
            var owner = pool;
            pool = null;
            onLanded = null;
            owner.Release(this);
        }
    }
}
