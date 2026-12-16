using UnityEngine;
using UnityEngine.EventSystems;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Attract;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Abilities;

using ProjectB.Meta;
using ProjectB.Core.Events;
using ProjectB.Combat;
using ProjectB.Arena;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Visuals;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Core.Telemetry;
#endif

namespace ProjectB.Core
{
    public class GameLifetimeScope : LifetimeScope
    {
        protected override void Configure(IContainerBuilder builder)
        {
            bool isAttract = Parent != null
                && Parent.Container != null
                && Parent.Container.TryResolve<RunLaunchContext>(out var launchCtx)
                && launchCtx.IsAttract;

            if (isAttract)
            {
                DisableGameplayUiRootsForAttract();
            }

            // Register ScriptableObject Configs (single source of truth via DI)
            RegisterResourceConfig<RunRulesConfig>(builder, RunRulesConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<ComboConfig>(builder, ComboConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<DeathTipCatalog>(builder, DeathTipCatalog.ResourcePath);
            RegisterResourceConfig<PickupConfig>(builder, PickupConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<SecretConfig>(builder, SecretConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<BarrelConfig>(builder, BarrelConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<CardCatalog>(builder, CardCatalog.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<DensityCurveConfig>(builder, DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<DamageNumberConfig>(builder, DamageNumberConfig.DEFAULT_RESOURCE_PATH);

            RegisterResourceConfig<GroundFxConfig>(builder, GroundFxConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<HailConfig>(builder, HailConfig.ResourcePath);
            RegisterResourceConfig<AbilityVisualConfig>(builder, AbilityVisualConfig.ResourcePath);

            RegisterResourceConfig<HitFeelConfig>(builder, HitFeelConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<AttackMotionConfig>(builder, AttackMotionConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<ShockwaveConfig>(builder, ShockwaveConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<BossEncounterConfig>(builder, BossEncounterConfig.ResourcePath);
            RegisterResourceConfig<LightingConfig>(builder, LightingConfig.ResourcePath);
            RegisterResourceConfig<HeroDeathConfig>(builder, HeroDeathConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<RunVictoryConfig>(builder, RunVictoryConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<ElementConfig>(builder, ElementConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<ReactionConfig>(builder, ReactionConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<ElementPowerConfig>(builder, ElementPowerConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<HeroStatusConfig>(builder, HeroStatusConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<SurfaceVisualConfig>(builder, SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            RegisterResourceConfig<HeroCrowdConfig>(builder, HeroCrowdConfig.DEFAULT_RESOURCE_PATH);
            AttractModeConfig attractModeConfig = Resources.Load<AttractModeConfig>(AttractModeConfig.RESOURCE_PATH);
            builder.RegisterInstance(attractModeConfig != null ? attractModeConfig : AttractModeConfig.CreateRuntimeDefault());

            // Register Core Systems
            // The run's combat seconds (22.1a): GameManager ticks it, PlayTime, density, zoom and HUD read it.
            builder.Register<RunClock>(Lifetime.Scoped);
            // The map's run schedule and the enemy roster and multipliers by run time (22.1c).
            builder.Register(resolver =>
            {
                resolver.TryResolve(out RunLaunchContext launch);
                resolver.TryResolve(out MapSelectionService maps);
                return new RunScheduleProvider(launch, maps);
            }, Lifetime.Scoped);
            builder.Register<EnemyScaling>(Lifetime.Scoped);
            // How hard puddles, statuses and reactions hit, by hero level (22.4a). Every mode: ElementalSystem asks for it.
            builder.Register<ElementPower>(Lifetime.Scoped);
            builder.Register<RunStatistics>(Lifetime.Scoped);
            builder.Register<RunComboTracker>(Lifetime.Scoped);
            builder.Register<GameEventBus>(Lifetime.Scoped);
            builder.Register<HeroRuntimeStats>(Lifetime.Scoped);
            builder.Register<UpgradeApplier>(Lifetime.Scoped);
            builder.Register<EnemyRuntimeModifiers>(Lifetime.Scoped);
            builder.Register<EnemyRegistry>(Lifetime.Scoped);
            builder.Register<EnemyProjectilePool>(Lifetime.Scoped);
            builder.Register<MoveInputService>(Lifetime.Scoped);
            // Lights of burning ground and live current, written by the surfaces, read by LocalLightService (21.7g).
            builder.Register<EffectLightBuffer>(Lifetime.Scoped);
            // Surfaces and clouds tick with the run (21.7c).
            builder.RegisterEntryPoint<ElementalSystem>(Lifetime.Scoped).AsSelf();
            // Element statuses on the hero (22.4c). Every mode: VContainer has no optional parameters; behind the
            // menu it switches itself off (RunLaunchContext.IsAttract).
            builder.RegisterEntryPoint<HeroElementStatus>(Lifetime.Scoped).AsSelf();
            // Puddle searches of the goblin shaman, a few per frame (22.3a4). Every mode: nobody asks behind the menu.
            builder.RegisterEntryPoint<PuddleFinder>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<EnemyDeathHandler>();
            builder.RegisterEntryPoint<EnemyTickSystem>().AsSelf();
            // The way round poison canals for enemies (22.5a4). Every mode: EnemySpawner asks for it; idle without canals.
            builder.RegisterEntryPoint<CanalFlowField>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<GroundFxSystem>(Lifetime.Scoped).AsSelf();
            builder.Register<EventAtmosphere>(Lifetime.Scoped);
            builder.Register<FrostHazardImpact>(Lifetime.Scoped);
            builder.RegisterEntryPoint<IceGeyserSystem>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<HailEvent>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<ShockwaveService>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<LightingPresetService>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<LocalLightService>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<AmbientParticlesService>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<GroundMarkSystem>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<DeathDebrisSystem>(Lifetime.Scoped).AsSelf();
            // The first run waits for the player's first step before enemies come (21.16).
            builder.RegisterEntryPoint<RunStartGate>(Lifetime.Scoped).AsSelf();
            // The map's boss at the schedule's moment and the run phase Horde -> Boss (22.1d2). Registered for the
            // attract fight too: SpawnDirector asks the container for it, and VContainer has no optional parameters.
            // Behind the menu it never brings the boss (MapBossDirector.CanSpawnNow).
            builder.RegisterEntryPoint<MapBossDirector>(Lifetime.Scoped).AsSelf();
            builder.RegisterEntryPoint<SpawnDirector>().AsSelf();
            // Stream formations (the goblin corridor, 22.3b). Every mode: it only runs what the director starts, and
            // behind the menu the director starts no formation.
            builder.RegisterEntryPoint<FormationStreamRunner>(Lifetime.Scoped).AsSelf();
            // Soft hero-crowd contact (22.12b): active in both real runs and attract battles behind the menu.
            builder.Register(resolver =>
            {
                resolver.TryResolve(out EnemyRegistry registry);
                resolver.TryResolve(out ArenaGenerator arena);
                resolver.TryResolve(out HeroCrowdConfig crowdConfig);
                return new HeroCrowdContact(registry, arena, crowdConfig);
            }, Lifetime.Scoped);

            if (isAttract)
            {
                builder.RegisterEntryPoint<AttractPilot>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<AttractSessionController>(Lifetime.Scoped).AsSelf();
            }
            else
            {
                // Mouse-hold movement feeds MoveInputService; the attract bot steers through SetOverride (21.14).
                builder.RegisterEntryPoint<PointerHoldMoveInput>(Lifetime.Scoped).AsSelf();
                // A run that starts in a hidden tab gets no blur or visibilitychange: pause it by polling (21.9).
                builder.RegisterEntryPoint<HiddenPageRunGuard>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<HitStopService>(Lifetime.Scoped).AsSelf();
                // The hero's statuses on the model, in sound and particles (22.4d); the attract hero has none.
                builder.RegisterEntryPoint<HeroStatusPresenter>(Lifetime.Scoped).AsSelf();
                // The hero dies in a poison canal (22.5a4); the attract pilot keeps away from them.
                builder.RegisterEntryPoint<HeroCanalFall>(Lifetime.Scoped).AsSelf();
                // The run's moments by run time (22.1d1): the timeline fires them, each service does its own action.
                // The attract fight has none of them (no mini-bosses, events or living arena behind the menu).
                builder.RegisterEntryPoint<RunTimeline>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<MiniBossSpawner>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<RunEventScheduler>(Lifetime.Scoped).AsSelf();
                // 22.13: a dead mini-boss brings new barrels and a shrine; a cleared shrine drops a magnet.
                builder.RegisterEntryPoint<LivingArenaService>(Lifetime.Scoped).AsSelf();
                // LevelUp, pause and the Game Over panel let the Web shader warmup's later part run (21.17).
                builder.RegisterEntryPoint<GameplayQuietMoments>(Lifetime.Scoped);
                builder.RegisterEntryPoint<BossEncounter>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<BossDeathSequence>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<HeroDeathSequence>(Lifetime.Scoped).AsSelf();
                // 22.1e: the map's boss killed wins the run; the victory beat holds the screen.
                builder.RegisterEntryPoint<RunVictoryService>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<RunVictoryBeat>(Lifetime.Scoped).AsSelf();
                builder.RegisterEntryPoint<MetaRunRewardsHandler>().AsSelf();
                builder.RegisterEntryPoint<RunMapProgressRecorder>();
                // The map's own run music (22.5a7); the boss and menu tracks stay shared.
                builder.RegisterEntryPoint<MapMusicService>();
                builder.RegisterEntryPoint<AchievementRunTracker>().AsSelf();
                builder.RegisterEntryPoint<ReactionDiscovery>().AsSelf();
                builder.RegisterEntryPoint<ReactionToastPresenter>().AsSelf();
                // 22.7d: run events move the endless quests; a finished quest shows a toast in the HUD.
                builder.RegisterEntryPoint<QuestRunTracker>().AsSelf();
                builder.RegisterEntryPoint<QuestToastPresenter>().AsSelf();
                // Enemies drop healing hearts; the star "Heart Chance" raises the chance. Not behind the menu.
                builder.RegisterEntryPoint<HeartDropService>(Lifetime.Scoped).AsSelf();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                builder.RegisterEntryPoint<RunTelemetry>().AsSelf();
#endif
            }

            // Register Managers & Environment
            builder.RegisterComponentInHierarchy<GameManager>();
            builder.RegisterComponentInHierarchy<EnemySpawner>();
            builder.RegisterComponentInHierarchy<RunEventService>();
            builder.RegisterComponentInHierarchy<XpManager>();
            builder.RegisterComponentInHierarchy<CoinManager>();
            builder.RegisterComponentInHierarchy<UpgradeManager>();
            builder.RegisterComponentInHierarchy<ArenaGenerator>();
            builder.RegisterComponentInHierarchy<SecretItemSpawner>();
            builder.RegisterComponentInHierarchy<VacuumMagnetSpawner>();
            builder.RegisterComponentInHierarchy<VfxFeedbackManager>();
            builder.RegisterComponentInHierarchy<CameraController>();
            
            if (!isAttract)
            {
                // Register UI
                builder.RegisterComponentInHierarchy<VirtualJoystick>();
                builder.RegisterComponentInHierarchy<CardSelectionUI>();
                builder.RegisterComponentInHierarchy<GameOverUI>();
                builder.RegisterComponentInHierarchy<HpBarUI>();
                builder.RegisterComponentInHierarchy<XpBarUI>();
                builder.RegisterComponentInHierarchy<RunTimerHudUI>();
                builder.RegisterComponentInHierarchy<BossTrackUI>();
                builder.RegisterComponentInHierarchy<RunEventBannerUI>();
                builder.RegisterComponentInHierarchy<CoinHudUI>();
                builder.RegisterComponentInHierarchy<ComboHudUI>();
                builder.RegisterComponentInHierarchy<AbilityHudUI>();
                builder.RegisterComponentInHierarchy<HudTopStack>();
                builder.RegisterComponentInHierarchy<BossHealthBarUI>();
                builder.RegisterComponentInHierarchy<UltimateButtonUI>();
                builder.RegisterComponentInHierarchy<SecretCompassIndicatorUI>();
                builder.RegisterComponentInHierarchy<DamageVignetteUI>();
                // The hero's status badges by the health bar and the quiet glow of a damaging status (22.4d).
                builder.RegisterComponentInHierarchy<HeroStatusHudUI>();
                builder.RegisterComponentInHierarchy<HeroStatusGlowUI>();
                builder.RegisterComponentInHierarchy<EventFogOverlayUI>();
                builder.RegisterComponentInHierarchy<DebugCheatMenu>();
                builder.RegisterComponentInHierarchy<AchievementPopupUI>();
                builder.RegisterComponentInHierarchy<PauseMenuUI>();
                // Sprint 13: modal HUD fade + shared settings popup (opened from Pause).
                builder.RegisterComponentInHierarchy<HudVisibilityController>();
                builder.RegisterComponentInHierarchy<KillCounterHudUI>();
                builder.RegisterComponentInHierarchy<SettingsPopupUI>();
                builder.RegisterComponentInHierarchy<GameplayFtueUI>();
            }
            
            // Register Player
            builder.RegisterComponentInHierarchy<HeroHealth>();
            builder.RegisterComponentInHierarchy<HeroExperience>();
            builder.RegisterComponentInHierarchy<HeroEconomy>();
            builder.RegisterComponentInHierarchy<HeroMovement>();
            builder.RegisterComponentInHierarchy<HeroAbilities>();
            builder.RegisterComponentInHierarchy<HeroCombat>();
            builder.RegisterComponentInHierarchy<HeroUltimate>();
        }

        private void DisableGameplayUiRootsForAttract()
        {
            var scene = gameObject.scene;
            if (!scene.IsValid()) return;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;

                Canvas[] canvases = root.GetComponentsInChildren<Canvas>(true);
                for (int c = 0; c < canvases.Length; c++)
                {
                    if (canvases[c] != null)
                    {
                        canvases[c].gameObject.SetActive(false);
                    }
                }

                EventSystem[] eventSystems = root.GetComponentsInChildren<EventSystem>(true);
                for (int e = 0; e < eventSystems.Length; e++)
                {
                    if (eventSystems[e] != null)
                    {
                        eventSystems[e].gameObject.SetActive(false);
                    }
                }
            }
        }

        private static void RegisterResourceConfig<T>(IContainerBuilder builder, string resourcePath) where T : ScriptableObject
        {
            T asset = Resources.Load<T>(resourcePath);
            if (asset != null)
            {
                builder.RegisterInstance(asset);
            }
            else
            {
                Debug.LogWarning($"[GameLifetimeScope] Config asset '{resourcePath}' ({typeof(T).Name}) not found in Resources; consumers will use default constants.");
            }
        }
    }
}
