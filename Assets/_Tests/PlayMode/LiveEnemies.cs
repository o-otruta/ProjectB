using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// Finds an enemy of the live Gameplay scene by its asset name: the map's run schedule first, then the other maps'
    /// enemies the rules keep for the DEV menu (Skeleton Runner, Void Summoner, Frost Wisp).
    /// </summary>
    public static class LiveEnemies
    {
        public static EnemyData Find(EnemySpawner waves, EnemyRulesConfig rules, string assetName)
        {
            RunScheduleConfig schedule = waves != null ? waves.Scaling.Schedule : null;
            if (schedule != null && schedule.enemies != null)
            {
                for (int i = 0; i < schedule.enemies.Length; i++)
                {
                    EnemyData enemy = schedule.enemies[i] != null ? schedule.enemies[i].enemy : null;
                    if (enemy != null && enemy.name == assetName) return enemy;
                }
            }

            if (rules != null && rules.otherMapEnemies != null)
            {
                for (int i = 0; i < rules.otherMapEnemies.Count; i++)
                {
                    EnemyData enemy = rules.otherMapEnemies[i];
                    if (enemy != null && enemy.name == assetName) return enemy;
                }
            }
            return null;
        }
    }
}
