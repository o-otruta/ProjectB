using System.Collections.Generic;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// The enemy types a run can spawn, so that their pools exist before the first spawn (22.3a1): the map's roster,
    /// the formations' own enemies, the event enemies, and whatever those enemies make in the fight (split children,
    /// summoned minions). Bosses and their minions keep their own pools.
    /// </summary>
    public static class EnemyPoolRoster
    {
        /// <summary>Fills <paramref name="into"/> (cleared first) with every enemy type of the run, each once.</summary>
        public static void Collect(RunScheduleConfig schedule, DensityCurveConfig density, WaveConfig waves, List<EnemyData> into)
        {
            into.Clear();

            if (schedule != null && schedule.enemies != null)
            {
                for (int i = 0; i < schedule.enemies.Length; i++)
                {
                    RunEnemyEntry entry = schedule.enemies[i];
                    if (entry != null) Add(into, entry.enemy);
                }
            }

            if (density != null && density.patterns != null)
            {
                for (int i = 0; i < density.patterns.Count; i++)
                {
                    SpawnPatternData pattern = density.patterns[i];
                    if (pattern != null) Add(into, pattern.overrideEnemy);
                }
            }

            if (waves != null)
            {
                Add(into, waves.goldGoblinData);
                Add(into, waves.swarmRushEnemyData);
                Add(into, waves.corridorHordeEnemyData);
            }

            // The list grows while it is walked, so a child's own child joins too.
            for (int i = 0; i < into.Count; i++)
            {
                Add(into, ChildOf(into[i]));
            }
        }

        /// <summary>The enemy that <paramref name="data"/> makes in the fight (splits into, summons), or null.</summary>
        public static EnemyData ChildOf(EnemyData data)
        {
            switch (data)
            {
                case SplitterEnemyData splitter: return splitter.splitChildData;
                case SummonerEnemyData summoner: return summoner.minionData;
                default: return null;
            }
        }

        private static void Add(List<EnemyData> into, EnemyData data)
        {
            if (data == null || data is BossData || into.Contains(data)) return;
            into.Add(data);
        }
    }
}
