using System;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Combat;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;

namespace ProjectB.Core
{
    /// <summary>
    /// Tuning parameters for <see cref="CombatSteeringCore"/>. Plain struct so both
    /// dev-only <see cref="BalanceBot.BalanceBotBrain"/> and release <see cref="Attract.AttractPilot"/> share it.
    /// </summary>
    public struct CombatSteeringParams
    {
        public float ThreatRadius;
        public float RepulsionWeight;
        public float ProjectileDodgeRadius;
        public float ProjectileDodgeWeight;
        public float FrostZoneAvoidWeight;
        /// <summary>Share of <see cref="FrostZoneAvoidWeight"/> for puddles that only slow (ice, tar), 22.4h.</summary>
        public float SlowSurfaceAvoidShare;
        /// <summary>Step out of the hero's own harmful puddles too, while they hurt him (22.4h).</summary>
        public bool AvoidOwnSurfaces;
        public float BossTelegraphAvoidWeight;
        public float MeleePreferredDistance;
        public float RangedPreferredDistance;
        public float EngageWeight;
        public float StrafeWeight;
        public float StrafeFlipIntervalSeconds;
        public float PickupSearchRadius;
        public float PickupSafeThreatThreshold;
        public float PickupMinEnemyDistance;
        public float XpAttractWeight;
        public float CoinAttractWeight;
        public float ObstacleRayLength;
        public float StuckWindowSeconds;
        public float StuckMinDisplacement;
        public float UnstuckDurationSeconds;
        public float UltimateCheckRadius;
        public float ArenaHalfBound;
        public float WanderWeight;
        public float WanderFrequency;
        public float CenterPullRadius;
        public float CenterPullWeight;
        public bool EnablePickupAttraction;

        public static CombatSteeringParams CreateAttractDefaults(float arenaHalfBound)
        {
            return new CombatSteeringParams
            {
                ThreatRadius = 11f,
                RepulsionWeight = 3.6f,
                ProjectileDodgeRadius = 6f,
                ProjectileDodgeWeight = 4.2f,
                FrostZoneAvoidWeight = 4.0f,
                SlowSurfaceAvoidShare = 0.5f,
                AvoidOwnSurfaces = true,
                BossTelegraphAvoidWeight = 7.0f,
                MeleePreferredDistance = 2.4f,
                RangedPreferredDistance = 5.4f,
                EngageWeight = 1.85f,
                StrafeWeight = 1.15f,
                StrafeFlipIntervalSeconds = 5.5f,
                ObstacleRayLength = 3.6f,
                StuckWindowSeconds = 1.1f,
                StuckMinDisplacement = 0.65f,
                UnstuckDurationSeconds = 0.65f,
                UltimateCheckRadius = 7.5f,
                ArenaHalfBound = arenaHalfBound,
                WanderWeight = 0.45f,
                WanderFrequency = 0.55f,
                CenterPullRadius = 38f,
                CenterPullWeight = 2.2f,
                EnablePickupAttraction = false
            };
        }
    }

    /// <summary>
    /// Shared Zero-GC steering & threat-avoidance core compiled in ALL builds (Editor, Dev, and Release WebGL).
    /// </summary>
    public sealed class CombatSteeringCore
    {
        public delegate void ExtraSteerHook(Vector3 heroPos, ref Vector3 repulsion, ref Vector3 desired, float nearestEnemyDistSq, bool isMeleePrimary);

        private static readonly Vector3[] RayDirs =
        {
            new Vector3( 1f, 0f,  0f),
            new Vector3( 0.70710678f, 0f,  0.70710678f),
            new Vector3( 0f, 0f,  1f),
            new Vector3(-0.70710678f, 0f,  0.70710678f),
            new Vector3(-1f, 0f,  0f),
            new Vector3(-0.70710678f, 0f, -0.70710678f),
            new Vector3( 0f, 0f, -1f),
            new Vector3( 0.70710678f, 0f, -0.70710678f)
        };

        private readonly Collider[] enemyHitBuffer = new Collider[128];
        private readonly Collider[] pickupHitBuffer = new Collider[128];
        private readonly RaycastHit[] rayHitBuffer = new RaycastHit[4];

        private int enemyLayerMask;
        private int pickupLayerMask;
        private int obstacleLayerMask;

