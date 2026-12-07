using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>Which element the main menu onboarding pointer should highlight right now.</summary>
    public enum MenuFtueStep
    {
        None = 0,
        /// <summary>Point at the Constellation button on the hub.</summary>
        OpenConstellation = 1,
        /// <summary>Point at "Buy" in the detail panel of the cheapest round star.</summary>
        BuyStar = 2,
        OpenPlayTab = 4,
        PressStart = 5
    }

    /// <summary>
    /// Main menu onboarding after the first run (pure logic, no Unity objects, Sprint 21.6):
    /// coins are topped up to the cheapest round star → Constellation button → buy that star → back to the hub →
    /// START. The chain is finished by starting the next run.
    /// </summary>
    public static class MenuFtueFlow
    {
        public static bool IsFlowPending(SaveManager saveManager)
        {
            SaveData data = saveManager?.Data;
            return data != null && data.totalRuns >= 1 && !data.ftueMenuFlowCompleted;
        }

        public static bool ShouldBuyStar(SaveManager saveManager, bool canAffordStar)
        {
            return IsFlowPending(saveManager) && canAffordStar && !saveManager.HasAnyTalent();
        }

        public static MenuFtueStep Evaluate(SaveManager saveManager, int selectedTab, bool canAffordStar)
        {
            if (saveManager?.Data == null || saveManager.Data.totalRuns < 1) return MenuFtueStep.None;
            if (!IsFlowPending(saveManager)) return MenuFtueStep.None;

            bool onHub = selectedTab == MainMenuUI.TAB_PLAY;
            if (ShouldBuyStar(saveManager, canAffordStar))
            {
                if (selectedTab == MainMenuUI.TAB_CONSTELLATIONS) return MenuFtueStep.BuyStar;
                return onHub ? MenuFtueStep.OpenConstellation : MenuFtueStep.OpenPlayTab;
            }

            return onHub ? MenuFtueStep.PressStart : MenuFtueStep.OpenPlayTab;
        }
    }
}
