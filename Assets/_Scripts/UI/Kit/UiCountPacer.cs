namespace ProjectB.UI
{
    /// <summary>
    /// Paces a HUD number that climbs fast in a busy fight (kills, coins, the combo): each rewrite lays the text out
    /// again and re-batches its canvas, and in a dense fight the value changes almost every frame. A rising value is
    /// written at most one interval after the previous write; the first value and any drop (a new run, a broken combo)
    /// show at once. The caller keeps polling: the latest value always shows once the interval passes.
    /// </summary>
    public struct UiCountPacer
    {
        private bool hasShown;
        private int shown;
        private float nextWriteTime;

        /// <summary>The value on screen (meaningful once something was written).</summary>
        public int Shown => shown;

        public bool HasShown => hasShown;

        /// <summary>
        /// Whether to write <paramref name="value"/> now (<paramref name="now"/> in unscaled seconds). When it returns
        /// true the value counts as shown and the next rising write waits <paramref name="interval"/> seconds.
        /// </summary>
        public bool ShouldWrite(int value, float now, float interval)
        {
            if (hasShown && value == shown) return false;
            if (hasShown && value > shown && now < nextWriteTime) return false;
            hasShown = true;
            shown = value;
            nextWriteTime = now + interval;
            return true;
        }

        /// <summary>Forget what is shown: the next value writes at once (the text was changed elsewhere).</summary>
        public void Clear() => hasShown = false;
    }
}
