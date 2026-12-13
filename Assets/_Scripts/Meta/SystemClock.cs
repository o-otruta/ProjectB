using System;

namespace ProjectB.Meta
{
    /// <summary>Wall clock for meta systems that count real time (offline income, daily gifts); tests pass a fake one.</summary>
    public interface IClock
    {
        DateTime UtcNow { get; }
        /// <summary>The player's local time: daily resets happen at local midnight.</summary>
        DateTime LocalNow { get; }
    }

    public sealed class SystemClock : IClock
    {
        public DateTime UtcNow => DateTime.UtcNow;
        public DateTime LocalNow => DateTime.Now;
    }

    public static class ClockExtensions
    {
        public static long UtcUnixSeconds(this IClock clock) => new DateTimeOffset(clock.UtcNow, TimeSpan.Zero).ToUnixTimeSeconds();
    }
}
