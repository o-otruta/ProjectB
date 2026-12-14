#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;

namespace ProjectB.Core.BalanceBot
{
    /// <summary>
    /// Zero-GC gameplay AI controller for automated balance runs:
    /// delegates shared kiting/avoidance to <see cref="CombatSteeringCore"/> and adds boss avoidance,
    /// boss engagement, and automated LevelUp card selection.
    /// </summary>
    public sealed class BalanceBotBrain : MonoBehaviour
    {
        private readonly List<string> equippedActiveIdCache = new List<string>(8);
        private readonly List<ProjectB.Elements.Element> equippedActiveElementCache = new List<ProjectB.Elements.Element>(8);
        private readonly CombatSteeringCore steering = new CombatSteeringCore();

        private BalanceBotConfig config;
        private ICardPickStrategy cardStrategy;
        private CardPickContext cardContext;

        private MoveInputService moveInput;
        private GameManager gameManager;
        private HeroHealth heroHealth;
        private HeroCombat heroCombat;
        private HeroAbilities heroAbilities;
        private HeroUltimate heroUltimate;
        private RunStatistics runStatistics;
        private EnemySpawner enemySpawner;
        private ArenaGenerator arenaGenerator;
        private EnemyProjectilePool enemyProjectilePool;
        private CardSelectionUI cardSelectionUI;
        private GameEventBus eventBus;

        private Func<string, bool> cachedHasAbility;
        private Func<string, int> cachedGetAbilityLevel;
        private Func<string, long> cachedGetAbilityDamage;
        private Action cachedOnCardsShown;
        private Action<BossSpawnedEvent> cachedOnBossSpawned;
        private Action<BossDefeatedEvent> cachedOnBossDefeated;
        private CombatSteeringCore.ExtraSteerHook cachedExtraSteerHook;

        private BossBase activeBoss;
        private float activeBossSince;
        private bool currentEngageBoss;
        private Vector2 currentMoveDir;
        private float nextDecisionTime;
        private float arenaHalfBound = 240f;
        private bool pendingCardSelection;
        private bool isBound;

        public void Initialize(
            BalanceBotConfig botConfig,
            ICardPickStrategy strategy,
            MoveInputService moveInput,
            GameManager gameManager,
            HeroHealth heroHealth,
            HeroCombat heroCombat,
            HeroAbilities heroAbilities,
            HeroUltimate heroUltimate,
            RunStatistics runStatistics,
            EnemySpawner enemySpawner,
            ArenaGenerator arenaGenerator,
            EnemyProjectilePool enemyProjectilePool,
            CardSelectionUI cardSelectionUI,
            GameEventBus eventBus,
            int seed)
        {
            Unbind();

            config = botConfig != null ? botConfig : BalanceBotConfig.CreateRuntimeDefault();
            cardStrategy = strategy ?? new GreedyDamageCardPickStrategy();

            this.moveInput = moveInput;
            this.gameManager = gameManager;
            this.heroHealth = heroHealth;
            this.heroCombat = heroCombat;
            this.heroAbilities = heroAbilities;
            this.heroUltimate = heroUltimate;
            this.runStatistics = runStatistics;
            this.enemySpawner = enemySpawner;
            this.arenaGenerator = arenaGenerator;
            this.enemyProjectilePool = enemyProjectilePool;
            this.cardSelectionUI = cardSelectionUI;
            this.eventBus = eventBus;

            if (arenaGenerator != null)
            {
                arenaHalfBound = Mathf.Max(15f, arenaGenerator.ArenaSize * 0.5f - config.arenaWallMargin);
            }

            cachedHasAbility ??= HasAbilityLookup;
            cachedGetAbilityLevel ??= GetAbilityLevelLookup;
            cachedGetAbilityDamage ??= GetAbilityDamageLookup;
            cachedOnCardsShown ??= HandleCardsShown;
            cachedOnBossSpawned ??= HandleBossSpawned;
            cachedOnBossDefeated ??= HandleBossDefeated;
            cachedExtraSteerHook ??= ApplyBossSteerHook;

            cardContext ??= new CardPickContext();
            cardContext.HasAbility = cachedHasAbility;
            cardContext.GetAbilityLevel = cachedGetAbilityLevel;
            cardContext.GetAbilityDamage = cachedGetAbilityDamage;
            cardContext.EquippedActiveIds = equippedActiveIdCache;
            cardContext.EquippedActiveElements = equippedActiveElementCache;

            if (this.cardSelectionUI != null)
            {
                this.cardSelectionUI.OnCardsShown += cachedOnCardsShown;
                if (this.cardSelectionUI.IsActive)
                {
                    pendingCardSelection = true;
                }
            }

            if (this.eventBus != null)
            {
                this.eventBus.Subscribe(cachedOnBossSpawned);
                this.eventBus.Subscribe(cachedOnBossDefeated);
            }

            Vector3 startPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            steering.Reset(startPos, seed, config.strafeFlipIntervalSeconds);

            nextDecisionTime = 0f;
            currentMoveDir = Vector2.right;
            isBound = true;
        }

