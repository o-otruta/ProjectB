using UnityEngine;
using ProjectB.Combat;

namespace ProjectB.Abilities
{
    public class VoxelTornadoAbility : ActiveAbility
    {
        private const float MinCooldown = 0.4f;
        private float FireInterval => GetEffectiveCooldown(currentCooldown, MinCooldown);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentCount, currentRadius);

        private VoxelTornadoAbilityData TornadoData => Data as VoxelTornadoAbilityData;

        private float currentDamage;
        private float currentCooldown;
        private float currentRadius;
        private float currentDuration;
        private int currentCount;

        private Transform tornadoContainer;
        private AbilityPool<TornadoProjectile> tornadoPool;
        private TornadoProjectile lastSpawnedTornado;
        private readonly Collider[] hitBuffer = new Collider[128];

        public TornadoProjectile LastSpawnedTornado => lastSpawnedTornado;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            if (TornadoData != null)
            {
                currentDamage = TornadoData.baseDamage;
                currentCooldown = TornadoData.baseCooldown;
                currentRadius = TornadoData.vortexRadius;
                currentDuration = TornadoData.duration;
                currentCount = Mathf.Max(1, TornadoData.tornadoCount);
            }

            tornadoContainer = new GameObject($"Tornadoes_{Data.id}").transform;
            tornadoContainer.SetParent(null);

            tornadoPool = new AbilityPool<TornadoProjectile>(CreateTornado);
            PrewarmPools();
        }

        private TornadoProjectile CreateTornado()
        {
            var go = new GameObject("VoxelTornado");
            go.transform.SetParent(tornadoContainer, false);
            var projectile = go.AddComponent<TornadoProjectile>();
            projectile.PrewarmVisual(TornadoData != null ? TornadoData.tornadoMaterial : null,
                TornadoData != null ? TornadoData.tornadoVisualPrefab : null);
            return projectile;
        }

        public override void PrewarmPools(int count = 0)
        {
            int casts = AbilityPool.OverlappingCasts(Mathf.Max(TornadoProjectile.MinDuration, currentDuration),
                currentCooldown, MinCooldown);
            tornadoPool?.EnsureCapacity(Mathf.Max(count, currentCount * casts));
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Count:
                    currentCount = Mathf.Max(1, currentCount + Mathf.RoundToInt(value));
                    PrewarmPools();
                    break;
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Duration:
                    currentDuration += value;
                    PrewarmPools();
                    break;
                case ModifierType.Radius:
                case ModifierType.Area:
                    currentRadius += value;
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(MinCooldown, currentCooldown - value);
                    PrewarmPools();
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentRadius *= 1.2f;
                currentDuration *= 1.2f;
            }
            else if (tier == 2)
            {
                currentCount += 1;
            }
            if (tier <= 2) PrewarmPools();
        }

        private void Update()
        {
            if (Data == null || tornadoPool == null || Time.deltaTime <= 0f) return;

            if (IsCooldownReady)
            {
                SpawnTornadoes();
                StartCooldown(FireInterval);
            }
        }

        public int SpawnTornadoes()
        {
            if (TornadoData == null || tornadoPool == null) return 0;

            float searchRange = Mathf.Max(14f, currentRadius * 4f);
            Transform target = FindClosestTarget(searchRange, TornadoData.targetLayer);
            if (target == null) return 0;

            Vector3 baseDir = target.position - transform.position;
            baseDir.y = 0f;
            if (baseDir.sqrMagnitude < 0.0001f) baseDir = transform.forward;
            baseDir.Normalize();

            int spawned = 0;
            for (int i = 0; i < currentCount; i++)
            {
                TornadoProjectile tornado = tornadoPool.Get();
                if (tornado == null) continue;

                Vector3 dir = baseDir;
                if (currentCount > 1)
                {
                    float spread = 24f;
                    float angle = -spread * (currentCount - 1) * 0.5f + spread * i;
                    dir = Quaternion.Euler(0f, angle, 0f) * baseDir;
                }

                tornado.Initialize(
                    transform.position,
                    dir,
                    TornadoData.moveSpeed,
                    TornadoData.waveAmplitude,
                    TornadoData.waveFrequency,
                    currentRadius,
                    TornadoData.pullForce,
                    currentDuration,
                    TornadoData.tickInterval,
                    GetScaledDamage(currentDamage),
                    TornadoData.targetLayer,
                    runtimeStats,
                    TornadoData.tornadoMaterial,
                    tornadoPool,
                    runStatistics,
                    cachedAbilityId,
                    OverdriveSizeMultiplier,
                    TornadoData.tornadoVisualPrefab,
                    Element,
                    elemental);
                lastSpawnedTornado = tornado;
                spawned++;
            }

            return spawned;
        }

        private Transform FindClosestTarget(float searchRadius, LayerMask layer)
        {
            int found = Physics.OverlapSphereNonAlloc(transform.position, searchRadius, hitBuffer, layer);
            if (found == 0) return null;

            Transform best = null;
            float bestSqr = float.MaxValue;
            Vector3 origin = transform.position;

            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                if (!col.TryGetComponent<IDamageable>(out var dmg) ||
                    !CombatTargetFilter.IsValidAutoAimTarget(col, dmg, layer))
                {
                    continue;
                }

                float sqr = (col.transform.position - origin).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = col.transform;
                }
            }

            return best;
        }

        private void OnDestroy()
        {
            tornadoPool?.Clear();
            if (tornadoContainer != null)
            {
                if (Application.isPlaying) Destroy(tornadoContainer.gameObject);
                else DestroyImmediate(tornadoContainer.gameObject);
            }        }
    }
}
