#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;

namespace ProjectB.Core.Telemetry
{
    /// <summary>
    /// Zero-GC accumulator for once-per-second horde samples (Sprint 19.0, AUDIT 8.4):
    /// living enemies and whether the hero is surrounded (3+ of 4 sectors occupied).
    /// Keeps a per-segment window (a minute of the run clock or a boss fight) and a per-run timeline indexed by play-time second.
    /// All buffers are preallocated; percentiles sort a scratch copy only when a row is written.
    /// </summary>
    public sealed class HordeDensitySampler
    {
        /// <summary>Run timeline capacity in seconds (2 hours); samples past it are dropped.</summary>
        public const int MAX_RUN_SECONDS = 7200;
        private const int MAX_SEGMENT_SAMPLES = 1024;

        private readonly short[] runAlive = new short[MAX_RUN_SECONDS];
        private readonly bool[] runSurrounded = new bool[MAX_RUN_SECONDS];
        private readonly bool[] runHasSample = new bool[MAX_RUN_SECONDS];
        private readonly short[] segmentAlive = new short[MAX_SEGMENT_SAMPLES];
        private readonly short[] scratch = new short[MAX_RUN_SECONDS];

        private int segmentSampleCount;
        private int segmentSurroundedCount;
        private int segmentMax;
        private int lastSecond = -1;

        public int LastSampledSecond => lastSecond;
        public int SegmentSampleCount => segmentSampleCount;

        public void ResetRun()
        {
            Array.Clear(runHasSample, 0, runHasSample.Length);
            lastSecond = -1;
            ResetSegment();
        }

        public void ResetSegment()
        {
            segmentSampleCount = 0;
            segmentSurroundedCount = 0;
            segmentMax = 0;
        }

        /// <summary>True when <paramref name="second"/> has not been sampled yet (one sample per play-time second).</summary>
        public bool IsDue(int second) => second > lastSecond;

        public void AddSample(int second, int alive, bool surrounded)
        {
            if (second <= lastSecond) return;
            lastSecond = second;
            short value = (short)Mathf.Clamp(alive, 0, short.MaxValue);

            if (segmentSampleCount < MAX_SEGMENT_SAMPLES)
            {
                segmentAlive[segmentSampleCount++] = value;
                if (surrounded) segmentSurroundedCount++;
            }
            if (alive > segmentMax) segmentMax = alive;

            if (second >= 0 && second < MAX_RUN_SECONDS)
            {
                runAlive[second] = value;
                runSurrounded[second] = surrounded;
                runHasSample[second] = true;
            }
        }

        /// <summary>Segment window stats (one minute or a boss fight, 22.1b); −1 / −1f when the segment has no samples.</summary>
        public void GetSegmentStats(out int p50, out int p90, out int max, out float surroundedPct)
        {
            if (segmentSampleCount == 0)
            {
                p50 = p90 = max = -1;
                surroundedPct = -1f;
                return;
            }

            Array.Copy(segmentAlive, scratch, segmentSampleCount);
            Array.Sort(scratch, 0, segmentSampleCount);
            p50 = NearestRank(scratch, segmentSampleCount, 0.5f);
            p90 = NearestRank(scratch, segmentSampleCount, 0.9f);
            max = segmentMax;
            surroundedPct = segmentSurroundedCount * 100f / segmentSampleCount;
        }

        /// <summary>Percentile of living enemies over play-time seconds [from, to); −1 when no samples.</summary>
        public int GetRunAlivePercentile(int fromSecond, int toSecondExclusive, float percentile)
        {
            int n = 0;
            int from = Mathf.Max(0, fromSecond);
            int to = Mathf.Min(MAX_RUN_SECONDS, toSecondExclusive);
            for (int s = from; s < to; s++)
            {
                if (runHasSample[s]) scratch[n++] = runAlive[s];
            }
            if (n == 0) return -1;
            Array.Sort(scratch, 0, n);
            return NearestRank(scratch, n, percentile);
        }

        /// <summary>Share (0..100) of sampled seconds from <paramref name="fromSecond"/> on with the hero surrounded; −1 when none.</summary>
        public float GetRunSurroundedPct(int fromSecond)
        {
            int n = 0;
            int hits = 0;
            for (int s = Mathf.Max(0, fromSecond); s < MAX_RUN_SECONDS; s++)
            {
                if (!runHasSample[s]) continue;
                n++;
                if (runSurrounded[s]) hits++;
            }
            return n > 0 ? hits * 100f / n : -1f;
        }

        private static int NearestRank(short[] sorted, int count, float percentile)
        {
            int rank = Mathf.CeilToInt(Mathf.Clamp01(percentile) * count) - 1;
            return sorted[Mathf.Clamp(rank, 0, count - 1)];
        }
    }
}
#endif
