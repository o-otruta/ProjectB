using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Run-scoped combat multipliers for enemies and bosses (replaces global static fields on EnemyBase).
    /// Registered as a scoped service in GameLifetimeScope so values never leak across runs or tests.
    /// </summary>
    public sealed class EnemyRuntimeModifiers
    {
        private float eventSpeedMultiplier = 1f;
        private float bossDamageTakenMultiplier = 1f;
        private float eventEnemyHpMultiplier = 1f;
        private float eventEnemyCountMultiplier = 1f;
        private float eventEliteChanceMultiplier = 1f;
        private int eventMiniBossShardMultiplier = 1;
        private float executeThreshold;

        public float EventSpeedMultiplier
        {
            get => eventSpeedMultiplier;
            set => eventSpeedMultiplier = Mathf.Max(0.1f, value);
        }

        public float BossDamageTakenMultiplier
        {
            get => bossDamageTakenMultiplier;
            set => bossDamageTakenMultiplier = Mathf.Max(0.1f, value);
        }

        /// <summary>
        /// Constellation "Execute" (Sprint 21.6d): fraction of max HP (0..0.5) at or below which a surviving
        /// non-boss, non-mini-boss enemy is finished off by the hit. 0 disables it.
        /// </summary>
        public float ExecuteThreshold
        {
            get => executeThreshold;
            set => executeThreshold = Mathf.Clamp(value, 0f, 0.5f);
        }

        /// <summary>The running event's enemy HP multiplier (22.13).</summary>
        public float EventEnemyHpMultiplier
        {
            get => eventEnemyHpMultiplier;
            set => eventEnemyHpMultiplier = Mathf.Max(0.1f, value);
        }

        public float EventEnemyCountMultiplier
        {
            get => eventEnemyCountMultiplier;
            set => eventEnemyCountMultiplier = Mathf.Max(0.1f, value);
        }

        public float EventEliteChanceMultiplier
        {
            get => eventEliteChanceMultiplier;
            set => eventEliteChanceMultiplier = Mathf.Max(0f, value);
        }

        public int EventMiniBossShardMultiplier
        {
            get => eventMiniBossShardMultiplier;
            set => eventMiniBossShardMultiplier = Mathf.Max(1, value);
        }

        /// <summary>The running event's multipliers back to 1 (the event ended).</summary>
        public void ResetEventModifiers()
        {
            eventSpeedMultiplier = 1f;
            eventEnemyHpMultiplier = 1f;
            eventEnemyCountMultiplier = 1f;
            eventEliteChanceMultiplier = 1f;
            eventMiniBossShardMultiplier = 1;
        }

        public void Reset()
        {
            bossDamageTakenMultiplier = 1f;
            executeThreshold = 0f;
            ResetEventModifiers();
        }
    }
}
