using System;
using System.Collections.Generic;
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

    /// <summary>An event of the map's pool: how likely it is and the run second from which it may start.</summary>
    [Serializable]
    public class RunEventPoolEntry
    {
        public RunEventData data;

        [Min(0f)]
        [Tooltip("Relative weighted probability among the events open at that moment")]
        public float weight = 1f;

        [Min(0f)]
        [Tooltip("Run second from which this event may start")]
        public float fromSeconds;

        public bool IsOpenAt(float seconds) =>
            data != null && data.type != RunEventType.None && weight > 0f && seconds >= fromSeconds;
    }

    /// <summary>
    /// The schedule of one map's run by run time (plan 22.1c): who can spawn when, and how enemy HP, damage, drops and
    /// elite chance grow with the minutes. Curves are keyed in minutes of run time (<c>RunClock</c>).
    /// Since 22.1d1 it also holds the run's moments: mini-bosses and the run events (<c>RunTimeline</c> fires them).
    /// Since 22.1d2 the map's boss comes at <see cref="bossTimeSeconds"/> (<c>MapBossDirector</c>).
    /// </summary>
    [CreateAssetMenu(fileName = "RunSchedule", menuName = "ProjectB/Data/Enemies/RunSchedule")]
    public class RunScheduleConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "RunSchedules/RunSchedule_Forest";

        [Header("Run")]
        [Min(0f)]
        [Tooltip("Run second the map's boss arrives at")]
        public float bossTimeSeconds = 900f;

        [Tooltip("The map's boss: one per run")]
        public BossData boss;

        [Range(0f, 1f)]
        [Tooltip("Share of the alive target the horde keeps during the boss fight (fodder only)")]
        public float bossFodderShare = 0.5f;

        [Min(0.1f)]
        [Tooltip("The boss's own HP multiplier (not the horde's curve)")]
        public float bossHpMultiplier = 1f;

        [Min(0.1f)]
        [Tooltip("The boss's own damage multiplier (not the horde's curve)")]
        public float bossDamageMultiplier = 1f;

        [Min(1f)]
        [Tooltip("Victory reward (22.1e): the run's coins are multiplied by this once the boss is killed (1.5 = +50 %)")]
        public float victoryCoinMultiplier = 1.5f;

        [Header("Roster")]
        [Tooltip("Enemies of this map with the moment they join the spawn mix. No intro share: a new enemy spawns by its weight.")]
        public RunEnemyEntry[] enemies = Array.Empty<RunEnemyEntry>();

        [Tooltip("Optional map formations. Empty uses the common formations from DensityCurveConfig.")]
        public SpawnPatternData[] formations = Array.Empty<SpawnPatternData>();

        public static IReadOnlyList<SpawnPatternData> FormationsFor(RunScheduleConfig schedule, DensityCurveConfig density)
        {
            if (schedule != null && schedule.formations != null && schedule.formations.Length > 0)
                return schedule.formations;
            return density != null && density.patterns != null
                ? density.patterns
                : Array.Empty<SpawnPatternData>();
        }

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

        [Header("Mini-Bosses")]
        [Tooltip("Run seconds a mini-boss arrives at. None arrive in the boss fight.")]
        public float[] miniBossSeconds = Array.Empty<float>();

        [Header("Run Events")]
        [Tooltip("Events the run picks from: one event between each two bosses in a row (mini-bosses and the map's boss), " +
                 "never the same one twice in a row when another fits. None start in the boss fight.")]
        public RunEventPoolEntry[] eventPool = Array.Empty<RunEventPoolEntry>();

        [Min(0f)]
        [Tooltip("An event starts no sooner than this many seconds after a boss's moment")]
        public float eventClearAfterBossSeconds = 30f;

        [Min(0f)]
        [Tooltip("An event starts no later than this many seconds before the next boss's moment")]
        public float eventClearBeforeBossSeconds = 60f;

        /// <summary>True when the pool can start an event of <paramref name="type"/>.</summary>
        public bool HasEvent(RunEventType type) => FindEvent(type) != null;

        /// <summary>The pool's event of <paramref name="type"/>, or null.</summary>
        public RunEventData FindEvent(RunEventType type)
        {
            if (type == RunEventType.None || eventPool == null) return null;
            for (int i = 0; i < eventPool.Length; i++)
            {
                RunEventData data = eventPool[i]?.data;
                if (data != null && data.type == type) return data;
            }
            return null;
        }

        /// <summary>
        /// The windows of the run's events (22.13): one between each two bosses in a row — the mini-bosses and the map's
        /// boss — from <see cref="eventClearAfterBossSeconds"/> after the first to <see cref="eventClearBeforeBossSeconds"/>
        /// before the second (x = from, y = to). Windows that come out empty are skipped. Allocates: once per run.
        /// </summary>
        public Vector2[] BuildEventWindows()
        {
            var bosses = new List<float>((miniBossSeconds?.Length ?? 0) + 1);
            if (miniBossSeconds != null)
            {
                for (int i = 0; i < miniBossSeconds.Length; i++)
                {
                    if (miniBossSeconds[i] < bossTimeSeconds) bosses.Add(Mathf.Max(0f, miniBossSeconds[i]));
                }
            }
            bosses.Add(bossTimeSeconds);
            bosses.Sort();

            var windows = new List<Vector2>(bosses.Count);
            for (int i = 1; i < bosses.Count; i++)
            {
                float from = bosses[i - 1] + eventClearAfterBossSeconds;
                float to = bosses[i] - eventClearBeforeBossSeconds;
                if (to >= from) windows.Add(new Vector2(from, to));
            }
            return windows.ToArray();
        }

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
