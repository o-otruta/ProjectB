using System.Collections.Generic;
using UnityEngine;
using ProjectB.Data.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Run schedules for test rigs (22.1c, 22.1h3): the rig's enemies, all from 0:00 unless an entry says otherwise, flat horde
    /// multipliers, the forest's XP and coin-chance curves and its first-run windows.
    /// Test-only: it never touches the shipped assets.
    /// </summary>
    public static class TestRunSchedules
    {
        /// <summary>Length of each first-run window, as in the forest schedule.</summary>
        public const float FtueWindowSeconds = 16f;

        /// <summary>An enemy available from 0:00 with the given weight.</summary>
        public static RunEnemyEntry Enemy(EnemyData enemy, float weight = 1f) =>
            new RunEnemyEntry { enemy = enemy, debutSeconds = 0f, spawnWeight = weight };

        /// <summary>A schedule of these enemies with equal weights and no elites.</summary>
        public static RunScheduleConfig ForEnemies(DensityCurveConfig density, params EnemyData[] enemies) =>
            ForEnemies(density, 0f, enemies);

        /// <param name="eliteChance">Flat elite chance of the schedule (0: no elites, as most rigs want).</param>
        public static RunScheduleConfig ForEnemies(DensityCurveConfig density, float eliteChance, params EnemyData[] enemies)
        {
            var entries = new RunEnemyEntry[enemies != null ? enemies.Length : 0];
            for (int i = 0; i < entries.Length; i++) entries[i] = Enemy(enemies[i]);
            return ForEntries(density, eliteChance, entries);
        }

        /// <param name="eliteChance">Flat elite chance of the schedule (0: no elites, as most rigs want).</param>
        public static RunScheduleConfig ForEntries(DensityCurveConfig density, float eliteChance, params RunEnemyEntry[] entries)
        {
            DensityCurveConfig clock = density != null ? density : ScriptableObject.CreateInstance<DensityCurveConfig>();
            var schedule = ScriptableObject.CreateInstance<RunScheduleConfig>();
            schedule.enemies = entries ?? new RunEnemyEntry[0];

            // Flat horde multipliers: the rigs check spawn flow, not the forest's growth (RunScheduleTests does).
            schedule.hpByMinute = Flat(1f);
            schedule.damageByMinute = Flat(1f);
            schedule.coinByMinute = Flat(1f);
            schedule.eliteChanceByMinute = Flat(eliteChance);
            // XP and coin chance are already by run time in the forest schedule.
            RunScheduleConfig forest = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            schedule.xpByMinute = forest != null ? new AnimationCurve(forest.xpByMinute.keys) : Flat(1f);
            schedule.coinChanceByMinute = forest != null ? new AnimationCurve(forest.coinChanceByMinute.keys) : Flat(1f);

            // The forest's two first-run windows (0.75 / 0.85 HP, 0.85 / 0.90 damage), timed from this density's delay.
            var windows = new List<RunFtueWindow>();
            if (forest != null && forest.ftueWindows != null)
            {
                for (int i = 0; i < forest.ftueWindows.Length; i++)
                {
                    RunFtueWindow w = forest.ftueWindows[i];
                    w.endSeconds = Mathf.Max(0f, clock.initialStartDelay) + FtueWindowSeconds * (i + 1);
                    windows.Add(w);
                }
            }
            schedule.ftueWindows = windows.ToArray();
            return schedule;
        }

        private static AnimationCurve Flat(float value)
        {
            return new AnimationCurve(new Keyframe(0f, value), new Keyframe(1f, value));
        }
    }
}