        public void Unbind()
        {
            if (!isBound) return;
            isBound = false;

            if (cardSelectionUI != null && cachedOnCardsShown != null)
            {
                cardSelectionUI.OnCardsShown -= cachedOnCardsShown;
            }
            if (eventBus != null)
            {
                if (cachedOnBossSpawned != null) eventBus.Unsubscribe(cachedOnBossSpawned);
                if (cachedOnBossDefeated != null) eventBus.Unsubscribe(cachedOnBossDefeated);
            }
            moveInput?.SetOverride(null);
            activeBoss = null;
        }

        private void OnDestroy()
        {
            Unbind();
        }

        private void Update()
        {
            if (!isBound || gameManager == null) return;

            if (gameManager.CurrentState == GameState.LevelUp && cardSelectionUI != null && cardSelectionUI.IsActive)
            {
                if (pendingCardSelection)
                {
                    ProcessCardSelection();
                }
                return;
            }

            if (gameManager.CurrentState != GameState.Playing || heroHealth == null || heroHealth.IsDead)
            {
                moveInput?.SetOverride(null);
                return;
            }

            if (Time.time >= nextDecisionTime)
            {
                float interval = config != null ? Mathf.Max(0.05f, config.decisionIntervalSeconds) : 0.1f;
                nextDecisionTime = Time.time + interval;
                StepDecision(interval);
            }

            moveInput?.SetOverride(currentMoveDir);
        }

        /// <summary>
        /// Zero-GC decision step callable directly in tests or by Update at ~10 Hz.
        /// </summary>
        public void StepDecision(float stepDelta)
        {
            if (heroHealth == null || heroHealth.IsDead) return;

            float heroHpRatio = heroHealth.MaxHp > 0 ? (float)heroHealth.CurrentHp / heroHealth.MaxHp : 1f;
            currentEngageBoss = activeBoss != null && !activeBoss.IsDead
                                && Time.time - activeBossSince >= config.bossEngageAfterSeconds
                                && heroHpRatio >= config.bossEngageMinHpRatio
                                && !(activeBoss is GolemBoss g0 && (g0.IsTelegraphingSlam || g0.IsLeaping));

            var steeringParams = BuildSteeringParams();
            EnemyBase ignoredBoss = currentEngageBoss ? activeBoss : null;

            steering.Canals = arenaGenerator != null ? arenaGenerator.Canals : null;
            currentMoveDir = steering.Step(
                stepDelta,
                in steeringParams,
                heroHealth,
                heroCombat,
                heroAbilities,
                enemySpawner,
                enemyProjectilePool,
                ignoredBoss,
                cachedExtraSteerHook);

            if (heroUltimate != null && heroUltimate.IsReady)
            {
                int inUlt = steering.EnemiesInUltRadius;
                if (inUlt >= config.ultimateMinNearbyEnemies ||
                    (inUlt >= 2 && heroHpRatio <= config.ultimateLowHpEmergencyThreshold))
                {
                    heroUltimate.TryActivate();
                }
            }
        }

