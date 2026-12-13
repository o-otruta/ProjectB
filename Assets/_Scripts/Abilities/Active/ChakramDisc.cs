using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Pooled ricocheting voxel disc fired by <see cref="BuzzsawChakramAbility"/>.
    /// Bounces between enemies without hitting the same target twice. Zero-GC.
    /// </summary>
    public class ChakramDisc : MonoBehaviour
    {
        internal const float MaxLifetime = 6f;
        private const float SPIN_DEGREES_PER_SECOND = 900f;
        private const int MAX_HISTORY = 32;

        private BuzzsawChakramAbility owner;
        private IObjectPool<ChakramDisc> pool;
        private Transform target;
        private IDamageable targetDamageable;
        private readonly EntityId[] hitHistory = new EntityId[MAX_HISTORY];
        private int hitCount;
        private float speed;
        private float damage;
        private int remainingRicochets;
        private float expireTime;
        private bool isReturned;
        private AbilityVisualScale visualSize;

        // Touches the transforms while the pool is built (see AbilityVisualScale.Bind).
        private void Awake() => visualSize.Bind(transform);

        internal void PrewarmElementTint() => tint ??= new ProjectB.Elements.ElementTint(gameObject);

        // Sprint 21.7d: the disc takes the element of puddles it flies through and keeps it on every ricochet.
        private ProjectB.Elements.ElementalSystem elemental;
        private ProjectB.Elements.Element element;
        private ProjectB.Elements.ElementTint tint;

        public ProjectB.Elements.Element Element => element;

        public int RemainingRicochets => remainingRicochets;
        public int HitCount => hitCount;
        public float Speed => speed;
        public float Damage => damage;
        public Transform Target => target;
        public bool IsActive => !isReturned;

        public void Launch(
            BuzzsawChakramAbility owner,
            IObjectPool<ChakramDisc> pool,
            Vector3 position,
            Transform firstTarget,
            float damage,
            float speed,
            int ricochets,
            float visualScale)
        {
            this.owner = owner;
            this.pool = pool;
            this.damage = damage;
            this.speed = speed;
            remainingRicochets = Mathf.Max(0, ricochets);
            hitCount = 0;
            isReturned = false;
            expireTime = Time.time + MaxLifetime;
            transform.position = position;
            visualSize.Apply(transform, Mathf.Max(0.2f, visualScale));
            SetTarget(firstTarget);
            elemental = null;
            element = ProjectB.Elements.Element.None;
            tint?.Show(ProjectB.Elements.Element.None, null);
        }

        /// <summary>Sprint 21.7d: connects the disc to the run's surfaces (imbue).</summary>
        public void AttachElements(ProjectB.Elements.ElementalSystem system) => elemental = system;

        /// <summary>Imbue check of this frame (exposed for tests).</summary>
        public void UpdateImbue() => UpdateImbue(transform.position);

        private void UpdateImbue(Vector3 from)
        {
            if (elemental == null || !elemental.HasEnvironment) return;
            Vector3 to = transform.position;
            ProjectB.Elements.Element next = from == to
                ? ProjectB.Elements.ElementImbue.Resolve(elemental, to, element)
                : ProjectB.Elements.ElementImbue.ResolveAlongPath(elemental, from, to, element);
            if (next == element) return;
            element = next;
            tint ??= new ProjectB.Elements.ElementTint(gameObject);
            tint.Show(next, elemental.ElementConfig);
        }

        public void ExcludeTarget(Transform t)
        {
            if (t == null || hitCount >= MAX_HISTORY) return;
            hitHistory[hitCount++] = t.gameObject.GetEntityId();
        }

        public bool HasHit(Transform t)
        {
            if (t == null) return false;
            EntityId id = t.gameObject.GetEntityId();
            for (int i = 0; i < hitCount; i++)
            {
                if (hitHistory[i] == id) return true;
            }
            return false;
        }

        private void SetTarget(Transform t)
        {
            target = t;
            targetDamageable = t != null ? t.GetComponent<IDamageable>() : null;
        }

        private void Update()
        {
            StepSimulation(Time.deltaTime);
        }

        public void StepSimulation(float dt)
        {
            if (isReturned || dt <= 0f) return;

            transform.Rotate(0f, SPIN_DEGREES_PER_SECOND * dt, 0f, Space.World);

            if (Time.time >= expireTime)
            {
                ReturnToPool();
                return;
            }

            if (target == null || !target.gameObject.activeInHierarchy || (targetDamageable != null && targetDamageable.IsDead))
            {
                if (!Retarget())
                {
                    ReturnToPool();
                }
                return;
            }

            Vector3 from = transform.position;
            Vector3 targetPos = target.position;
            targetPos.y = from.y;
            Vector3 toTarget = targetPos - from;
            float step = speed * dt;
            float hitRadius = owner != null ? owner.HitRadius : 0.55f;

            if (toTarget.sqrMagnitude <= (step + hitRadius) * (step + hitRadius))
            {
                transform.position = targetPos;
                UpdateImbue(from);
                ResolveHit();
                return;
            }

            transform.position = from + toTarget.normalized * step;
            UpdateImbue(from);
        }

        /// <summary>Applies the hit on the current target and bounces (exposed for tests).</summary>
        public void ResolveHit()
        {
            if (isReturned) return;

            Transform hitTarget = target;
            ExcludeTarget(hitTarget);

            if (owner != null && targetDamageable != null && !targetDamageable.IsDead)
            {
                owner.HandleDiscHit(this, targetDamageable, transform.position);
            }

            if (isReturned) return;

            if (remainingRicochets <= 0 || !Retarget())
            {
                ReturnToPool();
                return;
            }

            remainingRicochets--;
        }

        private bool Retarget()
        {
            if (owner == null) return false;
            Transform next = owner.FindRicochetTarget(transform.position, this);
            if (next == null) return false;
            SetTarget(next);
            return true;
        }

        public void ReturnToPool()
        {
            if (isReturned) return;
            isReturned = true;
            target = null;
            targetDamageable = null;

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
