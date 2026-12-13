using System.Collections.Generic;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Sprint 21.7d, Rain Cloud (Common, water). Every few seconds a cloud appears over the densest enemy group near the
    /// hero and rains. Every tick the enemies under it get Wet and take a little water damage, and a water puddle of
    /// the same radius lies under it, refreshed while it rains: rain boils fire puddles into steam and puts out
    /// burning enemies, lightning then stuns the wet, frost freezes them. From Overdrive (Lv 10) the cloud drifts
    /// after its group. Clouds are pooled.
    /// </summary>
    public class RainCloudAbility : ActiveAbility
    {
        private const int INITIAL_CLOUD_POOL = 9;
        private const int MAX_CANDIDATES = 64;
        private const float MinCooldown = 1f;

        private float FireInterval => GetEffectiveCooldown(currentCooldown, MinCooldown);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentCloudCount, EffectiveRadius);

        private RainCloudAbilityData CloudData => Data as RainCloudAbilityData;

        private readonly List<RainCloudEntity> clouds = new List<RainCloudEntity>(INITIAL_CLOUD_POOL);
        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly Vector3[] candidates = new Vector3[MAX_CANDIDATES];
        private Vector3[] groups = new Vector3[24];
        private Transform cloudRoot;

        private float currentDamage;
        private float currentCooldown;
        private float currentRadius;
        private float currentDuration;
        private int currentCloudCount;

        public float EffectiveRadius => ScaleArea(currentRadius);
        public float CurrentRainDuration => currentDuration;
        public int CurrentCloudCount => currentCloudCount;
        public int MaxCloudCount => CloudData != null && CloudData.maxCloudCount > 0 ? CloudData.maxCloudCount : int.MaxValue;
        /// <summary>Enemies the last rain tick soaked.</summary>
        public int LastSoakedCount { get; private set; }

        public int ActiveCloudCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < clouds.Count; i++) if (clouds[i] != null && clouds[i].IsActive) count++;
                return count;
            }
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            var d = CloudData;
            if (d != null)
            {
                currentDamage = d.baseDamage;
                currentCooldown = d.baseCooldown;
                currentRadius = d.rainRadius;
                currentDuration = d.rainDuration;
                currentCloudCount = Mathf.Clamp(d.cloudCount, 1, MaxCloudCount);
            }

            cloudRoot = new GameObject($"RainClouds_{Data.id}").transform;
            clouds.Clear();
            PrewarmPools();
        }

        public override void PrewarmPools(int count = 0)
        {
            if (cloudRoot == null) return;
            int casts = AbilityPool.OverlappingCasts(currentDuration, currentCooldown, MinCooldown);
            int capacity = Mathf.Max(INITIAL_CLOUD_POOL, Mathf.Max(count, currentCloudCount * casts));
            while (clouds.Count < capacity)
            {
                CreateCloud(clouds.Count);
            }
            if (groups.Length < currentCloudCount) System.Array.Resize(ref groups, currentCloudCount);
        }

        private RainCloudEntity CreateCloud(int index)
        {
            using var sample = AbilityPool.CreateMarker.Auto();
            var d = CloudData;
            GameObject go = d != null && d.cloudPrefab != null
                ? Instantiate(d.cloudPrefab, cloudRoot)
                : AbilityVisualScale.CreatePlaceholder($"RainCloud_{index}", cloudRoot, PrimitiveType.Sphere,
                    new Vector3(3.2f, 0.9f, 2.4f), receiveShadows: false);
            go.name = $"RainCloud_{index}";
            var cloud = go.GetComponent<RainCloudEntity>();
            if (cloud == null) cloud = go.AddComponent<RainCloudEntity>();
            cloud.CacheParts();
            cloud.Deactivate();
            clouds.Add(cloud);
            return cloud;
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(MinCooldown, currentCooldown - value);
                    PrewarmPools();
                    break;
                case ModifierType.Radius:
                case ModifierType.Area: currentRadius += value; break;
                case ModifierType.Duration:
                    currentDuration += value;
                    PrewarmPools();
                    break;
                case ModifierType.Count:
                    currentCloudCount = Mathf.Min(MaxCloudCount, currentCloudCount + Mathf.Max(1, Mathf.RoundToInt(value)));
                    PrewarmPools();
                    break;
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private void Update()
        {
            if (Data == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (IsCooldownReady)
            {
                Summon();
                StartCooldown(FireInterval);
            }

            StepClouds(dt);
        }

        /// <summary>
        /// Summons clouds over the densest enemy groups in range, those whose centre lies past
        /// <see cref="RainCloudAbilityData.preferredMinGroupDistance"/> rain radii from the hero first (22.4f).
        /// Returns how many appeared.
        /// </summary>
        public int Summon()
        {
            var d = CloudData;
            if (d == null) return 0;

            float radius = EffectiveRadius;
            int groupCount = DensityTargeting.FindDensestGroups(transform.position, d.searchRadius,
                Mathf.Max(d.clusterRadius, radius), currentCloudCount, d.targetLayer, hitBuffer, candidates, groups,
                d.preferredMinGroupDistance * radius);
            int summoned = 0;
            for (int g = 0; g < groupCount; g++)
            {
                if (SummonAt(groups[g]) == null) break;
                summoned++;
            }
            return summoned;
        }

        /// <summary>A cloud over <paramref name="ground"/>; it rains at once.</summary>
        public RainCloudEntity SummonAt(Vector3 ground)
        {
            var d = CloudData;
            RainCloudEntity cloud = FindFreeCloud();
            if (d == null || cloud == null) return null;

            float radius = EffectiveRadius;
            float growth = Mathf.Sqrt(radius / Mathf.Max(0.01f, d.rainRadius));
            cloud.Activate(ground, currentDuration, radius, d.cloudHeight, VisualScaleMultiplier * growth);
            RainTick(cloud);
            return cloud;
        }

        private RainCloudEntity FindFreeCloud()
        {
            for (int i = 0; i < clouds.Count; i++)
            {
                if (clouds[i] != null && !clouds[i].IsActive) return clouds[i];
            }
            return cloudRoot != null ? CreateCloud(clouds.Count) : null;
        }

        private void StepClouds(float dt)
        {
            var d = CloudData;
            float now = Time.time;
            bool follow = d != null && OverdriveTier >= 1 && d.followSpeed > 0f;
            for (int i = 0; i < clouds.Count; i++)
            {
                RainCloudEntity cloud = clouds[i];
                if (cloud == null || !cloud.IsActive) continue;

                cloud.Remaining -= dt;
                if (cloud.Remaining <= 0f)
                {
                    cloud.Deactivate();
                    continue;
                }

                if (follow)
                {
                    Vector3 to = cloud.FollowTarget - cloud.GroundPosition;
                    to.y = 0f;
                    float distance = to.magnitude;
                    if (distance > 0.05f)
                    {
                        cloud.Place(cloud.GroundPosition + to * (Mathf.Min(distance, d.followSpeed * dt) / distance));
                    }
                }

                cloud.Step(dt);
                if (now >= cloud.NextTickTime) RainTick(cloud);
            }
        }

        /// <summary>
        /// One rain tick: the puddle under the cloud is placed or refreshed (on fire it boils into steam), then every
        /// enemy under the cloud takes a water hit — Wet, burning put out. Returns enemies soaked.
        /// </summary>
        public int RainTick(RainCloudEntity cloud)
        {
            var d = CloudData;
            if (d == null || cloud == null || !cloud.IsActive) return 0;

            cloud.NextTickTime = Time.time + d.tickInterval;
            Vector3 center = cloud.GroundPosition;
            float radius = EffectiveRadius;
            cloud.SetRadius(radius);

            SurfaceSystem surfaces = Surfaces;
            if (surfaces != null)
            {
                // Sprint 21.18: an uneven blot round the middle of the cloud; a bigger cloud wets a wider patch, but
                // ticks no longer pour a full disc of its whole radius: every tick repeats the cloud's own blot.
                // Rain falls on the whole cloud, so fire anywhere under it goes out into steam, not only where the
                // water collects.
                surfaces.Touch(Element.Water, center, radius, ElementOwner.Hero);
                float growth = d.rainRadius > 0f ? radius / d.rainRadius : AreaMultiplier;
                SurfaceShape shape = d.puddleShape.GrownFor(radius, growth, out float reach);
                surfaces.CreateSeeded(SurfaceType.Water, center, reach, in shape, cloud.ShapeSeed, d.puddleDuration,
                    ElementOwner.Hero, cachedAbilityId);
            }

            // With Overdrive the cloud also looks a little past its edge, to drift after the group.
            bool follow = OverdriveTier >= 1 && d.followSpeed > 0f;
            float search = follow ? radius * 1.6f : radius;
            float radiusSqr = radius * radius;
            int found = Physics.OverlapSphereNonAlloc(center, search, hitBuffer, d.targetLayer);
            int soaked = 0;
            Vector3 sum = Vector3.zero;
            int counted = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var target) || target.IsDead) continue;

                Vector3 p = col.transform.position;
                sum += p;
                counted++;
                if (follow)
                {
                    Vector3 diff = p - center;
                    diff.y = 0f;
                    if (diff.sqrMagnitude > radiusSqr) continue;
                }

                int damage = RollScaledDamage(currentDamage, out bool isCrit);
                DealDamage(target, damage, isCrit, isAoE: true, sourcePosition: center, knockbackScale: 0f);
                soaked++;
            }

            if (follow && counted > 0) cloud.FollowTarget = sum / counted;
            LastSoakedCount = soaked;
            return soaked;
        }

        private void OnDestroy()
        {
            if (cloudRoot == null) return;
            if (Application.isPlaying) Destroy(cloudRoot.gameObject);
            else DestroyImmediate(cloudRoot.gameObject);
        }
    }
}
