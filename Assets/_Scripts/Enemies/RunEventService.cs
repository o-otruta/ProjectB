using System;
using UnityEngine;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Arena;
using ProjectB.Player;
using ProjectB.Visuals;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Runs the run's events once started (22.13: events and mutators are one kind of thing, <see cref="RunEventData"/>):
    /// one at a time, for its combat seconds, with its multipliers on the horde and the rewards. Gold Goblin and Hail
    /// also put their actor on the arena. Events start from the run schedule (<see cref="RunEventScheduler"/>, which
    /// picks what and when) or the DEV menu. Their look over the lighting preset — Blood Moon light, fog — is
    /// <see cref="EventAtmosphere"/>. Zero GC allocations during Update.
    /// </summary>
    public class RunEventService : MonoBehaviour
    {
        public const string EVENTS_RESOURCE_FOLDER = "RunEvents";

        [SerializeField] private EnemyRulesConfig overrideConfig;
        [SerializeField] private Light arenaDirectionalLight;

        private EnemySpawner enemySpawner;
        private HeroHealth heroHealth;
        private GameEventBus eventBus;
        private GameManager gameManager;
        private EnemyRuntimeModifiers enemyRuntimeModifiers;
        private RunLaunchContext launchContext;
        private RunScheduleProvider scheduleProvider;
        private RunEventData[] catalog;

        private Action<EnemyBase> cachedGoblinDiedHandler;

        private RunEventData activeEvent;
        private RunEventType lastTriggeredEventType = RunEventType.None;
        private float eventDuration;
        private float remainingTime;
        private FleeingLootEnemy activeGoldGoblin;
        private bool isSubscribed;

        private bool hasSearchedForLight;
        private EventAtmosphere atmosphere = new();

        private RunClock runClock;
        private HailEvent hail;
        private int seenJumpCount;

        public RunEventData ActiveEvent => activeEvent;
        public RunEventType ActiveEventType => activeEvent != null ? activeEvent.type : RunEventType.None;
        public bool IsEventActive => activeEvent != null;
        public float EventDuration => eventDuration;
        public float RemainingTime => remainingTime;
        public float NormalizedRemainingTime => eventDuration > 0.001f ? Mathf.Clamp01(remainingTime / eventDuration) : 1f;
        public RunEventType LastTriggeredEventType => lastTriggeredEventType;
        public FleeingLootEnemy ActiveGoldGoblin => activeGoldGoblin;
        public Light ArenaDirectionalLight => arenaDirectionalLight;

        /// <summary>Blood Moon light and event fog over the lighting preset.</summary>
        public EventAtmosphere Atmosphere => atmosphere;

        /// <summary>XP of kills is multiplied by this while the event runs.</summary>
        public float ActiveXpMultiplier => activeEvent != null ? Mathf.Max(0.1f, activeEvent.xpMultiplier) : 1f;

        /// <summary>Coins of kills are multiplied by this while the event runs.</summary>
        public float ActiveCoinMultiplier => activeEvent != null ? Mathf.Max(0.1f, activeEvent.coinMultiplier) : 1f;

        private EnemyRulesConfig ActiveConfig => overrideConfig != null ? overrideConfig : (enemySpawner != null ? enemySpawner.Config : null);

        /// <summary>The enemy rules this service runs on (its override or the spawner's).</summary>
        public EnemyRulesConfig Config => ActiveConfig;

        /// <summary>The map's events (its run schedule's pool); empty without a schedule.</summary>
        public RunEventPoolEntry[] Pool => scheduleProvider?.Schedule?.eventPool ?? Array.Empty<RunEventPoolEntry>();

        [Inject]
        public void Construct(
            EnemySpawner enemySpawner,
            HeroHealth heroHealth,
            VacuumMagnetSpawner vacuumMagnetSpawner = null,
            GameEventBus eventBus = null,
            GameManager gameManager = null,
            EnemyRuntimeModifiers enemyRuntimeModifiers = null,
            RunLaunchContext launchContext = null,
            RunClock runClock = null,
            HailEvent hail = null,
            EventAtmosphere atmosphere = null,
            RunScheduleProvider scheduleProvider = null)
        {
            this.enemySpawner = enemySpawner;
            this.heroHealth = heroHealth;
            this.eventBus = eventBus;
            this.gameManager = gameManager;
            this.launchContext = launchContext;
            this.runClock = runClock;
            this.hail = hail;
            this.scheduleProvider = scheduleProvider;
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
            ResolveEnemyModifiers()?.ResetEventModifiers();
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
            if (ActiveEventType == RunEventType.Hail) EndCurrentEvent(completed: false, Vector3.zero);
        }

        private void OnDestroy()
        {
            EndCurrentEvent(completed: false, Vector3.zero);
            Unsubscribe();
            ResolveEnemyModifiers()?.ResetEventModifiers();
            atmosphere.RestoreImmediate(arenaDirectionalLight);
            CleanupTrackedEntities();
        }

        private void Subscribe()
        {
            if (isSubscribed || eventBus == null || (launchContext != null && launchContext.IsAttract)) return;
            eventBus.Subscribe<RunEndedEvent>(OnRunEnded);
            isSubscribed = true;
        }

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

            atmosphere.Tick(deltaTime, arenaDirectionalLight, activeEvent,
                ActiveEventType == RunEventType.Hail ? hail.Atmosphere : null);

            if (activeEvent == null || eventDuration <= 0f) return;

            remainingTime -= deltaTime;
            if (remainingTime <= 0f)
            {
                remainingTime = 0f;
                FinishCurrentEvent();
            }
        }

        /// <summary>
        /// A clock jump (DEV menu, staged scenes) clears the arena: the event of the moment the clock left ends
        /// unfinished, with no reward, and the light and the fog come back at once. An event started after the jump
        /// belongs to the new moment.
        /// </summary>
        private void EndOnClockJump()
        {
            if (runClock == null || runClock.JumpCount == seenJumpCount) return;
            seenJumpCount = runClock.JumpCount;
            if (activeEvent == null) return;
            EndCurrentEvent(completed: false, Vector3.zero);
            atmosphere.RestoreImmediate(arenaDirectionalLight);
        }

        /// <summary>The map's event of <paramref name="type"/>, else the shared one from Resources (DEV, tests), or null.</summary>
        public RunEventData FindEvent(RunEventType type)
        {
            if (type == RunEventType.None) return null;
            RunEventData data = scheduleProvider?.Schedule != null ? scheduleProvider.Schedule.FindEvent(type) : null;
            if (data != null) return data;

            catalog ??= Resources.LoadAll<RunEventData>(EVENTS_RESOURCE_FOLDER);
            for (int i = 0; i < catalog.Length; i++)
            {
                if (catalog[i] != null && catalog[i].type == type) return catalog[i];
            }
            return null;
        }

        /// <summary>True when <paramref name="type"/> can start now (its data and its actor exist).</summary>
        public bool CanStartEvent(RunEventType type) => CanStartEvent(FindEvent(type));

        public bool CanStartEvent(RunEventData data)
        {
            if (data == null) return false;
            return data.type switch
            {
                RunEventType.None => false,
                RunEventType.GoldGoblin => ActiveConfig != null && ActiveConfig.goldGoblinData != null && enemySpawner != null,
                RunEventType.Hail => hail != null && hail.IsAvailable,
                _ => true
            };
        }

        public bool StartEvent(RunEventType type) => StartEvent(FindEvent(type));

        public bool StartEvent(RunEventData data)
        {
            if (!CanStartEvent(data)) return false;
            // A start in the frame of a jump first ends what the jump left behind.
            EndOnClockJump();
            EndCurrentEvent(completed: false, Vector3.zero);

            float duration = Mathf.Max(1f, data.durationSeconds);
            switch (data.type)
            {
                case RunEventType.GoldGoblin:
                    if (!SpawnGoldGoblin(ActiveConfig)) return false;
                    break;
                case RunEventType.Hail:
                    if (!hail.Start()) return false;
                    duration = Mathf.Max(1f, hail.Duration);
                    break;
            }

            activeEvent = data;
            lastTriggeredEventType = data.type;
            eventDuration = duration;
            remainingTime = duration;
            ApplyModifiers(data);

            if (data.enableBloodMoonLight) atmosphere.CaptureLightBase(arenaDirectionalLight);
            if (data.enableFogVisuals) atmosphere.BeginFog(arenaDirectionalLight, data);

            string title = Loc.Resolve(data.titleKey, data.titleFallback);
            if (string.IsNullOrEmpty(title)) title = Loc.Get("event.default_title", "EVENT");
            string subtitle = Loc.Resolve(data.subtitleKey, data.subtitleFallback);
            if (subtitle.IndexOf("{0}", StringComparison.Ordinal) >= 0)
            {
                int seconds = Mathf.RoundToInt(duration);
                subtitle = !string.IsNullOrEmpty(data.subtitleKey)
                    ? Loc.FormatInt(data.subtitleKey, seconds)
                    : string.Format(subtitle, seconds);
            }

            eventBus?.Publish(new RunEventStartedEvent(data.type, title, subtitle, duration));
            return true;
        }

        private void ApplyModifiers(RunEventData data)
        {
            EnemyRuntimeModifiers mods = ResolveEnemyModifiers();
            if (mods == null) return;
            mods.EventSpeedMultiplier = data.enemySpeedMultiplier;
            mods.EventEnemyHpMultiplier = data.enemyHpMultiplier;
            mods.EventEnemyCountMultiplier = data.enemyCountMultiplier;
            mods.EventEliteChanceMultiplier = data.eliteChanceMultiplier;
            mods.EventMiniBossShardMultiplier = data.miniBossShardMultiplier;
        }

        private bool SpawnGoldGoblin(EnemyRulesConfig cfg)
        {
            if (cfg == null || cfg.goldGoblinData == null || enemySpawner == null) return false;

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
            return true;
        }

        /// <summary>
        /// The event's time is up (or the boss fight cut it): it ends completed, except a Gold Goblin still alive —
        /// it escapes and the event ends without its reward.
        /// </summary>
        public void FinishCurrentEvent()
        {
            if (activeEvent == null) return;

            if (activeEvent.type == RunEventType.GoldGoblin)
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
            if (enemy != activeGoldGoblin || ActiveEventType != RunEventType.GoldGoblin) return;

            if (cachedGoblinDiedHandler != null)
            {
                enemy.OnDied -= cachedGoblinDiedHandler;
            }
            Vector3 rewardPos = enemy.transform.position;
            activeGoldGoblin = null;
            EndCurrentEvent(completed: true, rewardPos);
        }

        public void EndCurrentEvent(bool completed, Vector3 rewardPosition)
        {
            if (activeEvent == null) return;

            RunEventType endedType = activeEvent.type;
            activeEvent = null;
            eventDuration = 0f;
            remainingTime = 0f;

            if (endedType == RunEventType.Hail) hail?.Stop();
            ResolveEnemyModifiers()?.ResetEventModifiers();

            CleanupTrackedEntities();
            eventBus?.Publish(new RunEventEndedEvent(endedType, completed, rewardPosition));
        }

        private void OnRunEnded(RunEndedEvent _)
        {
            EndCurrentEvent(completed: false, Vector3.zero);
            atmosphere.RestoreImmediate(arenaDirectionalLight);
        }

        private void CleanupTrackedEntities()
        {
            if (activeGoldGoblin != null)
            {
                if (cachedGoblinDiedHandler != null) activeGoldGoblin.OnDied -= cachedGoblinDiedHandler;
                activeGoldGoblin = null;
            }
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
