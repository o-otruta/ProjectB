namespace ProjectB.UI
{
    public enum AttractFrameVerdict
    {
        Pending,
        FastEnough,
        TooSlow
    }

    /// <summary>
    /// One-shot frame check of the live menu fight: skips a warm-up (the first shader compiles and pool fills of the
    /// fight), then averages one window of frames and gives a verdict once. Frames longer than
    /// <see cref="SPIKE_IGNORE_SECONDS"/> (scene loads, tab switches) say nothing about the device and are skipped.
    /// </summary>
    public sealed class AttractFrameGuard
    {
        public const float SPIKE_IGNORE_SECONDS = 0.25f;

        private float warmupLeft;
        private float windowSeconds;
        private float thresholdMs;
        private float elapsed;
        private int frames;

        public AttractFrameVerdict Verdict { get; private set; } = AttractFrameVerdict.Pending;

        /// <summary>Average frame of the measured window, ms (0 until the verdict).</summary>
        public float AverageMs { get; private set; }

        public void Begin(float warmupSeconds, float windowSeconds, float thresholdMs)
        {
            warmupLeft = warmupSeconds > 0f ? warmupSeconds : 0f;
            this.windowSeconds = windowSeconds > 0.1f ? windowSeconds : 0.1f;
            this.thresholdMs = thresholdMs;
            elapsed = 0f;
            frames = 0;
            AverageMs = 0f;
            Verdict = AttractFrameVerdict.Pending;
        }

        public AttractFrameVerdict Observe(float deltaSeconds)
        {
            if (Verdict != AttractFrameVerdict.Pending) return Verdict;
            if (deltaSeconds <= 0f || deltaSeconds > SPIKE_IGNORE_SECONDS) return Verdict;

            if (warmupLeft > 0f)
            {
                warmupLeft -= deltaSeconds;
                return Verdict;
            }

            elapsed += deltaSeconds;
            frames++;
            if (elapsed < windowSeconds) return Verdict;

            AverageMs = elapsed / frames * 1000f;
            Verdict = AverageMs > thresholdMs ? AttractFrameVerdict.TooSlow : AttractFrameVerdict.FastEnough;
            return Verdict;
        }
    }
}
