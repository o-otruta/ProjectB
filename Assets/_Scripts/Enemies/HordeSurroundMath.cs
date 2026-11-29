using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Pure helpers for the "is the hero surrounded" metric (Sprint 19.0, AUDIT 8.4).
    /// The plane around the hero is split into 4 screen-aligned sectors: right (+X), up (+Z), left (−X), down (−Z),
    /// each spanning 90° centred on its axis. A sector counts as occupied when it holds at least
    /// <c>minPerSector</c> enemies within the radius.
    /// </summary>
    public static class HordeSurroundMath
    {
        public const int SECTOR_COUNT = 4;

        /// <summary>Sector index 0..3 (right, up, left, down) for an XZ offset from the hero.</summary>
        public static int GetSector(float dx, float dz)
        {
            if (Mathf.Abs(dx) >= Mathf.Abs(dz))
            {
                return dx >= 0f ? 0 : 2;
            }
            return dz >= 0f ? 1 : 3;
        }

        /// <summary>Number of sectors whose count reaches <paramref name="minPerSector"/>.</summary>
        public static int CountOccupied(int c0, int c1, int c2, int c3, int minPerSector)
        {
            int min = Mathf.Max(1, minPerSector);
            int occupied = 0;
            if (c0 >= min) occupied++;
            if (c1 >= min) occupied++;
            if (c2 >= min) occupied++;
            if (c3 >= min) occupied++;
            return occupied;
        }
    }
}
