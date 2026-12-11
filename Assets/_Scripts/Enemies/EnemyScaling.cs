using UnityEngine;
using VContainer;
using ProjectB.Core;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Enemy multipliers at a moment of the run (plan 22.1c): HP, damage, coins, XP, coin chance and elite chance from
    /// the run schedule's curves, with the first run's FTUE windows and the active wave mutator.
    /// The moment is the run clock; the attract fight pins it to its staged moment. Zero-GC.
    /// </summary>
    public sealed class EnemyScaling
    {
        private readonly RunScheduleProvider provider;
        private readonly RunClock clock;
        private readonly EnemyRuntimeModifiers modifiers;
        private float pinnedSeconds = -1f;

        [Inject]
        public EnemyScaling(RunScheduleProvider provider, RunClock clock, EnemyRuntimeModifiers modifiers = null)
        {
            this.provider = provider ?? new RunScheduleProvider();
            this.clock = clock ?? new RunClock();
            this.modifiers = modifiers;
        }

        public RunScheduleConfig Schedule => provider.Schedule;
        public EnemyRoster Roster => provider.Roster;

        /// <summary>The moment spawns and drops are evaluated at: the run clock, or the pinned moment.</summary>
        public float Seconds => pinnedSeconds >= 0f ? pinnedSeconds : clock.Seconds;

        /// <summary>Holds the scaling moment still (the attract fight keeps its staged mix); a negative value releases it.</summary>
        public void PinSeconds(float seconds)
        {
            pinnedSeconds = seconds;
        }

        public bool TryGetFtueWindow(bool isFtueRun, out RunFtueWindow window) => TryGetFtueWindowAt(Seconds, isFtueRun, out window);

        public bool TryGetFtueWindowAt(float seconds, bool isFtueRun, out RunFtueWindow window)
        {
            if (isFtueRun && provider.Schedule.TryGetFtueWindow(seconds, out window)) return true;
            window = default;
            return false;
        }

        public bool IsFtueWindow(bool isFtueRun) => TryGetFtueWindow(isFtueRun, out _);

        public void GetDifficulty(bool isFtueRun, out float hpMultiplier, out float damageMultiplier, bool applyMutatorHp = true)
        {
            GetDifficultyAt(Seconds, isFtueRun, out hpMultiplier, out damageMultiplier, applyMutatorHp);
        }

        public void GetDifficultyAt(float seconds, bool isFtueRun, out float hpMultiplier, out float damageMultiplier, bool applyMutatorHp = true)
        {
            RunScheduleConfig schedule = provider.Schedule;
            hpMultiplier = schedule.EvaluateHp(seconds);
            damageMultiplier = schedule.EvaluateDamage(seconds);

            if (TryGetFtueWindowAt(seconds, isFtueRun, out RunFtueWindow ftue))
            {
                hpMultiplier = Mathf.Max(0.1f, hpMultiplier * Mathf.Max(0.1f, ftue.hpMultiplier));
                damageMultiplier = Mathf.Max(0.1f, damageMultiplier * Mathf.Max(0.1f, ftue.damageMultiplier));
            }

            if (applyMutatorHp && modifiers != null)
            {
                hpMultiplier = Mathf.Max(0.1f, hpMultiplier * modifiers.MutatorEnemyHpMultiplier);
            }
        }

        /// <summary>Chance a spawned enemy becomes an elite now (none in an FTUE window), with the mutator's multiplier.</summary>
        public float GetEliteChance(bool isFtueRun)
        {
            float seconds = Seconds;
            if (TryGetFtueWindowAt(seconds, isFtueRun, out _)) return 0f;
            float mult = modifiers != null ? modifiers.MutatorEliteChanceMultiplier : 1f;
            return Mathf.Clamp01(provider.Schedule.EvaluateEliteChance(seconds) * mult);
        }

        /// <summary>Coin amount multiplier of enemy and boss drops now.</summary>
        public float CoinMultiplier => provider.Schedule.EvaluateCoin(Seconds);

        /// <summary>XP multiplier of tier-scaled enemies now (times the tier's multiplier).</summary>
        public float XpMultiplier => provider.Schedule.EvaluateXp(Seconds);

        /// <summary>Coin chance multiplier of tier-scaled enemies now (times the tier's multiplier).</summary>
        public float CoinChanceMultiplier => provider.Schedule.EvaluateCoinChance(Seconds);
    }
}
