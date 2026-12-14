using UnityEngine;
using ProjectB.Arena;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.Player
{
    /// <summary>
    /// Soft crowd contact for the hero (22.12b): replaces rigid PhysX hero-vs-enemy collisions so the hero glides
    /// without friction along enemies, pushes regular enemies sideways out of the path by tier share, ramps into a
    /// surge to break out of encirclements, never pushes bosses/mini-bosses, and resolves overlaps smoothly without
    /// pushing the hero into poison canals. Zero-GC in <see cref="Resolve"/>.
    /// </summary>
    public sealed class HeroCrowdContact
    {
        private const int MaxContacts = 32;
        private const int MaxConstraints = 24;
        private const float BroadRejectDistSq = 36f;
        private const float DefaultHeroRadius = 0.55f;
        private const float DefaultEnemySolidPadding = 0.05f;
        private const float FallbackCoordPadding = 3f;
        private const float Epsilon = 1e-4f;

        private struct Contact
        {
            public EnemyBase Enemy;
            public Vector3 EnemyPos;
            public float NormalX;
            public float NormalZ;
            public float BasePass;
            public float EffPass;
            public float Into;
            public float Penetration;
            public bool IsBoss;
            public bool CanPush;
        }

        private struct Constraint
        {
            public float NormalX;
            public float NormalZ;
            public float Bound;
        }

        private readonly EnemyRegistry registry;
        private readonly ArenaGenerator arena;
        private readonly HeroCrowdConfig config;
        private readonly Contact[] contacts = new Contact[MaxContacts];
        private readonly Constraint[] constraints = new Constraint[MaxConstraints];
        private readonly Constraint[] baseConstraints = new Constraint[MaxConstraints];

        private ObstacleGrid overrideGrid;
        private CanalLayout overrideCanals;
        private CanalSettings overrideCanalSettings;
        private float overrideMaxArenaCoord;
        private bool hasEnvironmentOverride;

        private float surgeBlockedTime;
        private bool hasSurgeDirection;
        private Vector3 surgeDirection;
        private Vector3 lastHeroPos;
        private bool hasLastHeroPos;
        private float lastDesiredSpeed;
        private Vector3 lastDesiredDir;

        public float SurgeFraction { get; private set; }

        public HeroCrowdContact(EnemyRegistry registry, ArenaGenerator arena = null, HeroCrowdConfig config = null)
        {
            this.registry = registry;
            this.arena = arena;
            this.config = config != null ? config : HeroCrowdConfig.Default;
        }

        /// <summary>Overrides arena grid/canals/bounds for deterministic EditMode tests without a scene ArenaGenerator.</summary>
        public void SetEnvironment(ObstacleGrid grid, CanalLayout canals = null, CanalSettings canalSettings = null, float maxArenaCoord = 0f)
        {
            overrideGrid = grid;
            overrideCanals = canals;
            overrideCanalSettings = canalSettings;
            overrideMaxArenaCoord = maxArenaCoord;
            hasEnvironmentOverride = true;
        }

        public void Reset()
        {
            surgeBlockedTime = 0f;
            hasSurgeDirection = false;
            surgeDirection = Vector3.zero;
            hasLastHeroPos = false;
            lastHeroPos = Vector3.zero;
            lastDesiredSpeed = 0f;
            lastDesiredDir = Vector3.zero;
            SurgeFraction = 0f;
        }

        public Vector3 Resolve(Vector3 heroPosition, Vector3 desiredVelocity, float dt)
        {
            if (registry == null || registry.Count == 0)
            {
                Reset();
                lastHeroPos = heroPosition;
                hasLastHeroPos = true;
                return desiredVelocity;
            }

            float desiredX = desiredVelocity.x;
            float desiredZ = desiredVelocity.z;
            float desiredSq = desiredX * desiredX + desiredZ * desiredZ;
            bool hasInput = desiredSq > 1e-6f;
            float desiredSpeed = hasInput ? Mathf.Sqrt(desiredSq) : 0f;
            float dirX = hasInput ? desiredX / desiredSpeed : 0f;
            float dirZ = hasInput ? desiredZ / desiredSpeed : 0f;

            // 1. Update surge direction & current ramp factor
            if (!hasInput)
            {
                surgeBlockedTime = 0f;
                hasSurgeDirection = false;
                SurgeFraction = 0f;
            }
            else if (hasSurgeDirection && (dirX * surgeDirection.x + dirZ * surgeDirection.z) < config.surgeSameDirectionDot)
            {
                surgeBlockedTime = 0f;
                SurgeFraction = 0f;
                surgeDirection = new Vector3(dirX, 0f, dirZ);
            }
            else if (!hasSurgeDirection)
            {
                surgeDirection = new Vector3(dirX, 0f, dirZ);
                hasSurgeDirection = true;
            }

            float surgeT = surgeBlockedTime <= config.surgeDelaySeconds
                ? 0f
                : Mathf.Clamp01((surgeBlockedTime - config.surgeDelaySeconds) / Mathf.Max(0.01f, config.surgeRampSeconds));
            SurgeFraction = surgeT;

            ResolveEnvironment(out ObstacleGrid grid, out CanalLayout canals, out CanalSettings canalSettings, out float maxArenaCoord);

            // 2. Gather contacts from EnemyRegistry (zero-GC struct enumerator)
            int contactCount = GatherContacts(heroPosition, hasInput, dirX, dirZ, desiredSpeed, surgeT, canals);
            if (contactCount == 0)
            {
                surgeBlockedTime = 0f;
                SurgeFraction = 0f;
                lastHeroPos = heroPosition;
                hasLastHeroPos = true;
                lastDesiredSpeed = desiredSpeed;
                lastDesiredDir = new Vector3(dirX, 0f, dirZ);
                return desiredVelocity;
            }

            // 3. Solve 2D half-space velocity constraints (order-independent)
            float resVelX = desiredX;
            float resVelZ = desiredZ;
            float baseVelX = desiredX;
            float baseVelZ = desiredZ;
            bool anyNonBossImpeding = false;

            if (hasInput)
            {
                int constraintCount = BuildConstraints(contactCount, out anyNonBossImpeding);
                if (constraintCount > 0)
                {
                    SolveHalfSpaceProjection2D(desiredX, desiredZ, desiredSpeed, dirX, dirZ, constraints, constraintCount, out resVelX, out resVelZ);
                    if (anyNonBossImpeding)
                    {
                        SolveHalfSpaceProjection2D(desiredX, desiredZ, desiredSpeed, dirX, dirZ, baseConstraints, constraintCount, out baseVelX, out baseVelZ);
                    }
                }
            }
            else
            {
                resVelX = 0f;
                resVelZ = 0f;
            }

            float resolvedSpeed = Mathf.Sqrt(resVelX * resVelX + resVelZ * resVelZ);

            // 4. Displace pushable enemies sideways out of the hero's path (clamped by ObstacleGrid)
            if (hasInput && dt > 0f)
            {
                float perpX = -dirZ;
                float perpZ = dirX;
                float maxPushStep = resolvedSpeed * dt;

                for (int i = 0; i < contactCount; i++)
                {
                    ref Contact c = ref contacts[i];
                    if (!c.CanPush || c.Into <= Epsilon || c.EffPass <= 0f) continue;

                    float toEnemyX = c.EnemyPos.x - heroPosition.x;
                    float toEnemyZ = c.EnemyPos.z - heroPosition.z;
                    float side = toEnemyX * perpX + toEnemyZ * perpZ;
                    float sign;
                    if (Mathf.Abs(side) > 0.01f)
                    {
                        sign = side > 0f ? 1f : -1f;
                    }
                    else
                    {
                        sign = (c.Enemy.GetEntityId().GetHashCode() & 1) == 0 ? 1f : -1f;
                    }

                    Vector3 sideDir = new Vector3(perpX * sign, 0f, perpZ * sign);
                    float step = Mathf.Min(desiredSpeed * dt * c.EffPass, maxPushStep);
                    if (step <= 1e-5f) continue;

                    Vector3 nextPos = StepEnemySafely(c.EnemyPos, sideDir, step, grid, maxArenaCoord);
                    c.Enemy.transform.position = nextPos;
                    c.EnemyPos = nextPos;
                }
            }

            // 5. Gentle overlap separation (<= maxDepenetrationSpeed, enemy moves more, never into canal)
            float sepHeroX = 0f;
            float sepHeroZ = 0f;
            for (int i = 0; i < contactCount; i++)
            {
                ref Contact c = ref contacts[i];
                if (c.Penetration <= 0f) continue;

                float sepSpeed = Mathf.Min(config.maxDepenetrationSpeed, c.Penetration * config.depenetrationRate);
                if (c.CanPush)
                {
                    if (dt > 0f)
                    {
                        float enemyStep = sepSpeed * config.enemySeparationShare * dt;
                        if (enemyStep > 1e-5f)
                        {
                            Vector3 awayDir = new Vector3(-c.NormalX, 0f, -c.NormalZ);
                            Vector3 nextPos = StepEnemySafely(c.EnemyPos, awayDir, enemyStep, grid, maxArenaCoord);
                            c.Enemy.transform.position = nextPos;
                            c.EnemyPos = nextPos;
                        }
                    }

                    float heroShare = sepSpeed * (1f - config.enemySeparationShare);
                    if (hasInput && c.Into > 0f)
                    {
                        heroShare *= 1f - c.EffPass;
                    }
                    sepHeroX += c.NormalX * heroShare;
                    sepHeroZ += c.NormalZ * heroShare;
                }
                else
                {
                    sepHeroX += c.NormalX * sepSpeed;
                    sepHeroZ += c.NormalZ * sepSpeed;
                }
            }

            float sepSq = sepHeroX * sepHeroX + sepHeroZ * sepHeroZ;
            if (sepSq > config.maxDepenetrationSpeed * config.maxDepenetrationSpeed)
            {
                float scale = config.maxDepenetrationSpeed / Mathf.Sqrt(sepSq);
                sepHeroX *= scale;
                sepHeroZ *= scale;
                sepSq = config.maxDepenetrationSpeed * config.maxDepenetrationSpeed;
            }

            if (sepSq > 1e-6f && canals != null && !canals.IsEmpty)
            {
                FilterSeparationForCanals(heroPosition, dt, canals, canalSettings, ref sepHeroX, ref sepHeroZ);
            }

            float finalX = resVelX + sepHeroX;
            float finalZ = resVelZ + sepHeroZ;

            // Ensure separation from minions never shoves the hero into a touching boss/mini-boss.
            for (int i = 0; i < contactCount; i++)
            {
                ref readonly Contact c = ref contacts[i];
                if (!c.IsBoss) continue;
                float dot = finalX * c.NormalX + finalZ * c.NormalZ;
                if (dot < 0f)
                {
                    finalX -= dot * c.NormalX;
                    finalZ -= dot * c.NormalZ;
                }
            }

            // 6. Update surge timer for next physics step (anti-oscillation)
            if (hasInput && anyNonBossImpeding && dt > 0f)
            {
                float baseFwd = baseVelX * dirX + baseVelZ * dirZ;
                bool baseBlocked = baseFwd < config.surgeBlockedThreshold * desiredSpeed;
                bool actualBlocked = hasLastHeroPos && lastDesiredSpeed > 1e-3f &&
                    ((heroPosition.x - lastHeroPos.x) * lastDesiredDir.x + (heroPosition.z - lastHeroPos.z) * lastDesiredDir.z) <
                    config.surgeBlockedThreshold * lastDesiredSpeed * dt;

                if (baseBlocked || actualBlocked || surgeT > 0f)
                {
                    surgeBlockedTime += dt;
                }
                else
                {
                    surgeBlockedTime = 0f;
                    SurgeFraction = 0f;
                }
            }
            else if (!anyNonBossImpeding)
            {
                surgeBlockedTime = 0f;
                SurgeFraction = 0f;
            }

            lastHeroPos = heroPosition;
            hasLastHeroPos = true;
            lastDesiredSpeed = desiredSpeed;
            lastDesiredDir = new Vector3(dirX, 0f, dirZ);

            return new Vector3(finalX, desiredVelocity.y, finalZ);
        }

        private int GatherContacts(Vector3 heroPosition, bool hasInput, float dirX, float dirZ, float desiredSpeed, float surgeT, CanalLayout canals)
        {
            int count = 0;
            float contactPadding = config.contactPadding;

            foreach (EnemyBase enemy in registry)
            {
                if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;

                Vector3 ePos = enemy.transform.position;
                float dx = heroPosition.x - ePos.x;
                float dz = heroPosition.z - ePos.z;
                float distSq = dx * dx + dz * dz;
                if (distSq > BroadRejectDistSq) continue;

                float heroContact = enemy.HeroContactDistance;
                if (heroContact <= 0.01f) heroContact = enemy.BodyRadius + DefaultHeroRadius;
                float reach = heroContact + contactPadding;
                if (distSq >= reach * reach) continue;

                float dist;
                float nx;
                float nz;
                if (distSq > 1e-8f)
                {
                    dist = Mathf.Sqrt(distSq);
                    float inv = 1f / dist;
                    nx = dx * inv;
                    nz = dz * inv;
                }
                else
                {
                    dist = 0f;
                    ResolveDegenerateNormal(enemy, heroPosition, hasInput, dirX, dirZ, canals, out nx, out nz);
                }

                bool isBoss = enemy.IsBossOrMiniBoss;
                float basePass = ResolveBasePass(enemy, isBoss);
                float effPass = isBoss ? basePass : Mathf.Lerp(basePass, 1f, surgeT);
                bool canPush = !isBoss && !IsInUnpushableCharge(enemy);
                float into = hasInput ? -(dirX * desiredSpeed * nx + dirZ * desiredSpeed * nz) : 0f;

                float overlapRadius = Mathf.Max(0.05f, heroContact - DefaultEnemySolidPadding);
                float penetration = dist < overlapRadius ? overlapRadius - dist : 0f;

                int slot = count;
                if (slot < MaxContacts)
                {
                    count++;
                }
                else
                {
                    slot = FindReplaceableSlot(isBoss, basePass, into);
                    if (slot < 0) continue;
                }

                contacts[slot] = new Contact
                {
                    Enemy = enemy,
                    EnemyPos = ePos,
                    NormalX = nx,
                    NormalZ = nz,
                    BasePass = basePass,
                    EffPass = effPass,
                    Into = into,
                    Penetration = penetration,
                    IsBoss = isBoss,
                    CanPush = canPush
                };
            }

            return count;
        }

        private int FindReplaceableSlot(bool newIsBoss, float newBasePass, float newInto)
        {
            int worstSlot = -1;
            float worstScore = -1f;
            for (int i = 0; i < MaxContacts; i++)
            {
                if (contacts[i].IsBoss) continue;
                float score = contacts[i].BasePass - (contacts[i].Into > 0f ? 1f : 0f);
                if (score > worstScore)
                {
                    worstScore = score;
                    worstSlot = i;
                }
            }

            if (worstSlot < 0) return -1;
            if (newIsBoss) return worstSlot;
            float newScore = newBasePass - (newInto > 0f ? 1f : 0f);
            return newScore < worstScore ? worstSlot : -1;
        }

        private float ResolveBasePass(EnemyBase enemy, bool isBoss)
        {
            if (isBoss) return config.bossPass;
            if (enemy.IsElite) return config.elitePass;
            EnemyData data = enemy.EnemyData;
            if (data != null)
            {
                switch (data.tier)
                {
                    case EnemyTier.Fodder: return config.fodderPass;
                    case EnemyTier.Heavy: return config.heavyPass;
                }
            }
            return config.regularPass;
        }

        private static bool IsInUnpushableCharge(EnemyBase enemy)
        {
            if (enemy is ChargerEnemy charger &&
                (charger.CurrentState == ChargerEnemy.ChargeState.Charging ||
                 charger.CurrentState == ChargerEnemy.ChargeState.WindingUp))
            {
                return true;
            }
            if (enemy is DemonLordBoss demon &&
                (demon.CurrentState == DemonLordBoss.DemonLordState.Charging ||
                 demon.CurrentState == DemonLordBoss.DemonLordState.WindingUpCharge))
            {
                return true;
            }
            return false;
        }

        private static void ResolveDegenerateNormal(
            EnemyBase enemy, Vector3 heroPosition, bool hasInput, float dirX, float dirZ, CanalLayout canals,
            out float nx, out float nz)
        {
            if (hasInput)
            {
                nx = -dirX;
                nz = -dirZ;
                if (canals == null || canals.IsEmpty || !canals.IsLiquid(heroPosition.x + nx * 0.4f, heroPosition.z + nz * 0.4f))
                    return;
            }

            float angle = (enemy.GetEntityId().GetHashCode() & 7) * (Mathf.PI * 0.25f);
            nx = Mathf.Cos(angle);
            nz = Mathf.Sin(angle);
        }

        private int BuildConstraints(int contactCount, out bool anyNonBossImpeding)
        {
            anyNonBossImpeding = false;
            int count = 0;
            for (int i = 0; i < contactCount; i++)
            {
                ref readonly Contact c = ref contacts[i];
                if (c.Into <= Epsilon) continue;
                if (!c.IsBoss && c.BasePass < 0.999f) anyNonBossImpeding = true;

                float effBound = -c.EffPass * c.Into;
                float baseBound = -c.BasePass * c.Into;
                if (count < MaxConstraints)
                {
                    constraints[count] = new Constraint { NormalX = c.NormalX, NormalZ = c.NormalZ, Bound = effBound };
                    baseConstraints[count] = new Constraint { NormalX = c.NormalX, NormalZ = c.NormalZ, Bound = baseBound };
                    count++;
                }
                else
                {
                    int replace = FindLeastRestrictiveConstraint(count, c.IsBoss, effBound);
                    if (replace >= 0)
                    {
                        constraints[replace] = new Constraint { NormalX = c.NormalX, NormalZ = c.NormalZ, Bound = effBound };
                        baseConstraints[replace] = new Constraint { NormalX = c.NormalX, NormalZ = c.NormalZ, Bound = baseBound };
                    }
                }
            }
            return count;
        }

        private int FindLeastRestrictiveConstraint(int count, bool newIsBoss, float newEffBound)
        {
            int bestIdx = -1;
            float lowestBound = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (constraints[i].Bound < lowestBound)
                {
                    lowestBound = constraints[i].Bound;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0 && (newIsBoss || newEffBound > lowestBound)) return bestIdx;
            return -1;
        }

        private static void SolveHalfSpaceProjection2D(
            float desiredX, float desiredZ, float desiredSpeed, float dirX, float dirZ,
            Constraint[] list, int count, out float outX, out float outZ)
        {
            if (IsFeasible(desiredX, desiredZ, list, count))
            {
                outX = desiredX;
                outZ = desiredZ;
                return;
            }

            // Origin (0,0) is always feasible because every Bound <= 0.
            float bestX = 0f;
            float bestZ = 0f;
            float bestDistSq = desiredX * desiredX + desiredZ * desiredZ;

            // Single-line projections onto each constraint boundary.
            for (int i = 0; i < count; i++)
            {
                Constraint ci = list[i];
                float dot = ci.NormalX * desiredX + ci.NormalZ * desiredZ;
                float shift = ci.Bound - dot;
                float px = desiredX + shift * ci.NormalX;
                float pz = desiredZ + shift * ci.NormalZ;
                if ((px * dirX + pz * dirZ) < -Epsilon) continue;
                if (!IsFeasible(px, pz, list, count)) continue;

                float dx = px - desiredX;
                float dz = pz - desiredZ;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestX = px;
                    bestZ = pz;
                }
            }

            // Pairwise intersections of active constraint boundary lines.
            for (int i = 0; i < count; i++)
            {
                Constraint ci = list[i];
                for (int j = i + 1; j < count; j++)
                {
                    Constraint cj = list[j];
                    float det = ci.NormalX * cj.NormalZ - ci.NormalZ * cj.NormalX;
                    if (Mathf.Abs(det) <= Epsilon) continue;

                    float invDet = 1f / det;
                    float px = (ci.Bound * cj.NormalZ - ci.NormalZ * cj.Bound) * invDet;
                    float pz = (ci.NormalX * cj.Bound - ci.Bound * cj.NormalX) * invDet;
                    if ((px * dirX + pz * dirZ) < -Epsilon) continue;
                    if (!IsFeasible(px, pz, list, count)) continue;

                    float dx = px - desiredX;
                    float dz = pz - desiredZ;
                    float dSq = dx * dx + dz * dz;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestX = px;
                        bestZ = pz;
                    }
                }
            }

            float magSq = bestX * bestX + bestZ * bestZ;
            if (magSq > desiredSpeed * desiredSpeed && magSq > 1e-8f)
            {
                float scale = desiredSpeed / Mathf.Sqrt(magSq);
                bestX *= scale;
                bestZ *= scale;
            }

            outX = bestX;
            outZ = bestZ;
        }

        private static bool IsFeasible(float vx, float vz, Constraint[] list, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (list[i].NormalX * vx + list[i].NormalZ * vz < list[i].Bound - Epsilon) return false;
            }
            return true;
        }

        private Vector3 StepEnemySafely(Vector3 pos, Vector3 dir, float step, ObstacleGrid grid, float maxArenaCoord)
        {
            if (grid != null)
            {
                step = grid.ClampStep(pos, dir, step, config.enemyObstaclePadding);
                if (step <= 1e-5f) return pos;
            }
            else
            {
                int solidMask = ArenaLayers.Solid;
                if (solidMask != 0 && Physics.SphereCast(pos + Vector3.up * 0.5f, 0.35f, dir, out RaycastHit hit,
                    step + config.enemyObstaclePadding, solidMask, QueryTriggerInteraction.Ignore))
                {
                    step = Mathf.Max(0f, hit.distance - config.enemyObstaclePadding);
                    if (step <= 1e-5f) return pos;
                }
            }

            float nx = pos.x + dir.x * step;
            float nz = pos.z + dir.z * step;
            if (maxArenaCoord > 0f)
            {
                nx = Mathf.Clamp(nx, -maxArenaCoord, maxArenaCoord);
                nz = Mathf.Clamp(nz, -maxArenaCoord, maxArenaCoord);
            }
            return new Vector3(nx, pos.y, nz);
        }

        private void FilterSeparationForCanals(
            Vector3 heroPos, float dt, CanalLayout canals, CanalSettings settings, ref float sepX, ref float sepZ)
        {
            float margin = settings != null ? settings.HeroFallMargin : 0.3f;
            float stepDt = dt > 0f ? dt : 0.02f;
            if (IsSeparationSafe(heroPos, sepX, sepZ, stepDt, canals, margin)) return;

            if (Mathf.Abs(sepX) > 1e-4f && IsSeparationSafe(heroPos, sepX, 0f, stepDt, canals, margin))
            {
                sepZ = 0f;
                return;
            }
            if (Mathf.Abs(sepZ) > 1e-4f && IsSeparationSafe(heroPos, 0f, sepZ, stepDt, canals, margin))
            {
                sepX = 0f;
                return;
            }

            sepX = 0f;
            sepZ = 0f;
        }

        private static bool IsSeparationSafe(
            Vector3 heroPos, float vx, float vz, float stepDt, CanalLayout canals, float margin)
        {
            float speedSq = vx * vx + vz * vz;
            if (speedSq <= 1e-8f) return true;

            float nx = heroPos.x + vx * stepDt;
            float nz = heroPos.z + vz * stepDt;
            if (canals.IsLiquid(nx, nz) || canals.IsLiquidAround(nx, nz, margin)) return false;

            float invSpeed = 1f / Mathf.Sqrt(speedSq);
            float probeDist = Mathf.Max(Mathf.Sqrt(speedSq) * stepDt, 0.3f);
            float px = heroPos.x + vx * invSpeed * probeDist;
            float pz = heroPos.z + vz * invSpeed * probeDist;
            return !canals.IsLiquid(px, pz) && !canals.IsLiquidAround(px, pz, margin);
        }

        private void ResolveEnvironment(
            out ObstacleGrid grid, out CanalLayout canals, out CanalSettings canalSettings, out float maxArenaCoord)
        {
            if (hasEnvironmentOverride)
            {
                grid = overrideGrid;
                canals = overrideCanals;
                canalSettings = overrideCanalSettings;
                maxArenaCoord = overrideMaxArenaCoord;
                return;
            }

            if (arena != null)
            {
                grid = arena.ObstacleGrid;
                canals = arena.Canals;
                canalSettings = arena.Config != null ? arena.Config.Canals : null;
                maxArenaCoord = Mathf.Max(5f, arena.ArenaSize * 0.5f - FallbackCoordPadding);
                return;
            }

            grid = null;
            canals = null;
            canalSettings = null;
            maxArenaCoord = 0f;
        }
    }
}
