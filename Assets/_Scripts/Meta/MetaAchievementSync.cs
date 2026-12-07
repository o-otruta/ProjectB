using System;
using VContainer;
using VContainer.Unity;
using ProjectB.Data;

namespace ProjectB.Meta
{
    /// <summary>
    /// Feeds meta achievements (runs played, Constellation stars and key stars, round-star levels,
    /// daily bonus claims, unlocked abilities) from <see cref="SaveData"/>. Runs on startup and whenever
    /// a meta system reports a change; all conditions are "raise to value", so repeated syncs are idempotent.
    /// </summary>
    public sealed class MetaAchievementSync : IStartable, IDisposable
    {
        private readonly AchievementManager achievementManager;
        private readonly SaveManager saveManager;
        private readonly TalentTreeManager talentTreeManager;
        private readonly DailyBonusManager dailyBonusManager;

        private bool started;
        private bool syncing;

        [Inject]
        public MetaAchievementSync(
            AchievementManager achievementManager,
            SaveManager saveManager,
            TalentTreeManager talentTreeManager = null,
            DailyBonusManager dailyBonusManager = null)
        {
            this.achievementManager = achievementManager;
            this.saveManager = saveManager;
            this.talentTreeManager = talentTreeManager;
            this.dailyBonusManager = dailyBonusManager;
        }

        public void Start()
        {
            if (started) return;
            started = true;

            if (saveManager != null) saveManager.OnDataChanged += Sync;
            if (talentTreeManager != null) talentTreeManager.OnTalentLevelChanged += HandleTalentLevelChanged;
            if (dailyBonusManager != null) dailyBonusManager.OnBonusStateChanged += Sync;

            Sync();
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;

            if (saveManager != null) saveManager.OnDataChanged -= Sync;
            if (talentTreeManager != null) talentTreeManager.OnTalentLevelChanged -= HandleTalentLevelChanged;
            if (dailyBonusManager != null) dailyBonusManager.OnBonusStateChanged -= Sync;
        }

        private void HandleTalentLevelChanged(TalentNodeData _, int __) => Sync();

        /// <summary>Re-evaluates every meta condition from the current save.</summary>
        public void Sync()
        {
            if (syncing || achievementManager == null || saveManager?.Data == null) return;
            syncing = true;
            try
            {
                SaveData data = saveManager.Data;

                achievementManager.SetProgressByType(AchievementConditionType.TotalRuns, data.totalRuns);
                achievementManager.SetProgressByType(AchievementConditionType.TalentsUnlocked, talentTreeManager != null ? talentTreeManager.BoughtStarCount : 0);
                achievementManager.SetProgressByType(AchievementConditionType.KeyNodesUnlocked, talentTreeManager != null ? talentTreeManager.BoughtKeyCount : 0);
                achievementManager.SetProgressByType(AchievementConditionType.MetaUpgradeLevels, talentTreeManager != null ? talentTreeManager.LeveledLevelsBought : 0);
                achievementManager.SetProgressByType(AchievementConditionType.DailyBonusClaims, CountDailyClaims(data));
                achievementManager.SetProgressByType(AchievementConditionType.AbilitiesUnlocked, data.unlockedAbilityIds != null ? data.unlockedAbilityIds.Count : 0);
            }
            finally
            {
                syncing = false;
            }
        }

        private int CountDailyClaims(SaveData data)
        {
            int maxDays = dailyBonusManager != null ? Math.Max(1, dailyBonusManager.GetMaxDays()) : 7;
            int dayInCycle = Math.Max(1, data.dailyBonusDay);
            return Math.Max(0, data.dailyBonusCycle) * maxDays + (dayInCycle - 1);
        }
    }
}
