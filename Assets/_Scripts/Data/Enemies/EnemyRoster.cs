using System;
using System.Collections.Generic;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// Who can spawn at a moment of the run (plan 22.1c): a read-only view over a <see cref="RunScheduleConfig"/>'s
    /// roster. The entries are collected once; queries walk an array and never allocate.
    /// A new enemy joins the mix by its weight from its debut, with no intro share.
    /// </summary>
    public sealed class EnemyRoster
    {
        private readonly RunEnemyEntry[] entries;

        public EnemyRoster(RunScheduleConfig schedule)
        {
            RunEnemyEntry[] source = schedule != null ? schedule.enemies : null;
            int count = 0;
            if (source != null)
            {
                for (int i = 0; i < source.Length; i++)
                {
                    if (source[i] != null && source[i].enemy != null) count++;
                }
            }

            entries = count > 0 ? new RunEnemyEntry[count] : Array.Empty<RunEnemyEntry>();
            int n = 0;
            if (source != null)
            {
                for (int i = 0; i < source.Length; i++)
                {
                    if (source[i] != null && source[i].enemy != null) entries[n++] = source[i];
                }
            }
        }

        public int Count => entries.Length;
        public RunEnemyEntry this[int index] => entries[index];

        /// <summary>Fills <paramref name="results"/> with the entries available at <paramref name="seconds"/>.</summary>
        public int Collect(float seconds, List<RunEnemyEntry> results)
        {
            if (results == null) return 0;
            results.Clear();
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].IsAvailableAt(seconds)) results.Add(entries[i]);
            }
            return results.Count;
        }

        public bool IsAvailable(EnemyData enemy, float seconds)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (ReferenceEquals(entries[i].enemy, enemy) && entries[i].IsAvailableAt(seconds)) return true;
            }
            return false;
        }

        /// <summary>Weighted pick among the entries available at <paramref name="seconds"/> (raw weights).</summary>
        public RunEnemyEntry Select(float seconds, float normalizedRoll)
        {
            return SelectWeighted(seconds, normalizedRoll, excludeExploders: false);
        }

        /// <summary>
        /// Enemy a mini-boss or a shrine elite is made of: weighted among the available non-exploders, any available
        /// enemy when there is none.
        /// </summary>
        public EnemyData SelectMiniBossEnemy(float seconds, float normalizedRoll)
        {
            RunEnemyEntry entry = SelectWeighted(seconds, normalizedRoll, excludeExploders: true)
                ?? SelectWeighted(seconds, normalizedRoll, excludeExploders: false);
            return entry != null ? entry.enemy : null;
        }

        private RunEnemyEntry SelectWeighted(float seconds, float normalizedRoll, bool excludeExploders)
        {
            float total = 0f;
            for (int i = 0; i < entries.Length; i++)
            {
                RunEnemyEntry e = entries[i];
                if (!e.IsAvailableAt(seconds) || (excludeExploders && e.enemy is ExploderEnemyData)) continue;
                total += e.spawnWeight;
            }
            if (total <= 0f) return null;

            float roll = normalizedRoll < 0f ? 0f : (normalizedRoll > 1f ? 1f : normalizedRoll);
            float target = roll * total;
            float acc = 0f;
            RunEnemyEntry last = null;
            for (int i = 0; i < entries.Length; i++)
            {
                RunEnemyEntry e = entries[i];
                if (!e.IsAvailableAt(seconds) || (excludeExploders && e.enemy is ExploderEnemyData)) continue;
                last = e;
                acc += e.spawnWeight;
                if (acc >= target) return e;
            }
            return last;
        }
    }
}