        private CombatSteeringParams BuildSteeringParams()
        {
            return new CombatSteeringParams
            {
                ThreatRadius = config.threatRadius,
                RepulsionWeight = config.repulsionWeight,
                ProjectileDodgeRadius = config.projectileDodgeRadius,
                ProjectileDodgeWeight = config.projectileDodgeWeight,
                FrostZoneAvoidWeight = config.frostZoneAvoidWeight,
                SlowSurfaceAvoidShare = config.slowSurfaceAvoidShare,
                AvoidOwnSurfaces = config.avoidOwnSurfaces,
                BossTelegraphAvoidWeight = config.bossTelegraphAvoidWeight,
                MeleePreferredDistance = config.meleePreferredDistance,
                RangedPreferredDistance = config.rangedPreferredDistance,
                EngageWeight = config.engageWeight,
                StrafeWeight = config.strafeWeight,
                StrafeFlipIntervalSeconds = config.strafeFlipIntervalSeconds,
                PickupSearchRadius = config.pickupSearchRadius,
                PickupSafeThreatThreshold = config.pickupSafeThreatThreshold,
                PickupMinEnemyDistance = config.pickupMinEnemyDistance,
                XpAttractWeight = config.xpAttractWeight,
                CoinAttractWeight = config.coinAttractWeight,
                ObstacleRayLength = config.obstacleRayLength,
                StuckWindowSeconds = config.stuckWindowSeconds,
                StuckMinDisplacement = config.stuckMinDisplacement,
                UnstuckDurationSeconds = config.unstuckDurationSeconds,
                UltimateCheckRadius = config.ultimateCheckRadius,
                ArenaHalfBound = arenaHalfBound,
                EnablePickupAttraction = true
            };
        }

        private void ApplyBossSteerHook(Vector3 heroPos, ref Vector3 repulsion, ref Vector3 desired, float nearestEnemyDistSq, bool isMeleePrimary)
        {
            AddBossTelegraphAvoidance(heroPos, ref repulsion);

            if (currentEngageBoss && activeBoss != null && !activeBoss.IsDead)
            {
                Vector3 toBoss = activeBoss.transform.position - heroPos;
                toBoss.y = 0f;
                float bossDist = toBoss.magnitude;
                float bossPreferred = (isMeleePrimary ? config.meleePreferredDistance + 1f : config.rangedPreferredDistance)
                                      + activeBoss.BodyRadius;
                if (bossDist > bossPreferred && bossDist > 0.01f)
                {
                    desired += (toBoss / bossDist) * config.bossEngageWeight;
                }
            }
        }

        private void AddBossTelegraphAvoidance(Vector3 heroPos, ref Vector3 repulsion)
        {
            if (activeBoss == null || activeBoss.IsDead)
            {
                activeBoss = null;
                return;
            }

            Vector3 bossPos = activeBoss.transform.position;
            bossPos.y = 0f;

            if (activeBoss is GolemBoss leaper && leaper.IsLeapAirborne)
            {
                float safeR = leaper.LeapImpactRadius + 1.2f;
                Vector3 land = leaper.LeapLandingPosition;
                land.y = 0f;
                Vector3 diff = heroPos - land;
                diff.y = 0f;
                if (diff.sqrMagnitude < safeR * safeR)
                {
                    Vector3 push = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.forward;
                    repulsion += push * config.bossTelegraphAvoidWeight;
                }
            }
            else if (activeBoss is GolemBoss golem && golem.IsTelegraphingSlam)
            {
                float safeR = golem.SlamRadius + 1.5f;
                Vector3 diff = heroPos - bossPos;
                diff.y = 0f;
                if (diff.sqrMagnitude < safeR * safeR)
                {
                    Vector3 push = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.forward;
                    repulsion += push * config.bossTelegraphAvoidWeight;
                }
            }
            else if (activeBoss is FrostLichBoss lich && lich.BossData != null)
            {
                var st = lich.CurrentState;
                if (st == FrostLichBoss.FrostLichState.TelegraphingBlizzard || st == FrostLichBoss.FrostLichState.ActiveBlizzard)
                {
                    Vector3 diff = heroPos - bossPos;
                    diff.y = 0f;
                    float dist = diff.magnitude;
                    float safeInner = lich.BossData.blizzardSafeInnerRadius;
                    float outer = lich.BossData.blizzardOuterRadius;
                    if (dist > safeInner * 0.85f && dist < outer + 1f)
                    {
                        Vector3 dir = dist > 0.01f ? diff / dist : Vector3.forward;
                        if (dist < (safeInner + outer) * 0.45f)
                        {
                            repulsion -= dir * config.bossTelegraphAvoidWeight;
                        }
                        else
                        {
                            repulsion += dir * config.bossTelegraphAvoidWeight;
                        }
                    }
                }
            }
            else if (activeBoss is DemonLordBoss demon && demon.BossData != null)
            {
                var st = demon.CurrentState;
                if (st == DemonLordBoss.DemonLordState.WindingUpCharge || st == DemonLordBoss.DemonLordState.Charging)
                {
                    Vector3 cDir = demon.LockedChargeDirection;
                    Vector3 perp = new Vector3(-cDir.z, 0f, cDir.x);
                    Vector3 diff = heroPos - bossPos;
                    diff.y = 0f;
                    if (Vector3.Dot(perp, diff) < 0f) perp = -perp;
                    repulsion += perp * config.bossTelegraphAvoidWeight;
                }
                else if (st == DemonLordBoss.DemonLordState.TelegraphingMeteors)
                {
                    float meteorSafeR = demon.BossData.demonMeteorRadius + 1.2f;
                    float meteorSafeRSq = meteorSafeR * meteorSafeR;
                    int zoneCount = demon.ActiveMeteorZoneCount;
                    for (int i = 0; i < zoneCount; i++)
                    {
                        Vector3 zp = demon.GetMeteorZonePosition(i);
                        Vector3 diff = heroPos - zp;
                        diff.y = 0f;
                        if (diff.sqrMagnitude < meteorSafeRSq)
                        {
                            Vector3 push = diff.sqrMagnitude > 0.01f ? diff.normalized : Vector3.forward;
                            repulsion += push * config.bossTelegraphAvoidWeight;
                        }
                    }
                }
            }
        }

