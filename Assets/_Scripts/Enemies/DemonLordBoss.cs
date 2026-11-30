using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Visuals;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Wave 100 Boss: Demon Lord — 2-phase encounter.
    /// Phase 1: Telegraphed Fire Charge + 8-fireball 360 ring.
    /// Phase 2 (&lt;50% HP ENRAGE): Crimson glow, +35% speed, 12-fireball ring, and 5 telegraphed meteor impact zones.
    /// </summary>
    public class DemonLordBoss : BossBase
    {
        public enum DemonLordState
        {
            Idle = 0,
            WindingUpCharge = 1,
            Charging = 2,
            RecoveringCharge = 3,
            CastingFireRing = 4,
            TelegraphingMeteors = 5,
            ShowingMeteors = 6
        }

        private const int MAX_METEOR_ZONES = 8;
        // Demon Lord v2 (19.6.3) is a 6 x 7 m part rig: a thin, faint rim keeps the skin and lava readable.
        // Phase 2 widens and reddens the rim on top of the hotter glow material.
        private static readonly Color Phase1RimColor = new Color(1.00f, 0.36f, 0.12f, 0.35f);
        private static readonly Color EnragedRimColor = new Color(1.00f, 0.10f, 0.06f, 0.60f);
        private static readonly Color EnragedBaseTint = new Color(1.00f, 0.82f, 0.80f, 1.00f);

        [Header("Voxel Visuals")]
        // Legacy single-mesh flipbook links; BossRigBuilder clears them for the v2 part rig (19.6.3).
        [SerializeField] private VoxelMeshAnimator meshAnimator;
        [SerializeField] private MeshFilter bodyMeshFilter;
        [SerializeField] private Mesh chargePoseMesh;
        [SerializeField] private Mesh castMesh;

        [Header("Phase 2 Glow (19.6.3)")]
        [Tooltip("Hotter, brighter copy of the glow material. On enrage it replaces the glow sub-mesh material of every part.")]
        [SerializeField] private Material enragedGlowMaterial;

        private Renderer[] glowRenderers;
        private Material[][] calmMaterials;
        private Material[][] enragedMaterials;
        private bool glowCached;
        private bool enragedGlowActive;

        private float growFrom = 1f;
        private float growTarget = 1f;
        private float growDuration;
        private float growTimer;

        private DemonLordState state;
        private float stateTimer;
        private float chargeCooldownRemaining;
        private float fireballCooldownRemaining;
        private float meteorCooldownRemaining;

        private Vector3 chargeDirection;
        private float plannedChargeDistance;
        private float chargeDistanceTravelled;
        private bool hitHeroThisCharge;

        private int chargeHandle;
        private readonly int[] meteorHandles = new int[MAX_METEOR_ZONES];
        private readonly Vector3[] meteorZonePositions = new Vector3[MAX_METEOR_ZONES];
        private int activeMeteorZoneCount;
        private bool isMoving;

        public DemonLordState CurrentState => state;
        public int CurrentPhase { get; private set; } = 1;
        public bool IsEnraged { get; private set; }
        public Vector3 LockedChargeDirection => chargeDirection;
        public int ActiveMeteorZoneCount => activeMeteorZoneCount;
        public int LastFireballRingCount { get; private set; }
        public bool IsEnragedGlowActive => enragedGlowActive;
        public float ScaleMultiplier => activeScaleMultiplier;

        /// <summary>Charge hit reach from the boss centre; grows with the phase 2 body like the collider.</summary>
        public float ChargeHitRadius => bossData != null ? Mathf.Max(0.5f, bossData.demonChargeHitRadius) * activeScaleMultiplier : 0f;

        public Vector3 GetMeteorZonePosition(int index)
        {
            if (index < 0 || index >= activeMeteorZoneCount) return Vector3.zero;
            return meteorZonePositions[index];
        }

        protected override float GetAdditionalSpeedMultiplier()
        {
            float timed = base.GetAdditionalSpeedMultiplier(); // ярость по таймеру из BossBase
            if (IsEnraged && bossData != null)
            {
                return timed * Mathf.Max(1f, bossData.demonEnrageSpeedMultiplier);
            }
            return timed;
        }

        protected override Color GetBossRimColor() => IsEnraged ? EnragedRimColor : Phase1RimColor;
        protected override float BossRimPower => IsEnraged ? 3.5f : 4.5f;
        protected override Color GetBossBaseTint() => IsEnraged ? EnragedBaseTint : Color.white;

        public override void InitializeBoss(
            BossData data,
            Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus,
            EnemyProjectilePool projectilePool,
            System.Action<EnemyData, Vector3> onSummonMinion,
            System.Func<Vector3, float, float, Vector3> safePositionProvider,
            float difficultyMultiplier = 1f,
            float damageDifficultyMultiplier = -1f)
        {
            base.InitializeBoss(data, heroTarget, enemyPool, bus, projectilePool, onSummonMinion, safePositionProvider, difficultyMultiplier, damageDifficultyMultiplier);

            if (meshAnimator == null)
            {
                meshAnimator = GetComponentInChildren<VoxelMeshAnimator>(true);
            }
            // Part rigs (19.6.3) have no flipbook: never grab an arbitrary part's MeshFilter for pose swaps.
            if (bodyMeshFilter == null && meshAnimator != null)
            {
                bodyMeshFilter = meshAnimator.TargetMeshFilter;
            }

            CurrentPhase = 1;
            IsEnraged = false;
            activeScaleMultiplier = 1f;
            transform.localScale = baseLocalScale;
            growFrom = growTarget = 1f;
            growDuration = growTimer = 0f;
            SetEnragedGlow(false);

            state = DemonLordState.Idle;
            stateTimer = 0f;
            chargeDirection = transform.forward;
            plannedChargeDistance = 0f;
            chargeDistanceTravelled = 0f;
            hitHeroThisCharge = false;
            activeMeteorZoneCount = 0;
            LastFireballRingCount = 0;
            isMoving = false;

            chargeCooldownRemaining = data != null ? Mathf.Max(1.5f, data.demonChargeCooldown * 0.45f) : 2.5f;
            fireballCooldownRemaining = data != null ? Mathf.Max(1.5f, data.demonFireballCooldown * 0.65f) : 3.0f;
            meteorCooldownRemaining = data != null ? Mathf.Max(2.0f, data.demonMeteorCooldown * 0.5f) : 3.5f;

            meshAnimator?.Stop();
            HideAllTelegraphs();
            ApplyVisualState(0f);
        }

        protected override void OnDamageApplied(int finalAmount, bool isCrit, bool wasBlocked)
        {
            base.OnDamageApplied(finalAmount, isCrit, wasBlocked);
            CheckEnrageThreshold();
        }

        public bool CheckEnrageThreshold()
        {
            if (IsEnraged || !isAlive || maxHp <= 0) return false;
            float threshold = bossData != null ? Mathf.Clamp(bossData.demonEnrageHpThreshold, 0.1f, 0.9f) : 0.5f;
            if (currentHp > 0 && currentHp <= Mathf.CeilToInt(maxHp * threshold))
            {
                EnterEnrage();
                return true;
            }
            return false;
        }

        private void EnterEnrage()
        {
            if (IsEnraged) return;
            IsEnraged = true;
            CurrentPhase = 2;

            // Grow into phase 2 instead of popping; collider and BodyRadius follow the root scale.
            CaptureBaseScale();
            growFrom = activeScaleMultiplier;
            growTarget = bossData != null ? Mathf.Max(1f, bossData.demonEnrageScaleMultiplier) : 1.08f;
            growDuration = bossData != null ? Mathf.Max(0f, bossData.demonEnrageGrowDuration) : 0.6f;
            growTimer = 0f;
            if (growDuration <= 0f) SetScaleMultiplier(growTarget);
            SetEnragedGlow(true);
            meteorCooldownRemaining = Mathf.Min(meteorCooldownRemaining, 1.2f);
            ApplyVisualState(hitFlashTimerFallback());
            eventBus?.Publish(new DemonLordEnragedEvent(transform.position));
        }

        private float hitFlashTimerFallback() => IsHitFlashing ? 1f : 0f;

        /// <summary>Advances the phase 2 growth (called from <see cref="Tick"/>; public for tests).</summary>
        public void TickEnrageGrowth(float deltaTime)
        {
            if (growTimer >= growDuration || deltaTime <= 0f) return;
            growTimer = Mathf.Min(growDuration, growTimer + deltaTime);
            float t = growTimer / growDuration;
            SetScaleMultiplier(Mathf.Lerp(growFrom, growTarget, t * t * (3f - 2f * t)));
        }

        private void SetScaleMultiplier(float multiplier)
        {
            activeScaleMultiplier = multiplier;
            transform.localScale = baseLocalScale * multiplier;
        }

        private void CacheGlowMaterials()
        {
            if (glowCached) return;
            glowCached = true;
            if (enragedGlowMaterial == null) return;

            // One-off allocation: per part, its calm material pair and the phase 2 pair with the hot glow material.
            var renderers = GetComponentsInChildren<MeshRenderer>(true);
            int count = 0;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i].sharedMaterials.Length > 1) count++;
            glowRenderers = new Renderer[count];
            calmMaterials = new Material[count][];
            enragedMaterials = new Material[count][];
            int idx = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] calm = renderers[i].sharedMaterials;
                if (calm.Length <= 1) continue;
                var hot = (Material[])calm.Clone();
                hot[1] = enragedGlowMaterial;
                glowRenderers[idx] = renderers[i];
                calmMaterials[idx] = calm;
                enragedMaterials[idx] = hot;
                idx++;
            }
        }

        private void SetEnragedGlow(bool enraged)
        {
            CacheGlowMaterials();
            enragedGlowActive = enraged && glowRenderers != null && glowRenderers.Length > 0;
            if (glowRenderers == null) return;
            Material[][] set = enraged ? enragedMaterials : calmMaterials;
            for (int i = 0; i < glowRenderers.Length; i++)
            {
                if (glowRenderers[i] != null) glowRenderers[i].sharedMaterials = set[i];
            }
        }

        public override void Tick(float deltaTime)
        {
            if (!isAlive || target == null || enemyData == null) return;
            isMoving = false;
            TickEnrageGrowth(deltaTime);
            base.Tick(deltaTime);

            if (IsTargetDead())
            {
                isMoving = false;
            }

            UpdateAnimationState();
        }

        protected override void UpdateMovement()
        {
            if (state != DemonLordState.Idle) return;
            isMoving = true;
            base.UpdateMovement();
        }

        protected override void UpdateAttack()
        {
            if (state != DemonLordState.Charging)
            {
                base.UpdateAttack();
            }

            if (bossData == null) return;
            TickBossAbilities(Time.deltaTime);
        }

        public void TickBossAbilities(float deltaTime)
        {
            if (!isAlive || bossData == null || deltaTime < 0f) return;

            CheckEnrageThreshold();

            switch (state)
            {
                case DemonLordState.Idle:
                    if (chargeCooldownRemaining > 0f) chargeCooldownRemaining -= deltaTime;
                    if (fireballCooldownRemaining > 0f) fireballCooldownRemaining -= deltaTime;
                    if (IsEnraged && meteorCooldownRemaining > 0f) meteorCooldownRemaining -= deltaTime;

                    if (target != null && !IsTargetDead())
                    {
                        if (IsEnraged && meteorCooldownRemaining <= 0f)
                        {
                            BeginMeteorBarrageTelegraph();
                        }
                        else if (fireballCooldownRemaining <= 0f)
                        {
                            ExecuteFireballRing();
                        }
                        else if (chargeCooldownRemaining <= 0f)
                        {
                            Vector3 diff = target.position - transform.position;
                            diff.y = 0f;
                            float triggerRange = Mathf.Max(2f, bossData.demonChargeTriggerRange);
                            if (diff.sqrMagnitude <= triggerRange * triggerRange)
                            {
                                BeginFireChargeWindup();
                            }
                        }
                    }
                    break;

                case DemonLordState.WindingUpCharge:
                    stateTimer -= deltaTime;
                    if (stateTimer <= 0f)
                    {
                        BeginFireCharge();
                    }
                    break;

                case DemonLordState.Charging:
                    StepFireCharge(deltaTime);
                    break;

                case DemonLordState.RecoveringCharge:
                case DemonLordState.CastingFireRing:
                case DemonLordState.ShowingMeteors:
                    stateTimer -= deltaTime;
                    if (stateTimer <= 0f)
                    {
                        state = DemonLordState.Idle;
                    }
                    break;

                case DemonLordState.TelegraphingMeteors:
                    stateTimer -= deltaTime;
                    if (stateTimer <= 0f)
                    {
                        ExecuteMeteorBarrage();
                    }
                    break;
            }
        }

        public void BeginFireChargeWindup()
        {
            if (!isAlive || bossData == null) return;

            state = DemonLordState.WindingUpCharge;
            stateTimer = Mathf.Max(0.2f, bossData.demonChargeWindupDuration);

            Vector3 dir = target != null ? target.position - transform.position : transform.forward;
            dir.y = 0f;
            chargeDirection = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(chargeDirection);

            float maxDistance = Mathf.Max(2f, bossData.demonChargeDistance);
            plannedChargeDistance = maxDistance;
            if (ObstacleMask != 0 && Physics.SphereCast(
                transform.position + Vector3.up * 0.6f,
                0.55f,
                chargeDirection,
                out RaycastHit hit,
                maxDistance,
                ObstacleMask,
                QueryTriggerInteraction.Ignore))
            {
                plannedChargeDistance = Mathf.Max(0.5f, hit.distance - 0.35f);
            }

            SetPoseMesh(chargePoseMesh);
            groundFx?.Release(ref chargeHandle);
            chargeHandle = groundFx?.Spawn(GroundFxRequest.Capsule(transform, transform.position,
                transform.position + chargeDirection * plannedChargeDistance,
                ChargeHitRadius, stateTimer)) ?? 0;
        }

        public void BeginFireCharge()
        {
            if (!isAlive) return;
            state = DemonLordState.Charging;
            chargeDistanceTravelled = 0f;
            hitHeroThisCharge = false;
            groundFx?.Impact(ref chargeHandle);
        }

        private void StepFireCharge(float deltaTime)
        {
            float baseSpeed = bossData != null ? bossData.demonChargeSpeed : 13f;
            float speed = baseSpeed * slowFactor * externalHasteMultiplier * EventSpeedMultiplier * GetAdditionalSpeedMultiplier();
            float requestedStep = Mathf.Max(0f, speed * deltaTime);
            float remaining = Mathf.Max(0f, plannedChargeDistance - chargeDistanceTravelled);
            float step = Mathf.Min(requestedStep, remaining);

            bool hitObstacle = false;
            if (step > 0.0001f && ObstacleMask != 0 && Physics.SphereCast(
                transform.position + Vector3.up * 0.6f,
                0.55f,
                chargeDirection,
                out RaycastHit obsHit,
                step + 0.45f,
                ObstacleMask,
                QueryTriggerInteraction.Ignore))
            {
                step = Mathf.Min(step, Mathf.Max(0f, obsHit.distance - 0.35f));
                hitObstacle = true;
            }

            if (step > 0.0001f)
            {
                transform.position += chargeDirection * step;
                chargeDistanceTravelled += step;
            }

            TryDealChargeHit();

            if (hitObstacle || chargeDistanceTravelled >= plannedChargeDistance - 0.001f)
            {
                groundFx?.Release(ref chargeHandle);
                state = DemonLordState.RecoveringCharge;
                stateTimer = 0.4f;
                chargeCooldownRemaining = bossData != null ? Mathf.Max(2f, bossData.demonChargeCooldown) : 5.5f;
            }
        }

        private void TryDealChargeHit()
        {
            if (hitHeroThisCharge || bossData == null || target == null || targetDamageable == null || targetDamageable.IsDead) return;

            Vector3 diff = target.position - transform.position;
            diff.y = 0f;
            float hitRadius = ChargeHitRadius;
            if (diff.sqrMagnitude <= hitRadius * hitRadius)
            {
                int dmg = Mathf.Max(1, Mathf.RoundToInt(bossData.demonChargeDamage * currentDamageMultiplier));
                if (targetDamageable is ProjectB.Player.HeroHealth heroHealth)
                {
                    heroHealth.TakeDamage(dmg, "DemonLord_FireCharge");
                }
                else
                {
                    targetDamageable.TakeDamage(dmg);
                }
                hitHeroThisCharge = true;
            }
        }

        public int ExecuteFireballRing()
        {
            if (!isAlive || bossData == null) return 0;

            int count = IsEnraged
                ? Mathf.Max(1, bossData.demonPhase2FireballCount)
                : Mathf.Max(1, bossData.demonPhase1FireballCount);
            LastFireballRingCount = count;

            if (sharedProjectilePool != null && bossData.demonFireballWeaponData != null)
            {
                float step = (Mathf.PI * 2f) / count;
                float shootHeight = target != null ? target.position.y : 0.7f;
                // Fireballs leave from the edge of the body, as with the old 1 m body and its 0.9 m offset (19.6.3).
                float spawnOffset = BodyRadius;
                int finalDmg = Mathf.Max(1, Mathf.RoundToInt(bossData.demonFireballWeaponData.damage * currentDamageMultiplier));

                for (int i = 0; i < count; i++)
                {
                    float angle = step * i;
                    Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    Vector3 spawnPos = new Vector3(transform.position.x, shootHeight, transform.position.z) + dir * spawnOffset;
                    sharedProjectilePool.Spawn(
                        bossData.demonFireballWeaponData,
                        spawnPos,
                        dir,
                        finalDmg,
                        target,
                        targetDamageable,
                        "DemonLord_Fireball");
                }
            }

            SetPoseMesh(castMesh);
            state = DemonLordState.CastingFireRing;
            stateTimer = 0.35f;
            fireballCooldownRemaining = Mathf.Max(1.5f, bossData.demonFireballCooldown);
            return count;
        }

        public int BeginMeteorBarrageTelegraph()
        {
            if (!isAlive || bossData == null) return 0;

            int count = Mathf.Clamp(bossData.demonMeteorCount, 1, MAX_METEOR_ZONES);
            activeMeteorZoneCount = count;

            Vector3 center = target != null ? target.position : transform.position;
            center.y = 0f;
            float radius = Mathf.Max(1f, bossData.demonMeteorRadius);
            float spreadMin = Mathf.Max(0f, bossData.demonMeteorSpreadMin);
            float spreadMax = Mathf.Max(spreadMin, bossData.demonMeteorSpreadMax);
            // A zone mostly under the 6 m body would be hidden by the model: mirror it to the hero's far side.
            Vector3 bossPos = transform.position;
            bossPos.y = 0f;
            float keepOut = BodyRadius + radius * 0.5f;
            float keepOutSq = keepOut * keepOut;

            meteorZonePositions[0] = center;
            float angleOffset = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float ringStep = count > 1 ? (Mathf.PI * 2f) / (count - 1) : 0f;

            for (int i = 1; i < count; i++)
            {
                float angle = angleOffset + ringStep * (i - 1) + UnityEngine.Random.Range(-0.22f, 0.22f);
                float radiusDist = UnityEngine.Random.Range(spreadMin, spreadMax);
                Vector3 pos = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radiusDist;
                pos.y = 0f;
                if ((pos - bossPos).sqrMagnitude < keepOutSq) pos = center - (pos - center);
                meteorZonePositions[i] = pos;
            }

            SetPoseMesh(castMesh);
            state = DemonLordState.TelegraphingMeteors;
            stateTimer = Mathf.Max(0.3f, bossData.demonMeteorTelegraphDuration);
            for (int i = 0; i < meteorHandles.Length; i++) groundFx?.Release(ref meteorHandles[i]);
            for (int i = 0; i < count; i++)
            {
                meteorHandles[i] = groundFx?.Spawn(new GroundFxRequest(transform, meteorZonePositions[i],
                    radius, GroundFxPalette.Danger,
                    GroundFxMotion.Telegraph, stateTimer)) ?? 0;
            }
            return count;
        }

        public bool ExecuteMeteorBarrage()
        {
            if (!isAlive || bossData == null) return false;

            float radius = Mathf.Max(1f, bossData.demonMeteorRadius);
            float radiusSq = radius * radius;
            bool hitHero = false;

            for (int i = 0; i < activeMeteorZoneCount; i++)
            {
                Vector3 zonePos = meteorZonePositions[i];
                groundFx?.Impact(ref meteorHandles[i]);
                eventBus?.Publish(new MeteorImpactEvent(zonePos, radius, isEnemy: true));

                if (!hitHero && target != null && !IsTargetDead())
                {
                    float dx = target.position.x - zonePos.x;
                    float dz = target.position.z - zonePos.z;
                    if (dx * dx + dz * dz <= radiusSq)
                    {
                        if (targetDamageable == null) targetDamageable = target.GetComponent<IDamageable>();
                        int dmg = Mathf.Max(1, Mathf.RoundToInt(bossData.demonMeteorDamage * currentDamageMultiplier));
                        if (targetDamageable is ProjectB.Player.HeroHealth heroHealth)
                        {
                            heroHealth.TakeDamage(dmg, "DemonLord_Meteor");
                        }
                        else
                        {
                            targetDamageable?.TakeDamage(dmg);
                        }
                        hitHero = true;
                    }
                }
            }

            activeMeteorZoneCount = 0;
            state = DemonLordState.ShowingMeteors;
            stateTimer = 0.25f;
            meteorCooldownRemaining = Mathf.Max(2.5f, bossData.demonMeteorCooldown);
            return hitHero;
        }

        private void HideAllTelegraphs()
        {
            groundFx?.Release(ref chargeHandle);
            for (int i = 0; i < meteorHandles.Length; i++) groundFx?.Release(ref meteorHandles[i]);
        }

        private void SetPoseMesh(Mesh poseMesh)
        {
            if (meshAnimator != null && meshAnimator.IsPlaying)
            {
                meshAnimator.Pause();
            }
            if (bodyMeshFilter != null && poseMesh != null)
            {
                bodyMeshFilter.sharedMesh = poseMesh;
            }
        }

        private void UpdateAnimationState()
        {
            if (meshAnimator == null) return;

            if (state == DemonLordState.WindingUpCharge || state == DemonLordState.Charging)
            {
                SetPoseMesh(chargePoseMesh);
                return;
            }
            if (state == DemonLordState.CastingFireRing || state == DemonLordState.TelegraphingMeteors)
            {
                SetPoseMesh(castMesh);
                return;
            }

            if (isMoving)
            {
                meshAnimator.Play();
            }
            else if (meshAnimator.IsPlaying || (meshAnimator.IdleMesh != null && bodyMeshFilter != null && bodyMeshFilter.sharedMesh != meshAnimator.IdleMesh))
            {
                meshAnimator.Stop();
            }
        }

        public override void Teleport(Vector3 newPosition)
        {
            state = DemonLordState.Idle;
            stateTimer = 0f;
            HideAllTelegraphs();
            base.Teleport(newPosition);
        }

        protected override void Die()
        {
            state = DemonLordState.Idle;
            isMoving = false;
            HideAllTelegraphs();
            meshAnimator?.Stop();
            base.Die();
        }

        public override void Despawn()
        {
            state = DemonLordState.Idle;
            isMoving = false;
            HideAllTelegraphs();
            meshAnimator?.Stop();
            base.Despawn();
        }
    }
}
