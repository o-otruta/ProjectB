using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Abilities
{
    public class AbilityProjectile : MonoBehaviour
    {
        protected IObjectPool<AbilityProjectile> pool;
        protected Transform target;
        protected IDamageable targetDamageable;
        protected float damage;
        protected float speed;
        protected LayerMask enemyLayer;
        protected HeroRuntimeStats runtimeStats;
        protected RunStatistics runStatistics;
        protected string sourceId;
        /// <summary>Sprint 21.7: element of this projectile's hits and its owner as an element source.</summary>
        protected Element element;
        protected int elementSource;
        /// <summary>Sprint 21.7d: surfaces and clouds of the run (imbue, impact touch, puddles). Null outside a run.</summary>
        protected ElementalSystem elemental;
        /// <summary>Physical projectiles take the element of puddles they fly through.</summary>
        protected bool canImbue;
        private ElementTint tint;

        /// <summary>Element of this projectile's hits right now (its own, or picked up from a puddle).</summary>
        public Element CurrentElement => element;
        protected bool isReturned;
        protected float spawnTime;
        internal const float MaxLifetime = 8f;

        protected Vector3 lastMoveDir = Vector3.forward;
        private AbilityVisualScale visualSize;

        // Touches the transforms while the pool is built (see AbilityVisualScale.Bind).
        private void Awake() => visualSize.Bind(transform);

        internal void PrewarmElementTint()
        {
            visualSize.Bind(transform);
            tint ??= new ElementTint(gameObject);
        }

        public virtual void Initialize(
            float damage,
            float speed,
            Transform target,
            LayerMask enemyLayer,
            IObjectPool<AbilityProjectile> pool,
            HeroRuntimeStats runtimeStats = null)
        {
            visualSize.Apply(transform, 1f);

            this.damage = damage;
            this.speed = speed;
            this.target = target;
            this.targetDamageable = target != null ? target.GetComponent<IDamageable>() : null;
            this.enemyLayer = enemyLayer;
            this.pool = pool;
            this.runtimeStats = runtimeStats;
            this.isReturned = false;
            this.spawnTime = Time.time;

            this.runStatistics = null;
            this.sourceId = null;
            this.element = Element.None;
            this.elementSource = ElementSource.None;
            ResetElementState();
            this.lastMoveDir = target != null
                ? (target.position - transform.position).normalized
                : transform.forward;
            if (this.lastMoveDir.sqrMagnitude < 0.0001f) this.lastMoveDir = Vector3.forward;
        }

        public void ConfigureCombatContext(
            RunStatistics runStatistics,
            string sourceId,
            float visualScale = 1f,
            Element element = Element.None)
        {
            this.runStatistics = runStatistics;
            this.sourceId = sourceId;
            SetElementContext(sourceId, element);
            SetVisualSize(visualScale);
        }

        /// <summary>Sprint 21.7: the projectile hits with <paramref name="hitElement"/> as its owner (<paramref name="ownerId"/>).</summary>
        protected void SetElementContext(string ownerId, Element hitElement)
        {
            element = hitElement;
            elementSource = ElementSource.FromId(ownerId);
        }

        protected void SetVisualSize(float scale) => visualSize.Apply(transform, Mathf.Max(0.5f, scale));

        /// <summary>
        /// Sprint 21.7d: connects the projectile to the run's surfaces. Call after the element is set: a physical
        /// projectile then picks up the element of puddles it flies through and touches surfaces where it hits.
        /// </summary>
        public void AttachElements(ElementalSystem system)
        {
            elemental = system;
            canImbue = system != null && element == Element.None;
        }

        protected void ResetElementState()
        {
            elemental = null;
            canImbue = false;
            tint?.Show(Element.None, null);
        }

        /// <summary>Imbue check of this frame: the projectile takes the element of the puddle under it.</summary>
        public void UpdateImbue() => UpdateImbue(transform.position);

        protected void UpdateImbue(Vector3 from)
        {
            if (!canImbue || elemental == null || !elemental.HasEnvironment) return;
            Vector3 to = transform.position;
            Element next = from == to
                ? ElementImbue.Resolve(elemental, to, element)
                : ElementImbue.ResolveAlongPath(elemental, from, to, element);
            if (next == element) return;
            element = next;
            tint ??= new ElementTint(gameObject);
            tint.Show(next, elemental.ElementConfig);
        }

        /// <summary>A projectile carrying an element touches the surfaces where it hits.</summary>
        protected void TouchAtImpact(Vector3 position) =>
            ElementImbue.TouchAtImpact(elemental, element, position);

        protected virtual void Update()
        {
            StepSimulation(Time.deltaTime);
        }

        public virtual void StepSimulation(float dt)
        {
            if (isReturned || dt <= 0f) return;

            if (Time.time > spawnTime + MaxLifetime)
            {
                ReturnToPool();
                return;
            }

            if (target == null || !target.gameObject.activeInHierarchy || (targetDamageable != null && targetDamageable.IsDead))
            {
                ReturnToPool();
                return;
            }

            Vector3 from = transform.position;
            Vector3 toTarget = target.position - from;
            float distanceThisFrame = speed * dt;

            if (toTarget.sqrMagnitude > 0.0001f)
            {
                lastMoveDir = toTarget.normalized;
            }

            if (toTarget.sqrMagnitude <= distanceThisFrame * distanceThisFrame)
            {
                transform.position = target.position;
                UpdateImbue(from);
                HitTarget();
                return;
            }

            transform.position += lastMoveDir * distanceThisFrame;
            transform.rotation = Quaternion.LookRotation(lastMoveDir);
            UpdateImbue(from);
        }

        protected virtual void HitTarget()
        {
            if (targetDamageable != null && !targetDamageable.IsDead)
            {
                int finalDamage = RollHitDamage(damage, out bool isCrit);
                DamageTarget(finalDamage, isCrit);
            }

            ReturnToPool();
        }

        protected void DamageTarget(int finalDamage, bool isCrit)
        {
            int dealt = DealDamage(targetDamageable, finalDamage, isCrit, transform.position - lastMoveDir * 2f, isAoE: false);
            if (targetDamageable is EnemyBase && !string.IsNullOrEmpty(sourceId) && dealt > 0)
            {
                runStatistics?.RecordDamage(sourceId, dealt);
            }
            TouchAtImpact(transform.position);
        }

        protected int RollHitDamage(float rawDamage, out bool isCrit)
        {
            if (runtimeStats != null)
            {
                return runtimeStats.RollDamage(rawDamage, out isCrit);
            }
            isCrit = false;
            return Mathf.RoundToInt(rawDamage);
        }

        protected int DealDamage(IDamageable victim, int finalDamage, bool isCrit, Vector3? sourcePosition = null,
            bool isAoE = false, float? knockbackScale = null)
        {
            if (victim == null || victim.IsDead || finalDamage <= 0) return 0;
            if (victim is EnemyBase enemy)
            {
                Vector3 origin = sourcePosition ?? enemy.transform.position - Vector3.forward;
                return enemy.TakeDamageFrom(finalDamage, isCrit, origin, isAoE, knockbackScale,
                    element: element, elementSource: elementSource);
            }

            victim.TakeDamage(finalDamage);
            return finalDamage;
        }

        public virtual void ReturnToPool()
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
