namespace ProjectB.LevelUp
{
    /// <summary>
    /// Seeded random stream for the cards a run offers (LevelUp, reroll, banish replacement, Mystery Crystal). One run
    /// seed gives the same offers for the same picks, independent of how many UnityEngine.Random draws VFX, crits or
    /// clouds made in between, so BalanceBot runs before and after a change compare pair by pair (like
    /// <see cref="ProjectB.Enemies.SpawnRandom"/> for spawns). Until it is seeded it draws from UnityEngine.Random,
    /// as the cards did before. Draws do not allocate; only <see cref="Reseed"/> creates the generator.
    /// </summary>
    public sealed class CardRandom
    {
        /// <summary>Mixed into the run seed so the card stream differs from the arena and spawn streams of the same seed.</summary>
        public const int CardSalt = 0x2118_CA2D;

        private System.Random rng;

        public int Seed { get; private set; }
        public bool IsSeeded => rng != null;

        public static int DeriveSeed(int runSeed) => unchecked(runSeed * 486187739) ^ CardSalt;

        public void Reseed(int seed)
        {
            Seed = seed;
            rng = new System.Random(seed);
        }

        /// <summary>Uniform float in [min, max).</summary>
        public float Range(float min, float max) => rng != null
            ? min + (max - min) * (float)rng.NextDouble()
            : UnityEngine.Random.Range(min, max);

        /// <summary>Uniform int in [minInclusive, maxExclusive); returns minInclusive when the range is empty.</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return rng != null ? rng.Next(minInclusive, maxExclusive) : UnityEngine.Random.Range(minInclusive, maxExclusive);
        }
    }
}
