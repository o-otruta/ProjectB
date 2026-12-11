#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ProjectB.Core.Telemetry;
using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Core.BalanceBot
{
    public static class BalanceBotEditorBridge
    {
        public static Func<string> SimulatorComparisonProvider;
    }

    public static class BalanceBotReportGenerator
    {
        private readonly struct GroupKey : IEquatable<GroupKey>
        {
            public readonly string Hero;
            public readonly string Strategy;
            public readonly string Meta;

            public GroupKey(string hero, string strategy, string meta)
            {
                Hero = hero ?? string.Empty;
                Strategy = strategy ?? string.Empty;
                Meta = meta ?? string.Empty;
            }

            public bool Equals(GroupKey other)
            {
                return string.Equals(Hero, other.Hero, StringComparison.Ordinal) &&
                       string.Equals(Strategy, other.Strategy, StringComparison.Ordinal) &&
                       string.Equals(Meta, other.Meta, StringComparison.Ordinal);
            }

            public override bool Equals(object obj) => obj is GroupKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = Hero.GetHashCode();
                    hash = (hash * 397) ^ Strategy.GetHashCode();
                    hash = (hash * 397) ^ Meta.GetHashCode();
                    return hash;
                }
            }
        }

        private sealed class AbilityAgg
        {
            public string Id;
            public double SumShare;
            public int RunAppearances;
            public int Top3Count;
        }

        public static string WriteSummaryReport(
            string outputDirectory,
            IReadOnlyList<CompletedRunSummary> runs,
            IReadOnlyDictionary<string, CardOfferStat> cardStats,
            float timeScale = 1f,
            string simulationLabel = null)
        {
            if (string.IsNullOrEmpty(outputDirectory))
            {
                return null;
            }

            Directory.CreateDirectory(outputDirectory);
            string markdown = BuildSummaryMarkdown(runs, cardStats, timeScale, simulationLabel);
            string summaryPath = Path.Combine(outputDirectory, "summary.md");
            File.WriteAllText(summaryPath, markdown, CsvUtility.Utf8NoBom);
            return summaryPath;
        }

        public static string BuildSummaryMarkdown(
            IReadOnlyList<CompletedRunSummary> runs,
            IReadOnlyDictionary<string, CardOfferStat> cardStats,
            float timeScale = 1f,
            string simulationLabel = null)
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("# BalanceBot Batch Summary");
            sb.AppendLine();
            sb.AppendLine($"- **Generated (UTC):** {DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"- **Total runs:** {(runs != null ? runs.Count : 0)}");
            if (!string.IsNullOrEmpty(simulationLabel))
            {
                sb.AppendLine($"- **Simulation:** {simulationLabel}");
            }
            else
            {
                sb.AppendLine($"- **TimeScale:** {timeScale.ToString("F1", CultureInfo.InvariantCulture)}x");
            }
            sb.AppendLine();

            if (runs == null || runs.Count == 0)
            {
                sb.AppendLine("_No completed runs recorded._");
                return sb.ToString();
            }

            AppendHeroStrategyMetaSection(sb, runs);
            AppendTopAbilitiesSection(sb, runs);
            AppendCardPickRateSection(sb, cardStats);
            AppendLevelUpIntervalSection(sb, runs);
            AppendCoinsPerHourSection(sb, runs);
            AppendHordeDensitySection(sb, runs);
            AppendReactionsSection(sb, runs);
            AppendSimulatorComparisonSection(sb);

            return sb.ToString();
        }

        private static void AppendHeroStrategyMetaSection(StringBuilder sb, IReadOnlyList<CompletedRunSummary> runs)
        {
            sb.AppendLine("## 1. Hero x Strategy x Meta");
            sb.AppendLine();
            sb.AppendLine("Median/P25/P75 count only runs that ended in death; runs stopped by the time/watchdog limit or by leaving the scene are listed as Stalled (with their wave).");
            sb.AppendLine();
            sb.AppendLine("| Hero | Strategy | Meta | Runs | Median Wave | P25 Wave | P75 Wave | Median Time (s) | Avg Kills | Avg Coins | Stalled |");
            sb.AppendLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---|");

            var groups = new Dictionary<GroupKey, List<CompletedRunSummary>>();
            for (int i = 0; i < runs.Count; i++)
            {
                CompletedRunSummary r = runs[i];
                var key = new GroupKey(r.HeroId, r.Strategy, r.MetaProfile);
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<CompletedRunSummary>();
                    groups[key] = list;
                }
                list.Add(r);
            }

            var keys = new List<GroupKey>(groups.Keys);
            keys.Sort((a, b) =>
            {
                int m = string.CompareOrdinal(a.Meta, b.Meta);
                if (m != 0) return m;
                int s = string.CompareOrdinal(a.Strategy, b.Strategy);
                if (s != 0) return s;
                return string.CompareOrdinal(a.Hero, b.Hero);
            });

            var wavesBuf = new List<double>();
            var timesBuf = new List<double>();

            for (int k = 0; k < keys.Count; k++)
            {
                GroupKey key = keys[k];
                List<CompletedRunSummary> list = groups[key];
                wavesBuf.Clear();
                timesBuf.Clear();

                double sumKills = 0;
                double sumCoins = 0;
                var stalled = new StringBuilder();
                for (int i = 0; i < list.Count; i++)
                {
                    if (IsStalledRun(list[i]))
                    {
                        if (stalled.Length > 0) stalled.Append(", ");
                        stalled.Append('W').Append(list[i].DeathWave.ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        wavesBuf.Add(list[i].DeathWave);
                        timesBuf.Add(list[i].RunTimeSeconds);
                    }
                    sumKills += list[i].TotalKills;
                    sumCoins += list[i].TotalCoins;
                }

                double p25 = Percentile(wavesBuf, 0.25);
                double p50 = Percentile(wavesBuf, 0.50);
                double p75 = Percentile(wavesBuf, 0.75);
                double medTime = Percentile(timesBuf, 0.50);
                double avgKills = sumKills / list.Count;
                double avgCoins = sumCoins / list.Count;

                sb.AppendLine(
                    $"| {key.Hero} | {key.Strategy} | {key.Meta} | {list.Count} | " +
                    $"{p50.ToString("F1", CultureInfo.InvariantCulture)} | " +
                    $"{p25.ToString("F1", CultureInfo.InvariantCulture)} | " +
                    $"{p75.ToString("F1", CultureInfo.InvariantCulture)} | " +
                    $"{medTime.ToString("F1", CultureInfo.InvariantCulture)} | " +
                    $"{avgKills.ToString("F1", CultureInfo.InvariantCulture)} | " +
                    $"{avgCoins.ToString("F1", CultureInfo.InvariantCulture)} | " +
                    $"{(stalled.Length > 0 ? stalled.ToString() : "-")} |");
            }
            sb.AppendLine();
        }

        /// <summary>Забег остановлен лимитом времени/сторожем или выходом со сцены, а не смертью — его волна не «волна смерти».</summary>
        public static bool IsStalledRun(CompletedRunSummary run)
        {
            string cause = run.DeathCause;
            return cause == "TimeLimitReached" || cause == "WatchdogTimeout" || cause == "SceneExited";
        }

        private static void AppendTopAbilitiesSection(StringBuilder sb, IReadOnlyList<CompletedRunSummary> runs)
        {
            sb.AppendLine("## 2. Top Damage Sources (Share & Top-3 Frequency)");
            sb.AppendLine();
            sb.AppendLine("| Source ID | Avg Damage Share (%) | Top-3 Frequency (%) | Top-3 Count | Runs With Damage |");
            sb.AppendLine("|---|---:|---:|---:|---:|");

            var aggs = new Dictionary<string, AbilityAgg>(StringComparer.Ordinal);
            for (int i = 0; i < runs.Count; i++)
            {
                var shares = runs[i].TopDamageShares;
                if (shares == null) continue;

                for (int j = 0; j < shares.Length; j++)
                {
                    string id = shares[j].Key;
                    if (string.IsNullOrEmpty(id)) continue;

                    if (!aggs.TryGetValue(id, out var agg))
                    {
                        agg = new AbilityAgg { Id = id };
                        aggs[id] = agg;
                    }

                    agg.SumShare += shares[j].Value;
                    agg.RunAppearances++;
                    if (j < 3)
                    {
                        agg.Top3Count++;
                    }
                }
            }

            var sorted = new List<AbilityAgg>(aggs.Values);
            sorted.Sort((a, b) =>
            {
                double avgA = a.SumShare / runs.Count;
                double avgB = b.SumShare / runs.Count;
                int cmp = avgB.CompareTo(avgA);
                return cmp != 0 ? cmp : b.Top3Count.CompareTo(a.Top3Count);
            });

            int limit = Math.Min(20, sorted.Count);
            for (int i = 0; i < limit; i++)
            {
                AbilityAgg agg = sorted[i];
                double avgSharePct = (agg.SumShare / runs.Count) * 100.0;
                double top3Pct = ((double)agg.Top3Count / runs.Count) * 100.0;
                sb.AppendLine(
                    $"| {agg.Id} | {avgSharePct.ToString("F1", CultureInfo.InvariantCulture)}% | " +
                    $"{top3Pct.ToString("F1", CultureInfo.InvariantCulture)}% | {agg.Top3Count} | {agg.RunAppearances} |");
            }
            sb.AppendLine();
        }

        private static void AppendCardPickRateSection(StringBuilder sb, IReadOnlyDictionary<string, CardOfferStat> cardStats)
        {
            sb.AppendLine("## 3. Card Pick Rate");
            sb.AppendLine();

            if (cardStats == null || cardStats.Count == 0)
            {
                sb.AppendLine("_No card offers recorded._");
                sb.AppendLine();
                return;
            }

            sb.AppendLine("| Card ID | Offered (Free) | Picked | Pick Rate (%) |");
            sb.AppendLine("|---|---:|---:|---:|");

            var list = new List<KeyValuePair<string, CardOfferStat>>(cardStats);
            list.Sort((a, b) =>
            {
                double rateA = a.Value.OfferedFreeCount > 0 ? (double)a.Value.PickedCount / a.Value.OfferedFreeCount : 0.0;
                double rateB = b.Value.OfferedFreeCount > 0 ? (double)b.Value.PickedCount / b.Value.OfferedFreeCount : 0.0;
                int cmp = rateB.CompareTo(rateA);
                if (cmp != 0) return cmp;
                return b.Value.PickedCount.CompareTo(a.Value.PickedCount);
            });

            int limit = Math.Min(35, list.Count);
            for (int i = 0; i < limit; i++)
            {
                string id = list[i].Key;
                CardOfferStat st = list[i].Value;
                double rate = st.OfferedFreeCount > 0 ? (st.PickedCount * 100.0) / st.OfferedFreeCount : 0.0;
                sb.AppendLine(
                    $"| {id} | {st.OfferedFreeCount} | {st.PickedCount} | {rate.ToString("F1", CultureInfo.InvariantCulture)}% |");
            }
            sb.AppendLine();
        }

        private static void AppendLevelUpIntervalSection(StringBuilder sb, IReadOnlyList<CompletedRunSummary> runs)
        {
            sb.AppendLine("## 4. LevelUp Intervals (Sprint 12.1 Target on W30+: >= 15.0s)");
            sb.AppendLine();

            double sumW1 = 0;
            int cntW1 = 0;
            double sumW10 = 0;
            int cntW10 = 0;
            double sumW30 = 0;
            int cntW30 = 0;

            for (int i = 0; i < runs.Count; i++)
            {
                CompletedRunSummary r = runs[i];
                if (r.LevelUpCountW1_10 > 0)
                {
                    sumW1 += r.AvgLevelUpIntervalW1_10 * r.LevelUpCountW1_10;
                    cntW1 += r.LevelUpCountW1_10;
                }
                if (r.LevelUpCountW10_30 > 0)
                {
                    sumW10 += r.AvgLevelUpIntervalW10_30 * r.LevelUpCountW10_30;
                    cntW10 += r.LevelUpCountW10_30;
                }
                if (r.LevelUpCountW30Plus > 0)
                {
                    sumW30 += r.AvgLevelUpIntervalW30Plus * r.LevelUpCountW30Plus;
                    cntW30 += r.LevelUpCountW30Plus;
                }
            }

            sb.AppendLine($"- **W1–10 avg interval:** {(cntW1 > 0 ? (sumW1 / cntW1).ToString("F2", CultureInfo.InvariantCulture) + "s" : "N/A")} ({cntW1} level-ups)");
            sb.AppendLine($"- **W10–30 avg interval:** {(cntW10 > 0 ? (sumW10 / cntW10).ToString("F2", CultureInfo.InvariantCulture) + "s" : "N/A")} ({cntW10} level-ups)");
            sb.AppendLine($"- **W30+ avg interval:** {(cntW30 > 0 ? (sumW30 / cntW30).ToString("F2", CultureInfo.InvariantCulture) + "s" : "N/A (no runs reached W30+)")} ({cntW30} level-ups)");
            sb.AppendLine();
        }

        private static void AppendCoinsPerHourSection(StringBuilder sb, IReadOnlyList<CompletedRunSummary> runs)
        {
            sb.AppendLine("## 5. Coins & Shards Per Hour by Meta Profile");
            sb.AppendLine();
            sb.AppendLine("| Meta Profile | Runs | Total PlayTime (min) | Total Coins | Coins/hr (Raw) | Coins/hr (1.25x Menu Overhead) | Shards/hr (Raw) |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|");

            var byMeta = new Dictionary<string, (int runs, double sec, long coins, long shards)>(StringComparer.Ordinal);
            for (int i = 0; i < runs.Count; i++)
            {
                CompletedRunSummary r = runs[i];
                string meta = string.IsNullOrEmpty(r.MetaProfile) ? "Unknown" : r.MetaProfile;
                byMeta.TryGetValue(meta, out var cur);
                cur.runs++;
                cur.sec += r.RunTimeSeconds;
                cur.coins += r.TotalCoins;
                cur.shards += r.TotalShards;
                byMeta[meta] = cur;
            }

            foreach (var kv in byMeta)
            {
                double hours = kv.Value.sec / 3600.0;
                double cphRaw = hours > 0.0001 ? kv.Value.coins / hours : 0.0;
                double cphMenu = cphRaw / 1.25;
                double sphRaw = hours > 0.0001 ? kv.Value.shards / hours : 0.0;

                sb.AppendLine(
                    $"| {kv.Key} | {kv.Value.runs} | {(kv.Value.sec / 60.0).ToString("F2", CultureInfo.InvariantCulture)} | " +
                    $"{kv.Value.coins} | {cphRaw.ToString("F0", CultureInfo.InvariantCulture)} | " +
                    $"{cphMenu.ToString("F0", CultureInfo.InvariantCulture)} | {sphRaw.ToString("F1", CultureInfo.InvariantCulture)} |");
            }
            sb.AppendLine();
        }

        private static void AppendHordeDensitySection(StringBuilder sb, IReadOnlyList<CompletedRunSummary> runs)
        {
            sb.AppendLine("## 6. Horde Density & Surround (Sprint 19 targets, AUDIT 8.4)");
            sb.AppendLine();
            sb.AppendLine("Living enemies sampled once per play-time second; values are medians across runs of each run's median for that minute. " +
                          "Surround = enemies in 3+ of 4 screen sectors (>= 2 per sector within 12 m of the hero), share of seconds from minute 3 on.");
            sb.AppendLine("Targets: minute 1 = 15–30, minute 3 = 60–100, minute 6+ = 150–250 (cap 300), surround >= 40%.");
            sb.AppendLine();
            sb.AppendLine("| Meta Profile | Runs | Alive min 1 | Alive min 3 | Alive min 6+ | Surround after min 3 |");
            sb.AppendLine("|---|---:|---:|---:|---:|---:|");

            var byMeta = new Dictionary<string, List<CompletedRunSummary>>(StringComparer.Ordinal);
            for (int i = 0; i < runs.Count; i++)
            {
                string meta = string.IsNullOrEmpty(runs[i].MetaProfile) ? "Unknown" : runs[i].MetaProfile;
                if (!byMeta.TryGetValue(meta, out var list))
                {
                    list = new List<CompletedRunSummary>();
                    byMeta[meta] = list;
                }
                list.Add(runs[i]);
            }

            var buf = new List<double>();
            foreach (var kv in byMeta)
            {
                List<CompletedRunSummary> list = kv.Value;
                sb.AppendLine(
                    $"| {kv.Key} | {list.Count} | " +
                    $"{FormatMedian(list, r => r.AliveP50Min1, buf, "F0")} | " +
                    $"{FormatMedian(list, r => r.AliveP50Min3, buf, "F0")} | " +
                    $"{FormatMedian(list, r => r.AliveP50Min6Plus, buf, "F0")} | " +
                    $"{FormatMedian(list, r => r.SurroundPctAfterMin3, buf, "F1", "%")} |");
            }
            sb.AppendLine();
        }

        /// <summary>
        /// Sprint 21.7f: reactions by strategy and meta profile — rate, share of damage from reactions and statuses,
        /// control share and surfaces / clouds. Stalled runs are left out, as in section 1.
        /// </summary>
        private static void AppendReactionsSection(StringBuilder sb, IReadOnlyList<CompletedRunSummary> runs)
        {
            sb.AppendLine("## 7. Reactions (Sprint 21.7f targets)");
            sb.AppendLine();
            sb.AppendLine("Medians across runs. Reaction + status damage = reaction rows plus Burning and Poisoned in the Damage Breakdown, " +
                          "share of all damage. Control = Frozen or Stunned share of enemy-seconds, bosses and mini-bosses excluded " +
                          "(sampled once per second). Surfaces and clouds: each run's 90th percentile, then the median and the maximum.");
            sb.AppendLine("Targets: Elemental reaction + status damage 20–40%, control <= 30%, surfaces <= 40, clouds <= 10.");
            sb.AppendLine();
            sb.AppendLine("| Strategy | Meta | Runs | Median Wave | Reactions / min | Unique | Reaction + status dmg | Control | Puddles m2 p90 (max) | Clouds p90 (max) | Top reactions |");
            sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|");

            var groups = new Dictionary<string, List<CompletedRunSummary>>(StringComparer.Ordinal);
            var order = new List<string>();
            for (int i = 0; i < runs.Count; i++)
            {
                CompletedRunSummary r = runs[i];
                if (IsStalledRun(r)) continue;
                string key = r.Strategy + "\t" + r.MetaProfile;
                if (!groups.TryGetValue(key, out var list))
                {
                    list = new List<CompletedRunSummary>();
                    groups[key] = list;
                    order.Add(key);
                }
                list.Add(r);
            }
            order.Sort(string.CompareOrdinal);

            var buf = new List<double>();
            var totals = new int[ReactionIds.Count];
            foreach (string key in order)
            {
                List<CompletedRunSummary> list = groups[key];
                int tab = key.IndexOf('\t');
                Array.Clear(totals, 0, totals.Length);
                int surfacesMax = -1;
                int cloudsMax = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    int[] counts = list[i].ReactionCounts;
                    if (counts != null)
                        for (int c = 0; c < counts.Length && c < totals.Length; c++) totals[c] += counts[c];
                    surfacesMax = Math.Max(surfacesMax, list[i].SurfacesP90);
                    cloudsMax = Math.Max(cloudsMax, list[i].CloudsP90);
                }

                sb.AppendLine(
                    $"| {key.Substring(0, tab)} | {key.Substring(tab + 1)} | {list.Count} | " +
                    $"{FormatMedian(list, r => r.DeathWave, buf, "F1")} | " +
                    $"{FormatMedian(list, r => r.RunTimeSeconds > 0f ? r.ReactionsTotal * 60.0 / r.RunTimeSeconds : -1.0, buf, "F1")} | " +
                    $"{FormatMedian(list, r => r.UniqueReactions, buf, "F0")} | " +
                    $"{FormatMedian(list, r => r.ReactionStatusDamagePct, buf, "F1", "%")} | " +
                    $"{FormatMedian(list, r => r.ControlPct, buf, "F1", "%")} | " +
                    $"{FormatMedian(list, r => r.SurfacesP90, buf, "F0")} ({(surfacesMax >= 0 ? surfacesMax.ToString(CultureInfo.InvariantCulture) : "-")}) | " +
                    $"{FormatMedian(list, r => r.CloudsP90, buf, "F0")} ({(cloudsMax >= 0 ? cloudsMax.ToString(CultureInfo.InvariantCulture) : "-")}) | " +
                    $"{FormatTopReactions(totals)} |");
            }
            sb.AppendLine();
        }

        /// <summary>"steam 31% · explosion 22% · freeze 15%": the three most frequent reactions of a group.</summary>
        private static string FormatTopReactions(int[] totals)
        {
            int sum = 0;
            for (int i = 1; i < totals.Length; i++) sum += totals[i];
            if (sum <= 0) return "-";

            var text = new StringBuilder();
            var used = new bool[totals.Length];
            for (int n = 0; n < 3; n++)
            {
                int best = -1;
                for (int i = 1; i < totals.Length; i++)
                    if (!used[i] && totals[i] > 0 && (best < 0 || totals[i] > totals[best])) best = i;
                if (best < 0) break;
                used[best] = true;
                if (text.Length > 0) text.Append(" · ");
                text.Append(ReactionIds.Id((ReactionId)best)).Append(' ')
                    .Append((totals[best] * 100.0 / sum).ToString("F0", CultureInfo.InvariantCulture)).Append('%');
            }
            return text.ToString();
        }

        /// <summary>Median of non-negative values (negative = "not reached"), "-" when no run has the value.</summary>
        private static string FormatMedian(List<CompletedRunSummary> list, Func<CompletedRunSummary, double> selector, List<double> buf, string format, string suffix = "")
        {
            buf.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                double v = selector(list[i]);
                if (v >= 0.0) buf.Add(v);
            }
            if (buf.Count == 0) return "-";
            return Percentile(buf, 0.5).ToString(format, CultureInfo.InvariantCulture) + suffix + $" (n={buf.Count})";
        }

        private static void AppendSimulatorComparisonSection(StringBuilder sb)
        {
            sb.AppendLine("## 8. BalanceCurveSimulator Forecast Comparison");
            sb.AppendLine();

            if (BalanceBotEditorBridge.SimulatorComparisonProvider != null)
            {
                string simText = BalanceBotEditorBridge.SimulatorComparisonProvider.Invoke();
                if (!string.IsNullOrEmpty(simText))
                {
                    sb.AppendLine(simText);
                    return;
                }
            }

            sb.AppendLine("_Analytical simulator comparison is available when executed inside Unity Editor (`ProjectB.Editor`)._");
            sb.AppendLine();
        }

        public static double Percentile(List<double> values, double percentile)
        {
            if (values == null || values.Count == 0) return 0.0;
            values.Sort();
            if (values.Count == 1) return values[0];

            double index = Math.Max(0.0, Math.Min(1.0, percentile)) * (values.Count - 1);
            int lo = (int)Math.Floor(index);
            int hi = (int)Math.Ceiling(index);
            if (lo == hi) return values[lo];

            double frac = index - lo;
            return values[lo] + (values[hi] - values[lo]) * frac;
        }
    }
}
#endif
