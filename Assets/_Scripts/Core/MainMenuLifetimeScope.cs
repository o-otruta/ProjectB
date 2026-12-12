using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Meta;
using ProjectB.UI;

namespace ProjectB.Core
{
    public class MainMenuLifetimeScope : LifetimeScope
    {
        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterComponentInHierarchy<MainMenuUI>();
            builder.RegisterComponentInHierarchy<HeroSelectionUI>();
            builder.RegisterComponentInHierarchy<MapSelectionUI>();
            builder.RegisterComponentInHierarchy<PlayGoalCardUI>();
            builder.RegisterComponentInHierarchy<AbilitiesScreenUI>();
            builder.RegisterComponentInHierarchy<AchievementScreenUI>();
            builder.RegisterComponentInHierarchy<AchievementPopupUI>();
            builder.RegisterComponentInHierarchy<DailyBonusScreenUI>();
            builder.RegisterComponentInHierarchy<SettingsPopupUI>();
            builder.RegisterComponentInHierarchy<ConstellationTreeUI>();
            builder.RegisterComponentInHierarchy<MenuAttractHost>();
            builder.RegisterEntryPoint<MenuQuietMoments>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // DEV: window.projectBProbe answers in the menu too, to measure its background on a device (22.10).
            builder.RegisterBuildCallback(_ => ProjectB.UI.DevMenu.MenuDevProbe.Create(transform));
#endif
        }
    }
}
