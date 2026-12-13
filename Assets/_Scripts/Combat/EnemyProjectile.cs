using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Combat
{
    /// <summary>
    /// An enemy shot. It flies straight in the plane of the hero and hits by a segment test in XZ. A thrown shot (the
    /// Goblin Shooter's stone, 22.3a3) also lifts its child model along an arc, <c>4h·t(1−t)</c> over the distance to
    /// where it passes the hero; the body and the hit test stay on the straight line, so the arc is only a look and the
    /// player sees honestly where the stone goes. After the arc the model rolls on at the base height.
    /// A shot with an element (22.4i) puts that element's status on the hero by the shared rules and touches the puddles
    /// and clouds where it lands — on the hero, in a wall or at the end of its flight — as the enemy's; it never spills
    /// new puddles. A physical shot goes the old way.
    /// </summary>
    public class EnemyProjectile : MonoBehaviour
    {
        private const float MAX_LIFETIME = 6f;
        private const float PROJECTILE_RADIUS = 0.25f;
        private const float HERO_HIT_RADIUS = 0.75f;
        private const float HERO_HIT_RADIUS_SQ = HERO_HIT_RADIUS * HERO_HIT_RADIUS;
        private const float MIN_ARC_DISTANCE = 1f;

        private static int obstacleLayerMask = -1;

        [Header("Arc (thrown shots)")]
        [Tooltip("Child model lifted along the arc; the body and the hit test do not move with it. Empty = no arc")]
        [SerializeField] private Transform arcModel;
        [Tooltip("Peak of the arc above the flight line, metres (0 = flies straight)")]
        [SerializeField, Min(0f)] private float arcHeight;

        private IObjectPool<EnemyProjectile> pool;
        private Transform heroTarget;
        private IDamageable heroDamageable;
        private Vector3 direction;
        private int damage;
        private float speed;
        private string sourceId;
        private Element element;
        private ElementalSystem elemental;
        private bool fromBoss;
        private bool isReturned;
        private float age;
        private float travelled;
        private float arcDistance;
        private Vector3 arcModelBase;
        private bool arcModelBaseCaptured;

        public Vector3 Direction => direction;
        public float Speed => speed;
        public bool IsActive => !isReturned && gameObject.activeInHierarchy;
        /// <summary>Element the shot carries (22.4i); None for a physical shot.</summary>
        public Element Element => element;
        /// <summary>Height of the model above the flight line now (0 without an arc).</summary>
        public float ArcOffset { get; private set; }
        /// <summary>Distance over which the arc rises and lands (to where the shot passes the hero at the throw).</summary>
        public float ArcDistance => arcDistance;
        public float ArcHeight => arcModel != null ? arcHeight : 0f;

        private static void EnsureLayerMasks()
        {
            if (obstacleLayerMask == -1)
            {
                int obstaclesLayer = LayerMask.NameToLayer("Obstacles");
                obstacleLayerMask = obstaclesLayer != -1 ? (1 << obstaclesLayer) : 0;
            }
        }

        public void Initialize(
            int damage,
            float speed,
            Vector3 shootDirection,
            IObjectPool<EnemyProjectile> projectilePool,
            Transform targetHero = null,
            IDamageable targetHeroDamageable = null,
            string sourceId = "EnemyProjectile",
            bool fromBoss = false)
        {
            Initialize(damage, speed, shootDirection, projectilePool, targetHero, targetHeroDamageable, sourceId,
                Element.None, null, fromBoss);
        }

        /// <summary>
        /// A shot carrying <paramref name="shotElement"/> (22.4i). <paramref name="elementalSystem"/> is the run's element
        /// system: through it the shot reaches the hero's statuses and the ground; without it an elemental shot hits as a
        /// plain one and touches nothing.
        /// </summary>
        public void Initialize(
            int damage,
            float speed,
            Vector3 shootDirection,
            IObjectPool<EnemyProjectile> projectilePool,
            Transform targetHero,
            IDamageable targetHeroDamageable,
            string sourceId,
            Element shotElement,
            ElementalSystem elementalSystem,
            bool fromBoss = false)
        {
            EnsureLayerMasks();
            this.damage = damage;
            this.speed = speed;
            this.pool = projectilePool;
            this.heroTarget = targetHero;
            this.heroDamageable = targetHeroDamageable != null
                ? targetHeroDamageable
                : (targetHero != null ? targetHero.GetComponent<IDamageable>() : null);
            this.sourceId = !string.IsNullOrEmpty(sourceId) ? sourceId : "EnemyProjectile";
            this.element = shotElement;
            this.elemental = shotElement != Element.None ? elementalSystem : null;
            this.fromBoss = fromBoss;
            this.isReturned = false;
            this.age = 0f;
            this.travelled = 0f;

            if (shootDirection.sqrMagnitude > 0.001f)
            {
                this.direction = shootDirection.normalized;
            }
            else
            {
                this.direction = transform.forward;
            }

            transform.rotation = Quaternion.LookRotation(this.direction);
            arcDistance = ResolveArcDistance();
            ApplyArc();
        }

        public void Initialize(int damage, float speed, Transform target, IObjectPool<EnemyProjectile> projectilePool)
        {
            Vector3 dir = transform.forward;
            if (target != null)
            {
                dir = target.position - transform.position;
                dir.y = 0f;
                dir = dir.sqrMagnitude < 0.001f ? transform.forward : dir.normalized;
            }
            Initialize(damage, speed, dir, projectilePool, target, null, "EnemyProjectile");
        }

        private void Update()
        {
            Advance(Time.deltaTime);
        }

        /// <summary>One step of the flight (the frame's <see cref="Update"/>; tests drive it with their own steps).</summary>
        public void Advance(float deltaTime)
        {
            if (isReturned || deltaTime <= 0f) return;

            age += deltaTime;
            if (age > MAX_LIFETIME)
            {
                Land(transform.position);
                ReturnToPool();
                return;
            }

            Vector3 currentPos = transform.position;
            float step = speed * deltaTime;

            // 1. Проверка попадания по герою по отрезку движения в XZ (0 вызовов PhysX)
            if (heroTarget != null && heroDamageable != null && !heroDamageable.IsDead)
            {
                if (IntersectsHeroSegmentXZ(currentPos, direction, step, heroTarget.position))
                {
                    HitHero();
                    Land(heroTarget.position);
                    ReturnToPool();
                    return;
                }
            }

            // 2. Проверка столкновения только со стенами/препятствиями
            if (obstacleLayerMask != 0 &&
                Physics.SphereCast(currentPos, PROJECTILE_RADIUS, direction, out RaycastHit hitInfo, step, obstacleLayerMask, QueryTriggerInteraction.Ignore))
            {
                transform.position = currentPos + direction * hitInfo.distance;
                Land(transform.position);
                ReturnToPool();
                return;
            }

            // 3. Прямолинейный полет
            transform.position = currentPos + direction * step;
            travelled += step;
            ApplyArc();
        }

        /// <summary>
        /// The hit on the hero. A shot with an element goes through the hero's statuses (22.4i): the status by the shared
        /// rules (elemental protection applies to it as to puddles), then the hit itself through armour and i-frames with
        /// the reaction's multiplier (Wet + lightning, Thermal Shock). A physical shot — or any shot without the run's
        /// hero statuses (the attract fight, tests) — is a plain hit, as before.
        /// </summary>
        private void HitHero()
        {
            HeroElementStatus status = elemental != null ? elemental.HeroStatus : null;
            if (status != null && ReferenceEquals(status.Hero, heroDamageable))
            {
                status.ApplyElementHit(element, damage, sourceId, fromBoss);
                return;
            }

            if (heroDamageable is HeroHealth heroHealth)
            {
                heroHealth.TakeDamage(damage, sourceId, fromBoss);
            }
            else
            {
                heroDamageable.TakeDamage(damage);
            }
        }

        /// <summary>Where a shot with an element lands it touches the puddles and clouds there, as the enemy's (22.4i).</summary>
        private void Land(Vector3 point)
        {
            if (elemental == null) return;
            ElementImbue.TouchAtImpact(elemental, element, point, ElementOwner.Enemy);
        }

        /// <summary>Where the straight flight passes closest to the hero: the arc lands there.</summary>
        private float ResolveArcDistance()
        {
            if (arcModel == null || arcHeight <= 0f || heroTarget == null) return MIN_ARC_DISTANCE;
            Vector3 toHero = heroTarget.position - transform.position;
            float along = toHero.x * direction.x + toHero.z * direction.z;
            return Mathf.Max(MIN_ARC_DISTANCE, along);
        }

        private void ApplyArc()
        {
            if (arcModel == null) return;
            if (!arcModelBaseCaptured)
            {
                arcModelBase = arcModel.localPosition;
                arcModelBaseCaptured = true;
            }
            float t = arcDistance > 0f ? travelled / arcDistance : 1f;
            ArcOffset = arcHeight > 0f && t < 1f ? 4f * arcHeight * t * (1f - t) : 0f;
            // The body only turns about Y, so local up is world up.
            arcModel.localPosition = new Vector3(arcModelBase.x, arcModelBase.y + ArcOffset, arcModelBase.z);
        }

        private static bool IntersectsHeroSegmentXZ(Vector3 start, Vector3 dir, float length, Vector3 heroPos)
        {
            float dx = dir.x * length;
            float dz = dir.z * length;
            float toHeroX = heroPos.x - start.x;
            float toHeroZ = heroPos.z - start.z;

            float segLenSq = dx * dx + dz * dz;
            float t = segLenSq > 0.00001f
                ? Mathf.Clamp01((toHeroX * dx + toHeroZ * dz) / segLenSq)
                : 0f;

            float closestX = start.x + dx * t;
            float closestZ = start.z + dz * t;
            float distX = heroPos.x - closestX;
            float distZ = heroPos.z - closestZ;
            return (distX * distX + distZ * distZ) <= HERO_HIT_RADIUS_SQ;
        }

        private void ReturnToPool()
        {
            if (isReturned) return;
            isReturned = true;
            if (pool != null) pool.Release(this);
            else gameObject.SetActive(false);
        }
    }
}