        private Vector2 currentMoveDir = Vector2.right;
        private float strafeSign = 1f;
        private float nextStrafeFlipTime;
        private Vector3 stuckAnchorPos;
        private float stuckTimer;
        private float unstuckTimer;
        private Vector2 unstuckDir;
        private System.Random rng = new System.Random(42);
        private float elapsedTime;

        public Vector2 CurrentMoveDir => currentMoveDir;

        /// <summary>Poison canals of the arena (22.5a4): the pilot and the bot never step into open liquid.</summary>
        public ProjectB.Data.CanalLayout Canals { get; set; }
        public int EnemiesInUltRadius { get; private set; }
        public float NearestEnemyDistSq { get; private set; }

        public void Reset(Vector3 heroPos, int seed, float initialStrafeFlipInterval)
        {
            ResolveLayerMasks();
            rng = new System.Random(seed != 0 ? seed : 42);
            stuckAnchorPos = heroPos;
            stuckTimer = 0f;
            unstuckTimer = 0f;
            strafeSign = 1f;
            elapsedTime = 0f;
            nextStrafeFlipTime = Time.time + Mathf.Max(1f, initialStrafeFlipInterval);
            currentMoveDir = Vector2.right;
            EnemiesInUltRadius = 0;
            NearestEnemyDistSq = float.MaxValue;
        }

        public void ResolveLayerMasks()
        {
            int enemyMask = LayerMask.GetMask("Enemy", "Enemies");
            enemyLayerMask = enemyMask != 0 ? enemyMask : (1 << 8);

            int pickupsMask = LayerMask.GetMask("Pickups");
            pickupLayerMask = pickupsMask != 0 ? pickupsMask : ~0;

            obstacleLayerMask = ProjectB.Arena.ArenaLayers.Solid;
        }

