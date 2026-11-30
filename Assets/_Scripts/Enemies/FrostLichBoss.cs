using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Visuals;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Wave 75 Boss: Frost Lich — alternates between telegraphed Cross/Star Ice Spikes
    /// and a Blizzard Ring with a safe 3m inner eye around the boss.
    /// </summary>
    public class FrostLichBoss : BossBase
    {
        public enum FrostLichState
        {
            Idle = 0,
            TelegraphingSpikes = 1,
            ShowingSpikes = 2,
            TelegraphingBlizzard = 3,
            ActiveBlizzard = 4
        }

        [Header("Voxel Visuals")]
        [SerializeField] private VoxelMeshAnimator meshAnimator;
        [SerializeField] private MeshFilter bodyMeshFilter;
        [SerializeField] private Mesh castMesh;

        private const int MAX_SPIKE_LINES = 12;
        private const float SPIKE_SHOW_DURATION = 0.45f;

        private FrostLichState state;
        private float stateTimer;
        private float stateDuration;
        private float nextSpikeCooldown;
        private float nextBlizzardCooldown;
        private float blizzardTickTimer;
        private Vector3 spikeOrigin;
        private readonly Vector3[] spikeRayDirections = new Vector3[MAX_SPIKE_LINES];
        private int activeSpikeRayCount;
        private ISlowable targetSlowable;
        private bool isMoving;

        private readonly int[] spikeHandles = new int[MAX_SPIKE_LINES];
        private int blizzardHandle;

        public FrostLichState CurrentState => state;
        public int ActiveSpikeRayCount => activeSpikeRayCount;
        public Vector3[] SpikeRayDirections => spikeRayDirections;
        public Vector3 SpikeOrigin => spikeOrigin;

        // Frost Lich v2 (19.6.2) is a 7 m part rig with pale ice: a thin, faint rim keeps the model readable.
        protected override Color GetBossRimColor() => new Color(0.28f, 0.92f, 1.0f, 0.3f);
        protected override float BossRimPower => 4.5f;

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
            // Part rigs (19.6.2) have no flipbook: never grab an arbitrary part's MeshFilter for pose swaps.
            if (bodyMeshFilter == null && meshAnimator != null)
            {
                bodyMeshFilter = meshAnimator.TargetMeshFilter;
            }

            targetSlowable = heroTarget != null ? heroTarget.GetComponent<ISlowable>() : null;
            state = FrostLichState.Idle;
            stateTimer = 0f;
            stateDuration = 0f;
            activeSpikeRayCount = 0;
            blizzardTickTimer = 0f;
            isMoving = false;
            nextSpikeCooldown = data != null ? Mathf.Max(1.5f, data.spikeCooldown * 0.45f) : 2.5f;
            nextBlizzardCooldown = data != null ? Mathf.Max(3f, data.blizzardCooldown * 0.65f) : 6.0f;

            meshAnimator?.Stop();
            HideAllFrostVisuals();
        }

        public override void Tick(float deltaTime)
        {
            if (!isAlive || target == null || enemyData == null) return;
            isMoving = false;
            base.Tick(deltaTime);

            if (IsTargetDead())
            {
                isMoving = false;
            }

            UpdateAnimationState();
        }

        protected override void UpdateMovement()
        {
            if (state != FrostLichState.Idle || bossData == null)
            {
                if (state == FrostLichState.Idle)
                {
                    isMoving = true;
                    base.UpdateMovement();
                }
                return;
            }

            Vector3 direction = target.position - transform.position;
            direction.y = 0f;
            float stopDist = Mathf.Max(2f, bossData.frostStopDistance);

            if (direction.sqrMagnitude > stopDist * stopDist)
            {
                isMoving = true;
                base.UpdateMovement();
            }
            else
            {
                isMoving = false;
                if (direction.sqrMagnitude > 0.01f)
                {
                    transform.rotation = Quaternion.LookRotation(direction.normalized);
                }
            }
        }

        protected override void UpdateAttack()
        {
            base.UpdateAttack();
            if (bossData == null) return;
            TickBossAbilities(Time.deltaTime);
        }

        public void TickBossAbilities(float deltaTime)
        {
            if (!isAlive || bossData == null || deltaTime < 0f) return;

            switch (state)
            {
                case FrostLichState.Idle:
                    if (nextSpikeCooldown > 0f) nextSpikeCooldown -= deltaTime;
                    if (nextBlizzardCooldown > 0f) nextBlizzardCooldown -= deltaTime;

                    if (target != null && !IsTargetDead())
                    {
                        if (nextSpikeCooldown <= 0f)
                        {
                            BeginIceSpikesTelegraph();
                        }
                        else if (nextBlizzardCooldown <= 0f)
                        {
                            BeginBlizzardTelegraph();
                        }
                    }
                    break;

                case FrostLichState.TelegraphingSpikes:
                    stateTimer -= deltaTime;
                    if (stateTimer <= 0f)
                    {
                        ExecuteIceSpikes();
                    }
                    break;

                case FrostLichState.ShowingSpikes:
                    stateTimer -= deltaTime;
                    if (stateTimer <= 0f)
                    {
                        state = FrostLichState.Idle;
                        nextSpikeCooldown = Mathf.Max(2f, bossData.spikeCooldown);
                    }
                    break;

                case FrostLichState.TelegraphingBlizzard:
                    stateTimer -= deltaTime;
                    groundFx?.Update(blizzardHandle, transform.position, BlizzardOuterRadius);
                    if (stateTimer <= 0f)
                    {
                        BeginActiveBlizzard();
                    }
                    break;

                case FrostLichState.ActiveBlizzard:
                    groundFx?.Update(blizzardHandle, transform.position, BlizzardOuterRadius);
                    blizzardTickTimer -= deltaTime;
                    if (blizzardTickTimer <= 0f)
                    {
                        TickBlizzardDamage();
                        blizzardTickTimer = Mathf.Max(0.15f, bossData.blizzardTickInterval);
                    }

                    stateTimer -= deltaTime;
                    if (stateTimer <= 0f)
                    {
                        groundFx?.Release(ref blizzardHandle);
                        state = FrostLichState.Idle;
                        nextBlizzardCooldown = Mathf.Max(3f, bossData.blizzardCooldown);
                    }
                    break;
            }
        }

        public void BeginIceSpikesTelegraph()
        {
            if (!isAlive || bossData == null) return;

            state = FrostLichState.TelegraphingSpikes;
            stateDuration = Mathf.Max(0.25f, bossData.spikeTelegraphDuration);
            stateTimer = stateDuration;

            spikeOrigin = transform.position;
            spikeOrigin.y = 0f;

            Vector3 forwardDir = target != null ? target.position - spikeOrigin : transform.forward;
            forwardDir.y = 0f;
            float baseAngle = forwardDir.sqrMagnitude > 0.001f
                ? Mathf.Atan2(forwardDir.z, forwardDir.x)
                : 0f;

            if (forwardDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(forwardDir.normalized);
            }

            activeSpikeRayCount = Mathf.Clamp(bossData.spikeLineCount, 4, MAX_SPIKE_LINES);
            float step = (Mathf.PI * 2f) / activeSpikeRayCount;
            for (int i = 0; i < activeSpikeRayCount; i++)
            {
                float angle = baseAngle + step * i;
                spikeRayDirections[i] = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            }

            for (int i = 0; i < spikeHandles.Length; i++) groundFx?.Release(ref spikeHandles[i]);
            float rayLength = Mathf.Max(2f, bossData.spikeLineLength);
            float halfWidth = Mathf.Max(0.25f, bossData.spikeLineHalfWidth);
            for (int i = 0; i < activeSpikeRayCount; i++)
            {
                spikeHandles[i] = groundFx?.Spawn(GroundFxRequest.Capsule(transform, spikeOrigin,
                    spikeOrigin + spikeRayDirections[i] * rayLength, halfWidth, stateDuration)) ?? 0;
            }
        }

        public bool ExecuteIceSpikes()
        {
            if (!isAlive || bossData == null) return false;

            for (int i = 0; i < activeSpikeRayCount; i++) groundFx?.Impact(ref spikeHandles[i]);

            float rayLength = Mathf.Max(2f, bossData.spikeLineLength);
            float halfWidth = Mathf.Max(0.25f, bossData.spikeLineHalfWidth);
            eventBus?.Publish(new FrostLichNovaEvent(spikeOrigin, rayLength, isBlizzard: false));

            bool hitHero = false;
            if (target != null && !IsTargetDead())
            {
                if (IsPointHitBySpikeRays(spikeOrigin, target.position, spikeRayDirections, activeSpikeRayCount, rayLength, halfWidth))
                {
                    if (targetDamageable == null) targetDamageable = target.GetComponent<IDamageable>();
                    if (targetSlowable == null) targetSlowable = target.GetComponent<ISlowable>();

                    int dmg = Mathf.Max(1, Mathf.RoundToInt(bossData.spikeDamage * currentDamageMultiplier));
                    if (targetDamageable is ProjectB.Player.HeroHealth heroHealth)
                    {
                        heroHealth.TakeDamage(dmg, "FrostLich_IceSpikes");
                    }
                    else
                    {
                        targetDamageable?.TakeDamage(dmg);
                    }
                    targetSlowable?.ApplySlow(bossData.spikeSlowFactor, bossData.spikeSlowDuration);
                    hitHero = true;
                }
            }

            state = FrostLichState.ShowingSpikes;
            stateTimer = SPIKE_SHOW_DURATION;
            return hitHero;
        }

        public void BeginBlizzardTelegraph()
        {
            if (!isAlive || bossData == null) return;

            state = FrostLichState.TelegraphingBlizzard;
            stateDuration = Mathf.Max(0.3f, bossData.blizzardTelegraphDuration);
            stateTimer = stateDuration;

            groundFx?.Release(ref blizzardHandle);
            SpawnBlizzard(GroundFxMotion.Telegraph, stateDuration);
        }

        private void BeginActiveBlizzard()
        {
            if (!isAlive || bossData == null) return;

            state = FrostLichState.ActiveBlizzard;
            stateDuration = Mathf.Max(0.5f, bossData.blizzardActiveDuration);
            stateTimer = stateDuration;
            blizzardTickTimer = 0f;

            groundFx?.Impact(ref blizzardHandle);
            SpawnBlizzard(GroundFxMotion.Field);
            eventBus?.Publish(new FrostLichNovaEvent(transform.position, bossData.blizzardOuterRadius, isBlizzard: true));
        }

        public bool TickBlizzardDamage()
        {
            if (!isAlive || bossData == null || target == null || IsTargetDead()) return false;

            float inner = Mathf.Max(0.5f, bossData.blizzardSafeInnerRadius);
            float outer = Mathf.Max(inner + 0.5f, bossData.blizzardOuterRadius);
            if (!IsPointInBlizzardRing(transform.position, target.position, inner, outer))
            {
                return false;
            }

            if (targetDamageable == null) targetDamageable = target.GetComponent<IDamageable>();
            if (targetSlowable == null) targetSlowable = target.GetComponent<ISlowable>();

            int dmg = Mathf.Max(1, Mathf.RoundToInt(bossData.blizzardTickDamage * currentDamageMultiplier));
            if (targetDamageable is ProjectB.Player.HeroHealth heroHealth)
            {
                heroHealth.TakeDamage(dmg, "FrostLich_Blizzard");
            }
            else
            {
                targetDamageable?.TakeDamage(dmg);
            }
            targetSlowable?.ApplySlow(bossData.blizzardSlowFactor, Mathf.Max(0.6f, bossData.blizzardTickInterval * 1.4f));
            return true;
        }

        public static bool IsPointHitBySpikeRays(
            Vector3 origin,
            Vector3 targetPos,
            Vector3[] rayDirs,
            int rayCount,
            float rayLength,
            float halfWidth)
        {
            if (rayDirs == null || rayCount <= 0 || rayLength <= 0f || halfWidth <= 0f) return false;

            Vector2 toTarget = new Vector2(targetPos.x - origin.x, targetPos.z - origin.z);
            float halfWidthSq = halfWidth * halfWidth;

            for (int i = 0; i < rayCount && i < rayDirs.Length; i++)
            {
                Vector2 dir = new Vector2(rayDirs[i].x, rayDirs[i].z);
                float lenSq = dir.sqrMagnitude;
                if (lenSq <= 0.00001f) continue;
                dir /= Mathf.Sqrt(lenSq);

                float projection = Vector2.Dot(toTarget, dir);
                if (projection < 0f || projection > rayLength) continue;

                Vector2 closest = dir * projection;
                if ((toTarget - closest).sqrMagnitude <= halfWidthSq)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsPointInBlizzardRing(Vector3 center, Vector3 targetPos, float innerRadius, float outerRadius)
        {
            float dx = targetPos.x - center.x;
            float dz = targetPos.z - center.z;
            float distSq = dx * dx + dz * dz;
            return distSq >= innerRadius * innerRadius && distSq <= outerRadius * outerRadius;
        }

        private float BlizzardInnerRadius => Mathf.Max(0.5f, bossData.blizzardSafeInnerRadius);
        private float BlizzardOuterRadius => Mathf.Max(BlizzardInnerRadius + 0.5f, bossData.blizzardOuterRadius);

        private void SpawnBlizzard(GroundFxMotion motion, float duration = 0f)
        {
            blizzardHandle = groundFx?.Spawn(new GroundFxRequest(transform, transform.position, BlizzardOuterRadius,
                GroundFxPalette.Danger, motion, duration)
            {
                Shape = GroundFxShape.Ring,
                InnerRadius = BlizzardInnerRadius
            }) ?? 0;
        }

        private void HideAllFrostVisuals()
        {
            for (int i = 0; i < spikeHandles.Length; i++) groundFx?.Release(ref spikeHandles[i]);
            groundFx?.Release(ref blizzardHandle);
        }

        private void UpdateAnimationState()
        {
            if (meshAnimator == null) return;

            bool isCasting = state == FrostLichState.TelegraphingSpikes
                || state == FrostLichState.ShowingSpikes
                || state == FrostLichState.TelegraphingBlizzard
                || state == FrostLichState.ActiveBlizzard;

            if (isCasting)
            {
                if (meshAnimator.IsPlaying)
                {
                    meshAnimator.Pause();
                }
                if (bodyMeshFilter != null && castMesh != null && bodyMeshFilter.sharedMesh != castMesh)
                {
                    bodyMeshFilter.sharedMesh = castMesh;
                }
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

        protected override void Die()
        {
            state = FrostLichState.Idle;
            isMoving = false;
            HideAllFrostVisuals();
            meshAnimator?.Stop();
            base.Die();
        }

        public override void Despawn()
        {
            state = FrostLichState.Idle;
            isMoving = false;
            HideAllFrostVisuals();
            meshAnimator?.Stop();
            base.Despawn();
        }
    }
}