        private void HandleCardsShown()
        {
            pendingCardSelection = true;
        }

        private void ProcessCardSelection()
        {
            if (cardSelectionUI == null || !cardSelectionUI.IsActive)
            {
                pendingCardSelection = false;
                return;
            }

            pendingCardSelection = false;
            RefreshCardContext();

            CardPickDecision decision = cardStrategy.Choose(cardContext);
            if (decision.RequestFreeReroll && cardSelectionUI.CanFreeReroll)
            {
                if (cardSelectionUI.TryFreeRerollForAutomation())
                {
                    RefreshCardContext();
                    decision = cardStrategy.Choose(cardContext);
                }
            }

            int freeCount = cardContext.FreeOfferCount;
            int slot = Mathf.Clamp(decision.SlotIndex, 0, Mathf.Max(0, freeCount - 1));
            if (!cardSelectionUI.SelectCardForAutomation(slot))
            {
                cardSelectionUI.SelectCardForAutomation(0);
            }
        }

        private void RefreshCardContext()
        {
            equippedActiveIdCache.Clear();
            equippedActiveElementCache.Clear();
            if (heroAbilities != null && heroAbilities.ActiveAbilities != null)
            {
                var actives = heroAbilities.ActiveAbilities;
                for (int i = 0; i < actives.Count; i++)
                {
                    ActiveAbility a = actives[i];
                    if (a != null && a.Data != null && !string.IsNullOrEmpty(a.Data.id))
                    {
                        equippedActiveIdCache.Add(a.Data.id);
                        equippedActiveElementCache.Add(a.Element);
                    }
                }
            }

            cardContext.OfferedCards = cardSelectionUI != null ? cardSelectionUI.CurrentOfferedCards : null;
            cardContext.FreeSlotsCount = cardSelectionUI != null ? cardSelectionUI.FreeSlotsCount : 3;
            cardContext.CanFreeReroll = cardSelectionUI != null && cardSelectionUI.CanFreeReroll;
            cardContext.CanAddActive = heroAbilities == null || heroAbilities.CanAddActive();
            cardContext.CanAddPassive = heroAbilities == null || heroAbilities.CanAddPassive();
        }

        private bool HasAbilityLookup(string id) => heroAbilities != null && heroAbilities.HasAbility(id);
        private int GetAbilityLevelLookup(string id) => heroAbilities != null ? heroAbilities.GetAbilityLevel(id) : 0;
        private long GetAbilityDamageLookup(string id) => runStatistics != null ? runStatistics.GetDamageBySource(id) : 0L;

        private void HandleBossSpawned(BossSpawnedEvent evt)
        {
            if (enemySpawner == null || enemySpawner.Registry.Enemies == null) return;
            var all = FindObjectsByType<BossBase>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].IsDead)
                {
                    activeBoss = all[i];
                    activeBossSince = Time.time;
                    return;
                }
            }
        }

        private void HandleBossDefeated(BossDefeatedEvent evt)
        {
            activeBoss = null;
        }
    }
}
#endif