        public Vector2 Step(
            float stepDelta,
            in CombatSteeringParams p,
            HeroHealth heroHealth,
            HeroCombat heroCombat,
            HeroAbilities heroAbilities,
            EnemySpawner enemySpawner,
            EnemyProjectilePool enemyProjectilePool,
            EnemyBase ignoreRepulsionEnemy = null,
            ExtraSteerHook extraHook = null)
        {
            if (heroHealth == null || heroHealth.IsDead)
            {
                EnemiesInUltRadius = 0;
                NearestEnemyDistSq = float.MaxValue;
                return Vector2.zero;
            }

            elapsedTime += Mathf.Max(0f, stepDelta);
            Vector3 heroPos = heroHealth.transform.position;
            heroPos.y = 0f;

            if (Time.time >= nextStrafeFlipTime)
            {
                strafeSign = -strafeSign;
                float jitter = p.WanderWeight > 0f ? (float)(rng.NextDouble() * 2.5 - 1.0) : 0f;
                nextStrafeFlipTime = Time.time + Mathf.Max(1.5f, p.StrafeFlipIntervalSeconds + jitter);
            }

            // 1. Stuck detector
            stuckTimer += stepDelta;
            if (unstuckTimer > 0f)
            {
                unstuckTimer -= stepDelta;
                currentMoveDir = KeepOffCanals(heroPos, unstuckDir);
                return currentMoveDir;
            }

            if (stuckTimer >= p.StuckWindowSeconds)
            {
                float movedSq = (heroPos - stuckAnchorPos).sqrMagnitude;
                stuckAnchorPos = heroPos;
                stuckTimer = 0f;

                if (movedSq < p.StuckMinDisplacement * p.StuckMinDisplacement && currentMoveDir.sqrMagnitude > 0.05f)
                {
                    PickUnstuckDirection(heroPos, p.ObstacleRayLength);
                    unstuckTimer = p.UnstuckDurationSeconds;
                    strafeSign = -strafeSign;
                    currentMoveDir = KeepOffCanals(heroPos, unstuckDir);
                    return currentMoveDir;
                }
            }

            // 2. Evaluate enemy threats, nearest enemy, and ultimate readiness
            Vector3 repulsion = Vector3.zero;
            Vector3 nearestEnemyPos = Vector3.zero;
            float nearestEnemyDistSq = float.MaxValue;
            int enemiesInUlt = 0;
            int veryCloseEnemies = 0;
            float ultRadiusSq = p.UltimateCheckRadius * p.UltimateCheckRadius;
            float threatRadiusSq = p.ThreatRadius * p.ThreatRadius;
            const float veryCloseRadiusSq = 1.7f * 1.7f;

            int enemyCount = Physics.OverlapSphereNonAlloc(heroPos, p.ThreatRadius, enemyHitBuffer, enemyLayerMask);
            for (int i = 0; i < enemyCount; i++)
            {
                Collider col = enemyHitBuffer[i];
                if (col == null) continue;

                if (!col.TryGetComponent(out EnemyBase enemy)) enemy = col.GetComponentInParent<EnemyBase>();
                if (enemy == null || enemy.IsDead) continue;

                Vector3 ePos = enemy.transform.position;
                Vector3 toHero = heroPos - ePos;
                toHero.y = 0f;
                float distSq = toHero.sqrMagnitude;
                if (distSq > threatRadiusSq) continue;

                if (distSq < nearestEnemyDistSq)
                {
                    nearestEnemyDistSq = distSq;
                    nearestEnemyPos = ePos;
                }
                if (distSq <= ultRadiusSq)
                {
                    enemiesInUlt++;
                }
                if (distSq < veryCloseRadiusSq)
                {
                    veryCloseEnemies++;
                }

                float weight = p.RepulsionWeight;
                if (enemy.IsMiniBoss || enemy.IsBoss)
                {
                    weight *= ReferenceEquals(enemy, ignoreRepulsionEnemy) ? 0.25f : 1.8f;
                }
                if (enemy is ExploderEnemy) weight *= 2.2f;

                if (enemy is ChargerEnemy charger &&
                    (charger.CurrentState == ChargerEnemy.ChargeState.WindingUp ||
                     charger.CurrentState == ChargerEnemy.ChargeState.Charging))
                {
                    Vector3 cDir = charger.LockedChargeDirection;
                    Vector3 perp = new Vector3(-cDir.z, 0f, cDir.x);
                    if (Vector3.Dot(perp, toHero) < 0f) perp = -perp;
                    repulsion += perp * p.BossTelegraphAvoidWeight;
                }

                float safeDistSq = Mathf.Max(0.4f, distSq);
                Vector3 awayDir = distSq > 0.0001f ? toHero / Mathf.Sqrt(distSq) : Vector3.forward;
                repulsion += awayDir * (weight / safeDistSq);
            }

            EnemiesInUltRadius = enemiesInUlt;
            NearestEnemyDistSq = nearestEnemyDistSq;

            // 3. Enemy projectile dodging (O(N), zero PhysX)
            AddProjectileAvoidance(heroPos, in p, enemyProjectilePool, ref repulsion);

            // 4. Frost Wisp slow zones avoidance (O(N), zero PhysX)
            AddFrostZoneAvoidance(heroPos, in p, enemySpawner, ref repulsion);
            AddSurfaceHazardAvoidance(heroPos, in p, enemySpawner != null ? enemySpawner.Elemental : null, ref repulsion);

            // 5. Combat engagement & circular kiting
            bool isMeleePrimary = IsMeleePrimaryHero(heroCombat);
            bool meleeHasNoActiveAbilities = isMeleePrimary && (heroAbilities == null || heroAbilities.ActiveAbilities.Count == 0);
            if (meleeHasNoActiveAbilities && veryCloseEnemies == 0 && nearestEnemyDistSq < float.MaxValue)
            {
                repulsion *= 0.22f;
            }

            Vector3 desired = Vector3.zero;
            extraHook?.Invoke(heroPos, ref repulsion, ref desired, nearestEnemyDistSq, isMeleePrimary);
            desired += repulsion;

            float preferredDist = isMeleePrimary ? p.MeleePreferredDistance : p.RangedPreferredDistance;
            if (nearestEnemyDistSq < float.MaxValue)
            {
                float nearestDist = Mathf.Sqrt(nearestEnemyDistSq);
                Vector3 toNearest = nearestEnemyPos - heroPos;
                toNearest.y = 0f;
                Vector3 dirToNearest = nearestDist > 0.01f ? toNearest / nearestDist : Vector3.forward;
                Vector3 tangent = new Vector3(-dirToNearest.z, 0f, dirToNearest.x) * strafeSign;

                if (meleeHasNoActiveAbilities && veryCloseEnemies == 0)
                {
                    desired += tangent * (p.StrafeWeight * 1.15f);
                    if (nearestDist > 1.85f)
                    {
                        desired += dirToNearest * (p.EngageWeight * 1.6f);
                    }
                }
                else
                {
                    desired += tangent * p.StrafeWeight;
                    if (nearestDist > preferredDist)
                    {
                        float engageScale = isMeleePrimary ? p.EngageWeight * 1.4f : p.EngageWeight;
                        desired += dirToNearest * engageScale;
                    }
                }
            }

            // 6. Optional pickup attraction when close-range threat is low
            if (p.EnablePickupAttraction)
            {
                float threatMag = repulsion.magnitude;
                if (nearestEnemyDistSq > p.PickupMinEnemyDistance * p.PickupMinEnemyDistance &&
                    threatMag < p.PickupSafeThreatThreshold)
                {
                    desired += ComputePickupAttraction(heroPos, in p);
                }
            }

            // 7. Organic wander & soft center pull (keeps attract fight lively and non-robotic)
            if (p.WanderWeight > 0f)
            {
                float a1 = elapsedTime * p.WanderFrequency;
                float a2 = elapsedTime * (p.WanderFrequency * 0.63f) + 1.7f;
                desired += new Vector3(Mathf.Cos(a1) + 0.5f * Mathf.Sin(a2), 0f, Mathf.Sin(a1) - 0.5f * Mathf.Cos(a2)) * p.WanderWeight;
            }
            if (p.CenterPullRadius > 0f)
            {
                float sqDistFromCenter = heroPos.x * heroPos.x + heroPos.z * heroPos.z;
                if (sqDistFromCenter > p.CenterPullRadius * p.CenterPullRadius)
                {
                    float dist = Mathf.Sqrt(sqDistFromCenter);
                    desired += new Vector3(-heroPos.x / dist, 0f, -heroPos.z / dist) * p.CenterPullWeight;
                }
            }

            // 8. Arena wall boundary push
            if (Mathf.Abs(heroPos.x) > p.ArenaHalfBound)
            {
                desired.x += -Mathf.Sign(heroPos.x) * 4.5f;
            }
            if (Mathf.Abs(heroPos.z) > p.ArenaHalfBound)
            {
                desired.z += -Mathf.Sign(heroPos.z) * 4.5f;
            }

            // Default fallback drift if completely calm
            if (desired.sqrMagnitude < 0.001f)
            {
                desired = new Vector3(Mathf.Cos(Time.time * 0.6f), 0f, Mathf.Sin(Time.time * 0.6f));
            }

            desired.y = 0f;
            Vector3 desiredNorm = desired.normalized;

            // 9. 8-ray RaycastNonAlloc obstacle avoidance
            Vector3 steered = SteerAroundObstacles(heroPos, desiredNorm, p.ObstacleRayLength);
            currentMoveDir = KeepOffCanals(heroPos, new Vector2(steered.x, steered.z));
            return currentMoveDir;
        }

