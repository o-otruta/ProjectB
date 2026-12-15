using System;
using ProjectB.Data.Platform;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>What a calibration window decided.</summary>
    public enum CalibrationVerdict
    {
        /// <summary>Not enough gameplay frames yet (or still settling).</summary>
        Sampling,
        /// <summary>The frame meets the target: keep the level.</summary>
        FastEnough,
        /// <summary>Too slow, but the frame waits for the CPU: fewer pixels would not help.</summary>
        CpuBound,
        /// <summary>Too slow and GPU-bound: go down <c>steps</c> levels.</summary>
        StepDown,
        /// <summary>The last step drew fewer pixels but did not shorten the frame in a comparable scene: undo it.</summary>
        Revert,
    }

    /// <summary>
    /// Pure decision logic of the adaptive graphics ladder: collects gameplay frames (interval between frame starts and
    /// the CPU work of the frame) over a window and decides whether to go down, by how many levels, and whether the
    /// last step paid off. Zero-GC: the sample buffers are preallocated and sorted in place.
    /// A window is judged by its mean frame with the slowest few left out (<see cref="HitchShare"/>), not by the median:
    /// frames start on a vsync, so on a 90 Hz screen a game just short of 30 fps runs frames of 33.3 and 44.4 ms. While
    /// most land on 33.3 the median says 30 fps, yet the player sees 27; and a step that removes the 44.4 ms frames
    /// barely moves the median, so the median would also undo the step that fixed it.
    /// </summary>
    public sealed class GraphicsTierCalibrator
    {
        /// <summary>Share of the slowest frames a window leaves out: a GC pause, a shader compile, a spawn burst.</summary>
        public const float HitchShare = 0.05f;

        private const int Capacity = 600;
        // Each ladder level saves roughly a fifth of the GPU frame, so the frames-to-target ratio maps to steps by log.
        private const float StepGain = 1.25f;
        // Frames this much slower than the target decide after a short window: the first seconds on a weak GPU are
        // the ones a new player sees, and a 6 fps start must not last a whole window.
        private const float EarlyFactor = 2.5f;
        private const int EarlyFrames = 6;
        private const float EarlySeconds = 0.75f;
        // Display refresh bounds (144 Hz .. 60 Hz). Until frames say otherwise, assume 60 Hz: the cautious guess.
        private const float MinRefreshMs = 6.9f;
        private const float MaxRefreshMs = 1000f / 60f;
        // Refresh rates of real displays, lowest first: the lowest one whose period explains the frames wins.
        private static readonly float[] DisplayRates = { 60f, 72f, 75f, 90f, 100f, 120f, 144f };
        // Recent frame intervals (paused frames too) the refresh is estimated from.
        private const int RefreshSamples = 240;
        private const float RefreshSampleMaxMs = 60f;
        // Share of the recent frames a display rate must explain (a vsync multiple within the jitter) to be taken, and
        // how far below the best fit a lower rate may stay and still win (every 30 Hz multiple fits 60, 90 and 120 Hz).
        private const float RefreshFitShare = 0.75f;
        private const float RefreshFitTie = 0.03f;
        private static readonly float[] rateFit = new float[DisplayRates.Length];

        private readonly float[] intervals = new float[Capacity];
        private readonly float[] cpu = new float[Capacity];
        private int count;
        private float sampledSeconds;
        private float settleRemaining;
        private readonly float[] refreshIntervals = new float[RefreshSamples];
        private int refreshCount;
        private int refreshNext;
        private bool refreshDirty;
        private float refreshMs = MaxRefreshMs;
        private bool checkPending;
        private bool checkFewerPixels;

        /// <summary>Frame interval of the last decided window, ms: its mean with the slowest frames left out.</summary>
        public float LastFrameMs { get; private set; }
        /// <summary>CPU work per frame of the last decided window, ms (mean, the slowest frames left out).</summary>
        public float LastCpuMs { get; private set; }
        public CalibrationVerdict LastVerdict { get; private set; } = CalibrationVerdict.Sampling;
        /// <summary>A step was taken and the next window will tell whether it shortened the frame.</summary>
        public bool StepCheckPending => checkPending;
        /// <summary>Frame interval just before the step under check, ms.</summary>
        public float StepCheckBaselineMs { get; private set; }
        /// <summary>CPU work per frame just before the step under check, ms (tells whether the scene changed).</summary>
        public float StepCheckBaselineCpuMs { get; private set; }

        /// <summary>
        /// One display refresh, ms. Frames start on a vsync, so every interval is a whole number of refreshes give or take
        /// the timer's jitter: the estimate is the period of the lowest real display rate that explains most of the
        /// recent intervals (paused frames too). A 90 Hz screen running 33.3 and 44.4 ms frames gives 11.1 ms, and one
        /// late frame followed by an early one (14 + 8 ms) no longer reads as 120 Hz. Intervals that fit no rate (a
        /// variable-refresh screen, no vsync) fall back to their low end. A frame bound by its own work can run up to
        /// one refresh past it; one refresh is also the headroom a step up needs.
        /// </summary>
        public float RefreshMs
        {
            get
            {
                if (refreshDirty)
                {
                    refreshMs = EstimateRefresh(refreshIntervals, refreshCount);
                    refreshDirty = false;
                }
                return refreshMs;
            }
        }

        /// <summary>Drops the window and ignores the next <paramref name="settleSeconds"/> of frames. A step check stays.</summary>
        public void Reset(float settleSeconds)
        {
            count = 0;
            sampledSeconds = 0f;
            settleRemaining = Mathf.Max(0f, settleSeconds);
        }

        /// <summary>
        /// Starts checking the step just taken against the last window. A step that drew fewer pixels and did not shorten
        /// the frame is answered with <see cref="CalibrationVerdict.Revert"/>; a step that only made effects cheaper may
        /// legitimately gain nothing in the scene at hand, so it is kept either way. So is any step when the CPU work
        /// moved by more than <see cref="GraphicsQualityConfig.sceneChangeCpu"/>: the scene changed between the windows
        /// (fewer pixels barely change the CPU work), and they say nothing about the step. And so is a step after which
        /// the frames meet the target: vsync caps the gain there (frames cannot start sooner than the target's refresh),
        /// so a small gain is the whole gain.
        /// </summary>
        public void BeginStepCheck(bool fewerPixels)
        {
            checkPending = true;
            checkFewerPixels = fewerPixels;
            StepCheckBaselineMs = LastFrameMs;
            StepCheckBaselineCpuMs = LastCpuMs;
        }

        public void CancelStepCheck() => checkPending = false;

        /// <summary>Every measured frame, paused or not: feeds the display refresh estimate.</summary>
        public void ObserveInterval(float intervalMs)
        {
            // Below ~4 ms it is a double callback or a timer glitch; long frames (loading, a throttled tab) say nothing.
            if (intervalMs <= 4f || intervalMs > RefreshSampleMaxMs) return;
            refreshIntervals[refreshNext] = intervalMs;
            refreshNext = (refreshNext + 1) % RefreshSamples;
            if (refreshCount < RefreshSamples) refreshCount++;
            refreshDirty = true;
        }

        /// <summary>
        /// The refresh period the intervals show: the display rate whose whole multiples hold the most of them within
        /// the jitter (at least <see cref="RefreshFitShare"/>), the lowest such rate on a near tie, because 30 Hz frames
        /// fit 60, 90 and 120 Hz alike and the longer period is the cautious answer. Intervals that fit no rate give
        /// their 10th percentile, clamped to 144–60 Hz. No allocation.
        /// </summary>
        public static float EstimateRefresh(float[] intervals, int count)
        {
            if (intervals == null || count <= 0) return MaxRefreshMs;
            float best = 0f;
            for (int r = 0; r < DisplayRates.Length; r++)
            {
                float period = 1000f / DisplayRates[r];
                float tolerance = Mathf.Clamp(period * 0.09f, 0.7f, 1.3f);
                int fit = 0;
                for (int i = 0; i < count; i++)
                {
                    float multiple = Mathf.Max(1f, Mathf.Round(intervals[i] / period));
                    if (Mathf.Abs(intervals[i] - multiple * period) <= tolerance) fit++;
                }
                rateFit[r] = fit / (float)count;
                best = Mathf.Max(best, rateFit[r]);
            }
            if (best >= RefreshFitShare)
            {
                for (int r = 0; r < DisplayRates.Length; r++)
                {
                    if (rateFit[r] >= best - RefreshFitTie) return 1000f / DisplayRates[r];
                }
            }
            return Mathf.Clamp(LowPercentile(intervals, count, 0.1f), MinRefreshMs, MaxRefreshMs);
        }

        private static readonly float[] percentileScratch = new float[RefreshSamples];

        private static float LowPercentile(float[] values, int count, float share)
        {
            int n = Mathf.Min(count, percentileScratch.Length);
            Array.Copy(values, percentileScratch, n);
            Array.Sort(percentileScratch, 0, n);
            return percentileScratch[Mathf.Clamp(Mathf.FloorToInt(n * share), 0, n - 1)];
        }

        /// <summary>
        /// Adds one gameplay frame and decides when the window is full. <paramref name="steps"/> is set for
        /// <see cref="CalibrationVerdict.StepDown"/>; the window restarts after every verdict except Sampling.
        /// </summary>
        public CalibrationVerdict AddFrame(float intervalMs, float cpuMs, GraphicsQualityConfig config, out int steps) =>
            AddFrame(intervalMs, cpuMs, config, config != null ? config.targetFps : 30f, out steps);

        /// <summary>
        /// <see cref="AddFrame(float,float,GraphicsQualityConfig,out int)"/> against another frame-rate target (frames of
        /// an idle touch device are judged against a lower one).
        /// </summary>
        public CalibrationVerdict AddFrame(float intervalMs, float cpuMs, GraphicsQualityConfig config, float targetFps,
                                           out int steps)
        {
            steps = 0;
            if (config == null || intervalMs <= 0f) return CalibrationVerdict.Sampling;
            float seconds = intervalMs * 0.001f;
            if (settleRemaining > 0f)
            {
                settleRemaining -= seconds;
                return CalibrationVerdict.Sampling;
            }

            if (count < Capacity)
            {
                intervals[count] = intervalMs;
                cpu[count] = Mathf.Max(0f, cpuMs);
                count++;
            }
            sampledSeconds += seconds;
            bool full = (sampledSeconds >= config.windowSeconds && count >= config.minFrames) || count >= Capacity;
            if (!full && !IsFarTooSlow(intervalMs, targetFps)) return CalibrationVerdict.Sampling;

            CalibrationVerdict verdict = Decide(config, targetFps, out steps);
            LastVerdict = verdict;
            count = 0;
            sampledSeconds = 0f;
            return verdict;
        }

        private bool IsFarTooSlow(float lastIntervalMs, float targetFps)
        {
            if (count < EarlyFrames || sampledSeconds < EarlySeconds) return false;
            float slowMs = 1000f / Mathf.Max(1f, targetFps) * EarlyFactor;
            // Only a slow frame can tip the median over; a fast one skips the sort. The median (not the mean) here: the
            // first frames of a level may still include a loading hitch, and a short window must not trip on it.
            if (lastIntervalMs <= slowMs) return false;
            // The buffer order does not matter (only sorted statistics are read), so sorting it in place is harmless.
            return Median(intervals, count) > slowMs;
        }

        private CalibrationVerdict Decide(GraphicsQualityConfig config, float targetFps, out int steps)
        {
            steps = 0;
            float frameMs = TrimmedMean(intervals, count, HitchShare);
            float cpuMs = TrimmedMean(cpu, count, HitchShare);
            LastFrameMs = frameMs;
            LastCpuMs = cpuMs;

            float targetMs = 1000f / Mathf.Max(1f, targetFps);
            bool fastEnough = frameMs <= targetMs * config.slowFactor;
            if (checkPending)
            {
                checkPending = false;
                bool gained = frameMs <= StepCheckBaselineMs * (1f - config.minStepGain);
                float cpuRatio = cpuMs / Mathf.Max(0.1f, StepCheckBaselineCpuMs);
                float sameSceneRatio = 1f + Mathf.Max(0f, config.sceneChangeCpu);
                bool sameScene = cpuRatio <= sameSceneRatio && cpuRatio >= 1f / sameSceneRatio;
                if (!gained && !fastEnough && checkFewerPixels && sameScene) return CalibrationVerdict.Revert;
            }

            if (fastEnough) return CalibrationVerdict.FastEnough;

            // A frame that waits for the GPU (or the browser compositor) spends far longer between starts than on its
            // own work; when the CPU work itself fills the interval, a lower resolution changes nothing. Frames start on
            // a vsync, so a CPU-bound frame may run up to one refresh past its work: that slack is not the GPU.
            bool gpuBound = frameMs > cpuMs * config.gpuBoundFactor + 1.5f + RefreshMs;
            if (!gpuBound) return CalibrationVerdict.CpuBound;

            // Aim at the target, or at what the CPU allows when it alone is slower than the target.
            float reachableMs = Mathf.Max(targetMs, cpuMs * 1.05f);
            float ratio = frameMs / reachableMs;
            // Slightly below a whole step still counts as one: a 1.27x gap is one level, not two.
            int wanted = Mathf.CeilToInt(Mathf.Log(Mathf.Max(1.0001f, ratio)) / Mathf.Log(StepGain) - 0.2f);
            steps = Mathf.Clamp(wanted, 1, Mathf.Max(1, config.maxStepsPerDecision));
            return CalibrationVerdict.StepDown;
        }

        /// <summary>Median of the first <paramref name="n"/> values, sorted in place (no allocation).</summary>
        public static float Median(float[] values, int n)
        {
            if (values == null || n <= 0) return 0f;
            Array.Sort(values, 0, n);
            return (n & 1) == 1 ? values[n / 2] : 0.5f * (values[n / 2 - 1] + values[n / 2]);
        }

        /// <summary>
        /// Mean of the first <paramref name="n"/> values without the largest <paramref name="dropShare"/> of them (rounded
        /// down, at least one value kept), sorted in place (no allocation).
        /// </summary>
        public static float TrimmedMean(float[] values, int n, float dropShare)
        {
            if (values == null || n <= 0) return 0f;
            Array.Sort(values, 0, n);
            int keep = Mathf.Clamp(n - Mathf.FloorToInt(n * Mathf.Clamp01(dropShare)), 1, n);
            double sum = 0.0;
            for (int i = 0; i < keep; i++) sum += values[i];
            return (float)(sum / keep);
        }
    }
}
