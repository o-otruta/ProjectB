namespace ProjectB.UI
{
    /// <summary>
    /// The last of a quick series of choices, once the series settles (22.10): browsing a hub card several times in a
    /// row changes the menu background once, for the last choice, <c>settleSeconds</c> after it.
    /// </summary>
    public sealed class SettlingChoice<T> where T : class
    {
        private T pending;
        private float offeredAt;

        public bool HasPending => pending != null;

        /// <summary>The newest choice; it replaces one still settling and starts the wait again.</summary>
        public void Offer(T value, float now)
        {
            pending = value;
            offeredAt = now;
        }

        public void Clear() => pending = null;

        /// <summary>The choice once <paramref name="settleSeconds"/> passed since it was offered; taken only once.</summary>
        public bool TryTake(float now, float settleSeconds, out T value)
        {
            value = null;
            if (pending == null || now - offeredAt < settleSeconds) return false;
            value = pending;
            pending = null;
            return true;
        }
    }
}