        private static void AddProjectileAvoidance(Vector3 heroPos, in CombatSteeringParams p, EnemyProjectilePool enemyProjectilePool, ref Vector3 repulsion)
        {
            if (enemyProjectilePool == null) return;
            var projectiles = enemyProjectilePool.ActiveProjectiles;
            if (projectiles == null || projectiles.Count == 0) return;

            float dodgeRadiusSq = p.ProjectileDodgeRadius * p.ProjectileDodgeRadius;
            int count = projectiles.Count;

            for (int i = 0; i < count; i++)
            {
                EnemyProjectile proj = projectiles[i];
                if (proj == null || !proj.IsActive) continue;

                Vector3 pPos = proj.transform.position;
                Vector3 toHero = heroPos - pPos;
                toHero.y = 0f;
                float distSq = toHero.sqrMagnitude;
                if (distSq > dodgeRadiusSq || distSq < 0.001f) continue;

                Vector3 pDir = proj.Direction;
                pDir.y = 0f;
                if (Vector3.Dot(toHero, pDir) <= 0f) continue;

                Vector3 perp = new Vector3(-pDir.z, 0f, pDir.x);
                if (Vector3.Dot(perp, toHero) < 0f) perp = -perp;
                float urgency = 1f - Mathf.Clamp01(Mathf.Sqrt(distSq) / p.ProjectileDodgeRadius);
                repulsion += perp * (p.ProjectileDodgeWeight * (0.5f + urgency));
            }
        }

