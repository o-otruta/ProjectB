using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Mini Dragon: dragons follow the hero and breathe fire cones. Sprint 21.7d: flame hits touch the surfaces
    /// under the enemy with fire and now and then leave a small fire puddle there.
    /// </summary>
    public class MiniDragonAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 0.3f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentDragonCount, currentSearchRadius, isRange: true);

        private MiniDragonAbilityData DragonData => Data as MiniDragonAbilityData;

        private readonly List<DragonFollower> followers = new List<DragonFollower>();
        private readonly Collider[] hitBuffer = new Collider[128];

        private float currentDamage;
        private float currentCooldown;
        private float currentSearchRadius;
        private int currentDragonCount;

        private Transform dragonContainer;
        private IObjectPool<DragonFlameProjectile> flamePool;
        private Action<Vector3, float> flameHitHandler;
        private float nextBurnPuddleTime;

        public int ActiveDragonCount => followers.Count;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            if (DragonData != null)
            {
                currentDamage = DragonData.baseDamage;
                currentCooldown = DragonData.baseCooldown;
                currentSearchRadius = DragonData.searchRadius;
                currentDragonCount = Mathf.Max(1, DragonData.dragonCount);
            }

            flameHitHandler = (position, share) => HandleFlameHit(position, share);
            nextBurnPuddleTime = 0f;
            dragonContainer = new GameObject($"Dragons_{Data.id}").transform;
            dragonContainer.SetParent(null);

            InitializePool();
            SyncFollowers();
        }

        private void InitializePool()
        {
            flamePool = new ObjectPool<DragonFlameProjectile>(
                createFunc: CreateFlameInstance,
                actionOnGet: f => { if (f != null) f.gameObject.SetActive(true); },
                actionOnRelease: f => { if (f != null) f.gameObject.SetActive(false); },
                actionOnDestroy: f => { if (f != null) SafeDestroy(f.gameObject); },
                collectionCheck: true,
                defaultCapacity: 9,
                maxSize: 160);

            if (Application.isPlaying)
            {
                PrewarmPools(9);
            }
        }

        public override void PrewarmPools(int count = 0)
        {
            int targetCount = count > 0 ? count : 9;
            if (flamePool != null)
            {
                var temp = new DragonFlameProjectile[targetCount];
                for (int i = 0; i < targetCount; i++) temp[i] = flamePool.Get();
                for (int i = 0; i < targetCount; i++) if (temp[i] != null) flamePool.Release(temp[i]);
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private DragonFlameProjectile CreateFlameInstance()
        {
            if (DragonData != null && DragonData.flamePrefab != null)
            {
                GameObject flameObj = Instantiate(DragonData.flamePrefab, dragonContainer);
                flameObj.name = "DragonFlame";
                var renderers = flameObj.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                    {
                        renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        renderers[i].receiveShadows = false;
                    }
                }
                var existing = flameObj.GetComponent<DragonFlameProjectile>();
                return existing != null ? existing : flameObj.AddComponent<DragonFlameProjectile>();
            }

            var placeholder = AbilityVisualScale.CreatePlaceholder("DragonFlame", dragonContainer, PrimitiveType.Cube,
                new Vector3(0.28f, 0.28f, 0.42f), DragonData?.flameMaterial, receiveShadows: false);
            return placeholder.AddComponent<DragonFlameProjectile>();
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Count:
                    currentDragonCount = Mathf.Max(1, currentDragonCount + Mathf.RoundToInt(value));
                    SyncFollowers();
                    break;
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(0.3f, currentCooldown - value);
                    break;
                case ModifierType.Radius:
                    currentSearchRadius += value;
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentSearchRadius *= 1.2f;
                UpdateFollowerScales();
            }
            else if (tier == 2)
            {
                currentDragonCount += 1;
                SyncFollowers();
                UpdateFollowerScales();
            }
        }

        private void SyncFollowers()
        {
            if (dragonContainer == null) return;

            while (followers.Count > currentDragonCount)
            {
                DragonFollower last = followers[followers.Count - 1];
                if (last != null) SafeDestroy(last.gameObject);
                followers.RemoveAt(followers.Count - 1);
            }

            float followDist = DragonData != null ? DragonData.followDistance : 2f;
            float smooth = DragonData != null ? DragonData.followSmoothTime : 0.22f;
            Material mat = DragonData != null ? DragonData.dragonMaterial : null;

            for (int i = followers.Count; i < currentDragonCount; i++)
            {
                GameObject obj;
                if (DragonData != null && DragonData.followerPrefab != null)
                {
                    obj = Instantiate(DragonData.followerPrefab, dragonContainer);
                }
                else
                {
                    obj = new GameObject($"DragonWhelp_{i}");
                    obj.transform.SetParent(dragonContainer, false);
                }

                var follower = obj.GetComponent<DragonFollower>();
                if (follower == null) follower = obj.AddComponent<DragonFollower>();

                Vector3 offset = ComputeFollowOffset(i, currentDragonCount, followDist);
                follower.Initialize(transform, offset, smooth, i * 1.4f, mat);
                follower.SetVisualSize(VisualScaleMultiplier, OverdriveSizeMultiplier);
                followers.Add(follower);
            }

            for (int i = 0; i < followers.Count; i++)
            {
                if (followers[i] != null)
                {
                    followers[i].SetOffset(ComputeFollowOffset(i, followers.Count, followDist));
                }
            }
        }

        private void UpdateFollowerScales()
        {
            float visualScale = VisualScaleMultiplier;
            for (int i = 0; i < followers.Count; i++)
            {
                if (followers[i] != null)
                {
                    followers[i].SetVisualSize(visualScale, OverdriveSizeMultiplier);
                }
            }
        }

        private static Vector3 ComputeFollowOffset(int index, int totalCount, float distance)
        {
            if (totalCount <= 1)
            {
                return new Vector3(-distance * 0.7f, 0f, -distance * 0.7f);
            }

            float arcSpan = 140f;
            float startAngle = 180f - arcSpan * 0.5f;
            float angle = startAngle + (arcSpan / (totalCount - 1)) * index;
            float rad = angle * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * distance;
        }

        private void Update()
        {
            if (Data == null || flamePool == null || Time.deltaTime <= 0f) return;

            if (IsCooldownReady)
            {
                FireAllDragons();
                StartCooldown(FireInterval);
            }
        }

        public int FireAllDragons()
        {
            if (DragonData == null || flamePool == null || followers.Count == 0) return 0;

            const int pierce = 1;
            float flameScale = VisualScaleMultiplier;
            int totalFired = 0;
            for (int i = 0; i < followers.Count; i++)
            {
                DragonFollower dragon = followers[i];
                if (dragon == null) continue;

                Transform target = ChooseTarget(dragon.transform.position);
                if (target == null) continue;

                totalFired += dragon.FireCone(
                    target,
                    DragonData.coneProjectileCount,
                    DragonData.coneSpreadAngle,
                    DragonData.projectileSpeed,
                    GetScaledDamage(currentDamage),
                    DragonData.targetLayer,
                    runtimeStats,
                    flamePool,
                    pierce,
                    flameHitHandler,
                    runStatistics,
                    cachedAbilityId,
                    flameScale * VisualConfig.dragonFlameSize,
                    Element);
            }

            return totalFired;
        }

        /// <summary>
        /// A flame hit at <paramref name="position"/>: fire touches the surfaces there (explodes poison, lights tar,
        /// boils water into steam) and, at most every <see cref="MiniDragonAbilityData.burnPuddleInterval"/>, a
        /// small fire puddle is left under the enemy. Returns true when a puddle was placed.
        /// </summary>
        public bool HandleFlameHit(Vector3 position, float hitShare)
        {
            var d = DragonData;
            SurfaceSystem surfaces = Surfaces;
            if (d == null || surfaces == null || Element == Element.None) return false;

            bool spent = surfaces.Touch(Element, position, elemental.ReactionConfig.projectileTouchRadius, ElementOwner.Hero);
            if (spent || Element != Element.Fire || d.burnPuddleRadius <= 0f || d.burnPuddleDuration <= 0f) return false;
            if (Time.time < nextBurnPuddleTime) return false;

            nextBurnPuddleTime = Time.time + d.burnPuddleInterval;
            // Sprint 21.18: a burning spot under the enemy and embers round it; area bonuses add embers.
            SurfaceShape shape = d.burnPuddleShape.GrownFor(ScaleArea(d.burnPuddleRadius), AreaMultiplier, out float reach);
            return surfaces.Create(SurfaceType.Fire, position, reach, in shape, d.burnPuddleDuration,
                ElementOwner.Hero, cachedAbilityId) != 0;
        }

        /// <summary>
        /// The enemy a dragon at <paramref name="dragonPosition"/> breathes at: the nearest to it, preferring those at
        /// least <see cref="MiniDragonAbilityData.preferredMinTargetDistance"/> from the hero (22.4f); with none round
        /// the dragon, the same search round the hero. Null when no enemy is in range.
        /// </summary>
        public Transform ChooseTarget(Vector3 dragonPosition)
        {
            if (DragonData == null) return null;
            Transform target = FindClosestTarget(dragonPosition, currentSearchRadius, DragonData.targetLayer);
            return target != null ? target : FindClosestTarget(transform.position, currentSearchRadius, DragonData.targetLayer);
        }

        private Transform FindClosestTarget(Vector3 origin, float radius, LayerMask layer)
        {
            int found = Physics.OverlapSphereNonAlloc(origin, radius, hitBuffer, layer);
            if (found == 0) return null;

            Vector3 hero = transform.position;
            float preferred = DragonData != null ? DragonData.preferredMinTargetDistance : 0f;
            Transform best = null;
            float bestSqr = float.MaxValue;
            bool bestFar = false;

            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                if (!col.TryGetComponent<IDamageable>(out var dmg) ||
                    !CombatTargetFilter.IsValidAutoAimTarget(col, dmg, layer))
                {
                    continue;
                }

                Vector3 position = col.transform.position;
                float sqr = (position - origin).sqrMagnitude;
                bool far = AwayFromHeroAim.IsFar(position, hero, preferred);
                if (AwayFromHeroAim.BeatsNearer(far, sqr, bestFar, bestSqr))
                {
                    bestSqr = sqr;
                    bestFar = far;
                    best = col.transform;
                }
            }

            return best;
        }

        private void OnDestroy()
        {
            followers.Clear();
            flamePool?.Clear();
            if (dragonContainer != null)
            {
                SafeDestroy(dragonContainer.gameObject);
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
