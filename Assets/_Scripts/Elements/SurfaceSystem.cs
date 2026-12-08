using System;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.Visuals;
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
        public float Potency;
        /// <summary>Id of this surface or cloud state: a new one on every transformation.</summary>
        public int Key;
    }

    /// <summary>Read-only view of one surface (bot avoidance, debug, tests).</summary>
    public readonly struct SurfaceInfo
    {
        public readonly SurfaceType Type;
        public readonly ElementOwner Owner;
        public readonly Vector3 Center;
        public readonly float Radius;
        public readonly float Potency;
        public readonly float Remaining;
        public readonly int Key;

        public SurfaceInfo(SurfaceType type, ElementOwner owner, Vector3 center, float radius, float potency,
            float remaining, int key)
        {
            Type = type;
            Owner = owner;
            Center = center;
            Radius = radius;
            Potency = potency;
            Remaining = remaining;
            Key = key;
        }
    }

    /// <summary>
    /// Sprint 21.7c: puddles on the ground in the spirit of Divinity: Original Sin 2. Round surfaces live in a fixed
    /// array (<see cref="ReactionConfig.maxSurfaces"/>) indexed by a 4 m grid of bit masks, so an enemy or a projectile
    /// finds the surfaces under it without physics queries. Elements touching a surface transform it (fire + water →
    /// steam, frost + water → ice, lightning + water → current, fire + poison → explosion, fire + tar → wildfire);
    /// chains run through <see cref="ReactionQueue"/> with a delay per step and a depth limit. Surfaces of the same
    /// type and owner merge. Hero surfaces affect only enemies (see <see cref="ElementalSystem.PollEnvironment"/>),
    /// enemy surfaces only the hero (this class). Zero allocations after construction.
    /// </summary>
    public sealed class SurfaceSystem : IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new("Elements.Surfaces");
        private static readonly ProfilerMarker ExplosionMarker = new("Elements.Explosion");
        private const int QueueCapacity = 64;
        private const int MaxExplosionHits = 96;
        private const string HeroDamageSource = "reaction_surface";

        private struct Surface
        {
            public bool Active;
            public SurfaceType Type;
            public ElementOwner Owner;
            public Vector2 Center;
            public float Radius;
            public float Potency;
            /// <summary>Potency before the Wildfire boost: what a burning tar passes on, so chains do not compound.</summary>
            public float BasePotency;
            public float Remaining;
            public float ElectrifiedRemaining;
            public float Age;
            public int Key;
            public int GroundFx;
            public float EmitTimer;
            public float HeroSlow;
            public float HeroSlowRefresh;
            public string SourceId;
        }

        private readonly ElementalSystem host;
        private readonly CloudSystem clouds;
        private readonly ReactionConfig rc;
        private readonly GroundFxSystem groundFx;
        private readonly Surface[] surfaces;
        private readonly SurfaceGrid grid = new SurfaceGrid();
        private readonly ReactionQueue queue = new ReactionQueue(QueueCapacity);
        private readonly float[] explosionTimes;
        private readonly Collider[] explosionHits = new Collider[MaxExplosionHits];
        private int explosionHead;
        private int explosionCount;
        private int nextKey;
        private float now;
        private float heroTimer;
        private float heroDamageTimer;
        private bool disposed;

        public int ActiveCount { get; private set; }
        public int Capacity => surfaces.Length;
        public int QueuedSteps => queue.Count;
        public int ExplosionsTotal { get; private set; }

        internal SurfaceSystem(ElementalSystem host, CloudSystem clouds, ReactionConfig config, GroundFxSystem groundFx)
        {
            this.host = host;
            this.clouds = clouds;
            rc = config != null ? config : ReactionConfig.Default;
            this.groundFx = groundFx;
            surfaces = new Surface[Mathf.Clamp(rc.maxSurfaces, 1, SurfaceGrid.MaxSlots)];
            explosionTimes = new float[Mathf.Max(1, rc.explosionsPerSecond)];
        }

        // ── Creating and touching ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Places a surface. Its element first touches what is already there: fire landing on water boils it into
        /// steam and is not placed itself, water landing on fire does the same, frost freezes water, poison or tar
        /// landing in fire explodes or catches fire. A surface of the same type and owner that overlaps enough
        /// merges with it. Returns the surface key, or 0 when nothing was placed.
        /// </summary>
        /// <param name="potency">Damage of one hit of the ability that made it (<c>GetScaledDamage</c>); reactions and statuses scale from it.</param>
        /// <param name="sourceId">Damage source id for the hero's death cause (enemy surfaces).</param>
        /// <param name="heroSlow">Enemy ice: hero speed factor (0 = <see cref="ReactionConfig.enemyIceHeroSlow"/>).</param>
        public int Create(SurfaceType type, Vector3 center, float radius, float duration, ElementOwner owner,
            float potency, string sourceId = null, float heroSlow = 0f, float heroSlowRefresh = 0f)
        {
            if (disposed || type == SurfaceType.None || radius <= 0f || duration <= 0f) return 0;
            Vector2 c = ToXZ(center);
            potency = Mathf.Max(0f, potency);

            if (TouchInternal(SurfaceRules.ElementOf(type), c, radius, owner, potency, 0f, 0, -1)) return 0;

            int slot = FindMergeTarget(type, owner, c, radius);
            if (slot >= 0)
            {
                Merge(slot, c, radius, duration, potency, heroSlow, heroSlowRefresh);
            }
            else
            {
                slot = AllocateSlot();
                ref Surface s = ref surfaces[slot];
                s.Active = true;
                s.Type = type;
                s.Owner = owner;
                s.Center = c;
                s.Radius = radius;
                s.Potency = potency;
                s.BasePotency = potency;
                s.Remaining = duration;
                // Water created under current (a storm, 21.7d) keeps it for the usual time.
                s.ElectrifiedRemaining = type == SurfaceType.ElectrifiedWater ? rc.electrifyDuration : 0f;
                s.Age = 0f;
                s.Key = NextKey();
                s.EmitTimer = 0f;
                s.HeroSlow = heroSlow;
                s.HeroSlowRefresh = heroSlowRefresh;
                s.SourceId = sourceId;
                ActiveCount++;
                grid.Add(slot, c, radius);
                SpawnVisual(slot);
            }

            // Poison or tar landing in fire reacts as if the fire touched it; new water picks up a nearby current.
            if (type == SurfaceType.Poison || type == SurfaceType.Tar) ReactWithFireUnder(slot);
            else if (type == SurfaceType.Water) PickUpCurrent(slot);

            int key = surfaces[slot].Active ? surfaces[slot].Key : 0;
            if (owner == ElementOwner.Enemy)
            {
                // Enemy surfaces act on the hero at once (a Frost Wisp dying next to the hero slows straight away).
                heroTimer = 0f;
                TickHero(0f);
            }
            return key;
        }

        /// <summary>
        /// An element touches every surface and cloud the disc overlaps: fire boils water and melts ice, explodes
        /// poison and sets tar alight; frost freezes water and boils fire into steam; lightning electrifies water and
        /// steam. Nothing happens for pairs without a reaction.
        /// </summary>
        /// <param name="trigger">Damage of the hit that touched; explosions add a share of it.</param>
        /// <returns>True when the touch boiled a surface into steam or melted ice (the touching fire or water is spent).</returns>
        public bool Touch(Element element, Vector3 center, float radius, ElementOwner owner, float potency, float trigger = 0f)
        {
            if (disposed) return false;
            return TouchInternal(element, ToXZ(center), radius, owner, Mathf.Max(0f, potency), Mathf.Max(0f, trigger), 0, -1);
        }

        // ── Queries ───────────────────────────────────────────────────────────────────────────

        /// <summary>Surfaces containing the point, written from <paramref name="start"/>; returns how many were written.</summary>
        public int Query(Vector3 point, EnvironmentContact[] buffer, int start)
        {
            if (ActiveCount == 0 || buffer == null) return 0;
            Vector2 p = ToXZ(point);
            int written = 0;
            ulong mask = grid.MaskAt(p);
            while (mask != 0 && start + written < buffer.Length)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (!s.Active || !SurfaceRules.Contains(s.Center, s.Radius, p)) continue;
                buffer[start + written] = new EnvironmentContact
                {
                    Surface = s.Type,
                    Cloud = CloudType.None,
                    Owner = s.Owner,
                    Potency = s.Potency,
                    Key = s.Key
                };
                written++;
            }
            return written;
        }

        /// <summary>Element of the newest surface under the point.</summary>
        public bool TryGetElementAt(Vector3 point, out Element element, out ElementOwner owner)
        {
            bool found = TryGetNewestAt(point, out SurfaceType type, out owner);
            element = found ? SurfaceRules.ElementOf(type) : Element.None;
            return found;
        }

        /// <summary>The newest surface under the point (projectile imbue, totems, 21.7d).</summary>
        public bool TryGetNewestAt(Vector3 point, out SurfaceType type, out ElementOwner owner)
        {
            type = SurfaceType.None;
            owner = ElementOwner.Hero;
            int slot = NewestSlotAt(ToXZ(point));
            if (slot < 0) return false;
            type = surfaces[slot].Type;
            owner = surfaces[slot].Owner;
            return true;
        }

        /// <summary>True when a surface of this type covers the point (Seismic Hammer topples enemies on ice).</summary>
        public bool HasSurfaceAt(Vector3 point, SurfaceType type)
        {
            if (ActiveCount == 0) return false;
            Vector2 p = ToXZ(point);
            ulong mask = grid.MaskAt(p);
            while (mask != 0)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (s.Active && s.Type == type && SurfaceRules.Contains(s.Center, s.Radius, p)) return true;
            }
            return false;
        }

        /// <summary>
        /// The surface of <paramref name="owner"/> whose edge is closest to <paramref name="from"/>, within
        /// <paramref name="maxDistance"/> of it (totems step onto a nearby puddle, shields knock enemies into one).
        /// </summary>
        public bool TryFindNearest(Vector3 from, float maxDistance, ElementOwner owner, out SurfaceInfo info)
        {
            info = default;
            if (ActiveCount == 0 || maxDistance < 0f) return false;
            Vector2 p = ToXZ(from);
            int best = -1;
            float bestGap = float.MaxValue;
            ulong mask = grid.MaskInArea(p, maxDistance);
            while (mask != 0)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (!s.Active || s.Owner != owner) continue;
                float gap = Mathf.Max(0f, Vector2.Distance(p, s.Center) - s.Radius);
                if (gap > maxDistance || gap >= bestGap) continue;
                bestGap = gap;
                best = slot;
            }
            return best >= 0 && TryGetSurface(best, out info);
        }

        /// <summary>
        /// Elemental Vortex (21.7d): a tornado draws in the newest surface under it. Returns its type, or
        /// <see cref="SurfaceType.None"/> when there is nothing under the point.
        /// </summary>
        public SurfaceType AbsorbAt(Vector3 point, out ElementOwner owner, out float radius)
        {
            owner = ElementOwner.Hero;
            radius = 0f;
            int slot = NewestSlotAt(ToXZ(point));
            if (slot < 0) return SurfaceType.None;
            ref Surface s = ref surfaces[slot];
            SurfaceType type = s.Type;
            owner = s.Owner;
            radius = s.Radius;
            Remove(slot);
            return type;
        }

        /// <summary>
        /// Frost that spares fire (Ice Aura, 21.7d): water and electrified water under the disc freeze into ice, the
        /// "Ice" reaction. Fire surfaces stay: the aura must not put out the fire around the hero.
        /// </summary>
        public int FreezeWater(Vector3 center, float radius, ElementOwner owner, float potency)
        {
            if (disposed || ActiveCount == 0 || radius <= 0f) return 0;
            Vector2 c = ToXZ(center);
            int frozen = 0;
            ulong mask = grid.MaskInArea(c, radius);
            while (mask != 0)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (!s.Active || (s.Type != SurfaceType.Water && s.Type != SurfaceType.ElectrifiedWater)) continue;
                if (!SurfaceRules.Touches(c, radius, s.Center, s.Radius)) continue;
                ApplyChange(slot, SurfaceChange.Freeze, owner, Mathf.Max(0f, potency), 0f, 0);
                frozen++;
            }
            return frozen;
        }

        private int NewestSlotAt(Vector2 p)
        {
            if (ActiveCount == 0) return -1;
            int best = -1;
            float youngest = float.MaxValue;
            ulong mask = grid.MaskAt(p);
            while (mask != 0)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (!s.Active || s.Age >= youngest || !SurfaceRules.Contains(s.Center, s.Radius, p)) continue;
                youngest = s.Age;
                best = slot;
            }
            return best;
        }

        public bool TryGetSurface(int slot, out SurfaceInfo info)
        {
            if (slot < 0 || slot >= surfaces.Length || !surfaces[slot].Active)
            {
                info = default;
                return false;
            }
            ref Surface s = ref surfaces[slot];
            info = new SurfaceInfo(s.Type, s.Owner, new Vector3(s.Center.x, 0f, s.Center.y), s.Radius, s.Potency,
                s.Remaining, s.Key);
            return true;
        }

        /// <summary>Slot of the surface with this key, or −1.</summary>
        public int FindByKey(int key)
        {
            if (key == 0) return -1;
            for (int i = 0; i < surfaces.Length; i++)
            {
                if (surfaces[i].Active && surfaces[i].Key == key) return i;
            }
            return -1;
        }

        public int CountOf(SurfaceType type, ElementOwner? owner = null)
        {
            int count = 0;
            for (int i = 0; i < surfaces.Length; i++)
            {
                ref Surface s = ref surfaces[i];
                if (s.Active && s.Type == type && (owner == null || s.Owner == owner.Value)) count++;
            }
            return count;
        }

        // ── Frame ─────────────────────────────────────────────────────────────────────────────

        public void Tick(float deltaTime)
        {
            if (disposed || deltaTime <= 0f) return;
            using var sample = TickMarker.Auto();
            now += deltaTime;
            if (queue.Count > 0) ProcessQueue();
            if (ActiveCount == 0) return;

            for (int slot = 0; slot < surfaces.Length; slot++)
            {
                ref Surface s = ref surfaces[slot];
                if (!s.Active) continue;
                s.Age += deltaTime;
                s.Remaining -= deltaTime;
                if (s.Remaining <= 0f)
                {
                    Remove(slot);
                    continue;
                }

                if (s.Type == SurfaceType.ElectrifiedWater)
                {
                    s.ElectrifiedRemaining -= deltaTime;
                    // The current runs out: plain water again.
                    if (s.ElectrifiedRemaining <= 0f) Retype(slot, SurfaceType.Water, s.Owner, s.Potency, -1f);
                }

                float emitInterval = EmitInterval(s.Type);
                if (emitInterval > 0f)
                {
                    s.EmitTimer -= deltaTime;
                    if (s.EmitTimer <= 0f)
                    {
                        s.EmitTimer = emitInterval;
                        groundFx?.EmitBubble(s.GroundFx);
                    }
                }
            }

            TickHero(deltaTime);
        }

        /// <summary>Removes every surface and pending chain step.</summary>
        public void Clear()
        {
            for (int slot = 0; slot < surfaces.Length; slot++)
            {
                if (surfaces[slot].Active) Remove(slot);
            }
            queue.Clear();
        }

        /// <summary>Removes one side's surfaces (a wave jump or a revive clears the enemy hazards).</summary>
        public void ClearOwner(ElementOwner owner)
        {
            for (int slot = 0; slot < surfaces.Length; slot++)
            {
                if (surfaces[slot].Active && surfaces[slot].Owner == owner) Remove(slot);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            Clear();
            disposed = true;
        }

        // ── Transformations ───────────────────────────────────────────────────────────────────

        /// <returns>True when a touched surface boiled or melted (a new surface of that element is not placed).</returns>
        private bool TouchInternal(Element element, Vector2 center, float radius, ElementOwner owner, float potency,
            float trigger, int depth, int excludeSlot)
        {
            if (element == Element.None || radius <= 0f || depth > rc.maxChainDepth) return false;
            bool consumed = false;

            if (ActiveCount > 0)
            {
                ulong mask = grid.MaskInArea(center, radius);
                while (mask != 0)
                {
                    int slot = SurfaceGrid.LowestBit(mask);
                    mask &= mask - 1;
                    if (slot == excludeSlot) continue;
                    ref Surface s = ref surfaces[slot];
                    if (!s.Active || !SurfaceRules.Touches(center, radius, s.Center, s.Radius)) continue;

                    SurfaceChange change = SurfaceRules.Resolve(s.Type, element);
                    if (change == SurfaceChange.None) continue;
                    if (SurfaceRules.ConsumesNewSurface(change)) consumed = true;
                    ApplyChange(slot, change, owner, potency, trigger, depth);
                }
            }

            clouds.Touch(element, center, radius, owner, potency);
            return consumed;
        }

        private void ApplyChange(int slot, SurfaceChange change, ElementOwner owner, float potency, float trigger, int depth)
        {
            ref Surface s = ref surfaces[slot];
            switch (change)
            {
                case SurfaceChange.Steam:
                    ToSteam(slot, owner, potency);
                    break;
                case SurfaceChange.Thaw:
                    Retype(slot, SurfaceType.Water, SurfaceRules.Combine(s.Owner, owner), Mathf.Max(s.Potency, potency), -1f);
                    Record(ReactionId.Thaw, slot);
                    break;
                case SurfaceChange.Freeze:
                    Retype(slot, SurfaceType.Ice, SurfaceRules.Combine(s.Owner, owner), Mathf.Max(s.Potency, potency), -1f);
                    Record(ReactionId.Ice, slot);
                    break;
                case SurfaceChange.Electrify:
                    Electrify(slot, owner, potency, depth);
                    break;
                case SurfaceChange.Explode:
                    if (!queue.Contains(ReactionStepKind.Explode, slot, s.Key))
                    {
                        Enqueue(ReactionStepKind.Explode, slot, depth == 0 ? 0f : rc.explosionChainDelay, depth, owner,
                            potency, trigger);
                    }
                    break;
                case SurfaceChange.Wildfire:
                    Ignite(slot, owner, potency, depth);
                    break;
            }
        }

        /// <summary>Fire and water: the surface is gone, a steam cloud of the same size takes its place.</summary>
        private void ToSteam(int slot, ElementOwner owner, float potency)
        {
            ref Surface s = ref surfaces[slot];
            CloudType cloud = s.Type == SurfaceType.ElectrifiedWater ? CloudType.ElectrifiedSteam : CloudType.Steam;
            Vector2 center = s.Center;
            float radius = s.Radius;
            ElementOwner result = SurfaceRules.Combine(s.Owner, owner);
            float strength = Mathf.Max(s.Potency, potency);
            Remove(slot);
            clouds.Create(cloud, center, radius, rc.steamDuration, result, strength);
            host?.RecordReaction(ReactionId.Steam, new Vector3(center.x, 0f, center.y), radius);
        }

        private void Electrify(int slot, ElementOwner owner, float potency, int depth)
        {
            ref Surface s = ref surfaces[slot];
            ElementOwner result = SurfaceRules.Combine(s.Owner, owner);
            float strength = Mathf.Max(s.Potency, potency);
            if (s.Type == SurfaceType.ElectrifiedWater)
            {
                // Already under current: the current lasts longer, no new reaction.
                s.ElectrifiedRemaining = Mathf.Max(s.ElectrifiedRemaining, rc.electrifyDuration);
                s.Owner = result;
                s.Potency = strength;
                s.BasePotency = strength;
                return;
            }

            Retype(slot, SurfaceType.ElectrifiedWater, result, strength, -1f);
            surfaces[slot].ElectrifiedRemaining = rc.electrifyDuration;
            Record(ReactionId.Electrify, slot);
            if (depth < rc.electrifySteps)
            {
                EnqueueTouching(slot, SurfaceType.Water, ReactionStepKind.Electrify, rc.electrifyStepDelay, depth + 1,
                    result, strength, 0f);
            }
        }

        /// <summary>
        /// Wildfire: the tar burns longer and hotter than plain fire and sets touching tar alight. The chain carries
        /// the potency before the boost: every tar in it burns at ×<see cref="ReactionConfig.wildfirePotencyMultiplier"/>,
        /// not ×1.5 per step.
        /// </summary>
        private void Ignite(int slot, ElementOwner owner, float potency, int depth)
        {
            ref Surface s = ref surfaces[slot];
            ElementOwner result = SurfaceRules.Combine(s.Owner, owner);
            float basePotency = Mathf.Max(s.Potency, potency);
            float remaining = Mathf.Max(rc.wildfireMinDuration, s.Remaining * rc.wildfireDurationMultiplier);
            Retype(slot, SurfaceType.Fire, result, basePotency * rc.wildfirePotencyMultiplier, remaining);
            surfaces[slot].BasePotency = basePotency;
            Record(ReactionId.Wildfire, slot);
            EnqueueTouching(slot, SurfaceType.Tar, ReactionStepKind.Ignite, rc.wildfireChainDelay, depth + 1, result,
                basePotency, 0f);
        }

        private bool ExecuteExplosion(in ReactionStep step)
        {
            ref Surface s = ref surfaces[step.Slot];
            if (!s.Active || s.Key != step.Generation || s.Type != SurfaceType.Poison) return true;
            if (!TryConsumeExplosionBudget()) return false;
            using var sample = ExplosionMarker.Auto();

            ElementOwner owner = SurfaceRules.Combine(s.Owner, step.Owner);
            float potency = Mathf.Max(s.Potency, step.Potency);
            Vector2 c = s.Center;
            float radius = s.Radius + rc.explosionExtraRadius;
            int damage = Mathf.Max(1, Mathf.RoundToInt(potency * rc.explosionPotencyMultiplier +
                                                        step.Trigger * rc.explosionTriggerMultiplier));

            // The puddle burns on as fire, so the chain below cannot set it off again.
            Retype(step.Slot, SurfaceType.Fire, owner, potency, rc.explosionFireDuration);
            ExplosionsTotal++;

            Vector3 center = new Vector3(c.x, 0f, c.y);
            DealExplosion(center, radius, damage, owner);
            host?.RecordReaction(ReactionId.Explosion, center, radius);

            // Fire reaches what the blast touches: poison explodes next, tar catches fire, water boils, ice melts.
            TouchInternal(Element.Fire, c, radius, owner, potency, 0f, step.Depth + 1, step.Slot);
            return true;
        }

        private void DealExplosion(Vector3 center, float radius, int damage, ElementOwner owner)
        {
            if (owner == ElementOwner.Enemy)
            {
                HeroHealth hero = host != null ? host.Hero : null;
                if (hero == null || hero.IsDead) return;
                Vector3 delta = hero.transform.position - center;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radius * radius) hero.TakeDamage(damage, ReactionIds.DamageSourceId(ReactionId.Explosion));
                return;
            }

            int found = Physics.OverlapSphereNonAlloc(center, radius, explosionHits, host != null ? host.EnemyMask : 1 << 8);
            int total = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = explosionHits[i];
                explosionHits[i] = null;
                if (col == null) continue;
                if (!col.TryGetComponent(out EnemyBase enemy)) enemy = col.GetComponentInParent<EnemyBase>();
                if (enemy == null || enemy.IsDead) continue;
                total += enemy.TakeDamageFrom(damage, false, center, isAoE: true, knockbackScale: rc.explosionKnockback,
                    element: Element.Fire, elementSource: ElementSource.Reaction);
            }
            host?.RecordReactionDamage(ReactionId.Explosion, total);
        }

        /// <summary>A new poison or tar surface landed in fire.</summary>
        private void ReactWithFireUnder(int slot)
        {
            ref Surface s = ref surfaces[slot];
            if (!s.Active) return;
            ulong mask = grid.MaskInArea(s.Center, s.Radius);
            while (mask != 0)
            {
                int other = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                if (other == slot) continue;
                ref Surface fire = ref surfaces[other];
                if (!fire.Active || fire.Type != SurfaceType.Fire ||
                    !SurfaceRules.Touches(s.Center, s.Radius, fire.Center, fire.Radius)) continue;

                ApplyChange(slot, s.Type == SurfaceType.Poison ? SurfaceChange.Explode : SurfaceChange.Wildfire,
                    fire.Owner, fire.BasePotency, 0f, 0);
                return;
            }
        }

        /// <summary>New water touching water under current is electrified too.</summary>
        private void PickUpCurrent(int slot)
        {
            ref Surface s = ref surfaces[slot];
            if (!s.Active || s.Type != SurfaceType.Water) return;
            ulong mask = grid.MaskInArea(s.Center, s.Radius);
            while (mask != 0)
            {
                int other = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                if (other == slot) continue;
                ref Surface current = ref surfaces[other];
                if (!current.Active || current.Type != SurfaceType.ElectrifiedWater ||
                    !SurfaceRules.Touches(s.Center, s.Radius, current.Center, current.Radius)) continue;

                // The new puddle joins at the end of the chain: it does not pass the current further.
                Electrify(slot, current.Owner, current.Potency, rc.electrifySteps);
                return;
            }
        }

        // ── Queue ─────────────────────────────────────────────────────────────────────────────

        private void ProcessQueue()
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (i >= queue.Count) continue;
                ReactionStep step = queue.Get(i);
                if (step.Due > now) continue;

                bool done;
                switch (step.Kind)
                {
                    case ReactionStepKind.Explode:
                        done = ExecuteExplosion(in step);
                        break;
                    case ReactionStepKind.Ignite:
                        done = true;
                        if (IsCurrent(in step, SurfaceType.Tar)) Ignite(step.Slot, step.Owner, step.Potency, step.Depth);
                        break;
                    default:
                        done = true;
                        if (IsCurrent(in step, SurfaceType.Water)) Electrify(step.Slot, step.Owner, step.Potency, step.Depth);
                        break;
                }
                if (done) RemoveStep(in step);
            }
        }

        private void RemoveStep(in ReactionStep step)
        {
            // Executing a step may have appended or moved others: find it again by identity.
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                ReactionStep queued = queue.Get(i);
                if (queued.Kind == step.Kind && queued.Slot == step.Slot && queued.Generation == step.Generation &&
                    queued.Depth == step.Depth)
                {
                    queue.RemoveAt(i);
                    return;
                }
            }
        }

        private bool IsCurrent(in ReactionStep step, SurfaceType expected)
        {
            ref Surface s = ref surfaces[step.Slot];
            return s.Active && s.Key == step.Generation && s.Type == expected;
        }

        private void Enqueue(ReactionStepKind kind, int slot, float delay, int depth, ElementOwner owner, float potency,
            float trigger)
        {
            queue.TryEnqueue(new ReactionStep
            {
                Kind = kind,
                Slot = slot,
                Generation = surfaces[slot].Key,
                Due = now + Mathf.Max(0f, delay),
                Depth = depth,
                Owner = owner,
                Potency = potency,
                Trigger = trigger
            });
        }

        /// <summary>Queues a chain step for every surface of <paramref name="type"/> touching the one in <paramref name="slot"/>.</summary>
        private void EnqueueTouching(int slot, SurfaceType type, ReactionStepKind kind, float delay, int depth,
            ElementOwner owner, float potency, float trigger)
        {
            if (depth > rc.maxChainDepth) return;
            ref Surface s = ref surfaces[slot];
            ulong mask = grid.MaskInArea(s.Center, s.Radius);
            while (mask != 0)
            {
                int other = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                if (other == slot) continue;
                ref Surface t = ref surfaces[other];
                if (!t.Active || t.Type != type || !SurfaceRules.Touches(s.Center, s.Radius, t.Center, t.Radius)) continue;
                if (queue.Contains(kind, other, t.Key)) continue;
                Enqueue(kind, other, delay, depth, owner, potency, trigger);
            }
        }

        private bool TryConsumeExplosionBudget()
        {
            int capacity = explosionTimes.Length;
            if (explosionCount >= capacity && now - explosionTimes[explosionHead] < 1f) return false;
            explosionTimes[explosionHead] = now;
            explosionHead = (explosionHead + 1) % capacity;
            if (explosionCount < capacity) explosionCount++;
            return true;
        }

        // ── Slots, merging, eviction ──────────────────────────────────────────────────────────

        private int FindMergeTarget(SurfaceType type, ElementOwner owner, Vector2 center, float radius)
        {
            if (ActiveCount == 0) return -1;
            int best = -1;
            float bestOverlap = rc.mergeOverlap;
            ulong mask = grid.MaskInArea(center, radius);
            while (mask != 0)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (!s.Active || s.Type != type || s.Owner != owner) continue;
                float overlap = SurfaceRules.OverlapFraction(center, radius, s.Center, s.Radius);
                if (overlap >= bestOverlap && overlap > 0f)
                {
                    bestOverlap = overlap;
                    best = slot;
                }
            }
            return best;
        }

        private void Merge(int slot, Vector2 center, float radius, float duration, float potency, float heroSlow,
            float heroSlowRefresh)
        {
            ref Surface s = ref surfaces[slot];
            grid.Remove(slot, s.Center, s.Radius);
            float overlapArea = SurfaceRules.OverlapArea(s.Center, s.Radius, center, radius);
            s.Center = SurfaceRules.MergedCenter(s.Center, s.Radius, center, radius);
            s.Radius = SurfaceRules.MergedRadius(s.Radius, radius, overlapArea, rc.mergeMaxGrowth);
            s.Remaining = Mathf.Max(s.Remaining, duration);
            s.Potency = Mathf.Max(s.Potency, potency);
            s.BasePotency = Mathf.Max(s.BasePotency, potency);
            if (heroSlow > 0f) s.HeroSlow = s.HeroSlow > 0f ? Mathf.Min(s.HeroSlow, heroSlow) : heroSlow;
            if (heroSlowRefresh > 0f) s.HeroSlowRefresh = Mathf.Max(s.HeroSlowRefresh, heroSlowRefresh);
            grid.Add(slot, s.Center, s.Radius);
            ResizeVisual(slot);
        }

        /// <summary>A free slot; when all are taken, the oldest hero surface (or the oldest of all) goes out.</summary>
        private int AllocateSlot()
        {
            for (int i = 0; i < surfaces.Length; i++)
            {
                if (!surfaces[i].Active) return i;
            }

            int oldestHero = -1;
            int oldest = 0;
            for (int i = 0; i < surfaces.Length; i++)
            {
                ref Surface s = ref surfaces[i];
                if (s.Age > surfaces[oldest].Age) oldest = i;
                if (s.Owner == ElementOwner.Hero && (oldestHero < 0 || s.Age > surfaces[oldestHero].Age)) oldestHero = i;
            }
            int victim = oldestHero >= 0 ? oldestHero : oldest;
            Remove(victim);
            return victim;
        }

        private void Retype(int slot, SurfaceType type, ElementOwner owner, float potency, float remaining)
        {
            ref Surface s = ref surfaces[slot];
            s.Type = type;
            s.Owner = owner;
            s.Potency = potency;
            s.BasePotency = potency;
            if (remaining >= 0f) s.Remaining = remaining;
            if (type != SurfaceType.ElectrifiedWater) s.ElectrifiedRemaining = 0f;
            if (type != SurfaceType.Ice)
            {
                s.HeroSlow = 0f;
                s.HeroSlowRefresh = 0f;
            }
            s.Key = NextKey();
            s.EmitTimer = 0f;
            RestyleVisual(slot);
        }

        private void Remove(int slot)
        {
            ref Surface s = ref surfaces[slot];
            if (!s.Active) return;
            grid.Remove(slot, s.Center, s.Radius);
            if (groundFx != null && s.GroundFx != 0) groundFx.Release(ref s.GroundFx);
            s = default;
            ActiveCount--;
        }

        private void Record(ReactionId reaction, int slot)
        {
            ref Surface s = ref surfaces[slot];
            host?.RecordReaction(reaction, new Vector3(s.Center.x, 0f, s.Center.y), s.Radius);
        }

        private int NextKey()
        {
            // Even keys for surfaces, odd for clouds (see CloudSystem).
            nextKey = nextKey >= int.MaxValue - 2 ? 2 : nextKey + 2;
            return nextKey;
        }

        // ── Hero ──────────────────────────────────────────────────────────────────────────────

        /// <summary>Enemy ice and tar slow the hero, enemy fire, poison and current hurt (potency per hit).</summary>
        private void TickHero(float deltaTime)
        {
            heroTimer -= deltaTime;
            heroDamageTimer -= deltaTime;
            if (heroTimer > 0f) return;
            heroTimer = rc.heroTickInterval;

            HeroHealth hero = host != null ? host.Hero : null;
            if (hero == null || hero.IsDead || ActiveCount == 0) return;

            Vector2 p = ToXZ(hero.transform.position);
            bool damaged = false;
            ulong mask = grid.MaskAt(p);
            while (mask != 0)
            {
                int slot = SurfaceGrid.LowestBit(mask);
                mask &= mask - 1;
                ref Surface s = ref surfaces[slot];
                if (!s.Active || s.Owner != ElementOwner.Enemy || !SurfaceRules.Contains(s.Center, s.Radius, p)) continue;

                switch (s.Type)
                {
                    case SurfaceType.Ice:
                        host.SlowHero(s.HeroSlow > 0f ? s.HeroSlow : rc.enemyIceHeroSlow,
                            s.HeroSlowRefresh > 0f ? s.HeroSlowRefresh : rc.heroSlowRefresh);
                        break;
                    case SurfaceType.Tar:
                        host.SlowHero(rc.enemyTarHeroSlow, rc.heroSlowRefresh);
                        break;
                    case SurfaceType.Fire:
                    case SurfaceType.Poison:
                    case SurfaceType.ElectrifiedWater:
                        int damage = Mathf.RoundToInt(s.Potency);
                        if (!damaged && heroDamageTimer <= 0f && damage > 0)
                        {
                            hero.TakeDamage(damage, !string.IsNullOrEmpty(s.SourceId) ? s.SourceId : HeroDamageSource);
                            damaged = true;
                        }
                        break;
                }
            }
            if (damaged) heroDamageTimer = rc.heroDamageInterval;
        }

        // ── Look ──────────────────────────────────────────────────────────────────────────────

        private static float EmitInterval(SurfaceType type) => type switch
        {
            SurfaceType.Poison => 0.4f,
            SurfaceType.Fire => 0.22f,
            SurfaceType.ElectrifiedWater => 0.3f,
            SurfaceType.Tar => 0.9f,
            _ => 0f
        };

        public static GroundFxPalette PaletteFor(SurfaceType type, ElementOwner owner)
        {
            // Red is kept for danger: every enemy surface wears it.
            if (owner == ElementOwner.Enemy) return type == SurfaceType.Ice ? GroundFxPalette.FrostDanger : GroundFxPalette.Danger;
            return type switch
            {
                SurfaceType.Fire => GroundFxPalette.FireSurface,
                SurfaceType.Water => GroundFxPalette.Water,
                SurfaceType.Ice => GroundFxPalette.IceSurface,
                SurfaceType.ElectrifiedWater => GroundFxPalette.ElectrifiedWater,
                SurfaceType.Poison => GroundFxPalette.Poison,
                SurfaceType.Tar => GroundFxPalette.Tar,
                _ => GroundFxPalette.Arcane
            };
        }

        public static GroundFxMotion MotionFor(SurfaceType type, ElementOwner owner)
        {
            if (type == SurfaceType.ElectrifiedWater) return GroundFxMotion.Electric;
            // Enemy ice keeps the look of the Frost Wisp zone it replaced.
            return owner == ElementOwner.Enemy && type == SurfaceType.Ice ? GroundFxMotion.Puddle : GroundFxMotion.SoftPuddle;
        }

        private void SpawnVisual(int slot)
        {
            if (groundFx == null) return;
            ref Surface s = ref surfaces[slot];
            s.GroundFx = groundFx.Spawn(new GroundFxRequest(null, new Vector3(s.Center.x, 0f, s.Center.y), s.Radius,
                PaletteFor(s.Type, s.Owner), MotionFor(s.Type, s.Owner), s.Remaining));
        }

        private void RestyleVisual(int slot)
        {
            if (groundFx == null) return;
            ref Surface s = ref surfaces[slot];
            if (s.GroundFx == 0)
            {
                SpawnVisual(slot);
                return;
            }
            groundFx.SetStyle(s.GroundFx, PaletteFor(s.Type, s.Owner), MotionFor(s.Type, s.Owner));
            groundFx.SetRemaining(s.GroundFx, s.Remaining);
        }

        private void ResizeVisual(int slot)
        {
            if (groundFx == null) return;
            ref Surface s = ref surfaces[slot];
            if (s.GroundFx == 0)
            {
                SpawnVisual(slot);
                return;
            }
            groundFx.Update(s.GroundFx, new Vector3(s.Center.x, 0f, s.Center.y), s.Radius);
            groundFx.SetRemaining(s.GroundFx, s.Remaining);
        }

        internal static Vector2 ToXZ(Vector3 v) => new Vector2(v.x, v.z);
    }

    /// <summary>
    /// Uniform grid of 4 m cells over the arena; each cell keeps a bit mask of the surface slots overlapping it.
    /// Points outside fall into the border cells, so lookups stay correct (the exact distance check follows).
    /// </summary>
    internal sealed class SurfaceGrid
    {
        public const int MaxSlots = 64;
        public const float CellSize = 4f;
        private const int Cells = 136;
        private const float Origin = -Cells * CellSize * 0.5f;

        private readonly ulong[] masks = new ulong[Cells * Cells];

        public void Add(int slot, Vector2 center, float radius) => Set(slot, center, radius, true);

        public void Remove(int slot, Vector2 center, float radius) => Set(slot, center, radius, false);

        public ulong MaskAt(Vector2 point) => masks[Cell(point.y) * Cells + Cell(point.x)];

        /// <summary>Union of the masks of every cell the square around the disc covers.</summary>
        public ulong MaskInArea(Vector2 center, float radius)
        {
            int x0 = Cell(center.x - radius), x1 = Cell(center.x + radius);
            int z0 = Cell(center.y - radius), z1 = Cell(center.y + radius);
            ulong mask = 0;
            for (int z = z0; z <= z1; z++)
            {
                int row = z * Cells;
                for (int x = x0; x <= x1; x++) mask |= masks[row + x];
            }
            return mask;
        }

        public static int LowestBit(ulong mask)
        {
            int index = 0;
            if ((mask & 0xFFFFFFFFUL) == 0) { index += 32; mask >>= 32; }
            if ((mask & 0xFFFFUL) == 0) { index += 16; mask >>= 16; }
            if ((mask & 0xFFUL) == 0) { index += 8; mask >>= 8; }
            if ((mask & 0xFUL) == 0) { index += 4; mask >>= 4; }
            if ((mask & 0x3UL) == 0) { index += 2; mask >>= 2; }
            if ((mask & 0x1UL) == 0) index += 1;
            return index;
        }

        private void Set(int slot, Vector2 center, float radius, bool add)
        {
            ulong bit = 1UL << slot;
            int x0 = Cell(center.x - radius), x1 = Cell(center.x + radius);
            int z0 = Cell(center.y - radius), z1 = Cell(center.y + radius);
            for (int z = z0; z <= z1; z++)
            {
                int row = z * Cells;
                for (int x = x0; x <= x1; x++)
                {
                    if (add) masks[row + x] |= bit;
                    else masks[row + x] &= ~bit;
                }
            }
        }

        private static int Cell(float value)
        {
            int cell = Mathf.FloorToInt((value - Origin) / CellSize);
            return cell < 0 ? 0 : cell >= Cells ? Cells - 1 : cell;
        }
    }
}
