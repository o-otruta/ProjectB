namespace ProjectB.Enemies
{
    /// <summary>
    /// Seeded random stream for every spawn decision of a run (21.10): which enemy, pack sizes, formations,
    /// spawn points, elite rolls and summons. One run seed gives the same spawn sequence, independent of how many
    /// UnityEngine.Random draws VFX, crits or card rolls made in between, so balance can be compared before / after.
    /// Draws do not allocate; only <see cref="Reseed"/> creates the generator.
    /// </summary>
    public sealed class SpawnRandom
    {
        /// <summary>Mixed into the run seed so the spawn stream differs from the arena layout stream of the same seed.</summary>
        public const int SpawnSalt = 0x2110_5EED;

        private System.Random rng;

        public int Seed { get; private set; }
        public bool IsSeeded { get; private set; }

        public SpawnRandom()
        {
            rng = new System.Random(0);
        }

        public SpawnRandom(int seed)
        {
            Reseed(seed);
        }

        public static int DeriveSeed(int runSeed) => unchecked(runSeed * 16777619) ^ SpawnSalt;

        public void Reseed(int seed)
        {
            Seed = seed;
            IsSeeded = true;
            rng = new System.Random(seed);
        }

        /// <summary>Uniform value in [0, 1).</summary>
        public float Value => (float)rng.NextDouble();

        /// <summary>Uniform float in [min, max).</summary>
        public float Range(float min, float max) => min + (max - min) * (float)rng.NextDouble();

        /// <summary>Uniform int in [minInclusive, maxExclusive); returns minInclusive when the range is empty.</summary>
        public int Range(int minInclusive, int maxExclusive) =>
            maxExclusive > minInclusive ? rng.Next(minInclusive, maxExclusive) : minInclusive;
    }
}