        private static void AddFrostZoneAvoidance(Vector3 heroPos, in CombatSteeringParams p, EnemySpawner enemySpawner, ref Vector3 repulsion)
        {
            if (enemySpawner == null) return;
            var zones = enemySpawner.ActiveFrostZones;
            if (zones == null || zones.Count == 0) return;

            int count = zones.Count;
            for (int i = 0; i < count; i++)
            {
                FrostSlowZone z = zones[i];
                if (z == null || !z.IsActive) continue;

                Vector3 diff = heroPos - z.transform.position;
                diff.y = 0f;
                float safeR = z.Radius + 0.9f;
                if (diff.sqrMagnitude < safeR * safeR)
                {
                    Vector3 away = diff.sqrMagnitude > 0.001f ? diff.normalized : Vector3.forward;
                    repulsion += away * p.FrostZoneAvoidWeight;
                }
            }
        }

        private const float SurfaceAvoidRadius = 2.5f;
        // How far outside a harmful cloud the hero starts to step away from it.
        private const float CloudAvoidMargin = 1.0f;

        /// <summary>
        /// Harmful puddles and clouds push the hero out like the slowing zones (21.7c; 22.4h: of any owner). Fire,
        /// poison and live water push hardest, ice and tar by <see cref="CombatSteeringParams.SlowSurfaceAvoidShare"/>,
        /// plain water and steam not at all. The hero's own count while they hurt him
        /// (<see cref="ElementalSystem.OwnSurfacesHurtHero"/>) and <see cref="CombatSteeringParams.AvoidOwnSurfaces"/>.
        /// </summary>
        public static void AddSurfaceHazardAvoidance(Vector3 heroPos, in CombatSteeringParams p, ElementalSystem elemental, ref Vector3 repulsion)
        {
            if (elemental == null) return;
            bool includeOwn = p.AvoidOwnSurfaces && elemental.OwnSurfacesHurtHero;

            // Cells within reach push the hero out, the nearer the stronger (21.18: puddles of any shape).
            SurfaceSystem surfaces = elemental.Surfaces;
            if (surfaces != null && surfaces.ActiveCount > 0 &&
                surfaces.TryGetHazardAvoidance(heroPos, SurfaceAvoidRadius, includeOwn, p.SlowSurfaceAvoidShare, out Vector3 away))
            {
                repulsion += away * p.FrostZoneAvoidWeight;
            }

            // Steam under current shocks the hero; plain steam only wets him.
            CloudSystem clouds = elemental.Clouds;
            if (clouds == null || clouds.ActiveCount == 0) return;
            for (int slot = 0; slot < clouds.Capacity; slot++)
            {
                if (!clouds.TryGetCloud(slot, out CloudType type, out ElementOwner owner, out Vector3 center, out float radius)) continue;
                if (type != CloudType.ElectrifiedSteam || (owner == ElementOwner.Hero && !includeOwn)) continue;
                Vector3 diff = heroPos - center;
                diff.y = 0f;
                float reach = radius + CloudAvoidMargin;
                float d2 = diff.sqrMagnitude;
                if (d2 >= reach * reach) continue;
                Vector3 dir = d2 > 0.001f ? diff / Mathf.Sqrt(d2) : Vector3.forward;
                repulsion += dir * p.FrostZoneAvoidWeight;
            }
        }

        private Vector3 ComputePickupAttraction(Vector3 heroPos, in CombatSteeringParams p)
        {
            int count = Physics.OverlapSphereNonAlloc(heroPos, p.PickupSearchRadius, pickupHitBuffer, pickupLayerMask);
            if (count == 0) return Vector3.zero;

            Vector3 bestXpPos = Vector3.zero;
            float bestXpDistSq = float.MaxValue;
            Vector3 bestCoinPos = Vector3.zero;
            float bestCoinDistSq = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider col = pickupHitBuffer[i];
                if (col == null) continue;

                Vector3 pos = col.transform.position;
                Vector3 diff = pos - heroPos;
                diff.y = 0f;
                float dSq = diff.sqrMagnitude;

                if (col.TryGetComponent<XpCrystal>(out _))
                {
                    if (dSq < bestXpDistSq)
                    {
                        bestXpDistSq = dSq;
                        bestXpPos = pos;
                    }
                }
                else if (col.TryGetComponent<CoinPickup>(out _))
                {
                    if (dSq < bestCoinDistSq)
                    {
                        bestCoinDistSq = dSq;
                        bestCoinPos = pos;
                    }
                }
            }

