using System.Collections.Generic;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine.Pool;

namespace ProjectB.Abilities
{
    public class LaserTurret : MonoBehaviour
    {
        private static readonly List<LaserTurret> activeTurrets = new List<LaserTurret>(16);
        public static IReadOnlyList<LaserTurret> ActiveTurrets => activeTurrets;

        [Header("References")]
        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField] private Transform firePoint;
        [SerializeField] private VoxelMeshAnimator meshAnimator;

        [Header("Aiming Settings")]
        [SerializeField] private float rotationSpeed = 720f;

        private float searchRadius;
        private float dps;
        private float lifetime;
        private LayerMask enemyLayer;
        private IObjectPool<LaserTurret> pool;
        private HeroRuntimeStats runtimeStats;
        private RunStatistics runStatistics;
        private string damageSourceId;
        private Element element;
        private int elementSource;
        private ElementalSystem elemental;
        private ElementTint tint;
        private float nextTouchTime;
        private SurfaceType dripType;
        private float dripInterval;
        private float dripRadius;
        private float dripDuration;
        private SurfaceShape dripShape;
        private float nextDripTime;
        private bool isReturned;
        private AbilityVisualScale visualSize;

        // Touches the transforms while the pool is built (see AbilityVisualScale.Bind).
        private void Awake() => visualSize.Bind(transform);

        private const float TARGET_SCAN_INTERVAL = 0.2f;

        private float spawnTime;
        private float nextScanTime;
        private Transform currentTarget;
        private IDamageable currentTargetDamageable;
        private readonly Collider[] hitBuffer = new Collider[128];

        public void Initialize(
            float searchRadius,
            float dps,
            float lifetime,
            LayerMask enemyLayer,
            IObjectPool<LaserTurret> pool,
            HeroRuntimeStats runtimeStats = null,
            RunStatistics runStatistics = null,
            string damageSourceId = "LaserTurret",
            float visualScale = 1f,
            AbilityVisualConfig visualConfig = null,
            Element element = Element.Fire,
            ElementalSystem elemental = null,
            Element defaultElement = Element.Fire)
        {
            this.elemental = elemental;
            nextTouchTime = 0f;
            dripType = SurfaceType.None;
            nextDripTime = 0f;
            visualSize.Apply(transform, Mathf.Max(0.5f, visualScale));

            this.searchRadius = searchRadius;
            this.dps = dps;
            this.lifetime = lifetime;
            this.enemyLayer = enemyLayer;
            this.pool = pool;
            this.runtimeStats = runtimeStats;
            this.runStatistics = runStatistics;
            this.damageSourceId = !string.IsNullOrEmpty(damageSourceId) ? damageSourceId : "LaserTurret";
            this.element = element;
            this.elementSource = ElementSource.FromId(this.damageSourceId);
            this.isReturned = false;

            spawnTime = Time.time;
            nextScanTime = 0f;
            currentTarget = null;
            currentTargetDamageable = null;
            accumulatedDamage = 0f;

            if (!activeTurrets.Contains(this))
            {
                activeTurrets.Add(this);
            }

            if (lineRenderer == null)
            {
                lineRenderer = GetComponent<LineRenderer>();
                if (lineRenderer == null)
                {
                    lineRenderer = gameObject.AddComponent<LineRenderer>();
                    lineRenderer.startWidth = 0.1f;
                    lineRenderer.endWidth = 0.1f;
                    Color beam = (visualConfig ?? AbilityVisualConfig.Default).turretBeam;
                    lineRenderer.startColor = beam;
                    lineRenderer.endColor = beam;
                }
            }
            lineRenderer.enabled = false;
            ApplyElementLook(element, defaultElement, visualConfig);

            if (meshAnimator == null)
            {
                meshAnimator = GetComponentInChildren<VoxelMeshAnimator>();
            }
            meshAnimator?.Stop();
        }

        private void OnDisable()
        {
            activeTurrets.Remove(this);
            currentTarget = null;
            currentTargetDamageable = null;
            accumulatedDamage = 0f;
            if (lineRenderer != null) lineRenderer.enabled = false;
            meshAnimator?.Stop();
        }

        private void OnDestroy()
        {
            activeTurrets.Remove(this);
        }

        private void Update()
        {
            if (isReturned || Time.deltaTime <= 0f) return;

            if (Time.time >= spawnTime + lifetime)
            {
                ReturnToPool();
                return;
            }

            FindTarget();

            if (currentTarget != null)
            {
                Vector3 targetPos = currentTarget.position;
                Vector3 targetDir = targetPos - transform.position;
                targetDir.y = 0;
                if (targetDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(targetDir);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
                }

                lineRenderer.enabled = true;
                Vector3 origin = firePoint != null ? firePoint.position : (transform.position + Vector3.up * 0.5f);
                lineRenderer.SetPosition(0, origin);
                lineRenderer.SetPosition(1, targetPos + Vector3.up * 0.5f);
                TouchAtBeamEnd(targetPos);
                DripAlongBeam(targetPos);

                meshAnimator?.Play();

                if (currentTargetDamageable != null && !currentTargetDamageable.IsDead)
                {
                    float effectiveDps = runtimeStats != null ? dps * runtimeStats.AbilityDamageMultiplier : dps;
                    accumulatedDamage += effectiveDps * Time.deltaTime;
                    if (accumulatedDamage >= 1f)
                    {
                        int baseDmg = Mathf.FloorToInt(accumulatedDamage);
                        accumulatedDamage -= baseDmg;
                        bool isCrit = false;
                        int finalDmg = runtimeStats != null
                            ? runtimeStats.RollDamage(baseDmg, out isCrit)
                            : baseDmg;

                        if (currentTargetDamageable is EnemyBase enemy)
                        {
                            int dealt = enemy.TakeDamageFrom(finalDmg, isCrit, transform.position, isAoE: false,
                                element: element, elementSource: elementSource);
                            if (dealt > 0) runStatistics?.RecordDamage(damageSourceId, dealt);
                        }
                        else
                        {
                            currentTargetDamageable.TakeDamage(finalDmg);
                        }
                    }
                }
                else
                {
                    currentTarget = null;
                    currentTargetDamageable = null;
                }
            }
            else
            {
                lineRenderer.enabled = false;
                accumulatedDamage = 0f;
                meshAnimator?.Stop();
            }
        }

