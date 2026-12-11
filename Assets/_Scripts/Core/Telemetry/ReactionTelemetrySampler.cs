#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Text;
using ProjectB.Elements;

namespace ProjectB.Core.Telemetry
{
    /// <summary>
    /// Sprint 21.7f: reaction telemetry of a run — reactions by type, the share of Frozen or Stunned enemies (control,
    /// bosses and mini-bosses excluded), the ground covered by surfaces (m², 21.18) and the number of clouds, sampled once per
    /// play-time second.
    /// Zero-GC: fixed buffers, percentiles sorted in a scratch array at wave and run end.
    /// </summary>
    public sealed class ReactionTelemetrySampler
    {
        /// <summary>Per-wave sample cap (seconds); longer boss waves keep their first samples.</summary>
        public const int MAX_WAVE_SAMPLES = 1024;

        private readonly int[] waveReactions = new int[ReactionIds.Count];
        private readonly int[] runReactions = new int[ReactionIds.Count];
        private readonly short[] waveSurfaces = new short[MAX_WAVE_SAMPLES];
        private readonly short[] waveClouds = new short[MAX_WAVE_SAMPLES];
        private readonly short[] runSurfaces = new short[HordeDensitySampler.MAX_RUN_SECONDS];
        private readonly short[] runClouds = new short[HordeDensitySampler.MAX_RUN_SECONDS];
        private readonly short[] scratch = new short[HordeDensitySampler.MAX_RUN_SECONDS];
        private int waveSampleCount;
        private int runSampleCount;
        private long waveControllable;
        private long waveLocked;
        private long runControllable;
        private long runLocked;

        public int WaveSampleCount => waveSampleCount;
        public int RunSampleCount => runSampleCount;

        public void ResetRun()
        {
            Array.Clear(runReactions, 0, runReactions.Length);
            runSampleCount = 0;
            runControllable = 0;
            runLocked = 0;
            ResetWave();
        }

        public void ResetWave()
        {
            Array.Clear(waveReactions, 0, waveReactions.Length);
            waveSampleCount = 0;
            waveControllable = 0;
            waveLocked = 0;
        }

        public void RecordReaction(ReactionId reaction)
        {
            int index = (int)reaction;
            if (index <= 0 || index >= ReactionIds.Count) return;
            waveReactions[index]++;
            runReactions[index]++;
        }

        /// <param name="controllable">Living enemies that can be frozen or stunned (no bosses or mini-bosses).</param>
        /// <param name="locked">How many of them are Frozen or Stunned now.</param>
        public void AddSample(int controllable, int locked, int surfaces, int clouds)
        {
            waveControllable += Math.Max(0, controllable);
            waveLocked += Math.Max(0, locked);
            runControllable += Math.Max(0, controllable);
            runLocked += Math.Max(0, locked);

            short s = (short)Math.Min(Math.Max(0, surfaces), short.MaxValue);
            short c = (short)Math.Min(Math.Max(0, clouds), short.MaxValue);
            if (waveSampleCount < MAX_WAVE_SAMPLES)
            {
                waveSurfaces[waveSampleCount] = s;
                waveClouds[waveSampleCount] = c;
                waveSampleCount++;
            }
            if (runSampleCount < runSurfaces.Length)
            {
                runSurfaces[runSampleCount] = s;
                runClouds[runSampleCount] = c;
                runSampleCount++;
            }
        }

        public int WaveReactionCount(ReactionId reaction) => Count(waveReactions, reaction);
        public int RunReactionCount(ReactionId reaction) => Count(runReactions, reaction);
        public int WaveReactionTotal => Sum(waveReactions);
        public int RunReactionTotal => Sum(runReactions);

        /// <summary>Reaction types seen this run (Stagger counts as the Freeze or Stun it replaced).</summary>
        public int RunUniqueReactions
        {
            get
            {
                int unique = 0;
                for (int i = 1; i < runReactions.Length; i++)
                    if (runReactions[i] > 0) unique++;
                return unique;
            }
        }

        /// <summary>Frozen or Stunned share (0..100) of controllable enemy-seconds this wave; −1 without samples.</summary>
        public float WaveControlPct => Pct(waveLocked, waveControllable);
        public float RunControlPct => Pct(runLocked, runControllable);

        /// <summary>Percentile of the ground covered by surfaces this wave, m²; −1 without samples.</summary>
        public int WaveSurfacesPercentile(float p) => Percentile(waveSurfaces, waveSampleCount, p);
        public int WaveCloudsPercentile(float p) => Percentile(waveClouds, waveSampleCount, p);
        public int RunSurfacesPercentile(float p) => Percentile(runSurfaces, runSampleCount, p);
        public int RunCloudsPercentile(float p) => Percentile(runClouds, runSampleCount, p);

        /// <summary>"explosion:3|steam:5" in codex order, only reactions that happened.</summary>
        public void AppendWaveCounts(StringBuilder sb) => AppendCounts(sb, waveReactions);
        public void AppendRunCounts(StringBuilder sb) => AppendCounts(sb, runReactions);

        /// <summary>Copy of the run counts by <see cref="ReactionId"/> (run summary).</summary>
        public int[] CopyRunCounts()
        {
            var copy = new int[runReactions.Length];
            Array.Copy(runReactions, copy, runReactions.Length);
            return copy;
        }

        private static void AppendCounts(StringBuilder sb, int[] counts)
        {
            ReactionId[] all = ReactionIds.All;
            bool first = true;
            for (int i = 0; i < all.Length; i++)
            {
                int n = counts[(int)all[i]];
                if (n <= 0) continue;
                if (!first) sb.Append('|');
                sb.Append(ReactionIds.Id(all[i])).Append(':').Append(n.ToString(CultureInfo.InvariantCulture));
                first = false;
            }
        }

        private static int Count(int[] counts, ReactionId reaction)
        {
            int index = (int)reaction;
            return index > 0 && index < counts.Length ? counts[index] : 0;
        }

        private static int Sum(int[] counts)
        {
            int total = 0;
            for (int i = 1; i < counts.Length; i++) total += counts[i];
            return total;
        }

        private static float Pct(long part, long whole) => whole > 0 ? part * 100f / whole : -1f;

        private int Percentile(short[] samples, int count, float p)
        {
            if (count <= 0) return -1;
            Array.Copy(samples, scratch, count);
            Array.Sort(scratch, 0, count);
            int index = (int)Math.Round((count - 1) * Math.Max(0f, Math.Min(1f, p)), MidpointRounding.AwayFromZero);
            return scratch[index];
        }
    }
}
#endif
