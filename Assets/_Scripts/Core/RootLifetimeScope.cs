using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Ads;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.Meta;
using ProjectB.Visuals;

namespace ProjectB.Core
{
    public class RootLifetimeScope : LifetimeScope
    {
        protected override void Awake()
        {
            FrameRatePolicy.Apply();
            GameplayShaderWarmup.WarmUpIfNeeded();
            base.Awake();
            DontDestroyOnLoad(gameObject);
        }

        protected override void Configure(IContainerBuilder builder)
        {
            builder.Register<SaveManager>(Lifetime.Singleton);
            builder.Register<AbilitySlotService>(Lifetime.Singleton);
            builder.Register<AchievementManager>(Lifetime.Singleton);
            // 22.7: retention — real time, the player being in the game, offline income, playtime gifts.
            RetentionConfig retentionConfig = Resources.Load<RetentionConfig>(RetentionConfig.RESOURCE_PATH);
            builder.RegisterInstance(retentionConfig != null ? retentionConfig : RetentionConfig.CreateRuntimeDefault());
            builder.Register<SystemClock>(Lifetime.Singleton).As<IClock>();
            builder.Register<AppPresenceService>(Lifetime.Singleton);
            builder.RegisterEntryPoint<OfflineIncomeService>().AsSelf();
            builder.RegisterEntryPoint<PlaytimeGiftService>().AsSelf();
            builder.Register<LuckyWheelService>(Lifetime.Singleton);
            QuestCatalog questCatalog = Resources.Load<QuestCatalog>(QuestCatalog.RESOURCE_PATH);
            builder.RegisterInstance(questCatalog != null ? questCatalog : QuestCatalog.CreateRuntimeDefault());
            builder.RegisterEntryPoint<QuestService>().AsSelf();
            builder.Register<SelectedHeroService>(Lifetime.Singleton);
            MapCatalog maps = Resources.Load<MapCatalog>(MapCatalog.ResourcePath);
            builder.RegisterInstance(maps != null ? maps : ScriptableObject.CreateInstance<MapCatalog>());
            builder.Register<MapSelectionService>(Lifetime.Singleton);
            // Sprint 11 / 21.6: Constellation (with the former coin Upgrades) grants bonus ability slots.
            builder.Register<TalentTreeManager>(Lifetime.Singleton)
                .AsSelf()
                .As<IAbilitySlotBonusProvider>();
            // Meta achievements (runs, Constellation, meta upgrades, daily bonus, unlocked abilities).
            builder.RegisterEntryPoint<MetaAchievementSync>().AsSelf();
            builder.Register<AudioManager>(Lifetime.Singleton);
            builder.Register<AdManager>(Lifetime.Singleton);
            builder.Register<LocalizationService>(Lifetime.Singleton);
            builder.Register<ProjectB.Visuals.DamageNumberSettings>(Lifetime.Singleton);

            builder.Register<ProjectB.Visuals.HitFeelOptions>(Lifetime.Singleton);
            builder.Register<MenuBackgroundState>(Lifetime.Singleton);
            builder.Register<RunLaunchContext>(Lifetime.Singleton);

            // Sprint 14.1: adaptive foundation — layout mode (Portrait/Landscape), input mode and build-profile orientation.
            builder.RegisterEntryPoint<LayoutModeService>().AsSelf();
            builder.Register<InputModeService>(Lifetime.Singleton);
            builder.RegisterEntryPoint<OrientationPolicyService>().AsSelf();
            builder.RegisterEntryPoint<WebBrowserLifecycle>().AsSelf();

            // Sprint 14.3: multi-input config and project-wide InputActionAsset service.
            InputConfig inputConfig = Resources.Load<InputConfig>(InputConfig.RESOURCE_PATH);
            if (inputConfig == null) inputConfig = InputConfig.CreateRuntimeDefault();
            builder.RegisterInstance(inputConfig);
            builder.Register<GameInputService>(Lifetime.Singleton);

            // Sprint 14.2: short-side camera framing, frustum spawn ring and HUD compass margins.
            CameraConfig cameraConfig = Resources.Load<CameraConfig>(CameraConfig.RESOURCE_PATH);
            if (cameraConfig == null) cameraConfig = CameraConfig.CreateRuntimeDefault();
            builder.RegisterInstance(cameraConfig);

            // Adaptive graphics quality for weak GPUs: floor path, render scale and light cap by frame times.
            GraphicsQualityConfig graphicsQualityConfig = Resources.Load<GraphicsQualityConfig>(GraphicsQualityConfig.RESOURCE_PATH);
            if (graphicsQualityConfig == null) graphicsQualityConfig = GraphicsQualityConfig.CreateRuntimeDefault();
            builder.RegisterInstance(graphicsQualityConfig);
            builder.RegisterEntryPoint<ProjectB.Visuals.GraphicsQualityService>().AsSelf();

            // Moments when one long frame goes unnoticed (LevelUp, pause, menu): the Web shader warmup's later part.
            builder.RegisterEntryPoint<QuietMomentService>().AsSelf();

            // Web: compile the recorded shader passes behind the loading screen (BootRouter waits for the boot part).
            ShaderWarmupConfig shaderWarmupConfig = Resources.Load<ShaderWarmupConfig>(ShaderWarmupConfig.RESOURCE_PATH);
            if (shaderWarmupConfig != null) builder.RegisterInstance(shaderWarmupConfig);
            else builder.RegisterInstance(ScriptableObject.CreateInstance<ShaderWarmupConfig>());
            builder.RegisterEntryPoint<WebShaderWarmup>().AsSelf();

            // Eagerly construct LocalizationService first so Current is bound to SaveManager before any UI reads or subscribes.
            builder.RegisterBuildCallback(container =>
            {
                container.Resolve<LocalizationService>();
                container.Resolve<TalentTreeManager>();
                // Sprint 19.3: bind DamageNumberSettings.Current to the saved mode before gameplay reads it.
                container.Resolve<ProjectB.Visuals.DamageNumberSettings>();
                ProjectB.Visuals.HitFeelOptions.SetCurrent(container.Resolve<ProjectB.Visuals.HitFeelOptions>());
                MenuBackgroundState.SetCurrent(container.Resolve<MenuBackgroundState>());
                // Start tracking the active device from the very first frame, before any UI asks for it.
                container.Resolve<InputModeService>();
                container.Resolve<GameInputService>();
            });
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && Container != null)
            {
                Container.Resolve<SaveManager>()?.SaveIfDirty();
            }
        }
    }
}
