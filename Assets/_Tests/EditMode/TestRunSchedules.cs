using System.Collections.Generic;
using UnityEngine;
using ProjectB.Data.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Run schedules for tests that build their own WaveConfig (22.1c): the same roster, scaling and FTUE windows by
    /// run time, keyed at each wave's start on the wave clock (the forest asset was built the same way, 1:1 by time).
    /// Test-only: it never touches the shipped assets.
    /// </summary>
    public static class TestRunSchedules
    {
        public static RunScheduleConfig FromWaveConfig(WaveConfig cfg, DensityCurveConfig density = null, int lastKeyWave = 120)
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
                        debutSeconds = e.minWave <= 1 ? 0f : clock.EvaluateWaveStartSeconds(e.minWave),
                        endSeconds = e.maxWave > 0 ? clock.EvaluateWaveStartSeconds(e.maxWave + 1) : 0f,
                        spawnWeight = e.spawnWeight
                    });
                }
            }
            schedule.enemies = entries.ToArray();

            schedule.hpByMinute = Curve(clock, lastKeyWave, cfg.GetHpDifficultyMultiplier);
            schedule.damageByMinute = Curve(clock, lastKeyWave, cfg.GetDamageDifficultyMultiplier);
            schedule.coinByMinute = Curve(clock, lastKeyWave, cfg.GetCoinMultiplier);
            schedule.eliteChanceByMinute = Curve(clock, lastKeyWave, cfg.GetEliteChanceForWave);
            schedule.xpByMinute = Curve(clock, lastKeyWave, w => Mathf.Max(0.05f, clock.waveXpMultiplierByWave.Evaluate(w)));
            schedule.coinChanceByMinute = Curve(clock, lastKeyWave, w => Mathf.Max(0.05f, clock.waveCoinChanceMultiplierByWave.Evaluate(w)));

            var windows = new List<RunFtueWindow>();
            if (cfg.ftueWaves != null)
            {
                for (int i = 0; i < cfg.ftueWaves.Count; i++)
                {
                    windows.Add(new RunFtueWindow
                    {
                        endSeconds = Mathf.Max(0f, clock.initialStartDelay) + clock.ftueWavePhaseDuration * (i + 1),
                        hpMultiplier = cfg.ftueWaves[i].hpMultiplier,
                        damageMultiplier = cfg.ftueWaves[i].damageMultiplier,
                        targetAlive = i == 0 ? clock.ftueWave1TargetAlive : clock.ftueWave2TargetAlive
                    });
                }
            }
            schedule.ftueWindows = windows.ToArray();
            return schedule;
        }

        private static AnimationCurve Curve(DensityCurveConfig clock, int lastWave, System.Func<int, float> valueAt)
        {
            var keys = new Keyframe[lastWave];
            float[] t = new float[lastWave];
            float[] v = new float[lastWave];
            for (int i = 0; i < lastWave; i++)
            {
                t[i] = clock.EvaluateWaveStartSeconds(i + 1) / 60f;
                v[i] = valueAt(i + 1);
            }
            for (int i = 0; i < lastWave; i++)
            {
                float outSlope = i < lastWave - 1 ? (v[i + 1] - v[i]) / (t[i + 1] - t[i]) : 0f;
                float inSlope = i > 0 ? (v[i] - v[i - 1]) / (t[i] - t[i - 1]) : outSlope;
                keys[i] = new Keyframe(t[i], v[i], inSlope, outSlope);
            }
            return new AnimationCurve(keys);
        }
    }
}
