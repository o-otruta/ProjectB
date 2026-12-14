using ProjectB.Data;
using ProjectB.Player;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Arena
{
    /// <summary>
    /// Sprint 22.5a4: the way enemies take to the hero across poison canals. A breadth-first field of steps over 1 m
    /// cells in a window around the hero, rebuilt when the hero changes cell (at most four times a second). An enemy
    /// whose way by the field is longer than the straight way, or who stands by a canal, walks along the field, to a
    /// bridge and over it; everywhere else it keeps its own chase. Bats fly over. Idle on maps without canals.
    /// </summary>
    public sealed class CanalFlowField : ITickable
    {
        /// <summary>Cells (metres) per side of the window: enemies further away chase as usual until they get closer.</summary>
        public const int WindowSize = 72;
        private const float RebuildInterval = 0.25f;
        private const ushort Unreached = ushort.MaxValue;
        private static readonly int[] NeighbourX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] NeighbourZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        private readonly ArenaGenerator arena;
        private readonly Transform hero;
        private readonly ushort[] steps = new ushort[WindowSize * WindowSize];
        private readonly int[] queue = new int[WindowSize * WindowSize];
        private CanalLayout blockedFor;
        private bool[] blocked;
        private int blockedOrigin;
        private int blockedSize;
        private int originX;
        private int originZ;
        private int heroX;
        private int heroZ;
        private float nextBuild;

        public CanalFlowField(ArenaGenerator arena, HeroHealth hero)
        {
            this.arena = arena;
            this.hero = hero != null ? hero.transform : null;
        }

        /// <summary>A field is built for the current arena's canals.</summary>
        public bool IsActive { get; private set; }

        public void Tick() => Tick(arena != null ? arena.Canals : null, hero != null ? hero.position : Vector3.zero,
            Time.time);

        /// <summary>Rebuilds the field around <paramref name="heroPosition"/> when the hero changed cell (tests call it).</summary>
        public void Tick(CanalLayout canals, Vector3 heroPosition, float now)
        {
            if (canals == null || canals.IsEmpty || (hero == null && arena != null))
            {
                IsActive = false;
                return;
            }

            int x = Mathf.FloorToInt(heroPosition.x);
            int z = Mathf.FloorToInt(heroPosition.z);
            bool sameLayout = IsActive && blockedFor == canals;
            if (sameLayout && x == heroX && z == heroZ) return;
            if (sameLayout && now < nextBuild) return;
            Build(canals, x, z);
            nextBuild = now + RebuildInterval;
        }

        /// <summary>
        /// True when the hero is across a canal from <paramref name="position"/> or the enemy stands by one:
        /// <paramref name="direction"/> (XZ, normalized) leads along the shortest way round, to a bridge.
        /// <paramref name="heading"/> (the way the enemy walks now) breaks ties between equally short steps, so an
        /// enemy straight across from the hero keeps to the side it took instead of turning back and forth.
        /// </summary>
        public bool TryGetDetour(Vector3 position, Vector3 heading, out Vector3 direction)
        {
            direction = default;
            if (!IsActive) return false;
            int cx = Mathf.FloorToInt(position.x) - originX;
            int cz = Mathf.FloorToInt(position.z) - originZ;
            if (cx < 0 || cz < 0 || cx >= WindowSize || cz >= WindowSize) return false;

            int here = steps[cz * WindowSize + cx];
            int straight = Mathf.Max(Mathf.Abs(cx - (heroX - originX)), Mathf.Abs(cz - (heroZ - originZ)));
            // Reached in the straight number of steps (one of slack) and no canal beside: own chase. By a canal (on a
            // deck, along a bank) the field leads, so a straight line does not cut over the liquid.
            if (here != Unreached && here <= straight + 1 && !NearBlocked(originX + cx, originZ + cz)) return false;

            int best = here;
            float bestAlign = float.MinValue;
            int bestX = 0;
            int bestZ = 0;
            for (int i = 0; i < NeighbourX.Length; i++)
            {
                int nx = cx + NeighbourX[i];
                int nz = cz + NeighbourZ[i];
                if (nx < 0 || nz < 0 || nx >= WindowSize || nz >= WindowSize) continue;
                int value = steps[nz * WindowSize + nx];
                if (value == Unreached || value > best) continue;
                // As in the field: no diagonal step past the corner of a canal.
                if (i >= 4 && (IsBlocked(originX + nx, originZ + cz) || IsBlocked(originX + cx, originZ + nz))) continue;
                float align = NeighbourX[i] * heading.x + NeighbourZ[i] * heading.z;
                if (value == best && align <= bestAlign) continue;
                best = value;
                bestAlign = align;
                bestX = nx;
                bestZ = nz;
            }

            if (best == here || best == Unreached) return false;
            direction = new Vector3(originX + bestX + 0.5f - position.x, 0f, originZ + bestZ + 0.5f - position.z);
            if (direction.sqrMagnitude < 1e-6f) return false;
            direction.Normalize();
            return true;
        }

        private void Build(CanalLayout canals, int x, int z)
        {
            if (blockedFor != canals) BuildBlocked(canals);
            IsActive = true;
            heroX = x;
            heroZ = z;
            originX = x - WindowSize / 2;
            originZ = z - WindowSize / 2;
            System.Array.Fill(steps, Unreached);

            int start = (heroZ - originZ) * WindowSize + (heroX - originX);
            steps[start] = 0;
            int head = 0;
            int tail = 0;
            queue[tail++] = start;
            while (head < tail)
            {
                int cell = queue[head++];
                int cx = cell % WindowSize;
                int cz = cell / WindowSize;
                ushort next = (ushort)(steps[cell] + 1);
                for (int i = 0; i < NeighbourX.Length; i++)
                {
                    int nx = cx + NeighbourX[i];
                    int nz = cz + NeighbourZ[i];
                    if (nx < 0 || nz < 0 || nx >= WindowSize || nz >= WindowSize) continue;
                    int neighbour = nz * WindowSize + nx;
                    if (steps[neighbour] != Unreached || IsBlocked(originX + nx, originZ + nz)) continue;
                    // No diagonal step past the corner of a canal.
                    if (i >= 4 && (IsBlocked(originX + nx, originZ + cz) || IsBlocked(originX + cx, originZ + nz)))
                        continue;
                    steps[neighbour] = next;
                    queue[tail++] = neighbour;
                }
            }
        }

        /// <summary>Open liquid at any of the four 0.5 m samples of a cell (the enemies' obstacle grid samples).</summary>
        private void BuildBlocked(CanalLayout canals)
        {
            blockedFor = canals;
            blockedSize = canals.Size;
            blockedOrigin = canals.Origin;
            if (blocked == null || blocked.Length != blockedSize * blockedSize)
                blocked = new bool[blockedSize * blockedSize];
            else
                System.Array.Clear(blocked, 0, blocked.Length);

            var legs = canals.Legs;
            for (int i = 0; i < legs.Count; i++)
            {
                RectInt leg = legs[i];
                for (int z = leg.yMin - 1; z < leg.yMax + 1; z++)
                for (int x = leg.xMin - 1; x < leg.xMax + 1; x++)
                {
                    int ix = x - blockedOrigin;
                    int iz = z - blockedOrigin;
                    if (ix < 0 || iz < 0 || ix >= blockedSize || iz >= blockedSize) continue;
                    blocked[iz * blockedSize + ix] = canals.IsLiquid(x + 0.25f, z + 0.25f)
                        || canals.IsLiquid(x + 0.75f, z + 0.25f) || canals.IsLiquid(x + 0.25f, z + 0.75f)
                        || canals.IsLiquid(x + 0.75f, z + 0.75f);
                }
            }
        }

        /// <summary>Open liquid within two cells: the whole deck of a 3 m bridge counts as by the canal.</summary>
        private bool NearBlocked(int x, int z)
        {
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
                if (IsBlocked(x + dx, z + dz)) return true;
            return false;
        }

        private bool IsBlocked(int x, int z)
        {
            int ix = x - blockedOrigin;
            int iz = z - blockedOrigin;
            if (ix < 0 || iz < 0 || ix >= blockedSize || iz >= blockedSize) return true;
            return blocked[iz * blockedSize + ix];
        }
    }
}
