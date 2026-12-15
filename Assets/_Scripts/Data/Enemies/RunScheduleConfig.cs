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

    /// <summary>What a slot of the event stream starts (22.1d1): an event from the pool or a mutator.</summary>
    public enum RunEventSlotKind
    {
        Event = 0,
        Mutator = 1
    }

    /// <summary>One slot of the run's single stream of events and mutators.</summary>
    [Serializable]
    public struct RunEventSlot
    {
        [Min(0f)]
        [Tooltip("Run second of the slot before the jitter")]
        public float seconds;

        public RunEventSlotKind kind;
        [Tooltip("A reserved event from the pool. Its slot keeps the authored time without jitter.")]
        public RunEventType reservedEvent;
    }

    /// <summary>An event of the map's pool and the run second from which a slot may pick it.</summary>
    [Serializable]
    public struct RunEventPoolEntry
    {
        public RunEventType type;
        [Tooltip("Only reserved slots may start this event.")]
        public bool reservedOnly;

        [Min(0f)]
        [Tooltip("Run second from which an event slot may pick this event")]
        public float fromSeconds;
    }

    /// <summary>
    /// The schedule of one map's run by run time (plan 22.1c): who can spawn when, and how enemy HP, damage, drops and
    /// elite chance grow with the minutes. Curves are keyed in minutes of run time (<c>RunClock</c>).
    /// Since 22.1d1 it also holds the run's moments: mini-bosses, the stream of events and mutators and the living
    /// arena (<c>RunTimeline</c> fires them). Since 22.1d2 the map's boss comes at <see cref="bossTimeSeconds"/>
    /// (<c>MapBossDirector</c>).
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

        [Header("Event Stream")]
        [Tooltip("One stream of events and mutators: each slot starts an event or a mutator, never both at once. " +
                 "A slot waits while another event or mutator runs; a newer slot drops a waiting one. None start in the boss fight.")]
        public RunEventSlot[] eventSlots = Array.Empty<RunEventSlot>();

        [Min(0f)]
        [Tooltip("Each slot moves by a seeded random offset in ±this many seconds")]
        public float eventSlotJitterSeconds = 10f;

        [Tooltip("Events an event slot picks from (never the same one twice in a row when another fits)")]
        public RunEventPoolEntry[] eventPool = Array.Empty<RunEventPoolEntry>();

        [Header("Living Arena")]
        [Tooltip("Run seconds new barrels and a Challenge Shrine appear near the hero (no banner)")]
        public float[] livingArenaSeconds = Array.Empty<float>();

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