            if (bestXpDistSq < float.MaxValue && bestXpDistSq > 0.25f)
            {
                Vector3 dir = bestXpPos - heroPos;
                dir.y = 0f;
                return dir.normalized * p.XpAttractWeight;
            }

            if (bestCoinDistSq < float.MaxValue && bestCoinDistSq > 0.25f)
            {
                Vector3 dir = bestCoinPos - heroPos;
                dir.y = 0f;
                return dir.normalized * p.CoinAttractWeight;
            }

            return Vector3.zero;
        }

        private Vector3 SteerAroundObstacles(Vector3 heroPos, Vector3 desiredDir, float rayLen)
        {
            if (obstacleLayerMask == 0) return desiredDir;

            Vector3 origin = heroPos + Vector3.up * 0.6f;
            if (Physics.RaycastNonAlloc(origin, desiredDir, rayHitBuffer, rayLen * 0.85f, obstacleLayerMask, QueryTriggerInteraction.Ignore) == 0)
            {
                return desiredDir;
            }

            Vector3 bestDir = desiredDir;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < RayDirs.Length; i++)
            {
                Vector3 cand = RayDirs[i];
                int hits = Physics.RaycastNonAlloc(origin, cand, rayHitBuffer, rayLen, obstacleLayerMask, QueryTriggerInteraction.Ignore);
                float clearance = hits == 0 ? 1f : (rayHitBuffer[0].distance / rayLen) - 1.1f;
                float align = Vector3.Dot(cand, desiredDir);
                float score = align + clearance * 1.4f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestDir = cand;
                }
            }

            return bestDir;
        }

        private const float CanalLookAhead = 1.4f;

        /// <summary>
        /// The move turned off a poison canal (22.5a4): when open liquid lies within <see cref="CanalLookAhead"/> along
        /// it, the closest of the eight directions that stays dry, or a stop when none does.
        /// </summary>
        public Vector2 KeepOffCanals(Vector3 heroPos, Vector2 move)
        {
            ProjectB.Data.CanalLayout canals = Canals;
            if (canals == null || canals.IsEmpty || move.sqrMagnitude < 1e-4f) return move;
            var dir = new Vector3(move.x, 0f, move.y);
            if (!LeadsIntoCanal(canals, heroPos, dir.normalized)) return move;

            Vector2 best = Vector2.zero;
            float bestAlign = float.NegativeInfinity;
            for (int i = 0; i < RayDirs.Length; i++)
            {
                Vector3 cand = RayDirs[i];
                if (LeadsIntoCanal(canals, heroPos, cand)) continue;
                float align = Vector3.Dot(cand, dir);
                if (align <= bestAlign) continue;
                bestAlign = align;
                best = new Vector2(cand.x, cand.z);
            }
            return best;
        }

        private static bool LeadsIntoCanal(ProjectB.Data.CanalLayout canals, Vector3 heroPos, Vector3 dir)
        {
            for (float d = 0.5f; d <= CanalLookAhead; d += 0.45f)
            {
                Vector3 q = heroPos + dir * d;
                if (canals.IsLiquid(q.x, q.z)) return true;
            }
            return false;
        }

        private void PickUnstuckDirection(Vector3 heroPos, float rayLen)
        {
            Vector3 origin = heroPos + Vector3.up * 0.6f;
            int start = rng.Next(0, RayDirs.Length);

            for (int offset = 0; offset < RayDirs.Length; offset++)
            {
                Vector3 cand = RayDirs[(start + offset) % RayDirs.Length];
                if (obstacleLayerMask == 0 ||
                    Physics.RaycastNonAlloc(origin, cand, rayHitBuffer, rayLen, obstacleLayerMask, QueryTriggerInteraction.Ignore) == 0)
                {
                    unstuckDir = new Vector2(cand.x, cand.z);
                    return;
                }
            }

            Vector3 fallback = RayDirs[start];
            unstuckDir = new Vector2(fallback.x, fallback.z);
        }

        public static bool IsMeleePrimaryHero(HeroCombat heroCombat)
        {
            if (heroCombat == null || heroCombat.ActiveWeapons == null || heroCombat.ActiveWeapons.Count == 0)
            {
                return false;
            }
            return heroCombat.ActiveWeapons[0] != null && heroCombat.ActiveWeapons[0].IsMelee;
        }
    }
}
