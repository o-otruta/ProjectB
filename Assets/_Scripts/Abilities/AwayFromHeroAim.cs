using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>
    /// 22.4f: auto-aim that keeps an ability's puddles off the hero, whom his own puddles hurt since 22.4e. Among the
    /// candidates a search already looks at, one at least <c>minDistance</c> from the hero on the ground beats every
    /// nearer one; only when none is that far does a near one win, as before. Comparisons only: a search keeps its one
    /// pass over the enemies and allocates nothing.
    /// </summary>
    public static class AwayFromHeroAim
    {
        /// <summary>True when <paramref name="candidate"/> is at least <paramref name="minDistance"/> from the hero on the ground; always with 0.</summary>
        public static bool IsFar(Vector3 candidate, Vector3 hero, float minDistance)
        {
            if (minDistance <= 0f) return true;
            float dx = candidate.x - hero.x;
            float dz = candidate.z - hero.z;
            return dx * dx + dz * dz >= minDistance * minDistance;
        }

        /// <summary>Nearest search: a far candidate beats a near one, then the nearer one wins.</summary>
        public static bool BeatsNearer(bool far, float sqrDistance, bool bestFar, float bestSqrDistance) =>
            far != bestFar ? far : sqrDistance < bestSqrDistance;

        /// <summary>Densest search: a far group beats a near one, then the denser one wins.</summary>
        public static bool BeatsDenser(bool far, int score, bool bestFar, int bestScore) =>
            far != bestFar ? far : score > bestScore;
    }
}
