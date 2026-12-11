using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Core
{
    public struct DamageSourceEntry
    {
        public string SourceId;
        public long TotalDamage;
        public float Share;
        public float Dps;
    }

    /// <summary>
    /// Zero-GC damage accumulator keyed by source id (weapon, ultimate, barrel, ability id, reaction id).
    /// </summary>
    public sealed class RunDamageTracker
    {
        public const int MAX_SOURCES = 64;

        private readonly string[] sourceIds = new string[MAX_SOURCES];
        private readonly long[] sourceTotals = new long[MAX_SOURCES];
        private int sourceCount;

        public long TotalDamage { get; private set; }
        public int SourceCount => sourceCount;

        public void RecordDamage(string sourceId, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(sourceId)) return;

            TotalDamage += amount;

            for (int i = 0; i < sourceCount; i++)
            {
                if (ReferenceEquals(sourceIds[i], sourceId) ||
                    string.Equals(sourceIds[i], sourceId, StringComparison.Ordinal))
                {
                    sourceTotals[i] += amount;
                    return;
                }
            }

            if (sourceCount < MAX_SOURCES)
            {
                sourceIds[sourceCount] = sourceId;
                sourceTotals[sourceCount] = amount;
                sourceCount++;
            }
        }

        public long GetDamage(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId)) return 0L;

            for (int i = 0; i < sourceCount; i++)
            {
                if (ReferenceEquals(sourceIds[i], sourceId) ||
                    string.Equals(sourceIds[i], sourceId, StringComparison.Ordinal))
                {
                    return sourceTotals[i];
                }
            }

            return 0L;
        }

        /// <summary>
        /// Zero-GC copy of accumulated damage totals into caller-owned preallocated buffers.
        /// </summary>
        public int CopySnapshot(string[] outIds, long[] outTotals)
        {
            if (outIds == null || outTotals == null) return 0;
            int count = Mathf.Min(sourceCount, Mathf.Min(outIds.Length, outTotals.Length));
            for (int i = 0; i < count; i++)
            {
                outIds[i] = sourceIds[i];
                outTotals[i] = sourceTotals[i];
            }
            return count;
        }

        public void GetTopSources(List<DamageSourceEntry> results, float playTimeSeconds, int maxCount = 6)
        {
            if (results == null) return;
            results.Clear();

            if (sourceCount == 0 || maxCount <= 0) return;

            float safeDuration = Mathf.Max(1f, playTimeSeconds);
            long total = TotalDamage;

            for (int i = 0; i < sourceCount; i++)
            {
                long dmg = sourceTotals[i];
                if (dmg <= 0) continue;

                results.Add(new DamageSourceEntry
                {
                    SourceId = sourceIds[i],
                    TotalDamage = dmg,
                    Share = total > 0 ? (float)dmg / total : 0f,
                    Dps = dmg / safeDuration
                });
            }

            results.Sort((a, b) => b.TotalDamage.CompareTo(a.TotalDamage));

            if (results.Count > maxCount)
            {
                results.RemoveRange(maxCount, results.Count - maxCount);
            }
        }

        public void Reset()
        {
            for (int i = 0; i < sourceCount; i++)
            {
                sourceIds[i] = null;
                sourceTotals[i] = 0L;
            }
            sourceCount = 0;
            TotalDamage = 0L;
        }
    }

    public class RunStatistics
    {
        public int CoinsEarned { get; private set; }
        public int EnemiesKilled { get; private set; }

        /// <summary>The run's combat seconds, read from <see cref="RunClock"/> (plan 22.1a).</summary>
        public float PlayTime => Clock.Seconds;

        /// <summary>The run clock this run's time is read from.</summary>
        public RunClock Clock { get; }
        public int BestCombo { get; private set; }
        public int BossShardsEarned { get; private set; }
        public int ShrinesCleared { get; private set; }
        public RunDamageTracker DamageTracker { get; } = new RunDamageTracker();

        // Sprint 21.7: elemental reactions this run, indexed by ProjectB.Elements.ReactionId.
        private readonly int[] reactionCounts = new int[ProjectB.Elements.ReactionIds.Count];
        public int TotalReactions { get; private set; }

        public void AddReaction(ProjectB.Elements.ReactionId reaction)
        {
            int index = (int)reaction;
            if (index <= 0 || index >= reactionCounts.Length) return;
            reactionCounts[index]++;
            TotalReactions++;
        }

        public int GetReactionCount(ProjectB.Elements.ReactionId reaction)
        {
            int index = (int)reaction;
            return index > 0 && index < reactionCounts.Length ? reactionCounts[index] : 0;
        }

        public void AddBossShards(int amount)
        {
            if (amount > 0) BossShardsEarned += amount;
        }

        public void AddShrineCleared()
        {
            ShrinesCleared++;
        }
        public long TotalDamageDealt => DamageTracker.TotalDamage;

        // 22.1e: the run was won (the map's boss killed).
        public bool IsVictory { get; private set; }
        public ProjectB.Data.Enemies.BossData DefeatedBoss { get; private set; }
        public float BossFightSeconds { get; private set; }
        /// <summary>Coins the victory added on top of the run's coins (already in <see cref="CoinsEarned"/>).</summary>
        public int VictoryBonusCoins { get; private set; }

        /// <summary>The victory reward for <paramref name="coins"/> at <paramref name="multiplier"/>: the extra part, rounded.</summary>
        public static int VictoryBonusFor(int coins, float multiplier)
        {
            if (coins <= 0 || multiplier <= 1f) return 0;
            return Mathf.Max(0, Mathf.RoundToInt(coins * (multiplier - 1f)));
        }

        /// <summary>
        /// Records the victory and pays its reward into <see cref="CoinsEarned"/>: once per run, later calls change nothing.
        /// Called before the run's save so the reward is saved with the run.
        /// </summary>
        public bool RecordVictory(ProjectB.Data.Enemies.BossData boss, float fightSeconds, float coinMultiplier)
        {
            if (IsVictory) return false;
            IsVictory = true;
            DefeatedBoss = boss;
            BossFightSeconds = Mathf.Max(0f, fightSeconds);
            VictoryBonusCoins = VictoryBonusFor(CoinsEarned, coinMultiplier);
            CoinsEarned += VictoryBonusCoins;
            return true;
        }

        [VContainer.Inject]
        public RunStatistics(RunClock clock)
        {
            Clock = clock ?? new RunClock();
        }

        /// <summary>Statistics with their own clock (tests and systems without a game scope).</summary>
        public RunStatistics() : this(null)
        {
        }

        public void AddCoin(int amount = 1)
        {
            CoinsEarned += amount;
        }

        public void AddKill()
        {
            EnemiesKilled++;
        }

        public void RecordDamage(string sourceId, int amount)
        {
            DamageTracker.RecordDamage(sourceId, amount);
        }

        public long GetDamageBySource(string sourceId)
        {
            return DamageTracker.GetDamage(sourceId);
        }

        public void GetTopDamageSources(List<DamageSourceEntry> results, int maxCount = 6)
        {
            DamageTracker.GetTopSources(results, PlayTime, maxCount);
        }

        public void UpdateBestCombo(int combo)
        {
            if (combo > BestCombo)
            {
                BestCombo = combo;
            }
        }

        public void Reset()
        {
            CoinsEarned = 0;
            EnemiesKilled = 0;
            Clock.Reset();
            BestCombo = 0;
            BossShardsEarned = 0;
            ShrinesCleared = 0;
            IsVictory = false;
            DefeatedBoss = null;
            BossFightSeconds = 0f;
            VictoryBonusCoins = 0;
            TotalReactions = 0;
            System.Array.Clear(reactionCounts, 0, reactionCounts.Length);
            DamageTracker.Reset();
        }
    }
}