        private float accumulatedDamage = 0f;

        /// <summary>Element of the beam: the turret's own (fire) or the puddle it stands on (Sprint 21.7d totem).</summary>
        public Element BeamElement => element;

        /// <summary>A beam of another element than the default takes its colour; the turret body is tinted to match.</summary>
        private void ApplyElementLook(Element beamElement, Element defaultElement, AbilityVisualConfig visualConfig)
        {
            bool own = beamElement == defaultElement;
            ElementConfig config = elemental != null ? elemental.ElementConfig : ElementConfig.Default;
            Color beam = own ? (visualConfig ?? AbilityVisualConfig.Default).turretBeam : config.GetElementColor(beamElement);
            if (lineRenderer != null)
            {
                lineRenderer.startColor = beam;
                lineRenderer.endColor = beam;
            }
            if (own && tint == null) return;
            tint ??= new ElementTint(gameObject);
            tint.Show(own ? Element.None : beamElement, config);
        }

        /// <summary>The end of the beam touches surfaces with its element, at most every <see cref="ReactionConfig.continuousTouchInterval"/>.</summary>
        private void TouchAtBeamEnd(Vector3 point)
        {
            if (elemental == null || element == Element.None || !elemental.HasEnvironment || Time.time < nextTouchTime) return;
            ReactionConfig rc = elemental.ReactionConfig;
            nextTouchTime = Time.time + rc.continuousTouchInterval;
            float potency = runtimeStats != null ? dps * runtimeStats.AbilityDamageMultiplier : dps;
            elemental.Surfaces.Touch(element, point, rc.projectileTouchRadius, ElementOwner.Hero, potency, potency);
        }

        /// <summary>
        /// Sprint 21.18: a beam that took a liquid (water, poison, tar) from the puddle under the turret drips it along
        /// its path. Fire, frost and current do not drip. Call after <see cref="Initialize"/>; 0 interval = never.
        /// </summary>
        public void ConfigureDrips(float interval, float radius, float duration, in SurfaceShape shape)
        {
            dripType = LiquidOf(element);
            dripInterval = interval;
            dripRadius = radius;
            dripDuration = duration;
            dripShape = shape;
            if (interval <= 0f || radius <= 0f || duration <= 0f) dripType = SurfaceType.None;
            nextDripTime = Time.time + interval;
        }

        /// <summary>Liquid the beam drips, if any.</summary>
        public SurfaceType DripType => dripType;

        private static SurfaceType LiquidOf(Element beam) => beam switch
        {
            Element.Water => SurfaceType.Water,
            Element.Poison => SurfaceType.Poison,
            Element.Tar => SurfaceType.Tar,
            _ => SurfaceType.None
        };

        private void DripAlongBeam(Vector3 target)
        {
            if (dripType == SurfaceType.None || elemental == null || !elemental.HasEnvironment || Time.time < nextDripTime) return;
            nextDripTime = Time.time + dripInterval;
            float potency = runtimeStats != null ? dps * runtimeStats.AbilityDamageMultiplier : dps;
            elemental.Surfaces.CreateTrail(dripType, transform.position, target, dripRadius, in dripShape, dripDuration,
                ElementOwner.Hero, potency, damageSourceId);
        }

        private void FindTarget()
        {
            if (currentTarget != null && currentTarget.gameObject.activeInHierarchy)
            {
                if ((currentTarget.position - transform.position).sqrMagnitude <= searchRadius * searchRadius &&
                    currentTargetDamageable != null && !currentTargetDamageable.IsDead)
                {
                    return;
                }
            }

            currentTarget = null;
            currentTargetDamageable = null;

            if (Time.time < nextScanTime) return;
            nextScanTime = Time.time + TARGET_SCAN_INTERVAL;

            int targetsFound = Physics.OverlapSphereNonAlloc(transform.position, searchRadius, hitBuffer, enemyLayer);
            if (targetsFound == 0) return;

            float minSqrDist = float.MaxValue;

            for (int i = 0; i < targetsFound; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                if (!col.TryGetComponent<IDamageable>(out var damageable) ||
                    !CombatTargetFilter.IsValidAutoAimTarget(col, damageable, enemyLayer))
                {
                    continue;
                }

                var target = col.transform;
                float sqrDist = (target.position - transform.position).sqrMagnitude;
                if (sqrDist < minSqrDist)
                {
                    minSqrDist = sqrDist;
                    currentTarget = target;
                    currentTargetDamageable = damageable;
                }
            }
        }

        public void Despawn()
        {
            ReturnToPool();
        }

        public void ReturnToPool()
        {
            if (isReturned) return;
            isReturned = true;
            activeTurrets.Remove(this);

            currentTarget = null;
            currentTargetDamageable = null;
            accumulatedDamage = 0f;
            if (lineRenderer != null) lineRenderer.enabled = false;
            meshAnimator?.Stop();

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
