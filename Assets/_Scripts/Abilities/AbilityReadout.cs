namespace ProjectB.Abilities
{
    /// <summary>Live values before target-specific effects and critical hits. A missing value does not apply.</summary>
    public readonly struct AbilityReadout
    {
        public readonly float? Damage;
        public readonly float? Interval;
        public readonly int? Count;
        public readonly float? Radius;
        public readonly bool IsTickInterval;
        public readonly bool IsDamagePerSecond;
        public readonly bool IsRange;
        public readonly bool IsBounceCount;

        public AbilityReadout(float? damage, float interval, int? count = null, float? radius = null,
            bool isTickInterval = false, bool isDamagePerSecond = false, bool isRange = false, bool isBounceCount = false)
        {
            Damage = damage;
            Interval = interval;
            Count = count;
            Radius = radius;
            IsTickInterval = isTickInterval;
            IsDamagePerSecond = isDamagePerSecond;
            IsRange = isRange;
            IsBounceCount = isBounceCount;
        }
    }
}
