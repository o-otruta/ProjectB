using System;
using System.Collections.Generic;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.Player;
using Unity.Profiling;
using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>One surface or cloud a point stands in (<see cref="SurfaceSystem.Query"/>, <see cref="CloudSystem.Query"/>).</summary>
    public struct EnvironmentContact
    {
        /// <summary><see cref="SurfaceType.None"/> for a cloud.</summary>
        public SurfaceType Surface;
        /// <summary><see cref="CloudType.None"/> for a surface.</summary>
        public CloudType Cloud;
        public ElementOwner Owner;
        /// <summary>Burning tar (Wildfire): its fire burns <see cref="ReactionConfig.wildfireBurnMultiplier"/> times as hard.</summary>
        public bool Wildfire;
        /// <summary>Id of this surface or cloud state: a new one on every transformation.</summary>
        public int Key;
        /// <summary>Death cause of the hero when this surface hurts it (the spill's source id; null for clouds).</summary>
        public string SourceId;
    }

    /// <summary>Read-only view of a surface spot (totems, knockback, debug, tests).</summary>
    public readonly struct SurfaceInfo
    {
        public readonly SurfaceType Type;
        public readonly ElementOwner Owner;
        public readonly Vector3 Center;
        public readonly float Radius;
        public readonly float Remaining;
        public readonly int Key;

        public SurfaceInfo(SurfaceType type, ElementOwner owner, Vector3 center, float radius, float remaining, int key)
        {
            Type = type;
            Owner = owner;
            Center = center;
            Radius = radius;
            Remaining = remaining;
            Key = key;
        }
    }

    /// <summary>
    /// Sprint 21.7c, cells since 21.18: puddles on the ground as in Divinity: Original Sin 2. The ground is a map of
    /// 0.5 m cells (<see cref="SurfaceCellMap"/>); a cell holds one kind of liquid, so neighbouring cells of one kind
    /// are one puddle of any shape and puddles merge by touching. Every cell dries on its own clock, so an old drop
    /// dries while rain keeps falling next to it. Elements transform what they touch: fire boils water into steam and
    /// melts ice where it lands; frost freezes, lightning electrifies, fire explodes poison and sets tar alight through
    /// the whole connected puddle, as a front that moves from cell to cell (<see cref="SurfaceSpread"/>) with no depth
    /// limit. A new liquid takes the cells it lands on ("the latest wins"); the same liquid refreshes them. A surface
    /// acts on enemies (<see cref="ElementalSystem.PollEnvironment"/>) and on the hero (<see cref="HeroElementStatus"/>)
    /// whoever owns it (22.4e); the switches <see cref="ElementalSystem.OwnSurfacesHurtHero"/> and
    /// <see cref="ElementalSystem.EnemySurfacesHurtEnemies"/> bring back the old split.
    /// A cell keeps only its owner, its death-cause source and whether it is burning tar (22.4a): how hard it hits
    /// comes from <see cref="ElementPower"/> at the moment it acts, not from the hit that made it.
    /// Zero allocations once the pools have grown.
    /// </summary>
    public sealed class SurfaceSystem : IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new("Elements.Surfaces");
        private static readonly ProfilerMarker ExplosionMarker = new("Elements.Explosion");
        private static readonly ProfilerMarker EdgeMarker = new("Elements.SurfaceEdges");
        private const int MaxExplosionHits = 256;
        private const int MaxDirtyRects = 6;
        private const int DirtyJoinDistance = 12;
        private static readonly int[] NeighbourDx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] NeighbourDz = { 0, 0, 1, -1, 1, -1, 1, -1 };
        private static readonly float[] NeighbourCost = { 1f, 1f, 1f, 1f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };

        /// <summary>Things one placement or touch did on the way: steam to puff, ice that melted, fronts it started.</summary>
        private struct Operation
        {
            public int Waves0;
            public int Waves1;
            public int Waves2;
            public int Waves3;
            public ElementOwner Owner;
            public int SteamCells;
            public bool SteamElectrified;
            public ElementOwner SteamOwner;
            public float SteamSumX;
            public float SteamSumZ;
            public int ThawCells;
            public float ThawSumX;
            public float ThawSumZ;
            public ushort ThawSpill;
            public bool Consumed;
            public int Placed;
            public int RefreshedKey;

            public static Operation Start(ElementOwner owner) => new Operation
            {
                Waves0 = -1, Waves1 = -1, Waves2 = -1, Waves3 = -1,
                Owner = owner
            };

            public int GetWave(SpreadKind kind) => kind switch
            {
                SpreadKind.Explode => Waves0,
                SpreadKind.Ignite => Waves1,
                SpreadKind.Electrify => Waves2,
                _ => Waves3
            };

            public void SetWave(SpreadKind kind, int wave)
            {
                switch (kind)
                {
                    case SpreadKind.Explode: Waves0 = wave; break;
                    case SpreadKind.Ignite: Waves1 = wave; break;
                    case SpreadKind.Electrify: Waves2 = wave; break;
                    default: Waves3 = wave; break;
                }
            }
        }

        private readonly ElementalSystem host;
        private readonly CloudSystem clouds;
        private readonly ReactionConfig rc;
        private readonly SurfaceVisuals visuals;
        private readonly SurfaceCellMap map;
        private readonly SurfaceSpills spills;
        private readonly SurfaceSpread spread;
        private readonly SurfaceConeSpreads coneSpreads = new SurfaceConeSpreads();
        private readonly SurfaceDistanceField edges = new SurfaceDistanceField();
        private readonly int[] dirty = new int[MaxDirtyRects * 4];
        private int dirtyCount;
        private readonly Vector3[] discs = new Vector3[SurfaceShapes.MaxPieces];
        private readonly float[] explosionTimes;
        private readonly Collider[] explosionHits = new Collider[MaxExplosionHits];
        private readonly Dictionary<EntityId, int> lastWaveHit = new Dictionary<EntityId, int>(512);
        private readonly HashSet<int> islandSeen = new HashSet<int>();
        private readonly Queue<int> islandQueue = new Queue<int>(256);
        private int explosionHead;
        private int explosionCount;
        private uint rng = 0x6C8E9CF5u;
        private float now;
        private bool disposed;

        /// <summary>Cells holding a surface.</summary>
        public int ActiveCount => map.OccupiedCells;
        /// <summary>Square metres covered by surfaces.</summary>
        public float ActiveArea => map.OccupiedCells * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
        /// <summary>Cells the map can hold at once.</summary>
        public int Capacity => map.MaxChunks * SurfaceCellMap.ChunkCells;
        /// <summary>Cells waiting on a spreading front.</summary>
        public int QueuedSteps => spread.StepCount;
        /// <summary>Fronts running now.</summary>
        public int ActiveFronts => spread.WaveCount;

        /// <summary>Cells all fronts have converted (or passed through) since the start; a cost counter for tests.</summary>
        public long StepsProcessed { get; private set; }
        /// <summary>Poison explosions started (one per front, however many cells it ran through).</summary>
        public int ExplosionsTotal { get; private set; }
        /// <summary>Chunks of the map in use.</summary>
        public int ActiveChunks => map.ActiveChunks;
        /// <summary>Seconds of the surface clock (cells dry and fronts move on it).</summary>
        public float Now => now;

        internal SurfaceCellMap Map => map;
        internal SurfaceSpills Spills => spills;

        /// <summary>How hard the elements hit (22.4a): the run's table, or level 1 without a host.</summary>
        private ElementPower Power => host != null ? host.Power : ElementPower.Default;

        internal SurfaceSystem(ElementalSystem host, CloudSystem clouds, ReactionConfig config, SurfaceVisuals visuals)
        {
            this.host = host;
            this.clouds = clouds;
            rc = config != null ? config : ReactionConfig.Default;
            this.visuals = visuals;
            map = new SurfaceCellMap(rc.maxSurfaceChunks, 24);
            spills = new SurfaceSpills(1024);
            spread = new SurfaceSpread(48, 2048);
            explosionTimes = new float[Mathf.Max(1, rc.explosionsPerSecond)];
            visuals?.Bind(this);
        }

        // ── Creating ──────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Spills one puddle with an organic edge. The liquid first meets what is already there: fire landing on water
        /// boils it into steam and is not placed there, frost landing on water freezes the whole connected water,
        /// poison or tar landing in fire explodes or catches fire. The same liquid refreshes the cells it lands on.
        /// Returns the key of the new spill, or 0 when nothing was placed.
        /// </summary>
        /// <param name="sourceId">Damage source id for the hero's death cause (enemy surfaces).</param>
        public int Create(SurfaceType type, Vector3 center, float radius, float duration, ElementOwner owner,
            string sourceId = null)
        {
            SurfaceShape blob = SurfaceShape.Blob;
            return Create(type, center, radius, in blob, duration, owner, sourceId);
        }

        /// <summary>Spills liquid in a shape (<see cref="SurfaceShape"/>) bounded by <paramref name="radius"/>.</summary>
        public int Create(SurfaceType type, Vector3 center, float radius, in SurfaceShape shape, float duration,
            ElementOwner owner, string sourceId = null)
        {
            if (disposed || type == SurfaceType.None || radius <= 0f || duration <= 0f) return 0;
            int count = SurfaceShapes.Build(in shape, ToXZ(center), radius, ref rng, discs);
            return Paint(type, count, duration, owner, sourceId, ref rng, new Hole(ToXZ(center), shape.innerRadius));
        }

        /// <summary>
        /// A shape with its own random seed: the same seed gives the same pieces and the same edge, so a source that
        /// spills again and again in one place (a rain cloud) keeps one uneven blot instead of filling its whole reach.
        /// </summary>
        public int CreateSeeded(SurfaceType type, Vector3 center, float radius, in SurfaceShape shape, uint seed,
            float duration, ElementOwner owner, string sourceId = null)
        {
            if (disposed || type == SurfaceType.None || radius <= 0f || duration <= 0f) return 0;
            uint random = seed != 0u ? seed : 0x9E3779B9u; // xorshift needs a non-zero state
            int count = SurfaceShapes.Build(in shape, ToXZ(center), radius, ref random, discs);
            return Paint(type, count, duration, owner, sourceId, ref random, new Hole(ToXZ(center), shape.innerRadius));
        }

        /// <summary>Drops of liquid along a line (a beam carrying water, a wave).</summary>
        public int CreateTrail(SurfaceType type, Vector3 from, Vector3 to, float dropRadius, in SurfaceShape shape,
            float duration, ElementOwner owner, string sourceId = null)
        {
            if (disposed || type == SurfaceType.None || dropRadius <= 0f || duration <= 0f) return 0;
            int count = SurfaceShapes.BuildTrail(in shape, ToXZ(from), ToXZ(to), dropRadius, ref rng, discs);
            return Paint(type, count, duration, owner, sourceId, ref rng, default);
        }

        /// <summary>Lays the cone out once, then releases its drops from the origin outwards over the growth time.</summary>
        public void CreateGrowingCone(SurfaceType type, Vector3 origin, Vector3 direction, float length,
            in SurfaceShape shape, float growthSeconds, float duration, ElementOwner owner, string sourceId = null)
        {
            if (disposed || type == SurfaceType.None || duration <= 0f || shape.kind != SurfaceShapeKind.Cone) return;
            int count = SurfaceShapes.Build(in shape, ToXZ(origin), length, ref rng, discs, ToXZ(direction));
            if (count > 1 && growthSeconds > 0f &&
                coneSpreads.TryAdd(discs, count, now, growthSeconds, duration, type, owner, sourceId))
                count = 1;

            PaintConeDrops(type, discs, 0, count, duration, owner, sourceId);
        }

        internal void PaintConeDrops(SurfaceType type, Vector3[] drops, int first, int count, float duration,
            ElementOwner owner, string sourceId) =>
            Paint(type, count, duration, owner, sourceId, ref rng, default, drops, first);

        /// <summary>
        /// 22.4f: the bare middle of a ring shape (<see cref="SurfaceShape.innerRadius"/>). No cell of the spill lies in
        /// it; its edge wobbles like a puddle's edge, outwards only, and the cells along it are shallow, so the ring's
        /// inner edge is drawn like any other edge.
        /// </summary>
        private readonly struct Hole
        {
            public readonly Vector2 Center;
            public readonly float Radius;
            public readonly uint Seed;

            public Hole(Vector2 center, float radius, uint seed = 0u)
            {
                Center = center;
                Radius = Mathf.Max(0f, radius);
                Seed = seed;
            }

            public bool Exists => Radius > 0f;
        }

        private int Paint(SurfaceType type, int count, float duration, ElementOwner owner,
            string sourceId, ref uint random, in Hole hole, Vector3[] pieces = null, int first = 0)
        {
            if (count <= 0) return 0;
            ushort spill = spills.Allocate(owner, sourceId);
            if (spill == 0) return 0;

            var op = Operation.Start(owner);
            uint seed = SurfaceShapes.NextUInt(ref random);
            var bare = new Hole(hole.Center, hole.Radius, seed ^ 0x5BD1E995u);
            pieces ??= discs;
            for (int i = 0; i < count; i++)
            {
                Vector3 d = pieces[first + i];
                PaintDisc(type, new Vector2(d.x, d.y), d.z, seed + (uint)i * 7919u, spill, duration, ref op, in bare);
            }

            if (type == SurfaceType.Water && op.Placed > 0) PickUpCurrent(spill, ref op);
            Finish(ref op);

            int key = spills.IsActive(spill) && spills.Get(spill).Refs > 0 ? spills.Get(spill).Key : op.RefreshedKey;
            spills.ReleaseIfUnused(spill);
            // Surfaces that hurt the hero act on him at once (a Frost Wisp dying next to the hero chills straight away,
            // own fire dropped under the hero burns as soon as enemy fire would — 22.4e).
            if (key != 0)
            {
                HeroElementStatus heroStatus = host != null ? host.HeroStatus : null;
                if (heroStatus != null && heroStatus.Hurts(owner)) heroStatus.RequestPoll();
            }
            return key;
        }

        private void PaintDisc(SurfaceType type, Vector2 c, float r, uint seed, ushort spill, float duration,
            ref Operation op, in Hole hole)
        {
            float wobble = rc.surfaceEdgeWobble * Mathf.Clamp01(r / 1.2f);
            float holeWobble = hole.Exists ? rc.surfaceEdgeWobble * Mathf.Clamp01(hole.Radius / 1.2f) : 0f;
            float reach = r + wobble;
            int x0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.x - reach));
            int x1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.x + reach));
            int z0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.y - reach));
            int z1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.y + reach));
            int cx = SurfaceCellMap.CellOf(c.x);
            int cz = SurfaceCellMap.CellOf(c.y);
            float scale = rc.surfaceEdgeNoiseScale;
            // Poison canals take no puddles and do not react yet (22.5a4): cells over open canal liquid stay empty.
            CanalLayout canals = host != null ? host.Canals : null;
            if (canals != null && canals.IsEmpty) canals = null;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = SurfaceCellMap.CellCenter(x, z);
                    if (canals != null && canals.IsLiquid(p.x, p.y)) continue;
                    float limit = r;
                    if (wobble > 0f) limit += wobble * (SurfaceShapes.Noise(p, scale, seed) * 2f - 1f);
                    float inside = limit - (p - c).magnitude;
                    if (hole.Exists)
                    {
                        float bare = hole.Radius;
                        if (holeWobble > 0f) bare += holeWobble * SurfaceShapes.Noise(p, scale, hole.Seed);
                        float outside = (p - hole.Center).magnitude - bare;
                        if (outside < 0f) continue;
                        inside = Mathf.Min(inside, outside);
                    }
                    byte depth;
                    if (inside >= 0f) depth = SurfaceCellMap.EncodeDepth(inside * SurfaceCellMap.InvCellSize);
                    else if (x == cx && z == cz) depth = SurfaceCellMap.EncodeDepth(Mathf.Max(0.2f, r * SurfaceCellMap.InvCellSize));
                    else continue;
                    PaintCell(type, x, z, spill, duration, depth, ref op);
                }
            }
        }

        private void PaintCell(SurfaceType type, int x, int z, ushort spill, float duration, byte depth, ref Operation op)
        {
            SurfaceCellMap.Chunk chunk = map.Obtain(x, z);
            if (chunk == null) return;
            int local = SurfaceCellMap.Local(x, z);
            var under = (SurfaceType)chunk.Type[local];
            if (under == SurfaceType.None)
            {
                Place(chunk, local, x, z, type, spill, duration, depth);
                op.Placed++;
                return;
            }

            ref SurfaceSpills.Record old = ref spills.Get(chunk.Spill[local]);
            ref SurfaceSpills.Record fresh = ref spills.Get(spill);
            if (under == type || (type == SurfaceType.Water && under == SurfaceType.ElectrifiedWater))
            {
                // The same liquid refreshes the cell; the other side, or burning tar over plain fire, takes it over.
                float expire = now + duration;
                if (expire > chunk.Expire[local]) SetExpire(chunk, local, expire);
                if (depth > chunk.Depth[local])
                {
                    chunk.Depth[local] = depth;
                    MarkDirty(x, z);
                }
                bool sideChanged = fresh.Owner != old.Owner;
                if (under == type && (sideChanged || (fresh.Wildfire && !old.Wildfire)))
                {
                    AssignSpill(chunk, local, spill);
                    if (sideChanged) MarkDirty(x, z);
                }
                else
                {
                    op.RefreshedKey = old.Key;
                }
                op.Placed++;
                return;
            }

            Element element = SurfaceRules.ElementOf(type);
            SurfaceChange change = SurfaceRules.Resolve(under, element);
            switch (change)
            {
                case SurfaceChange.Steam:
                    Evaporate(chunk, local, x, z, under, SurfaceRules.Combine(old.Owner, fresh.Owner), ref op);
                    return;
                case SurfaceChange.Thaw:
                    Thaw(chunk, local, x, z, fresh.Owner, ref op);
                    return;
                case SurfaceChange.Freeze:
                    Seed(SpreadKind.Freeze, x, z, SurfaceRules.Combine(old.Owner, fresh.Owner), ref op);
                    return;
                case SurfaceChange.Electrify:
                    Seed(SpreadKind.Electrify, x, z, SurfaceRules.Combine(old.Owner, fresh.Owner), ref op);
                    return;
                case SurfaceChange.Explode:
                    Seed(SpreadKind.Explode, x, z, SurfaceRules.Combine(old.Owner, fresh.Owner), ref op);
                    return;
                case SurfaceChange.Wildfire:
                    Seed(SpreadKind.Ignite, x, z, SurfaceRules.Combine(old.Owner, fresh.Owner), ref op);
                    return;
            }

            if (under == SurfaceType.Fire && (type == SurfaceType.Poison || type == SurfaceType.Tar))
            {
                // Poison or tar landing in fire: it lands, then the fire under it sets it off.
                ElementOwner fireOwner = old.Owner;
                Place(chunk, local, x, z, type, spill, duration, depth);
                op.Placed++;
                Seed(type == SurfaceType.Poison ? SpreadKind.Explode : SpreadKind.Ignite, x, z,
                    SurfaceRules.Combine(fireOwner, fresh.Owner), ref op);
                return;
            }

            // Pairs without a reaction: the new liquid takes the cell.
            Place(chunk, local, x, z, type, spill, duration, depth);
            op.Placed++;
        }

        /// <summary>New water next to water under current is electrified too.</summary>
        private void PickUpCurrent(ushort spill, ref Operation op)
        {
            if (map.CountKind(SurfaceType.ElectrifiedWater) == 0) return;
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.KindCount[(int)SurfaceType.Water] == 0) continue;
                int bx = chunk.X << SurfaceCellMap.ChunkShift;
                int bz = chunk.Z << SurfaceCellMap.ChunkShift;
                for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
                {
                    if (chunk.Spill[local] != spill || chunk.Type[local] != (byte)SurfaceType.Water) continue;
                    int x = bx + (local & SurfaceCellMap.ChunkMask);
                    int z = bz + (local >> SurfaceCellMap.ChunkShift);
                    for (int n = 0; n < 4; n++)
                    {
                        int nx = x + NeighbourDx[n];
                        int nz = z + NeighbourDz[n];
                        SurfaceCellMap.Chunk other = map.Find(nx, nz);
                        if (other == null) continue;
                        int ol = SurfaceCellMap.Local(nx, nz);
                        if (other.Type[ol] != (byte)SurfaceType.ElectrifiedWater) continue;
                        Seed(SpreadKind.Electrify, x, z, spills.Get(other.Spill[ol]).Owner, ref op);
                        break;
                    }
                }
            }
        }

        // ── Touching ──────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// An element touches every cell and cloud in the disc: fire boils water and melts ice where it touches,
        /// explodes poison and sets tar alight through the whole connected puddle; frost freezes and lightning
        /// electrifies the whole connected water; water and frost boil fire into steam. Nothing happens for pairs
        /// without a reaction.
        /// </summary>
        /// <returns>True when the touch boiled a surface into steam or melted ice (the touching fire or water is spent).</returns>
        public bool Touch(Element element, Vector3 center, float radius, ElementOwner owner)
        {
            if (disposed) return false;
            return TouchInternal(element, ToXZ(center), radius, owner, false);
        }

        /// <summary>
        /// Frost that spares fire (Ice Aura, 21.7d): water under the disc freezes into ice, with the whole connected
        /// water. Fire stays: the aura must not put out the fire around the hero. Returns cells it froze directly.
        /// </summary>
        public int FreezeWater(Vector3 center, float radius, ElementOwner owner)
        {
            if (disposed || map.OccupiedCells == 0 || radius <= 0f) return 0;
            if (map.CountKind(SurfaceType.Water) == 0 && map.CountKind(SurfaceType.ElectrifiedWater) == 0) return 0;
            Vector2 c = ToXZ(center);
            var op = Operation.Start(owner);
            int seeded = 0;
            int x0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.x - radius));
            int x1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.x + radius));
            int z0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.y - radius));
            int z1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.y + radius));
            float r2 = radius * radius;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if ((SurfaceCellMap.CellCenter(x, z) - c).sqrMagnitude > r2) continue;
                    SurfaceCellMap.Chunk chunk = map.Find(x, z);
                    if (chunk == null) continue;
                    byte t = chunk.Type[SurfaceCellMap.Local(x, z)];
                    if (t != (byte)SurfaceType.Water && t != (byte)SurfaceType.ElectrifiedWater) continue;
                    Seed(SpreadKind.Freeze, x, z, owner, ref op);
                    seeded++;
                }
            }
            Finish(ref op);
            return seeded;
        }

        private bool TouchInternal(Element element, Vector2 c, float radius, ElementOwner owner, bool fromSpread)
        {
            if (element == Element.None || radius <= 0f) return false;
            var op = Operation.Start(owner);

            if (map.OccupiedCells > 0)
            {
                int x0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.x - radius));
                int x1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.x + radius));
                int z0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.y - radius));
                int z1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.y + radius));
                int cx = SurfaceCellMap.CellOf(c.x);
                int cz = SurfaceCellMap.CellOf(c.y);
                float r2 = radius * radius;
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        if ((SurfaceCellMap.CellCenter(x, z) - c).sqrMagnitude > r2 && (x != cx || z != cz)) continue;
                        SurfaceCellMap.Chunk chunk = map.Find(x, z);
                        if (chunk == null) continue;
                        int local = SurfaceCellMap.Local(x, z);
                        var under = (SurfaceType)chunk.Type[local];
                        if (under == SurfaceType.None) continue;
                        SurfaceChange change = SurfaceRules.Resolve(under, element);
                        if (change == SurfaceChange.None) continue;
                        ApplyChange(chunk, local, x, z, under, change, ref op);
                    }
                }
            }

            Finish(ref op);
            if (!fromSpread) clouds.Touch(element, c, radius, owner);
            return op.Consumed;
        }

        private void ApplyChange(SurfaceCellMap.Chunk chunk, int local, int x, int z, SurfaceType under,
            SurfaceChange change, ref Operation op)
        {
            ref SurfaceSpills.Record cell = ref spills.Get(chunk.Spill[local]);
            ElementOwner owner = SurfaceRules.Combine(cell.Owner, op.Owner);
            switch (change)
            {
                case SurfaceChange.Steam:
                    Evaporate(chunk, local, x, z, under, owner, ref op);
                    break;
                case SurfaceChange.Thaw:
                    Thaw(chunk, local, x, z, op.Owner, ref op);
                    break;
                case SurfaceChange.Freeze:
                    Seed(SpreadKind.Freeze, x, z, owner, ref op);
                    break;
                case SurfaceChange.Electrify:
                    Seed(SpreadKind.Electrify, x, z, owner, ref op);
                    break;
                case SurfaceChange.Explode:
                    Seed(SpreadKind.Explode, x, z, owner, ref op);
                    break;
                case SurfaceChange.Wildfire:
                    Seed(SpreadKind.Ignite, x, z, owner, ref op);
                    break;
            }
        }

        // ── Local changes: steam and melting ──────────────────────────────────────────────────

        private void Evaporate(SurfaceCellMap.Chunk chunk, int local, int x, int z, SurfaceType under, ElementOwner owner,
            ref Operation op)
        {
            op.SteamOwner = op.SteamCells == 0 ? owner : SurfaceRules.Combine(op.SteamOwner, owner);
            if (under == SurfaceType.ElectrifiedWater) op.SteamElectrified = true;
            op.SteamCells++;
            op.SteamSumX += SurfaceCellMap.CellCenter(x);
            op.SteamSumZ += SurfaceCellMap.CellCenter(z);
            op.Consumed = true;
            RemoveCell(chunk, local, x, z);
        }

        private void Thaw(SurfaceCellMap.Chunk chunk, int local, int x, int z, ElementOwner owner, ref Operation op)
        {
            if (op.ThawSpill == 0 || !spills.IsActive(op.ThawSpill))
            {
                op.ThawSpill = spills.Allocate(SurfaceRules.Combine(spills.Get(chunk.Spill[local]).Owner, owner));
            }
            if (op.ThawSpill == 0) return;
            Retype(chunk, local, x, z, SurfaceType.Water, op.ThawSpill, -1f);
            op.ThawCells++;
            op.ThawSumX += SurfaceCellMap.CellCenter(x);
            op.ThawSumZ += SurfaceCellMap.CellCenter(z);
            op.Consumed = true;
        }

        /// <summary>Steam clouds over boiled cells and the labels of what changed on the spot.</summary>
        private void Finish(ref Operation op)
        {
            if (op.SteamCells > 0)
            {
                float area = op.SteamCells * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
                float radius = Mathf.Max(0.6f, Mathf.Sqrt(area / Mathf.PI) + 0.25f);
                var center = new Vector2(op.SteamSumX / op.SteamCells, op.SteamSumZ / op.SteamCells);
                clouds.Create(op.SteamElectrified ? CloudType.ElectrifiedSteam : CloudType.Steam, center, radius,
                    rc.steamDuration, op.SteamOwner);
                host?.RecordReaction(ReactionId.Steam, new Vector3(center.x, 0f, center.y), radius);
                op.SteamCells = 0;
            }
            if (op.ThawCells > 0)
            {
                float area = op.ThawCells * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
                host?.RecordReaction(ReactionId.Thaw, new Vector3(op.ThawSumX / op.ThawCells, 0f, op.ThawSumZ / op.ThawCells),
                    Mathf.Max(0.5f, Mathf.Sqrt(area / Mathf.PI)));
                op.ThawCells = 0;
            }
            if (op.ThawSpill != 0)
            {
                spills.ReleaseIfUnused(op.ThawSpill);
                op.ThawSpill = 0;
            }
        }

        // ── Spreading reactions ───────────────────────────────────────────────────────────────

        private float StepTime(SpreadKind kind)
        {
            float speed = kind switch
            {
                SpreadKind.Explode => rc.explosionSpreadSpeed,
                SpreadKind.Ignite => rc.wildfireSpreadSpeed,
                SpreadKind.Electrify => rc.electrifySpreadSpeed,
                _ => rc.freezeSpreadSpeed
            };
            return SurfaceCellMap.CellSize / Mathf.Max(0.5f, speed);
        }

        /// <summary>Starts (or joins) the front of this operation and puts a cell on it, due now.</summary>
        private void Seed(SpreadKind kind, int x, int z, ElementOwner owner, ref Operation op)
        {
            int wave = op.GetWave(kind);
            if (!spread.IsActive(wave))
            {
                wave = BeginWave(kind, owner);
                op.SetWave(kind, wave);
                if (wave < 0)
                {
                    // Every front slot is busy: the cell changes at once.
                    ConvertNow(kind, x, z, owner);
                    return;
                }
            }
            else
            {
                ref SurfaceSpread.Wave w = ref spread.Get(wave);
                w.Owner = SurfaceRules.Combine(w.Owner, owner);
            }
            PushCell(wave, x, z, now);
        }

        private int BeginWave(SpreadKind kind, ElementOwner owner)
        {
            int wave = spread.Begin(kind, owner, StepTime(kind));
            if (wave >= 0) spread.Get(wave).NextBurst = now;
            return wave;
        }

        private void PushCell(int wave, int x, int z, float due)
        {
            SurfaceCellMap.Chunk chunk = map.Find(x, z);
            if (chunk == null) return;
            int local = SurfaceCellMap.Local(x, z);
            ref SurfaceSpread.Wave w = ref spread.Get(wave);
            if (chunk.Stamp[local] == w.Id) return;
            chunk.Stamp[local] = w.Id;
            if (spread.Push(wave, SurfaceSpread.Pack(x, z), due)) return;
            // The queue is full (a guard, not a game rule): the cell changes on the spot and the front stops here.
            ConvertNow(w.Kind, x, z, w.Owner);
        }

        /// <summary>No free front: convert one cell on the spot (rare; keeps the rules without the motion).</summary>
        private void ConvertNow(SpreadKind kind, int x, int z, ElementOwner owner)
        {
            SurfaceCellMap.Chunk chunk = map.Find(x, z);
            if (chunk == null) return;
            int local = SurfaceCellMap.Local(x, z);
            ushort spill = spills.Allocate(owner);
            if (spill == 0) return;
            if (kind == SpreadKind.Ignite) spills.Get(spill).Wildfire = true;
            switch (kind)
            {
                case SpreadKind.Explode:
                    if (chunk.Type[local] == (byte)SurfaceType.Poison)
                        Retype(chunk, local, x, z, SurfaceType.Fire, spill, now + rc.explosionFireDuration);
                    break;
                case SpreadKind.Ignite:
                    if (chunk.Type[local] == (byte)SurfaceType.Tar)
                    {
                        Retype(chunk, local, x, z, SurfaceType.Fire, spill,
                            now + Mathf.Max(rc.wildfireMinDuration, (chunk.Expire[local] - now) * rc.wildfireDurationMultiplier));
                    }
                    break;
                case SpreadKind.Electrify:
                    if (IsWater(chunk.Type[local])) Electrify(chunk, local, x, z, spill);
                    break;
                default:
                    if (IsWater(chunk.Type[local])) Retype(chunk, local, x, z, SurfaceType.Ice, spill, -1f);
                    break;
            }
            spills.ReleaseIfUnused(spill);
        }

        private static bool IsWater(byte type) =>
            type == (byte)SurfaceType.Water || type == (byte)SurfaceType.ElectrifiedWater;

        private void ProcessSpread()
        {
            // A frame converts at most spreadStepsPerFrame cells; the rest stay due and go first next frame.
            int budget = rc.spreadStepsPerFrame;
            while (budget-- > 0 && spread.TryPeek(out SurfaceSpread.Step next) && next.Due <= now)
            {
                SurfaceSpread.Step step = spread.Pop();
                SurfaceSpread.Unpack(step.Cell, out int x, out int z);
                StepsProcessed++;
                ConvertStep(step.Wave, x, z, step.Due);
            }

            for (int i = 0; i < spread.Capacity; i++)
            {
                if (!spread.IsActive(i)) continue;
                ref SurfaceSpread.Wave w = ref spread.Get(i);
                if (w.FrameBlasts > 0) DealBlast(ref w);
                if (w.Pending > 0 && (now >= w.NextBurst || w.Steps == 0)) Burst(ref w);
                if (w.Steps == 0)
                {
                    // The front lets go of its record; the cells it converted keep it alive.
                    if (w.Spill != 0) spills.Release(w.Spill);
                    spread.End(i);
                }
            }
        }

        private void ConvertStep(int wave, int x, int z, float due)
        {
            SurfaceCellMap.Chunk chunk = map.Find(x, z);
            if (chunk == null) return;
            int local = SurfaceCellMap.Local(x, z);
            ref SurfaceSpread.Wave w = ref spread.Get(wave);
            byte type = chunk.Type[local];
            switch (w.Kind)
            {
                case SpreadKind.Explode:
                {
                    if (type != (byte)SurfaceType.Poison) return;
                    if (!EnsureWaveSpill(ref w)) return;
                    // The blast of the whole front is the table's, read at its first cell (22.4a).
                    if (w.Damage == 0) w.Damage = Mathf.Max(1, Power.ExplosionDamage(w.Owner));
                    // The poison burns on as fire, so nothing can set it off again.
                    Retype(chunk, local, x, z, SurfaceType.Fire, w.Spill, now + rc.explosionFireDuration);
                    chunk.Blast[local] = w.Id;
                    float wx = SurfaceCellMap.CellCenter(x);
                    float wz = SurfaceCellMap.CellCenter(z);
                    w.FrameBlasts++;
                    w.FrameMinX = Mathf.Min(w.FrameMinX, wx);
                    w.FrameMaxX = Mathf.Max(w.FrameMaxX, wx);
                    w.FrameMinZ = Mathf.Min(w.FrameMinZ, wz);
                    w.FrameMaxZ = Mathf.Max(w.FrameMaxZ, wz);
                    Converted(ref w, ReactionId.Explosion, x, z);
                    if (w.Converted == 1) ExplosionsTotal++;
                    SpreadToNeighbours(wave, x, z, due);
                    return;
                }
                case SpreadKind.Ignite:
                {
                    if (type != (byte)SurfaceType.Tar) return;
                    if (!EnsureWaveSpill(ref w)) return;
                    spills.Get(w.Spill).Wildfire = true;
                    float remaining = Mathf.Max(rc.wildfireMinDuration, (chunk.Expire[local] - now) * rc.wildfireDurationMultiplier);
                    Retype(chunk, local, x, z, SurfaceType.Fire, w.Spill, now + remaining);
                    Converted(ref w, ReactionId.Wildfire, x, z);
                    SpreadToNeighbours(wave, x, z, due);
                    return;
                }
                case SpreadKind.Electrify:
                {
                    if (!IsWater(type)) return;
                    if (type == (byte)SurfaceType.Water)
                    {
                        if (!EnsureWaveSpill(ref w)) return;
                        Electrify(chunk, local, x, z, w.Spill);
                        Converted(ref w, ReactionId.Electrify, x, z);
                    }
                    else
                    {
                        // Already under current: it lasts longer, no new reaction. The front runs on only where the
                        // current was running low. Otherwise every lightning hit on a live sheet walked the whole
                        // sheet, and the fronts kept re-queuing each other's cells: 20–45 ms per frame and a 2 GB heap
                        // on phones (21.18 device gate).
                        float left = chunk.TimerEnd[local] - now;
                        float end = now + rc.electrifyDuration;
                        if (end > chunk.TimerEnd[local])
                        {
                            chunk.TimerEnd[local] = end;
                            if (end < chunk.NextEvent) chunk.NextEvent = end;
                        }
                        if (left >= rc.electrifyDuration * rc.electrifyRenewBelow) return;
                    }
                    SpreadToNeighbours(wave, x, z, due);
                    return;
                }
                default:
                {
                    if (!IsWater(type)) return;
                    if (!EnsureWaveSpill(ref w)) return;
                    Retype(chunk, local, x, z, SurfaceType.Ice, w.Spill, -1f);
                    Converted(ref w, ReactionId.Ice, x, z);
                    SpreadToNeighbours(wave, x, z, due);
                    return;
                }
            }
        }

        private bool EnsureWaveSpill(ref SurfaceSpread.Wave w)
        {
            if (w.Spill != 0 && spills.IsActive(w.Spill)) return true;
            w.Spill = spills.Allocate(w.Owner);
            if (w.Spill == 0) return false;
            // The front holds its record until it ends, so cells drying meanwhile cannot free it.
            spills.AddRef(w.Spill);
            return true;
        }

        private void Electrify(SurfaceCellMap.Chunk chunk, int local, int x, int z, ushort spill)
        {
            Retype(chunk, local, x, z, SurfaceType.ElectrifiedWater, spill, -1f);
            float end = now + rc.electrifyDuration;
            chunk.TimerEnd[local] = end;
            if (end < chunk.NextEvent) chunk.NextEvent = end;
        }

        /// <summary>The front moves on to the neighbouring cells it can change; fire also reaches what it touches.</summary>
        private void SpreadToNeighbours(int wave, int x, int z, float due)
        {
            ref SurfaceSpread.Wave w = ref spread.Get(wave);
            SpreadKind kind = w.Kind;
            for (int n = 0; n < 8; n++)
            {
                int nx = x + NeighbourDx[n];
                int nz = z + NeighbourDz[n];
                SurfaceCellMap.Chunk chunk = map.Find(nx, nz);
                if (chunk == null) continue;
                int local = SurfaceCellMap.Local(nx, nz);
                byte t = chunk.Type[local];
                if (t == 0) continue;
                float next = due + w.StepTime * NeighbourCost[n];
                switch (kind)
                {
                    case SpreadKind.Explode:
                        if (t == (byte)SurfaceType.Poison) PushCell(wave, nx, nz, next);
                        else if (t == (byte)SurfaceType.Tar) PushChild(wave, SpreadKind.Ignite, nx, nz, next);
                        else if (IsWater(t)) BoilFromFront(wave, chunk, local, nx, nz);
                        else if (t == (byte)SurfaceType.Ice) Retype(chunk, local, nx, nz, SurfaceType.Water, chunk.Spill[local], -1f);
                        break;
                    case SpreadKind.Ignite:
                        if (t == (byte)SurfaceType.Tar) PushCell(wave, nx, nz, next);
                        else if (t == (byte)SurfaceType.Poison) PushChild(wave, SpreadKind.Explode, nx, nz, next);
                        break;
                    default:
                        if (IsWater(t)) PushCell(wave, nx, nz, next);
                        break;
                }
                // The wave record may have moved: re-read after a child front started.
                w = ref spread.Get(wave);
            }
        }

        /// <summary>An explosion reaching tar lights it; Wildfire reaching poison sets it off (one child front each).</summary>
        private void PushChild(int wave, SpreadKind kind, int x, int z, float due)
        {
            ref SurfaceSpread.Wave w = ref spread.Get(wave);
            int child = kind == SpreadKind.Ignite ? w.ChildIgnite : w.ChildExplode;
            if (!spread.IsActive(child) || spread.Get(child).Kind != kind)
            {
                child = BeginWave(kind, w.Owner);
                w = ref spread.Get(wave);
                if (kind == SpreadKind.Ignite) w.ChildIgnite = child;
                else w.ChildExplode = child;
                if (child < 0)
                {
                    ConvertNow(kind, x, z, w.Owner);
                    return;
                }
            }
            PushCell(child, x, z, due);
        }

        private void BoilFromFront(int wave, SurfaceCellMap.Chunk chunk, int local, int x, int z)
        {
            ref SurfaceSpread.Wave w = ref spread.Get(wave);
            var op = Operation.Start(w.Owner);
            ElementOwner owner = SurfaceRules.Combine(spills.Get(chunk.Spill[local]).Owner, w.Owner);
            Evaporate(chunk, local, x, z, (SurfaceType)chunk.Type[local], owner, ref op);
            Finish(ref op);
        }

        private void Converted(ref SurfaceSpread.Wave w, ReactionId reaction, int x, int z)
        {
            w.Converted++;
            float wx = SurfaceCellMap.CellCenter(x);
            float wz = SurfaceCellMap.CellCenter(z);
            if (!w.Recorded)
            {
                // The reaction counts once per front: label, sound, achievements, the first burst of visuals.
                w.Recorded = true;
                float radius = reaction == ReactionId.Explosion ? Mathf.Max(1.2f, rc.explosionExtraRadius + 0.5f) : 1f;
                if (reaction == ReactionId.Explosion) ConsumeExplosionBurst();
                host?.RecordReaction(reaction, new Vector3(wx, 0f, wz), radius);
                w.NextBurst = now + rc.spreadBurstInterval;
                return;
            }
            w.Pending++;
            w.SumX += wx;
            w.SumZ += wz;
            w.MinX = Mathf.Min(w.MinX, wx);
            w.MaxX = Mathf.Max(w.MaxX, wx);
            w.MinZ = Mathf.Min(w.MinZ, wz);
            w.MaxZ = Mathf.Max(w.MaxZ, wz);
        }

        /// <summary>Visuals of the cells a front reached since the last burst (no new reaction is counted).</summary>
        private void Burst(ref SurfaceSpread.Wave w)
        {
            ReactionId reaction = w.Kind switch
            {
                SpreadKind.Explode => ReactionId.Explosion,
                SpreadKind.Ignite => ReactionId.Wildfire,
                SpreadKind.Electrify => ReactionId.Electrify,
                _ => ReactionId.Ice
            };
            if (reaction == ReactionId.Explosion && !ConsumeExplosionBurst() && w.Steps > 0) return;
            var center = new Vector3(w.SumX / w.Pending, 0f, w.SumZ / w.Pending);
            float radius = Mathf.Max(SurfaceCellMap.CellSize,
                0.5f * Mathf.Max(w.MaxX - w.MinX, w.MaxZ - w.MinZ) + SurfaceCellMap.CellSize);
            host?.PublishSurfaceBurst(reaction, center, radius);
            w.Pending = 0;
            w.SumX = w.SumZ = 0f;
            w.MinX = w.MinZ = float.MaxValue;
            w.MaxX = w.MaxZ = float.MinValue;
            w.NextBurst = now + rc.spreadBurstInterval;
        }

        private bool ConsumeExplosionBurst()
        {
            int capacity = explosionTimes.Length;
            if (explosionCount >= capacity && now - explosionTimes[explosionHead] < 1f) return false;
            explosionTimes[explosionHead] = now;
            explosionHead = (explosionHead + 1) % capacity;
            if (explosionCount < capacity) explosionCount++;
            return true;
        }

        /// <summary>Everyone next to a cell that exploded this frame takes the explosion once per front.</summary>
        private void DealBlast(ref SurfaceSpread.Wave w)
        {
            using var sample = ExplosionMarker.Auto();
            float extra = rc.explosionExtraRadius;
            var center = new Vector3((w.FrameMinX + w.FrameMaxX) * 0.5f, 0f, (w.FrameMinZ + w.FrameMaxZ) * 0.5f);
            float half = 0.5f * Mathf.Sqrt((w.FrameMaxX - w.FrameMinX) * (w.FrameMaxX - w.FrameMinX) +
                                           (w.FrameMaxZ - w.FrameMinZ) * (w.FrameMaxZ - w.FrameMinZ));
            float radius = half + extra + SurfaceCellMap.CellSize;
            w.FrameBlasts = 0;
            w.FrameMinX = w.FrameMinZ = float.MaxValue;
            w.FrameMaxX = w.FrameMaxZ = float.MinValue;

            BlastHero(w.Id, w.Owner, extra);
            // Enemy explosions hurt enemies too, unless switched off (22.4e: enemySurfacesHurtEnemies).
            ElementOwner owner = w.Owner;
            if (host != null ? !host.ActsOnEnemies(owner) : owner == ElementOwner.Enemy) return;

            int found = Physics.OverlapSphereNonAlloc(center, radius, explosionHits, host != null ? host.EnemyMask : 1 << 8);
            int total = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = explosionHits[i];
                explosionHits[i] = null;
                if (col == null) continue;
                if (!col.TryGetComponent(out EnemyBase enemy)) enemy = col.GetComponentInParent<EnemyBase>();
                if (enemy == null || enemy.IsDead) continue;
                EntityId id = enemy.GetEntityId();
                if (lastWaveHit.TryGetValue(id, out int last) && last == w.Id) continue;
                Vector3 position = enemy.transform.position;
                if (!BlastNear(position, w.Id, extra)) continue;
                lastWaveHit[id] = w.Id;
                total += enemy.TakeDamageFrom(w.Damage, false, center, isAoE: true, knockbackScale: rc.explosionKnockback, element: Element.Fire,
                    elementSource: ElementSource.Reaction, owner: owner);
            }
            w.DamageDealt += total;
            // An enemy Explosion is not the hero's damage: no Damage Breakdown row for it.
            if (owner == ElementOwner.Hero) host?.RecordReactionDamage(ReactionId.Explosion, total);
        }

        /// <summary>
        /// The hero next to a cell that exploded this frame takes the explosion once per front, if the front's owner
        /// hurts the hero (<see cref="HeroElementStatus.Hurts"/>); damage and fire come from the hero's statuses.
        /// </summary>
        private void BlastHero(int waveId, ElementOwner owner, float extra)
        {
            HeroElementStatus heroStatus = host != null ? host.HeroStatus : null;
            if (heroStatus == null || !heroStatus.Hurts(owner)) return;
            HeroHealth hero = heroStatus.Hero;
            if (hero == null || hero.IsDead) return;
            EntityId heroKey = hero.GetEntityId();
            if (lastWaveHit.TryGetValue(heroKey, out int hit) && hit == waveId) return;
            if (!BlastNear(hero.transform.position, waveId, extra)) return;
            lastWaveHit[heroKey] = waveId;
            heroStatus.ApplyExplosion(owner);
        }

        private bool BlastNear(Vector3 position, int waveId, float extra)
        {
            Vector2 p = ToXZ(position);
            int reach = Mathf.CeilToInt(extra * SurfaceCellMap.InvCellSize);
            int px = SurfaceCellMap.CellOf(p.x);
            int pz = SurfaceCellMap.CellOf(p.y);
            float limit = (extra + SurfaceCellMap.CellSize * 0.5f) * (extra + SurfaceCellMap.CellSize * 0.5f);
            for (int z = pz - reach; z <= pz + reach; z++)
            {
                for (int x = px - reach; x <= px + reach; x++)
                {
                    SurfaceCellMap.Chunk chunk = map.Find(x, z);
                    if (chunk == null || chunk.Blast[SurfaceCellMap.Local(x, z)] != waveId) continue;
                    if ((SurfaceCellMap.CellCenter(x, z) - p).sqrMagnitude <= limit) return true;
                }
            }
            return false;
        }

        // ── Queries ───────────────────────────────────────────────────────────────────────────

        /// <summary>The surface at the point (one per cell), written at <paramref name="start"/>; returns 0 or 1.</summary>
        public int Query(Vector3 point, EnvironmentContact[] buffer, int start)
        {
            if (map.OccupiedCells == 0 || buffer == null || start >= buffer.Length) return 0;
            int x = SurfaceCellMap.CellOf(point.x);
            int z = SurfaceCellMap.CellOf(point.z);
            SurfaceCellMap.Chunk chunk = map.Find(x, z);
            if (chunk == null) return 0;
            int local = SurfaceCellMap.Local(x, z);
            byte type = chunk.Type[local];
            if (type == 0) return 0;
            ref SurfaceSpills.Record s = ref spills.Get(chunk.Spill[local]);
            buffer[start] = new EnvironmentContact
            {
                Surface = (SurfaceType)type,
                Cloud = CloudType.None,
                Owner = s.Owner,
                Wildfire = s.Wildfire && type == (byte)SurfaceType.Fire,
                Key = s.Key | type,
                SourceId = s.SourceId
            };
            return 1;
        }

        /// <summary>Element of the surface under the point.</summary>
        public bool TryGetElementAt(Vector3 point, out Element element, out ElementOwner owner)
        {
            bool found = TryGetNewestAt(point, out SurfaceType type, out owner);
            element = found ? SurfaceRules.ElementOf(type) : Element.None;
            return found;
        }

        /// <summary>The surface under the point (projectile imbue, totems, 21.7d).</summary>
        public bool TryGetNewestAt(Vector3 point, out SurfaceType type, out ElementOwner owner)
        {
            type = SurfaceType.None;
            owner = ElementOwner.Hero;
            if (map.OccupiedCells == 0) return false;
            int x = SurfaceCellMap.CellOf(point.x);
            int z = SurfaceCellMap.CellOf(point.z);
            SurfaceCellMap.Chunk chunk = map.Find(x, z);
            if (chunk == null) return false;
            int local = SurfaceCellMap.Local(x, z);
            if (chunk.Type[local] == 0) return false;
            type = (SurfaceType)chunk.Type[local];
            owner = spills.Get(chunk.Spill[local]).Owner;
            return true;
        }

        /// <summary>True when a surface of this type covers the point (Seismic Hammer topples enemies on ice).</summary>
        public bool HasSurfaceAt(Vector3 point, SurfaceType type) =>
            TryGetNewestAt(point, out SurfaceType found, out _) && found == type;

        /// <summary>True when any cell of this kind exists.</summary>
        public bool HasAny(SurfaceType type) => type != SurfaceType.None && map.CountKind(type) > 0;

        /// <summary>Cells of this kind on the map.</summary>
        public int CellsOf(SurfaceType type) => type == SurfaceType.None ? 0 : map.CountKind(type);

        /// <summary>Square metres of this kind (optionally of one side).</summary>
        public float AreaOf(SurfaceType type, ElementOwner? owner = null)
        {
            if (owner == null) return CellsOf(type) * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
            int cells = 0;
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.KindCount[(int)type] == 0) continue;
                for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
                {
                    if (chunk.Type[local] == (byte)type && spills.Get(chunk.Spill[local]).Owner == owner.Value) cells++;
                }
            }
            return cells * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
        }

        /// <summary>
        /// The surface cell of <paramref name="owner"/> nearest to <paramref name="from"/>, within
        /// <paramref name="maxDistance"/> (totems step onto a nearby puddle, shields knock enemies into one).
        /// </summary>
        public bool TryFindNearest(Vector3 from, float maxDistance, ElementOwner owner, out SurfaceInfo info)
        {
            info = default;
            if (map.OccupiedCells == 0 || maxDistance < 0f) return false;
            Vector2 p = ToXZ(from);
            int px = SurfaceCellMap.CellOf(p.x);
            int pz = SurfaceCellMap.CellOf(p.y);
            int rings = Mathf.CeilToInt(maxDistance * SurfaceCellMap.InvCellSize) + 1;
            float best = (maxDistance + SurfaceCellMap.CellSize) * (maxDistance + SurfaceCellMap.CellSize);
            int bx = -1, bz = -1;
            for (int ring = 0; ring <= rings; ring++)
            {
                // A cell in a further ring is at least (ring - 1) cells away: stop once that beats the best.
                float ringNear = Mathf.Max(0, ring - 1) * SurfaceCellMap.CellSize;
                if (bx >= 0 && ringNear * ringNear > best) break;
                for (int z = pz - ring; z <= pz + ring; z++)
                {
                    bool edgeRow = z == pz - ring || z == pz + ring;
                    for (int x = px - ring; x <= px + ring; x += edgeRow ? 1 : Mathf.Max(1, 2 * ring))
                    {
                        SurfaceCellMap.Chunk chunk = map.Find(x, z);
                        if (chunk == null) continue;
                        int local = SurfaceCellMap.Local(x, z);
                        if (chunk.Type[local] == 0 || spills.Get(chunk.Spill[local]).Owner != owner) continue;
                        float d = (SurfaceCellMap.CellCenter(x, z) - p).sqrMagnitude;
                        if (d >= best) continue;
                        best = d;
                        bx = x;
                        bz = z;
                    }
                }
            }
            if (bx < 0) return false;
            SurfaceCellMap.Chunk found = map.Find(bx, bz);
            int l = SurfaceCellMap.Local(bx, bz);
            ref SurfaceSpills.Record s = ref spills.Get(found.Spill[l]);
            Vector2 c = SurfaceCellMap.CellCenter(bx, bz);
            info = new SurfaceInfo((SurfaceType)found.Type[l], s.Owner, new Vector3(c.x, 0f, c.y),
                SurfaceCellMap.CellSize * 0.5f, found.Expire[l] - now, s.Key | found.Type[l]);
            return true;
        }

        /// <summary>
        /// Chunks <see cref="TryFindNearestAny"/> reads at most, nearest rectangle first. Reading stops by itself once no
        /// unread chunk is nearer than the best cell (usually after one or two); the limit only bounds a sparse map.
        /// </summary>
        public const int NearestAnyChunkLimit = 16;

        /// <summary>Chunks whose cells <see cref="TryFindNearestAny"/> has read since the start (cost probe of 22.3a4).</summary>
        public long NearestAnyChunksRead { get; private set; }

        /// <summary>
        /// 22.3a4: the surface cell of any kind nearest to <paramref name="from"/> within <paramref name="maxDistance"/>
        /// (the goblin shaman walks to a puddle; <see cref="PuddleFinder"/> asks). Unlike <see cref="TryFindNearest"/>,
        /// which looks up cells ring by ring, it walks the list of active chunks: chunks with nothing in them or farther
        /// than the best cell so far are skipped by their 8 × 8 m rectangle, and the 256 cells of the nearest ones are
        /// read — usually one or two chunks, at most <see cref="NearestAnyChunkLimit"/>. <paramref name="enemyOnly"/> keeps
        /// only enemy puddles. Allocates nothing.
        /// </summary>
        public bool TryFindNearestAny(Vector3 from, float maxDistance, out Vector3 point, out SurfaceType type,
            bool enemyOnly = false)
        {
            point = default;
            type = SurfaceType.None;
            if (map.OccupiedCells == 0 || maxDistance <= 0f) return false;

            Vector2 p = ToXZ(from);
            const float chunkMetres = SurfaceCellMap.ChunkSize * SurfaceCellMap.CellSize;
            float best = maxDistance * maxDistance;
            int bestX = -1, bestZ = -1;
            // Chunks are read in order of (rectangle distance, list index), each once.
            float lastDistance = -1f;
            int lastIndex = -1;
            for (int read = 0; read < NearestAnyChunkLimit; read++)
            {
                int pick = -1;
                float pickDistance = 0f;
                for (int i = 0; i < map.ActiveChunks; i++)
                {
                    SurfaceCellMap.Chunk chunk = map.GetActive(i);
                    if (chunk.Occupied == 0) continue;
                    float x0 = SurfaceCellMap.Origin + chunk.X * chunkMetres;
                    float z0 = SurfaceCellMap.Origin + chunk.Z * chunkMetres;
                    float dx = p.x < x0 ? x0 - p.x : p.x > x0 + chunkMetres ? p.x - x0 - chunkMetres : 0f;
                    float dz = p.y < z0 ? z0 - p.y : p.y > z0 + chunkMetres ? p.y - z0 - chunkMetres : 0f;
                    float d = dx * dx + dz * dz;
                    if (d > best) continue;
                    if (d < lastDistance || (d == lastDistance && i <= lastIndex)) continue;
                    if (pick >= 0 && (d > pickDistance || (d == pickDistance && i > pick))) continue;
                    pick = i;
                    pickDistance = d;
                }
                if (pick < 0) break;
                lastDistance = pickDistance;
                lastIndex = pick;
                NearestAnyChunksRead++;

                SurfaceCellMap.Chunk near = map.GetActive(pick);
                int baseX = near.X << SurfaceCellMap.ChunkShift;
                int baseZ = near.Z << SurfaceCellMap.ChunkShift;
                for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
                {
                    if (near.Type[local] == 0) continue;
                    if (enemyOnly && spills.Get(near.Spill[local]).Owner != ElementOwner.Enemy) continue;
                    int x = baseX + (local & SurfaceCellMap.ChunkMask);
                    int z = baseZ + (local >> SurfaceCellMap.ChunkShift);
                    float d = (SurfaceCellMap.CellCenter(x, z) - p).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    bestX = x;
                    bestZ = z;
                }
            }
            if (bestX < 0) return false;

            SurfaceCellMap.Chunk found = map.Find(bestX, bestZ);
            type = (SurfaceType)found.Type[SurfaceCellMap.Local(bestX, bestZ)];
            Vector2 c = SurfaceCellMap.CellCenter(bestX, bestZ);
            point = new Vector3(c.x, from.y, c.y);
            return true;
        }

        /// <summary>
        /// How hard a steering hero keeps off a cell of <paramref name="type"/> (22.4h): 1 for what hurts (fire, poison,
        /// water under current), <paramref name="slowShare"/> for what only slows (ice, tar), 0 for plain water — it
        /// hurts nobody on its own.
        /// </summary>
        public static float HazardWeight(SurfaceType type, float slowShare)
        {
            switch (type)
            {
                case SurfaceType.Fire:
                case SurfaceType.Poison:
                case SurfaceType.ElectrifiedWater:
                    return 1f;
                case SurfaceType.Ice:
                case SurfaceType.Tar:
                    return slowShare;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Direction away from the harmful surface cells within <paramref name="radius"/> of the point, weighted by how
        /// close they are and by <see cref="HazardWeight"/> (22.4h: the bot steps out of fire, poison and live water,
        /// less hard out of ice and tar). Enemy cells always count, the hero's own only with
        /// <paramref name="includeOwn"/> (own puddles hurt him, <see cref="ElementalSystem.OwnSurfacesHurtHero"/>).
        /// The length of <paramref name="away"/> is the weight of the worst cell in reach (1 next to fire, the slow
        /// share next to ice alone). False when there are none.
        /// </summary>
        public bool TryGetHazardAvoidance(Vector3 point, float radius, bool includeOwn, float slowShare, out Vector3 away)
        {
            away = Vector3.zero;
            if (map.OccupiedCells == 0 || radius <= 0f) return false;
            Vector2 p = ToXZ(point);
            int reach = Mathf.CeilToInt(radius * SurfaceCellMap.InvCellSize);
            int px = SurfaceCellMap.CellOf(p.x);
            int pz = SurfaceCellMap.CellOf(p.y);
            float r2 = radius * radius;
            Vector2 sum = Vector2.zero;
            float worst = 0f;
            for (int z = pz - reach; z <= pz + reach; z++)
            {
                for (int x = px - reach; x <= px + reach; x++)
                {
                    SurfaceCellMap.Chunk chunk = map.Find(x, z);
                    if (chunk == null) continue;
                    int local = SurfaceCellMap.Local(x, z);
                    byte type = chunk.Type[local];
                    if (type == 0) continue;
                    float weight = HazardWeight((SurfaceType)type, slowShare);
                    if (weight <= 0f) continue;
                    if (!includeOwn && spills.Get(chunk.Spill[local]).Owner == ElementOwner.Hero) continue;
                    Vector2 delta = p - SurfaceCellMap.CellCenter(x, z);
                    float d2 = delta.sqrMagnitude;
                    if (d2 > r2) continue;
                    if (weight > worst) worst = weight;
                    float d = Mathf.Sqrt(d2);
                    sum += (d > 0.001f ? delta / d : Vector2.up) * ((1f - d / radius + 0.1f) * weight);
                }
            }
            if (worst <= 0f) return false;
            if (sum.sqrMagnitude < 1e-6f) sum = Vector2.up;
            sum.Normalize();
            away = new Vector3(sum.x, 0f, sum.y) * worst;
            return true;
        }

        /// <summary>
        /// Elemental Vortex (21.7d): a tornado draws in the surface under it, with its cells within
        /// <see cref="ReactionConfig.vortexAbsorbRadius"/>. Returns the type, or <see cref="SurfaceType.None"/>.
        /// </summary>
        public SurfaceType AbsorbAt(Vector3 point, out ElementOwner owner, out float radius) =>
            AbsorbAt(point, rc.vortexAbsorbRadius, out owner, out radius);

        public SurfaceType AbsorbAt(Vector3 point, float reach, out ElementOwner owner, out float radius)
        {
            radius = 0f;
            if (!TryGetNewestAt(point, out SurfaceType type, out owner)) return SurfaceType.None;
            Vector2 c = ToXZ(point);
            int removed = 0;
            int x0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.x - reach));
            int x1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.x + reach));
            int z0 = Mathf.Max(0, SurfaceCellMap.CellOfUnclamped(c.y - reach));
            int z1 = Mathf.Min(SurfaceCellMap.Cells - 1, SurfaceCellMap.CellOfUnclamped(c.y + reach));
            int cx = SurfaceCellMap.CellOf(c.x);
            int cz = SurfaceCellMap.CellOf(c.y);
            float r2 = reach * reach;
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if ((SurfaceCellMap.CellCenter(x, z) - c).sqrMagnitude > r2 && (x != cx || z != cz)) continue;
                    SurfaceCellMap.Chunk chunk = map.Find(x, z);
                    if (chunk == null) continue;
                    int local = SurfaceCellMap.Local(x, z);
                    if (chunk.Type[local] != (byte)type) continue;
                    RemoveCell(chunk, local, x, z);
                    removed++;
                }
            }
            radius = Mathf.Sqrt(removed * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize / Mathf.PI);
            return type;
        }

        /// <summary>Separate puddles (connected areas) of a kind, optionally of one side. For tests and debug: walks the cells.</summary>
        public int CountOf(SurfaceType type, ElementOwner? owner = null)
        {
            if (type == SurfaceType.None || map.CountKind(type) == 0) return 0;
            islandSeen.Clear();
            int islands = 0;
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.KindCount[(int)type] == 0) continue;
                int bx = chunk.X << SurfaceCellMap.ChunkShift;
                int bz = chunk.Z << SurfaceCellMap.ChunkShift;
                for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
                {
                    if (!Matches(chunk, local, type, owner)) continue;
                    int x = bx + (local & SurfaceCellMap.ChunkMask);
                    int z = bz + (local >> SurfaceCellMap.ChunkShift);
                    int key = SurfaceSpread.Pack(x, z);
                    if (!islandSeen.Add(key)) continue;
                    islands++;
                    islandQueue.Clear();
                    islandQueue.Enqueue(key);
                    while (islandQueue.Count > 0)
                    {
                        SurfaceSpread.Unpack(islandQueue.Dequeue(), out int qx, out int qz);
                        for (int n = 0; n < 8; n++)
                        {
                            int nx = qx + NeighbourDx[n];
                            int nz = qz + NeighbourDz[n];
                            SurfaceCellMap.Chunk other = map.Find(nx, nz);
                            if (other == null || !Matches(other, SurfaceCellMap.Local(nx, nz), type, owner)) continue;
                            int nk = SurfaceSpread.Pack(nx, nz);
                            if (islandSeen.Add(nk)) islandQueue.Enqueue(nk);
                        }
                    }
                }
            }
            return islands;
        }

        private bool Matches(SurfaceCellMap.Chunk chunk, int local, SurfaceType type, ElementOwner? owner) =>
            chunk.Type[local] == (byte)type && (owner == null || spills.Get(chunk.Spill[local]).Owner == owner.Value);

        /// <summary>The surface at a cell of the point, with its remaining time (tests, debug).</summary>
        public bool TryGetSurfaceAt(Vector3 point, out SurfaceInfo info)
        {
            info = default;
            int x = SurfaceCellMap.CellOf(point.x);
            int z = SurfaceCellMap.CellOf(point.z);
            SurfaceCellMap.Chunk chunk = map.Find(x, z);
            if (chunk == null) return false;
            int local = SurfaceCellMap.Local(x, z);
            if (chunk.Type[local] == 0) return false;
            ref SurfaceSpills.Record s = ref spills.Get(chunk.Spill[local]);
            Vector2 c = SurfaceCellMap.CellCenter(x, z);
            info = new SurfaceInfo((SurfaceType)chunk.Type[local], s.Owner, new Vector3(c.x, 0f, c.y),
                SurfaceCellMap.CellSize * 0.5f, chunk.Expire[local] - now, s.Key | chunk.Type[local]);
            return true;
        }

        // ── Frame ─────────────────────────────────────────────────────────────────────────────

        public void Tick(float deltaTime)
        {
            if (disposed || deltaTime <= 0f) return;
            using var sample = TickMarker.Auto();
            now += deltaTime;
            coneSpreads.Tick(now, this);
            if (spread.StepCount > 0 || spread.WaveCount > 0) ProcessSpread();
            if (map.OccupiedCells > 0) DryOut();
            FlushEdges();
        }

        /// <summary>Cells whose time ran out dry up; water whose current ran out is plain water again.</summary>
        private void DryOut()
        {
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.Occupied == 0 || chunk.NextEvent > now) continue;
                float next = float.MaxValue;
                int bx = chunk.X << SurfaceCellMap.ChunkShift;
                int bz = chunk.Z << SurfaceCellMap.ChunkShift;
                for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
                {
                    byte type = chunk.Type[local];
                    if (type == 0) continue;
                    int x = bx + (local & SurfaceCellMap.ChunkMask);
                    int z = bz + (local >> SurfaceCellMap.ChunkShift);
                    if (chunk.Expire[local] <= now)
                    {
                        RemoveCell(chunk, local, x, z);
                        continue;
                    }
                    if (type == (byte)SurfaceType.ElectrifiedWater)
                    {
                        if (chunk.TimerEnd[local] <= now)
                        {
                            Retype(chunk, local, x, z, SurfaceType.Water, chunk.Spill[local], -1f);
                            chunk.TimerEnd[local] = 0f;
                        }
                        else if (chunk.TimerEnd[local] < next)
                        {
                            next = chunk.TimerEnd[local];
                        }
                    }
                    if (chunk.Expire[local] < next) next = chunk.Expire[local];
                }
                chunk.NextEvent = next;
            }
        }

        /// <summary>Recomputes the edge distances around everything that changed (the look reads them).</summary>
        internal void FlushEdges()
        {
            if (dirtyCount == 0) return;
            using var sample = EdgeMarker.Auto();
            for (int i = 0; i < dirtyCount; i++)
            {
                int b = i * 4;
                edges.Recompute(map, spills, dirty[b], dirty[b + 1], dirty[b + 2], dirty[b + 3]);
            }
            dirtyCount = 0;
        }

        /// <summary>Removes every surface and pending front.</summary>
        public void Clear()
        {
            coneSpreads.Clear();
            spread.Clear();
            // Always the last chunk, so the swap-remove of the pool keeps the loop valid.
            while (map.ActiveChunks > 0)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(map.ActiveChunks - 1);
                chunk.Occupied = 0;
                chunk.Labelled = 0;
                map.ReleaseIfEmpty(chunk);
            }
            map.ResetCounters();
            spills.Clear();
            dirtyCount = 0;
            lastWaveHit.Clear();
        }

        /// <summary>Removes one side's surfaces (a wave jump or a revive clears the enemy hazards).</summary>
        public void ClearOwner(ElementOwner owner)
        {
            coneSpreads.ClearOwner(owner);
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.Occupied == 0) continue;
                int bx = chunk.X << SurfaceCellMap.ChunkShift;
                int bz = chunk.Z << SurfaceCellMap.ChunkShift;
                for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
                {
                    if (chunk.Type[local] == 0 || spills.Get(chunk.Spill[local]).Owner != owner) continue;
                    RemoveCell(chunk, local, bx + (local & SurfaceCellMap.ChunkMask), bz + (local >> SurfaceCellMap.ChunkShift));
                }
            }
            FlushEdges();
        }

        public void Dispose()
        {
            if (disposed) return;
            Clear();
            disposed = true;
        }

        // ── Cells ─────────────────────────────────────────────────────────────────────────────

        private void Place(SurfaceCellMap.Chunk chunk, int local, int x, int z, SurfaceType type, ushort spill, float duration,
            byte depth)
        {
            byte old = chunk.Type[local];
            chunk.Depth[local] = depth;
            AssignSpill(chunk, local, spill);
            map.SetType(chunk, local, type);
            if (old == 0) chunk.Born[local] = now;
            chunk.PrevType[local] = old;
            chunk.Changed[local] = now;
            chunk.LastChange = now;
            SetExpire(chunk, local, now + duration);
            if (type == SurfaceType.ElectrifiedWater)
            {
                chunk.TimerEnd[local] = now + rc.electrifyDuration;
                if (chunk.TimerEnd[local] < chunk.NextEvent) chunk.NextEvent = chunk.TimerEnd[local];
            }
            else
            {
                chunk.TimerEnd[local] = 0f;
            }
            MarkDirty(x, z);
        }

        /// <summary>The cell turns into another kind; a negative <paramref name="expire"/> keeps its drying time.</summary>
        private void Retype(SurfaceCellMap.Chunk chunk, int local, int x, int z, SurfaceType type, ushort spill, float expire)
        {
            byte old = chunk.Type[local];
            if (chunk.Spill[local] != spill) AssignSpill(chunk, local, spill);
            map.SetType(chunk, local, type);
            chunk.PrevType[local] = old;
            chunk.Changed[local] = now;
            chunk.LastChange = now;
            if (type != SurfaceType.ElectrifiedWater) chunk.TimerEnd[local] = 0f;
            if (expire >= 0f) SetExpire(chunk, local, expire);
            MarkDirty(x, z);
        }

        private void RemoveCell(SurfaceCellMap.Chunk chunk, int local, int x, int z)
        {
            if (chunk.Type[local] == 0) return;
            spills.Release(chunk.Spill[local]);
            chunk.Spill[local] = 0;
            chunk.PrevType[local] = chunk.Type[local];
            chunk.Changed[local] = now;
            chunk.LastChange = now;
            chunk.TimerEnd[local] = 0f;
            map.SetType(chunk, local, SurfaceType.None);
            MarkDirty(x, z);
        }

        private void AssignSpill(SurfaceCellMap.Chunk chunk, int local, ushort spill)
        {
            ushort old = chunk.Spill[local];
            if (old == spill) return;
            spills.AddRef(spill);
            chunk.Spill[local] = spill;
            if (old != 0) spills.Release(old);
        }

        private void SetExpire(SurfaceCellMap.Chunk chunk, int local, float expire)
        {
            chunk.Expire[local] = expire;
            if (expire < chunk.NextEvent) chunk.NextEvent = expire;
        }

        private void MarkDirty(int x, int z)
        {
            for (int i = 0; i < dirtyCount; i++)
            {
                int b = i * 4;
                if (x < dirty[b] - DirtyJoinDistance || x > dirty[b + 2] + DirtyJoinDistance ||
                    z < dirty[b + 1] - DirtyJoinDistance || z > dirty[b + 3] + DirtyJoinDistance) continue;
                if (x < dirty[b]) dirty[b] = x;
                if (z < dirty[b + 1]) dirty[b + 1] = z;
                if (x > dirty[b + 2]) dirty[b + 2] = x;
                if (z > dirty[b + 3]) dirty[b + 3] = z;
                return;
            }
            if (dirtyCount < MaxDirtyRects)
            {
                int b = dirtyCount++ * 4;
                dirty[b] = dirty[b + 2] = x;
                dirty[b + 1] = dirty[b + 3] = z;
                return;
            }
            // Full: grow the first rectangle (rare: changes in many far-apart places in one frame).
            if (x < dirty[0]) dirty[0] = x;
            if (z < dirty[1]) dirty[1] = z;
            if (x > dirty[2]) dirty[2] = x;
            if (z > dirty[3]) dirty[3] = z;
        }

        internal static Vector2 ToXZ(Vector3 v) => new Vector2(v.x, v.z);
    }
}
