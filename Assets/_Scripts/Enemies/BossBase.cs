using System;
using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    public abstract class BossBase : EnemyBase
    {
        protected BossData bossData;
        protected EnemyProjectilePool sharedProjectilePool;
        protected Action<EnemyData, Vector3> summonMinionCallback;
        protected Func<Vector3, float, float, float, Vector3?> getSafePositionNearTarget;

        private float nextSummonTime;

        // Old bodies (0.85–1.15 m) summoned on a fixed 2.5 m ring, ~1.4 m past their edge.
        private const float MinSummonRadius = 2.5f;
        private const float SummonMarginOutsideBody = 1.4f;

        // Ярость по таймеру боя (анти-кайт)
        private float bossFightStartTime;
        private float baseDamageMultiplier = 1f;
        private float timedEnrageSpeedMultiplier = 1f;
        private int timedEnrageLevel;
        private System.Action<Vector3, float, float, float> heroSlowZoneSpawner;

        // Part-rig animation (19.6.4): locomotion comes from the actual displacement, attacks set poses on the rig.
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        protected BossRig rig;
        private bool rigResolved;
        private Vector3 rigLastPosition;
        private bool rigHasLastPosition;
        private Color glowBaseEmission;
        private bool hasGlowEmission;

        public BossRig Rig => rig;
        private CapsuleCollider encounterBody;
        public event Action<BossBase> EncounterEnded;

        public Bounds EncounterBounds
        {
            get
            {
                if (encounterBody == null) TryGetComponent(out encounterBody);
                if (encounterBody == null) return new Bounds(transform.position, Vector3.zero);

                Vector3 scale = transform.lossyScale;
                float diameter = encounterBody.radius * 2f * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                float height = Mathf.Max(diameter, encounterBody.height * Mathf.Abs(scale.y));
                return new Bounds(transform.TransformPoint(encounterBody.center), new Vector3(diameter, height, diameter));
            }
        }

        private void OnDisable() => EncounterEnded?.Invoke(this);

        protected override void OnBeforeDeathBroadcast() => EncounterEnded?.Invoke(this);

        public override void Despawn()
        {
            if (!IsDead) EncounterEnded?.Invoke(this);
            base.Despawn();
        }

        public int TimedEnrageLevel => timedEnrageLevel;
        public bool IsTimedEnraged => timedEnrageLevel > 0;
        protected override bool HasEnrageRim => timedEnrageLevel > 0;

        /// <summary>Хук от EnemySpawner: зона замедления героя (позиция, радиус, длительность, slowFactor).</summary>
        public void SetHeroSlowZoneSpawner(System.Action<Vector3, float, float, float> spawner) => heroSlowZoneSpawner = spawner;

        protected void SpawnHeroSlowZone(Vector3 position, float radius, float duration, float slowFactor)
        {
            if (radius <= 0f || duration <= 0f) return;
            heroSlowZoneSpawner?.Invoke(position, radius, duration, slowFactor);
        }

        public override bool IsBoss => true;
        public override string BossId => bossData != null ? bossData.bossId : base.BossId;
        public BossData BossData => bossData;

        public virtual void InitializeBoss(
            BossData data,
            Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus,
            EnemyProjectilePool projectilePool,
            Action<EnemyData, Vector3> onSummonMinion,
            Func<Vector3, float, float, float, Vector3?> safePositionProvider,
            float difficultyMultiplier = 1f,
            float damageDifficultyMultiplier = -1f)
        {
            base.Initialize(data, heroTarget, enemyPool, bus, difficultyMultiplier, damageDifficultyMultiplier);

            bossData = data;
            sharedProjectilePool = projectilePool;
            summonMinionCallback = onSummonMinion;
            getSafePositionNearTarget = safePositionProvider;
            activeBossId = data != null ? data.bossId : "boss";
            isMiniBoss = data != null && data.isMiniBoss;
            hasBossRim = true;
            pullResistance = data != null ? Mathf.Clamp01(data.pullResistance) : 0.15f;
            ApplyVisualState(0f);

            float summonCd = data != null && data.summonCooldown > 0f ? data.summonCooldown : 10f;
            nextSummonTime = Time.time + summonCd * 0.6f;

            bossFightStartTime = Time.time;
            baseDamageMultiplier = currentDamageMultiplier;
            timedEnrageSpeedMultiplier = 1f;
            timedEnrageLevel = 0;

            string displayName = data != null ? Loc.Name(data) : string.Empty;
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = Loc.Get("ui.hud.boss", "Boss");
            }

            eventBus?.Publish(new BossSpawnedEvent(BossId, displayName, currentHp, maxHp, isMiniBoss, this));

            ResolveRig();
            rig?.ResetPose();
            rigHasLastPosition = false;
            SetOutline(ProjectB.Visuals.OutlineKind.Boss);
        }

        public override void Tick(float deltaTime)
        {
            if (!isAlive || target == null || enemyData == null) return;
            base.Tick(deltaTime);
            // Burning or poison may have finished the boss inside the tick (Sprint 21.7).
            if (!isAlive) return;

            if (!IsTargetDead())
            {
                UpdateSummoning();
                UpdateTimedEnrage();
            }
            TickRig(deltaTime);
        }

        private void ResolveRig()
        {
            if (rigResolved) return;
            rigResolved = true;
            rig = GetComponentInChildren<BossRig>(true);
            if (rig == null) return;
            // One-off: the glow material's emission is the base the rig's pulse multiplies.
            var renderers = rig.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length && !hasGlowEmission; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats.Length > 1 && mats[1] != null && mats[1].HasProperty(EmissionColorId))
                    SetGlowBaseEmission(mats[1].GetColor(EmissionColorId));
            }
        }

        /// <summary>Emission the glow pulse multiplies; bosses that swap the glow material update it (Demon Lord phase 2).</summary>
        protected void SetGlowBaseEmission(Color emission)
        {
            glowBaseEmission = emission;
            hasGlowEmission = true;
        }

        protected override bool TryGetGlowEmission(out Color emission)
        {
            if (!hasGlowEmission || rig == null || rig.Profile == null)
            {
                emission = default;
                return false;
            }
            float k = rig.GlowMultiplier;
            emission = new Color(glowBaseEmission.r * k, glowBaseEmission.g * k, glowBaseEmission.b * k, 1f);
            return true;
        }

        /// <summary>Advances the part rig (called from <see cref="Tick"/>; public for tests and previews).</summary>
        public void TickRig(float deltaTime)
        {
            if (rig == null || deltaTime <= 0f) return;

            Vector3 position = transform.position;
            if (rigHasLastPosition)
            {
                float dx = position.x - rigLastPosition.x;
                float dz = position.z - rigLastPosition.z;
                float speed = Mathf.Sqrt(dx * dx + dz * dz) / deltaTime;
                float reference = Mathf.Max(0.5f, enemyData != null ? enemyData.speed : 2f);
                rig.SetLocomotion(speed / reference);
            }
            rigLastPosition = position;
            rigHasLastPosition = true;

            rig.Tick(deltaTime);
            int steps = rig.ConsumeSteps();
            if (steps > 0) PublishFootstep();
            if (hasGlowEmission && rig.Profile != null) RefreshVisualState();
        }

        private void PublishFootstep()
        {
            var profile = rig.Profile;
            if (profile == null || profile.stepTrauma <= 0f || eventBus == null) return;
            float falloff = 1f;
            if (target != null)
            {
                float dx = target.position.x - transform.position.x;
                float dz = target.position.z - transform.position.z;
                float edge = Mathf.Max(0f, Mathf.Sqrt(dx * dx + dz * dz) - BodyRadius);
                falloff = 1f - Mathf.Clamp01(edge / profile.stepTraumaRange);
            }
            float trauma = profile.stepTrauma * falloff;
            if (trauma > 0.002f) eventBus.Publish(new BossFootstepEvent(transform.position, trauma));
        }

        public override void Teleport(Vector3 newPosition)
        {
            base.Teleport(newPosition);
            rigHasLastPosition = false;
        }

        protected override float GetAdditionalSpeedMultiplier() => timedEnrageSpeedMultiplier;

        public static int ComputeTimedEnrageLevel(float elapsed, float enrageAfter, float rampInterval)
        {
            if (enrageAfter <= 0f || elapsed < enrageAfter) return 0;
            return 1 + Mathf.FloorToInt((elapsed - enrageAfter) / Mathf.Max(5f, rampInterval));
        }

        private void UpdateTimedEnrage()
        {
            if (bossData == null || isMiniBoss || bossData.enrageAfterSeconds <= 0f) return;

            int level = ComputeTimedEnrageLevel(Time.time - bossFightStartTime, bossData.enrageAfterSeconds, bossData.enrageRampInterval);
            if (level <= timedEnrageLevel) return;

            timedEnrageLevel = level;
            int steps = level - 1;
            timedEnrageSpeedMultiplier = Mathf.Min(
                Mathf.Max(1f, bossData.enrageMaxSpeedMultiplier),
                bossData.enrageSpeedMultiplier + steps * bossData.enrageRampSpeedStep);
            float dmgMult = Mathf.Min(
                Mathf.Max(1f, bossData.enrageMaxDamageMultiplier),
                bossData.enrageDamageMultiplier + steps * bossData.enrageRampDamageStep);
            currentDamageMultiplier = baseDamageMultiplier * dmgMult;
            OnTimedEnrageLevelChanged(level);
            ApplyVisualState(0f);
            eventBus?.Publish(new BossEnragedEvent(transform.position, BossId, level));
        }

        /// <summary>Хук для боссов: например, Golem прыгает чаще в ярости.</summary>
        protected virtual void OnTimedEnrageLevelChanged(int level) { }

        protected void UpdateSummoning()
        {
            if (bossData == null || bossData.minionData == null || bossData.summonCount <= 0) return;
            if (summonMinionCallback == null) return;

            if (Time.time >= nextSummonTime)
            {
                SummonMinions();
                nextSummonTime = Time.time + Mathf.Max(2f, bossData.summonCooldown);
            }
        }

        protected void SummonMinions()
        {
            if (bossData == null || bossData.minionData == null || summonMinionCallback == null) return;

            int count = bossData.summonCount;
            rig?.PlayCast();
            // Minions appear just outside the body: the rebuilt bosses (19.6) are up to 2 m in radius.
            float radius = Mathf.Max(MinSummonRadius, BodyRadius + SummonMarginOutsideBody);
            float angleStep = (Mathf.PI * 2f) / Mathf.Max(1, count);

            for (int i = 0; i < count; i++)
            {
                float angle = angleStep * i + UnityEngine.Random.Range(-0.25f, 0.25f);
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                Vector3 spawnPos = transform.position + offset;
                spawnPos.y = 0f;
                summonMinionCallback.Invoke(bossData.minionData, spawnPos);
            }
        }

        public override void ApplyPull(Vector3 pullDelta)
        {
            base.ApplyPull(pullDelta);
        }
    }
}
