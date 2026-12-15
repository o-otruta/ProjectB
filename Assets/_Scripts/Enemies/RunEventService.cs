using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.Visuals;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Runs the run's events (Gold Goblin, Blood Moon, Elite Ambush) and mutators (Fog, Elite Surge, Glass Horde) once
    /// started: their state, enemies, rewards and modifiers. They start from the run schedule's event stream
    /// (<see cref="RunEventScheduler"/>, which picks what and when) or the DEV menu; a mutator lasts its combat seconds.
    /// Their look over the lighting preset — Blood Moon light, mutator fog — is <see cref="EventAtmosphere"/>.
    /// Zero GC allocations during Update.
    /// </summary>
    public class RunEventService : MonoBehaviour
    {
        [SerializeField] private EnemyRulesConfig overrideConfig;
        [SerializeField] private Light arenaDirectionalLight;

        private EnemySpawner enemySpawner;
        private HeroHealth heroHealth;
        private HeroEconomy heroEconomy;
        private CoinManager coinManager;
        private VacuumMagnetSpawner vacuumMagnetSpawner;
        private GameEventBus eventBus;
        private GameManager gameManager;
        private EnemyRuntimeModifiers enemyRuntimeModifiers;

        private readonly List<EnemyBase> ambushElites = new List<EnemyBase>(4);
        private Action<EnemyBase> cachedGoblinDiedHandler;
        private Action<EnemyBase> cachedAmbushEliteDiedHandler;

        private RunEventType activeEventType = RunEventType.None;
        private RunEventType lastTriggeredEventType = RunEventType.None;
        private float eventDuration;
        private float remainingTime;
        private int ambushTotalElites;
        private float nextAmbushPruneTime;
        private FleeingLootEnemy activeGoldGoblin;
        private bool isSubscribed;

        private RunMutatorData activeMutator;
        private RunMutatorType lastTriggeredMutatorType = RunMutatorType.None;
        private float mutatorRemainingSeconds;
        private float mutatorDurationSeconds;

        private bool hasSearchedForLight;
        private EventAtmosphere atmosphere = new();

        private RunClock runClock;
        private HailEvent hail;
        private int seenJumpCount;

        public RunEventType ActiveEventType => activeEventType;
        public bool IsEventActive => activeEventType != RunEventType.None;
        public bool IsBloodMoonActive => activeEventType == RunEventType.BloodMoon;
        public float EventDuration => eventDuration;
        public float RemainingTime => remainingTime;
        public float NormalizedRemainingTime => eventDuration > 0.001f ? Mathf.Clamp01(remainingTime / eventDuration) : 1f;
        public RunEventType LastTriggeredEventType => lastTriggeredEventType;
        public int AmbushTotalElites => ambushTotalElites;
        public int AmbushRemainingElites => ambushElites.Count;
        public FleeingLootEnemy ActiveGoldGoblin => activeGoldGoblin;
        public Light ArenaDirectionalLight => arenaDirectionalLight;

        /// <summary>Blood Moon light and mutator fog over the lighting preset.</summary>
        public EventAtmosphere Atmosphere => atmosphere;

        public RunMutatorData ActiveMutator => activeMutator;
        public RunMutatorType ActiveMutatorType => activeMutator != null ? activeMutator.mutatorType : RunMutatorType.None;
        public bool IsMutatorActive => activeMutator != null && activeMutator.mutatorType != RunMutatorType.None;
        public RunMutatorType LastTriggeredMutatorType => lastTriggeredMutatorType;
        public float MutatorRemainingSeconds => mutatorRemainingSeconds;
        public float MutatorDurationSeconds => mutatorDurationSeconds;
        public float NormalizedMutatorRemaining => mutatorDurationSeconds > 0.001f ? Mathf.Clamp01(mutatorRemainingSeconds / mutatorDurationSeconds) : 0f;
        public float ActiveMutatorXpMultiplier => activeMutator != null ? Mathf.Max(0.1f, activeMutator.xpMultiplier) : 1f;
        public float ActiveMutatorCoinMultiplier => activeMutator != null ? Mathf.Max(0.1f, activeMutator.coinMultiplier) : 1f;
        public float ActiveXpMultiplier => (IsBloodMoonActive ? BloodMoonXpMultiplier : 1f) * ActiveMutatorXpMultiplier;
        public float ActiveCoinMultiplier => (IsBloodMoonActive ? BloodMoonCoinMultiplier : 1f) * ActiveMutatorCoinMultiplier;

        public float BloodMoonXpMultiplier
        {
            get
            {
                EnemyRulesConfig cfg = ActiveConfig;
                return cfg != null ? Mathf.Max(1f, cfg.bloodMoonXpMultiplier) : 2f;
            }
        }

        public float BloodMoonCoinMultiplier
        {
            get
            {
                EnemyRulesConfig cfg = ActiveConfig;
                return cfg != null ? Mathf.Max(1f, cfg.bloodMoonCoinMultiplier) : 2f;
            }
        }

        private EnemyRulesConfig ActiveConfig => overrideConfig != null ? overrideConfig : (enemySpawner != null ? enemySpawner.Config : null);

        /// <summary>The enemy rules this service runs on (its override or the wave manager's).</summary>
        public EnemyRulesConfig Config => ActiveConfig;

        [Inject]
        public void Construct(
            EnemySpawner enemySpawner,
            HeroHealth heroHealth,
            HeroEconomy heroEconomy = null,
            CoinManager coinManager = null,
            VacuumMagnetSpawner vacuumMagnetSpawner = null,
            GameEventBus eventBus = null,
            GameManager gameManager = null,
            EnemyRuntimeModifiers enemyRuntimeModifiers = null,
            RunLaunchContext launchContext = null,
            RunClock runClock = null,
            HailEvent hail = null,
            EventAtmosphere atmosphere = null)
        {
            this.enemySpawner = enemySpawner;
            this.heroHealth = heroHealth;
            this.heroEconomy = heroEconomy;
            this.coinManager = coinManager;
            this.vacuumMagnetSpawner = vacuumMagnetSpawner;
            this.eventBus = eventBus;
            this.gameManager = gameManager;
            this.launchContext = launchContext;
            this.runClock = runClock;
            this.hail = hail;
            if (atmosphere != null) this.atmosphere = atmosphere;
            seenJumpCount = runClock != null ? runClock.JumpCount : 0;
            this.enemyRuntimeModifiers = enemyRuntimeModifiers ?? enemySpawner?.RuntimeModifiers;
            this.enemySpawner?.SetVacuumMagnetSpawner(vacuumMagnetSpawner);

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        public void SetDirectionalLight(Light light)
        {
            arenaDirectionalLight = light;
            hasSearchedForLight = true;
            atmosphere.ForgetLightBase();
        }

        private EnemyRuntimeModifiers ResolveEnemyModifiers()
        {
            if (enemyRuntimeModifiers == null && enemySpawner != null)
            {
                enemyRuntimeModifiers = enemySpawner.RuntimeModifiers;
            }
            return enemyRuntimeModifiers;
        }

        private void Awake()
        {
            cachedGoblinDiedHandler = HandleGoldGoblinDied;
            cachedAmbushEliteDiedHandler = HandleAmbushEliteDied;
            EnemyRuntimeModifiers mods = ResolveEnemyModifiers();
            if (mods != null)
            {
                mods.EventSpeedMultiplier = 1f;
                mods.ResetMutatorModifiers();
            }
        }

        private void Start()
        {
            ResolveDirectionalLight();
            Subscribe();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (activeEventType == RunEventType.Hail) EndCurrentEvent(completed: false, Vector3.zero);
        }

        private void OnDestroy()
        {
            EndCurrentMutator(completed: false);
            Unsubscribe();
            EnemyRuntimeModifiers mods = ResolveEnemyModifiers();
            if (mods != null)
            {
                mods.EventSpeedMultiplier = 1f;
                mods.ResetMutatorModifiers();
            }
            atmosphere.RestoreImmediate(arenaDirectionalLight);
            CleanupTrackedEntities();
        }

        private void Subscribe()
        {
            if (isSubscribed || eventBus == null || (launchContext != null && launchContext.IsAttract)) return;
            eventBus.Subscribe<RunEndedEvent>(OnRunEnded);
            isSubscribed = true;
        }

        private RunLaunchContext launchContext;

        private void Unsubscribe()
        {
            if (!isSubscribed || eventBus == null) return;
            eventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
            isSubscribed = false;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return;
            if (gameManager != null && gameManager.CurrentState != GameState.Playing) return;

            TickEvent(Time.deltaTime);
        }

        public void TickEvent(float deltaTime)
        {
            if (deltaTime < 0f) return;
            EndOnClockJump();

            atmosphere.Tick(deltaTime, arenaDirectionalLight, activeEventType == RunEventType.BloodMoon, activeMutator,
                activeEventType == RunEventType.Hail ? hail.Atmosphere : null);

            if (activeMutator != null)
            {
                mutatorRemainingSeconds -= deltaTime;
                if (mutatorRemainingSeconds <= 0f)
                {
                    EndCurrentMutator(completed: true);
                }
            }

            if (activeEventType == RunEventType.None) return;

            if (activeEventType == RunEventType.EliteAmbush)
            {
                nextAmbushPruneTime -= deltaTime;
                if (nextAmbushPruneTime <= 0f)
                {
                    nextAmbushPruneTime = 0.25f;
                    PruneDeadAmbushElites();
                }
                return;
            }

            if (eventDuration > 0f)
            {
                remainingTime -= deltaTime;
                if (remainingTime <= 0f)
                {
                    remainingTime = 0f;
                    HandleTimedEventExpired();
                }
            }
        }

        /// <summary>
        /// A clock jump (DEV menu, staged scenes) clears the arena: the event and the mutator of the moment the clock
        /// left end unfinished, with no reward, and the light and the fog come back at once. Elites of an ambush
        /// returned to the pool are not a cleared ambush. An event or a mutator started after the jump belongs to the
        /// new moment.
        /// </summary>
        private void EndOnClockJump()
        {
            if (runClock == null || runClock.JumpCount == seenJumpCount) return;
            seenJumpCount = runClock.JumpCount;
            if (activeEventType == RunEventType.None && activeMutator == null) return;
            EndCurrentEvent(completed: false, Vector3.zero);
            EndCurrentMutator(completed: false);
            atmosphere.RestoreImmediate(arenaDirectionalLight);
        }

        public bool StartMutator(RunMutatorType type)
        {
            if (type == RunMutatorType.None) return false;
            EnemyRulesConfig cfg = ActiveConfig;
            RunMutatorData mutator = cfg != null ? cfg.FindMutatorByType(type) : null;
            return StartMutator(mutator);
        }

        public bool StartMutator(RunMutatorData mutator)
        {
            if (mutator == null || mutator.mutatorType == RunMutatorType.None) return false;
            // A start in the frame of a jump first ends what the jump left behind.
            EndOnClockJump();

            if (activeEventType != RunEventType.None)
            {
                EndCurrentEvent(completed: false, Vector3.zero);
            }
            if (activeMutator != null)
            {
                EndCurrentMutator(completed: false);
            }

            activeMutator = mutator;
            lastTriggeredMutatorType = mutator.mutatorType;
            mutatorDurationSeconds = Mathf.Max(1f, mutator.durationSeconds);
            mutatorRemainingSeconds = mutatorDurationSeconds;

            EnemyRuntimeModifiers mods = ResolveEnemyModifiers();
            if (mods != null)
            {
                mods.MutatorEnemyHpMultiplier = mutator.enemyHpMultiplier;
                mods.MutatorEnemyCountMultiplier = mutator.enemyCountMultiplier;
                mods.MutatorEliteChanceMultiplier = mutator.eliteChanceMultiplier;
                mods.MutatorXpMultiplier = mutator.xpMultiplier;
                mods.MutatorCoinMultiplier = mutator.coinMultiplier;
                mods.MutatorMiniBossShardMultiplier = mutator.miniBossShardMultiplier;
            }

            if (mutator.enableFogVisuals)
            {
                atmosphere.BeginFog(arenaDirectionalLight, mutator);
            }

            string title = !string.IsNullOrEmpty(mutator.titleKey)
                ? Loc.Get(mutator.titleKey, mutator.titleFallback)
                : mutator.titleFallback;
            string subtitle = !string.IsNullOrEmpty(mutator.subtitleKey)
                ? Loc.Get(mutator.subtitleKey, mutator.subtitleFallback)
                : mutator.subtitleFallback;

            eventBus?.Publish(new RunMutatorStartedEvent(
                mutator.mutatorType,
                title,
                subtitle,
                mutatorDurationSeconds));
            return true;
        }

        public void EndCurrentMutator(bool completed)
        {
            if (activeMutator == null) return;

            RunMutatorType endedType = activeMutator.mutatorType;
            activeMutator = null;
            mutatorRemainingSeconds = 0f;
            mutatorDurationSeconds = 0f;

            ResolveEnemyModifiers()?.ResetMutatorModifiers();
            eventBus?.Publish(new RunMutatorEndedEvent(endedType, completed));
        }

        /// <summary>True when <paramref name="type"/> can start with the current config (its enemy data exists).</summary>
        public bool CanStartEvent(RunEventType type) => IsEventAvailable(ActiveConfig, type);

        private bool IsEventAvailable(EnemyRulesConfig cfg, RunEventType type)
        {
            if (cfg == null) return false;
            return type switch
            {
                RunEventType.GoldGoblin => cfg.goldGoblinData != null,
                RunEventType.BloodMoon => true,
                RunEventType.Hail => hail != null && hail.IsAvailable,
                RunEventType.EliteAmbush => enemySpawner != null && enemySpawner.Scaling.Roster.Count > 0,
                _ => false
            };
        }

        public bool StartEvent(RunEventType type)
        {
            if (type == RunEventType.None || (type == RunEventType.Hail && !CanStartEvent(type))) return false;
            EnemyRulesConfig cfg = ActiveConfig;
            if (cfg == null) return false;
            // A start in the frame of a jump first ends what the jump left behind.
            EndOnClockJump();

            if (activeEventType != RunEventType.None)
            {
                EndCurrentEvent(completed: false, Vector3.zero);
            }
            if (activeMutator != null)
            {
                EndCurrentMutator(completed: false);
            }

            switch (type)
            {
                case RunEventType.GoldGoblin:
                    return StartGoldGoblin(cfg);
                case RunEventType.BloodMoon:
                    return StartBloodMoon(cfg);
                case RunEventType.EliteAmbush:
                    return StartEliteAmbush(cfg);
                case RunEventType.Hail:
                    if (!hail.Start()) return false;
                    BeginEventState(type, hail.Duration, Loc.Get("event.hail.title", "Hail"),
                        Loc.FormatInt("event.hail.subtitle", Mathf.RoundToInt(hail.Duration)));
                    return true;
                default:
                    return false;
            }
        }

        private bool StartGoldGoblin(EnemyRulesConfig cfg)
        {
            if (cfg.goldGoblinData == null || enemySpawner == null) return false;

            Vector3 center = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            Vector3 spawnPos = enemySpawner.HasCameraSpawnBounds
                ? enemySpawner.GetValidSpawnPosition()
                : enemySpawner.GetValidPositionNear(center, 11f, 15f);
            EnemyBase spawned = enemySpawner.SpawnEventEnemy(cfg.goldGoblinData, spawnPos);
            activeGoldGoblin = spawned as FleeingLootEnemy;
            if (activeGoldGoblin == null) return false;

            if (cachedGoblinDiedHandler == null) cachedGoblinDiedHandler = HandleGoldGoblinDied;
            activeGoldGoblin.OnDied -= cachedGoblinDiedHandler;
            activeGoldGoblin.OnDied += cachedGoblinDiedHandler;

            BeginEventState(
                RunEventType.GoldGoblin,
                cfg.goldGoblinDuration,
                Loc.Get("event.gold_goblin.title", "GOLD GOBLIN!"),
                Loc.Get("event.gold_goblin.subtitle", "SLAY IT BEFORE IT ESCAPES!"));
            return true;
        }

        private bool StartBloodMoon(EnemyRulesConfig cfg)
        {
            atmosphere.CaptureLightBase(arenaDirectionalLight);
            EnemyRuntimeModifiers mods = ResolveEnemyModifiers();
            if (mods != null) mods.EventSpeedMultiplier = Mathf.Max(1f, cfg.bloodMoonEnemySpeedMultiplier);
            BeginEventState(
                RunEventType.BloodMoon,
                cfg.bloodMoonDuration,
                Loc.Get("event.blood_moon.title", "BLOOD MOON!"),
                Loc.Get("event.blood_moon.subtitle", "x2 XP & COINS  •  +20% ENEMY SPEED"));
            return true;
        }

        private bool StartEliteAmbush(EnemyRulesConfig cfg)
        {
            if (enemySpawner == null) return false;

            CleanupTrackedEntities();
            Vector3 center = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            center.y = 0f;
            float radius = Mathf.Max(5f, cfg.eliteAmbushRadius);
            float baseAngle = enemySpawner.SpawnRng.Range(0f, Mathf.PI * 2f);

            if (cachedAmbushEliteDiedHandler == null) cachedAmbushEliteDiedHandler = HandleAmbushEliteDied;

            for (int i = 0; i < 3; i++)
            {
                float angle = baseAngle + (Mathf.PI * 2f / 3f) * i;
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float offscreenRadius = enemySpawner.HasCameraSpawnBounds
                    ? enemySpawner.GetOffscreenSpawnDistance(dir, extraMargin: 1.5f)
                    : 0f;
                float effectiveRadius = Mathf.Max(radius, offscreenRadius);
                Vector3 desired = center + dir * effectiveRadius;
                Vector3 safePos = enemySpawner.GetValidPositionNear(desired, 0f, 1.5f);
                EliteArchetype archetype = i switch
                {
                    0 => EliteArchetype.Berserker,
                    1 => EliteArchetype.Juggernaut,
                    _ => EliteArchetype.HasteAura
                };

                EnemyBase elite = enemySpawner.SpawnChallengeElite(safePos, archetype);
                if (elite != null && !elite.IsDead)
                {
                    elite.OnDied -= cachedAmbushEliteDiedHandler;
                    elite.OnDied += cachedAmbushEliteDiedHandler;
                    ambushElites.Add(elite);
                }
            }

            if (ambushElites.Count == 0) return false;

            ambushTotalElites = ambushElites.Count;
            nextAmbushPruneTime = 0.25f;
            BeginEventState(
                RunEventType.EliteAmbush,
                0f,
                Loc.Get("event.elite_ambush.title", "ELITE AMBUSH!"),
                Loc.Get("event.elite_ambush.subtitle", "DEFEAT 3 ELITES FOR MAGNET & COINS!"));
            return true;
        }

        private void BeginEventState(RunEventType type, float duration, string title, string subtitle)
        {
            activeEventType = type;
            lastTriggeredEventType = type;
            eventDuration = Mathf.Max(0f, duration);
            remainingTime = eventDuration;
            eventBus?.Publish(new RunEventStartedEvent(type, title, subtitle, eventDuration));
        }

        private void HandleTimedEventExpired()
        {
            if (activeEventType == RunEventType.GoldGoblin)
            {
                if (activeGoldGoblin != null && !activeGoldGoblin.IsDead)
                {
                    if (cachedGoblinDiedHandler != null)
                    {
                        activeGoldGoblin.OnDied -= cachedGoblinDiedHandler;
                    }
                    activeGoldGoblin.EscapeAndDespawn();
                    enemySpawner?.DespawnTrackedEnemy(activeGoldGoblin);
                }
                activeGoldGoblin = null;
                EndCurrentEvent(completed: false, Vector3.zero);
                return;
            }

            EndCurrentEvent(completed: true, heroHealth != null ? heroHealth.transform.position : Vector3.zero);
        }

        private void HandleGoldGoblinDied(EnemyBase enemy)
        {
            if (enemy != activeGoldGoblin || activeEventType != RunEventType.GoldGoblin) return;

            if (cachedGoblinDiedHandler != null)
            {
                enemy.OnDied -= cachedGoblinDiedHandler;
            }
            Vector3 rewardPos = enemy.transform.position;
            activeGoldGoblin = null;
            EndCurrentEvent(completed: true, rewardPos);
        }

        private void HandleAmbushEliteDied(EnemyBase enemy)
        {
            if (enemy != null)
            {
                if (cachedAmbushEliteDiedHandler != null)
                {
                    enemy.OnDied -= cachedAmbushEliteDiedHandler;
                }
                ambushElites.Remove(enemy);
            }

            if (activeEventType != RunEventType.EliteAmbush) return;

            if (ambushElites.Count <= 0)
            {
                Vector3 rewardPos = enemy != null ? enemy.transform.position : (heroHealth != null ? heroHealth.transform.position : Vector3.zero);
                GrantEliteAmbushReward(rewardPos);
                EndCurrentEvent(completed: true, rewardPos);
            }
        }

        private void PruneDeadAmbushElites()
        {
            if (activeEventType != RunEventType.EliteAmbush) return;

            Vector3 lastKnownPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            bool removed = false;
            for (int i = ambushElites.Count - 1; i >= 0; i--)
            {
                EnemyBase elite = ambushElites[i];
                if (elite == null || elite.IsDead || !elite.gameObject.activeInHierarchy)
                {
                    if (elite != null)
                    {
                        lastKnownPos = elite.transform.position;
                        if (cachedAmbushEliteDiedHandler != null) elite.OnDied -= cachedAmbushEliteDiedHandler;
                    }
                    ambushElites.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed && ambushElites.Count <= 0)
            {
                GrantEliteAmbushReward(lastKnownPos);
                EndCurrentEvent(completed: true, lastKnownPos);
            }
        }

        private void GrantEliteAmbushReward(Vector3 rewardPos)
        {
            EnemyRulesConfig cfg = ActiveConfig;
            int totalCoins = cfg != null ? Mathf.Max(0, cfg.eliteAmbushCoinReward) : 50;
            int burstCount = cfg != null ? Mathf.Max(1, cfg.eliteAmbushCoinBurstCount) : 10;

            if (totalCoins > 0)
            {
                if (coinManager != null)
                {
                    coinManager.EnsureInitialized();
                    int perPickup = Mathf.Max(1, totalCoins / burstCount);
                    int remainder = totalCoins - perPickup * burstCount;
                    for (int i = 0; i < burstCount; i++)
                    {
                        int amount = perPickup + (i < remainder ? 1 : 0);
                        Vector2 scatter = UnityEngine.Random.insideUnitCircle * 1.6f;
                        coinManager.SpawnCoin(rewardPos + new Vector3(scatter.x, 0f, scatter.y), amount);
                    }
                }
                else
                {
                    heroEconomy?.AddCoin(totalCoins);
                }
            }

            vacuumMagnetSpawner?.SpawnVacuumMagnet(rewardPos);
        }

        public void EndCurrentEvent(bool completed, Vector3 rewardPosition)
        {
            if (activeEventType == RunEventType.None) return;

            RunEventType endedType = activeEventType;
            activeEventType = RunEventType.None;
            eventDuration = 0f;
            remainingTime = 0f;
            ambushTotalElites = 0;

            if (endedType == RunEventType.Hail) hail.Stop();

            if (endedType == RunEventType.BloodMoon)
            {
                EnemyRuntimeModifiers mods = ResolveEnemyModifiers();
                if (mods != null) mods.EventSpeedMultiplier = 1f;
            }

            CleanupTrackedEntities();
            eventBus?.Publish(new RunEventEndedEvent(endedType, completed, rewardPosition));
        }

        private void OnRunEnded(RunEndedEvent _)
        {
            EndCurrentEvent(completed: false, Vector3.zero);
            EndCurrentMutator(completed: false);
            atmosphere.RestoreImmediate(arenaDirectionalLight);
        }

        private void CleanupTrackedEntities()
        {
            if (activeGoldGoblin != null)
            {
                if (cachedGoblinDiedHandler != null) activeGoldGoblin.OnDied -= cachedGoblinDiedHandler;
                activeGoldGoblin = null;
            }

            for (int i = 0; i < ambushElites.Count; i++)
            {
                if (ambushElites[i] != null && cachedAmbushEliteDiedHandler != null)
                {
                    ambushElites[i].OnDied -= cachedAmbushEliteDiedHandler;
                }
            }
            ambushElites.Clear();
        }

        private void ResolveDirectionalLight()
        {
            if (arenaDirectionalLight == null && !hasSearchedForLight)
            {
                hasSearchedForLight = true;
                Light[] lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional)
                    {
                        arenaDirectionalLight = lights[i];
                        break;
                    }
                }
            }

            atmosphere.CaptureLightBase(arenaDirectionalLight);
        }
    }
}
