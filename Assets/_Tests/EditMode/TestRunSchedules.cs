using System.Collections.Generic;
using UnityEngine;
using ProjectB.Data.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Run schedules for tests that build their own WaveConfig (22.1c): the WaveConfig's enemy list as a roster (debuts at
    /// the old wave starts), flat horde multipliers, the forest's XP and coin-chance curves and its first-run windows.
    /// Test-only: it never touches the shipped assets.
    /// </summary>
    public static class TestRunSchedules
    {
        /// <summary>Length of each first-run window, as in the forest schedule.</summary>
        public const float FtueWindowSeconds = 16f;

        /// <param name="eliteChance">Flat elite chance of the schedule (0: no elites, as most rigs want).</param>
        public static RunScheduleConfig FromWaveConfig(WaveConfig cfg, DensityCurveConfig density = null, float eliteChance = 0f)
        {
            DensityCurveConfig clock = density != null ? density : ScriptableObject.CreateInstance<DensityCurveConfig>();
            var schedule = ScriptableObject.CreateInstance<RunScheduleConfig>();

            var entries = new List<RunEnemyEntry>();
            if (cfg.enemySchedule != null)
            {
                foreach (EnemyWaveEntry e in cfg.enemySchedule)
                {
                    if (e == null || e.enemy == null) continue;
                    entries.Add(new RunEnemyEntry
                    {
                        enemy = e.enemy,
                        debutSeconds = e.minWave <= 1 ? 0f : WaveStartSeconds(clock, e.minWave),
                        endSeconds = e.maxWave > 0 ? WaveStartSeconds(clock, e.maxWave + 1) : 0f,
                        spawnWeight = e.spawnWeight
                    });
                }
            }
            schedule.enemies = entries.ToArray();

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

        /// <summary>Seconds of one wave of a rig's wave-addressed enemy list (the run has no waves since 22.1h).</summary>
        public const float RigWaveSeconds = 18f;

        private static float WaveStartSeconds(DensityCurveConfig clock, int wave) =>
            Mathf.Max(0f, clock.initialStartDelay) + (wave - 1) * RigWaveSeconds;

        private static AnimationCurve Flat(float value)
        {
            return new AnimationCurve(new Keyframe(0f, value), new Keyframe(1f, value));
        }
    }
}
