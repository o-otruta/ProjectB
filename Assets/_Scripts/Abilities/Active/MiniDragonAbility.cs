using System;
using System.Collections.Generic;
using ProjectB.Combat;
using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Abilities
{
    public class MiniDragonAbility : ActiveAbility
    {
        private const float MinCooldown = 0.3f;
        private float FireInterval => GetEffectiveCooldown(currentCooldown, MinCooldown);
        public override AbilityReadout Readout =>
            new AbilityReadout(currentDamage > 0f ? GetScaledDamage(currentDamage) : null, FireInterval,
                currentDragonCount, currentSearchRadius, isRange: true);

        private MiniDragonAbilityData DragonData => (MiniDragonAbilityData)Data;

        private readonly List<DragonFollower> followers = new();
        private readonly Collider[] targetBuffer = new Collider[512];
        private readonly Collider[] impactBuffer = new Collider[128];
        private readonly DropTarget[] targets = new DropTarget[512];

        private struct DropTarget
        {
            public Transform Transform;
            public Vector3 Position;
            public float DistanceToHeroSquared;
            public bool IsFar;
            public bool Claimed;
        }

        private float currentDamage;
        private float currentCooldown;
        private float currentSearchRadius;
        private int currentDragonCount;

        private Transform dragonContainer;
        private AbilityPool<DragonFlameProjectile> flamePool;
        private Action<Vector3, float> onFlameLanded;

        public int ActiveDragonCount => followers.Count;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            currentDamage = DragonData.baseDamage;
            currentCooldown = DragonData.baseCooldown;
            currentSearchRadius = DragonData.searchRadius;
            currentDragonCount = Mathf.Max(1, DragonData.dragonCount);

            onFlameLanded = ResolveImpact;
            dragonContainer = new GameObject($"Dragons_{Data.id}").transform;
            flamePool = new AbilityPool<DragonFlameProjectile>(CreateFlameInstance);
            PrewarmPools();
            SyncFollowers();
        }

        public override void PrewarmPools(int count = 0)
        {
            if (flamePool == null) return;
            int casts = AbilityPool.OverlappingCasts(DragonData.maxDropDuration, currentCooldown, MinCooldown);
            flamePool.EnsureCapacity(Mathf.Max(count, currentDragonCount * casts));
        }

        public override void SimulateFrameTick() => Update();

        private DragonFlameProjectile CreateFlameInstance()
        {
            if (DragonData.flamePrefab != null)
            {
                GameObject flameObj = Instantiate(DragonData.flamePrefab, dragonContainer);
                flameObj.name = "DragonFireDrop";
                var renderers = flameObj.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderers[i].receiveShadows = false;
                }
                var existing = flameObj.GetComponent<DragonFlameProjectile>();
                return existing != null ? existing : flameObj.AddComponent<DragonFlameProjectile>();
            }

            var placeholder = AbilityVisualScale.CreatePlaceholder("DragonFireDrop", dragonContainer, PrimitiveType.Cube,
                new Vector3(0.28f, 0.28f, 0.42f), DragonData.flameMaterial, receiveShadows: false);
            return placeholder.AddComponent<DragonFlameProjectile>();
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Count:
                    currentDragonCount = Mathf.Max(1, currentDragonCount + Mathf.RoundToInt(value));
                    SyncFollowers();
                    PrewarmPools();
                    break;
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(MinCooldown, currentCooldown - value);
                    PrewarmPools();
                    break;
                case ModifierType.Radius:
                    currentSearchRadius += value;
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1) currentSearchRadius *= 1.2f;
            else if (tier == 2)
            {
                currentDragonCount++;
                SyncFollowers();
                PrewarmPools();
            }

            for (int i = 0; i < followers.Count; i++)
                followers[i].SetVisualSize(VisualScaleMultiplier, OverdriveSizeMultiplier);
        }

        private void SyncFollowers()
        {
            while (followers.Count > currentDragonCount)
            {
                int last = followers.Count - 1;
                DestroyObject(followers[last].gameObject);
                followers.RemoveAt(last);
            }

            for (int i = followers.Count; i < currentDragonCount; i++)
            {
                GameObject obj;
                if (DragonData.followerPrefab != null)
                    obj = Instantiate(DragonData.followerPrefab, dragonContainer);
                else
                {
                    obj = new GameObject($"DragonWhelp_{i}");
                    obj.transform.SetParent(dragonContainer, false);
                }

                if (!obj.TryGetComponent(out DragonFollower follower))
                    follower = obj.AddComponent<DragonFollower>();

                follower.Initialize(transform, DragonData, i);
                follower.SetVisualSize(VisualScaleMultiplier, OverdriveSizeMultiplier);
                followers.Add(follower);
            }
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f || !IsCooldownReady) return;
            if (FireAllDragons() > 0) StartCooldown(FireInterval);
            else DelayActivationRetry(0.2f);
        }

        public int FireAllDragons()
        {
            if (Data == null || flamePool == null || followers.Count == 0) return 0;

            Vector3 hero = transform.position;
            float patrolReach = 0f;
            foreach (DragonFollower dragon in followers)
                patrolReach = Mathf.Max(patrolReach, GroundDistanceSquared(hero, dragon.DropOrigin));
            int found = GatherTargets(hero, currentSearchRadius + Mathf.Sqrt(patrolReach));
            int fired = 0;

            foreach (DragonFollower dragon in followers)
            {
                Vector3 origin = dragon.DropOrigin;
                int index = FindBestTarget(origin, found);
                if (index < 0) continue;

                ref DropTarget target = ref targets[index];
                target.Claimed = true;
                Vector3 landing = target.Position;
                landing.y = 0f;
                float distance = Mathf.Sqrt(GroundDistanceSquared(origin, landing));
                float duration = Mathf.Lerp(DragonData.minDropDuration, DragonData.maxDropDuration,
                    Mathf.Clamp01(distance / currentSearchRadius));

                flamePool.Get().Initialize(origin, landing, duration, currentDamage, onFlameLanded, flamePool,
                    VisualScaleMultiplier * VisualConfig.dragonFlameSize);
                fired++;
            }

            return fired;
        }

        /// <summary>Tests or tools can sample the same aim selection from a given flight position.</summary>
        public Transform ChooseTarget(Vector3 dragonPosition)
        {
            if (Data == null) return null;
            Vector3 hero = transform.position;
            int found = GatherTargets(hero, currentSearchRadius + Mathf.Sqrt(GroundDistanceSquared(hero, dragonPosition)));
            int index = FindBestTarget(dragonPosition, found);
            return index >= 0 ? targets[index].Transform : null;
        }

        private int GatherTargets(Vector3 hero, float reach)
        {
            LayerMask layer = DragonData.targetLayer;
            int found = Physics.OverlapSphereNonAlloc(hero, reach, targetBuffer, layer);
            int count = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = targetBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) ||
                    !CombatTargetFilter.IsValidAutoAimTarget(col, damageable, layer))
                    continue;

                Transform candidate = col.transform;
                Vector3 position = candidate.position;
                targets[count++] = new DropTarget
                {
                    Transform = candidate,
                    Position = position,
                    DistanceToHeroSquared = GroundDistanceSquared(position, hero),
                    IsFar = AwayFromHeroAim.IsFar(position, hero, DragonData.preferredMinTargetDistance)
                };
            }

            return count;
        }

        private int FindBestTarget(Vector3 dragonPosition, int count)
        {
            float rangeSquared = currentSearchRadius * currentSearchRadius;
            int best = -1;
            float bestDistance = float.PositiveInfinity;
            int bestPriority = -1;

            for (int i = 0; i < count; i++)
            {
                ref DropTarget candidate = ref targets[i];
                float distance = GroundDistanceSquared(candidate.Position, dragonPosition);
                if (distance > rangeSquared && candidate.DistanceToHeroSquared > rangeSquared) continue;

                // Keep fire away from the hero first, then spread it over different targets.
                int priority = candidate.IsFar ? 2 : 0;
                if (!candidate.Claimed) priority++;
                if (priority < bestPriority || (priority == bestPriority && distance >= bestDistance)) continue;
                best = i;
                bestPriority = priority;
                bestDistance = distance;
            }

            return best;
        }

        private static float GroundDistanceSquared(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        private void ResolveImpact(Vector3 position, float rawDamage)
        {
            if (rawDamage > 0f)
            {
                int found = Physics.OverlapSphereNonAlloc(position, ScaleArea(DragonData.impactRadius),
                    impactBuffer, DragonData.targetLayer);
                for (int i = 0; i < found; i++)
                {
                    if (!impactBuffer[i].TryGetComponent<IDamageable>(out var target) || target.IsDead) continue;
                    int damage = RollScaledDamage(rawDamage, out bool isCrit);
                    DealDamage(target, damage, isCrit, isAoE: true, sourcePosition: position, knockbackScale: 0f);
                }
            }

            HandleFlameHit(position);
        }

        /// <summary>Reacts at the landing point and creates a fire puddle if the reaction did not consume the drop.</summary>
        public bool HandleFlameHit(Vector3 position)
        {
            SurfaceSystem surfaces = Surfaces;
            if (Data == null || surfaces == null || Element == Element.None) return false;

            bool spent = surfaces.Touch(Element, position, elemental.ReactionConfig.projectileTouchRadius, ElementOwner.Hero);
            if (spent || Element != Element.Fire || DragonData.burnPuddleRadius <= 0f || DragonData.burnPuddleDuration <= 0f)
                return false;

            SurfaceShape shape = DragonData.burnPuddleShape.GrownFor(ScaleArea(DragonData.burnPuddleRadius),
                AreaMultiplier, out float reach);
            return surfaces.Create(SurfaceType.Fire, position, reach, in shape, DragonData.burnPuddleDuration,
                ElementOwner.Hero, cachedAbilityId) != 0;
        }

        private void OnEnable()
        {
            if (dragonContainer != null) dragonContainer.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (dragonContainer != null) dragonContainer.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (dragonContainer != null) DestroyObject(dragonContainer.gameObject);
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
