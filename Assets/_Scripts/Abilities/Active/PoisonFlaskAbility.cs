using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Throws flasks at the nearest enemies. A landing flask splashes its damage over the puddle radius and leaves a
    /// poison surface (Sprint 21.7c): enemies in it are Poisoned, fire makes it explode, and the hero never takes
    /// damage from it.
    /// Sprint 21.7d: the same ability throws Tar Flask — <see cref="PoisonFlaskAbilityData.surfaceType"/> picks the
    /// puddle (tar slows, fire turns it into a wildfire), with a smaller splash, a flask cap and aim at the densest
    /// enemy groups.
    /// </summary>
    public class PoisonFlaskAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 0.35f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentFlaskCount, EffectivePuddleRadius);

        private PoisonFlaskAbilityData FlaskData => Data as PoisonFlaskAbilityData;

        private float currentDamage;
        private float currentCooldown;
        private float currentPuddleRadius;
        public float EffectivePuddleRadius => ScaleArea(currentPuddleRadius);
        /// <summary>Landing splash: its own radius (growing with the puddle cards), else the puddle radius.</summary>
        public float EffectiveSplashRadius => FlaskData != null && FlaskData.splashRadius > 0f
            ? ScaleArea(FlaskData.splashRadius * currentPuddleRadius / Mathf.Max(0.01f, FlaskData.puddleRadius))
            : EffectivePuddleRadius;
        public int CurrentFlaskCount => currentFlaskCount;
        public SurfaceType PuddleType => FlaskData != null ? FlaskData.surfaceType : SurfaceType.Poison;
        private float currentPuddleDuration;
        private int currentFlaskCount;
        private float currentThrowRange;

        private Transform zoneContainer;
        private IObjectPool<PoisonFlaskProjectile> flaskPool;
        private System.Action<Vector3> cachedLandCallback;

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly List<Transform> targetBuffer = new List<Transform>(8);
        private readonly Vector3[] densityCandidates = new Vector3[64];
        private readonly Vector3[] landingBuffer = new Vector3[24];

        public override void SimulateFrameTick()
        {
            Update();
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            if (FlaskData != null)
            {
                currentDamage = FlaskData.baseDamage;
                currentCooldown = FlaskData.baseCooldown;
                currentPuddleRadius = FlaskData.puddleRadius;
                currentPuddleDuration = FlaskData.puddleDuration;
                currentFlaskCount = CapFlasks(FlaskData.flaskCount);
                currentThrowRange = FlaskData.throwRange;
            }

            zoneContainer = new GameObject($"PoisonZones_{Data.id}").transform;
            zoneContainer.SetParent(null);
            cachedLandCallback = OnFlaskLanded;

            InitializePools();
        }

        private void InitializePools()
        {
            flaskPool = new ObjectPool<PoisonFlaskProjectile>(
                createFunc: CreateFlaskInstance,
                actionOnGet: f => { if (f != null) f.gameObject.SetActive(true); },
                actionOnRelease: f => { if (f != null) f.gameObject.SetActive(false); },
                actionOnDestroy: f => { if (f != null) SafeDestroy(f.gameObject); },
                collectionCheck: true,
                defaultCapacity: 4,
                maxSize: 48);

            if (Application.isPlaying)
            {
                PrewarmPools(4);
            }
        }

        public override void PrewarmPools(int count = 0)
        {
            int targetCount = count > 0 ? count : 4;
            if (flaskPool != null)
            {
                var tempFlasks = new PoisonFlaskProjectile[targetCount];
                for (int i = 0; i < targetCount; i++) tempFlasks[i] = flaskPool.Get();
                for (int i = 0; i < targetCount; i++) if (tempFlasks[i] != null) flaskPool.Release(tempFlasks[i]);
            }
        }

        private PoisonFlaskProjectile CreateFlaskInstance()
        {
            GameObject obj;
            if (FlaskData != null && FlaskData.flaskPrefab != null)
            {
                obj = Instantiate(FlaskData.flaskPrefab, zoneContainer);
            }
            else
            {
                obj = AbilityVisualScale.CreatePlaceholder("PoisonFlask", zoneContainer, PrimitiveType.Cube,
                    new Vector3(0.32f, 0.4f, 0.32f), FlaskData?.puddleMaterial);
            }

            var proj = obj.GetComponent<PoisonFlaskProjectile>();
            if (proj == null) proj = obj.AddComponent<PoisonFlaskProjectile>();
            return proj;
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Count:
                    currentFlaskCount = CapFlasks(currentFlaskCount + Mathf.RoundToInt(value));
                    break;
                case ModifierType.Area:
                case ModifierType.Radius:
                    currentPuddleRadius += value;
                    break;
                case ModifierType.Duration:
                    currentPuddleDuration += value;
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(0.35f, currentCooldown - value);
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentPuddleRadius *= 1.2f;
                currentThrowRange *= 1.15f;
            }
            else if (tier == 2)
            {
                currentFlaskCount = CapFlasks(currentFlaskCount + 1);
            }
        }

        private int CapFlasks(int count)
        {
            int cap = FlaskData != null && FlaskData.maxFlaskCount > 0 ? FlaskData.maxFlaskCount : int.MaxValue;
            return Mathf.Clamp(count, 1, cap);
        }

        private void Update()
        {
            if (Data == null || flaskPool == null || Time.deltaTime <= 0f) return;

            if (IsCooldownReady)
            {
                ThrowFlasks();
                StartCooldown(FireInterval);
            }
        }

        public int ThrowFlasks()
        {
            if (FlaskData == null || flaskPool == null) return 0;

            int found = ChooseLandingPoints();
            if (found == 0) return 0;

            Vector3 origin = transform.position + Vector3.up * 0.8f;
            float flight = FlaskData.flightDuration;

            for (int i = 0; i < currentFlaskCount; i++)
            {
                PoisonFlaskProjectile flask = flaskPool.Get();
                if (flask == null) continue;

                Vector3 landingPos = landingBuffer[i % found];
                if (i >= found)
                {
                    Vector2 jitter = Random.insideUnitCircle * 1.2f;
                    landingPos += new Vector3(jitter.x, 0f, jitter.y);
                }

                flask.Initialize(origin, landingPos, flight, cachedLandCallback, flaskPool, VisualScaleMultiplier);
            }

            return currentFlaskCount;
        }

        /// <summary>
        /// Landing points of the next throw (read them with <see cref="LandingPoint"/>): the densest enemy groups (Tar
        /// Flask) or the nearest enemies (Poison Flask), those at least
        /// <see cref="PoisonFlaskAbilityData.preferredMinTargetDistance"/> from the hero first (22.4f).
        /// </summary>
        public int ChooseLandingPoints() => FlaskData != null ? FindLandingPoints(currentFlaskCount) : 0;

        /// <summary>A landing point chosen by the last <see cref="ChooseLandingPoints"/>.</summary>
        public Vector3 LandingPoint(int index) => landingBuffer[Mathf.Clamp(index, 0, landingBuffer.Length - 1)];

        private int FindLandingPoints(int wanted)
        {
            wanted = Mathf.Clamp(wanted, 1, landingBuffer.Length);
            float preferred = FlaskData.preferredMinTargetDistance;
            if (FlaskData.aimAtDensestGroups)
            {
                return DensityTargeting.FindDensestGroups(transform.position, currentThrowRange, FlaskData.clusterRadius,
                    wanted, FlaskData.targetLayer, hitBuffer, densityCandidates, landingBuffer, preferred);
            }

            int found = FindClosestTargets(currentThrowRange, FlaskData.targetLayer, wanted, targetBuffer, preferred);
            int written = 0;
            for (int i = 0; i < found; i++)
            {
                if (targetBuffer[i] != null) landingBuffer[written++] = targetBuffer[i].position;
            }
            return written;
        }

        private void OnFlaskLanded(Vector3 position)
        {
            SpawnPuddleAt(position);
        }

        /// <summary>
        /// A flask lands: the splash hits every enemy in the puddle radius once, then the poison surface stays for
        /// the puddle duration. Returns the surface key, or 0 when there is no surface system (outside a run).
        /// </summary>
        public int SpawnPuddleAt(Vector3 position)
        {
            if (FlaskData == null) return 0;

            float radius = EffectivePuddleRadius;
            Splash(position, EffectiveSplashRadius);
            eventBus?.Publish(new AbilitySfxEvent(SfxType.PoisonSplash, 0.65f));

            SurfaceSystem surfaces = Surfaces;
            if (surfaces == null) return 0;
            // Sprint 21.18: a bigger flask flings more drops round a body that grows slowly, instead of one wide pool.
            float growth = FlaskData.puddleRadius > 0f ? radius / FlaskData.puddleRadius : AreaMultiplier;
            SurfaceShape shape = FlaskData.puddleShape.GrownFor(radius, growth, out float reach);
            return surfaces.Create(FlaskData.surfaceType, position, reach, in shape, currentPuddleDuration,
                ElementOwner.Hero, cachedAbilityId);
        }

        private void Splash(Vector3 position, float radius)
        {
            int found = Physics.OverlapSphereNonAlloc(position, radius, hitBuffer, FlaskData.targetLayer);
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent(out IDamageable target) || target.IsDead) continue;
                int damage = RollScaledDamage(currentDamage, out bool isCrit);
                DealDamage(target, damage, isCrit, isAoE: true, sourcePosition: position);
            }
        }

        private int FindClosestTargets(float searchRadius, LayerMask targetLayer, int maxTargets, List<Transform> results,
            float preferredMinDistance)
        {
            results.Clear();
            int targetsFound = Physics.OverlapSphereNonAlloc(transform.position, searchRadius, hitBuffer, targetLayer);
            if (targetsFound == 0) return 0;

            Vector3 origin = transform.position;
            int needed = Mathf.Min(maxTargets, targetsFound);

            for (int pick = 0; pick < needed; pick++)
            {
                Transform best = null;
                float bestSqr = float.MaxValue;
                bool bestFar = false;

                for (int i = 0; i < targetsFound; i++)
                {
                    Collider col = hitBuffer[i];
                    if (col == null) continue;
                    if (!col.TryGetComponent<IDamageable>(out var dmg) ||
                        !CombatTargetFilter.IsValidAutoAimTarget(col, dmg, targetLayer))
                    {
                        continue;
                    }

                    Transform cand = col.transform;
                    if (results.Contains(cand)) continue;

                    Vector3 position = cand.position;
                    float sqr = (position - origin).sqrMagnitude;
                    bool far = AwayFromHeroAim.IsFar(position, origin, preferredMinDistance);
                    if (AwayFromHeroAim.BeatsNearer(far, sqr, bestFar, bestSqr))
                    {
                        bestSqr = sqr;
                        bestFar = far;
                        best = cand;
                    }
                }

                if (best == null) break;
                results.Add(best);
            }

            return results.Count;
        }

        private void OnDestroy()
        {
            flaskPool?.Clear();
            if (zoneContainer != null)
            {
                SafeDestroy(zoneContainer.gameObject);
            }
        }

        private static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
