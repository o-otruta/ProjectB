using System;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>One enemy of a map's roster: it joins the spawn mix at <see cref="debutSeconds"/> with its weight.</summary>
    [Serializable]
    public class RunEnemyEntry
    {
        public EnemyData enemy;

        [Min(0f)]
        [Tooltip("Run second from which this enemy can spawn (inclusive)")]
        public float debutSeconds;

        [Min(0f)]
        [Tooltip("Run second after which this enemy no longer spawns (0 = stays to the end of the run)")]
        public float endSeconds;

        [Min(0f)]
        [Tooltip("Relative weighted spawn probability among the enemies available at that moment")]
        public float spawnWeight = 1f;

        public bool IsAvailableAt(float seconds)
        {
            if (enemy == null || spawnWeight <= 0f || seconds < debutSeconds) return false;
            return endSeconds <= 0f || seconds <= endSeconds;
        }
    }

    /// <summary>A lighter stretch at the start of a player's very first run (FTUE).</summary>
    [Serializable]
    public struct RunFtueWindow
    {
        [Min(0f)]
        [Tooltip("Run second this window ends at; it starts where the previous one ended (the first at 0:00)")]
        public float endSeconds;

        [Min(0.1f)] public float hpMultiplier;
        [Min(0.1f)] public float damageMultiplier;

        [Min(1)]
        [Tooltip("Alive enemies the spawn director keeps during this window")]
        public int targetAlive;
    }

    /// <summary>
    /// The schedule of one map's run by run time (plan 22.1c): who can spawn when, and how enemy HP, damage, drops and
    /// elite chance grow with the minutes. Curves are keyed in minutes of run time (<c>RunClock</c>).
    /// Mini-bosses, events, the living arena and the boss join this asset in 22.1d.
    /// </summary>
    [CreateAssetMenu(fileName = "RunSchedule", menuName = "ProjectB/Data/Enemies/RunSchedule")]
    public class RunScheduleConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "RunSchedules/RunSchedule_Forest";

        [Header("Roster")]
        [Tooltip("Enemies of this map with the moment they join the spawn mix. No intro share: a new enemy spawns by its weight.")]
        public RunEnemyEntry[] enemies = Array.Empty<RunEnemyEntry>();

        [Header("Scaling By Minute")]
        [Tooltip("Enemy HP multiplier by run minute")]
        public AnimationCurve hpByMinute = new AnimationCurve(new Keyframe(0f, 1f));

        [Tooltip("Enemy damage multiplier by run minute")]
        public AnimationCurve damageByMinute = new AnimationCurve(new Keyframe(0f, 1f));

        [Tooltip("Coin amount multiplier of enemy and boss drops by run minute")]
        public AnimationCurve coinByMinute = new AnimationCurve(new Keyframe(0f, 1f));

        [Tooltip("XP multiplier of tier-scaled enemies by run minute (times the tier multiplier of DensityCurveConfig)")]
        public AnimationCurve xpByMinute = new AnimationCurve(new Keyframe(0f, 1f));

        [Tooltip("Coin drop chance multiplier of tier-scaled enemies by run minute (times the tier multiplier of DensityCurveConfig)")]
        public AnimationCurve coinChanceByMinute = new AnimationCurve(new Keyframe(0f, 1f));

        [Tooltip("Chance a spawned enemy becomes an elite, by run minute (0..1)")]
        public AnimationCurve eliteChanceByMinute = new AnimationCurve(new Keyframe(0f, 0f));

        [Header("First Run (FTUE)")]
        [Tooltip("Lighter windows at the start of a player's first run, in order. Outside the first run they do nothing.")]
        public RunFtueWindow[] ftueWindows = Array.Empty<RunFtueWindow>();

        public float EvaluateHp(float seconds) => Evaluate(hpByMinute, seconds, 1f, 0.1f);
        public float EvaluateDamage(float seconds) => Evaluate(damageByMinute, seconds, 1f, 0.1f);
        public float EvaluateCoin(float seconds) => Evaluate(coinByMinute, seconds, 1f, 0.1f);
        public float EvaluateXp(float seconds) => Evaluate(xpByMinute, seconds, 1f, 0.05f);
        public float EvaluateCoinChance(float seconds) => Evaluate(coinChanceByMinute, seconds, 1f, 0.05f);
        public float EvaluateEliteChance(float seconds) => Mathf.Clamp01(Evaluate(eliteChanceByMinute, seconds, 0f, 0f));

        /// <summary>The FTUE window active at <paramref name="seconds"/> (windows apply only in a player's first run).</summary>
        public bool TryGetFtueWindow(float seconds, out RunFtueWindow window)
        {
            if (ftueWindows != null)
            {
                for (int i = 0; i < ftueWindows.Length; i++)
                {
                    if (seconds < ftueWindows[i].endSeconds)
                    {
                        window = ftueWindows[i];
                        return true;
                    }
                }
            }

            window = default;
            return false;
        }

        private static float Evaluate(AnimationCurve curve, float seconds, float fallback, float min)
        {
            if (curve == null || curve.length == 0) return fallback;
            return Mathf.Max(min, curve.Evaluate(Mathf.Max(0f, seconds) / 60f));
        }
    }
}
