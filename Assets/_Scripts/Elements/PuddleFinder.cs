using Unity.Profiling;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Elements
{
    /// <summary>
    /// One enemy's request for the nearest puddle (<see cref="PuddleFinder"/>). The enemy keeps one for its whole life
    /// and reads the answer when <see cref="Pending"/> drops: nothing is allocated per search.
    /// </summary>
    public sealed class PuddleQuery
    {
        /// <summary>Where to look from (the enemy, or the hero when the enemy lost it).</summary>
        public Vector3 From;
        public float Radius;
        /// <summary>Enemy puddles first, any puddle when there is none in reach.</summary>
        public bool PreferEnemy;

        /// <summary>Waiting in the queue; the answer fields are stale while it is set.</summary>
        public bool Pending { get; internal set; }
        /// <summary>Times this query was answered (tests and the shaman tell a fresh answer by it).</summary>
        public int Answers { get; internal set; }
        public bool Found { get; internal set; }
        /// <summary>Centre of the nearest puddle cell (y of <see cref="From"/>).</summary>
        public Vector3 Point { get; internal set; }
        public SurfaceType Type { get; internal set; }
    }

    /// <summary>
    /// Plan 22.3a4: answers "where is the nearest puddle" for enemies that walk to one (the goblin shaman). Requests wait
    /// in a ring of <see cref="Capacity"/> and are answered a few per frame (<see cref="ReactionConfig.puddleQueriesPerFrame"/>),
    /// so ten shamans that look at once cost two searches a frame, not ten. A search walks the active chunks of the
    /// surface map and reads the cells of the one or two nearest (<see cref="SurfaceSystem.TryFindNearestAny"/>).
    /// No allocations after construction. Registered in every mode; behind the menu nobody asks.
    /// </summary>
    public sealed class PuddleFinder : ITickable
    {
        public const int Capacity = 64;

        private static readonly ProfilerMarker QueryMarker = new ProfilerMarker("PuddleFinder.Query");

        private readonly ElementalSystem elemental;
        private readonly PuddleQuery[] ring = new PuddleQuery[Capacity];
        private int head;

        /// <summary>Requests waiting for an answer.</summary>
        public int QueueLength { get; private set; }

        /// <summary>Searches answered since the start of the run (the cost of the shamans in tests and the DEV probe).</summary>
        public int TotalAnswered { get; private set; }

        [Inject]
        public PuddleFinder(ElementalSystem elemental)
        {
            this.elemental = elemental;
            elemental?.AttachPuddleFinder(this);
        }

        /// <summary>
        /// Puts <paramref name="query"/> in the queue. A query that already waits keeps its place (its fields are read
        /// when it is answered, so a moved <see cref="PuddleQuery.From"/> is still taken into account). False when the
        /// queue is full: the caller asks again later.
        /// </summary>
        public bool Enqueue(PuddleQuery query)
        {
            if (query == null) return false;
            if (query.Pending) return true;
            if (QueueLength >= Capacity) return false;
            ring[(head + QueueLength) % Capacity] = query;
            QueueLength++;
            query.Pending = true;
            return true;
        }

        /// <summary>Answers up to <paramref name="max"/> waiting queries, oldest first; returns how many.</summary>
        public int Process(int max)
        {
            int done = 0;
            SurfaceSystem surfaces = elemental != null ? elemental.Surfaces : null;
            while (done < max && QueueLength > 0)
            {
                PuddleQuery query = ring[head];
                ring[head] = null;
                head = (head + 1) % Capacity;
                QueueLength--;
                Answer(surfaces, query);
                done++;
            }
            TotalAnswered += done;
            return done;
        }

        public void Tick()
        {
            if (QueueLength == 0) return;
            ReactionConfig cfg = elemental != null ? elemental.ReactionConfig : null;
            Process(cfg != null ? Mathf.Max(1, cfg.puddleQueriesPerFrame) : 2);
        }

        /// <summary>Answers one query now (also the path without a finder, in tests).</summary>
        public static void Answer(SurfaceSystem surfaces, PuddleQuery query)
        {
            if (query == null) return;
            using (QueryMarker.Auto())
            {
                Vector3 point = default;
                SurfaceType type = SurfaceType.None;
                bool found = surfaces != null
                             && ((query.PreferEnemy
                                  && surfaces.TryFindNearestAny(query.From, query.Radius, out point, out type, true))
                                 || surfaces.TryFindNearestAny(query.From, query.Radius, out point, out type));
                query.Found = found;
                query.Point = found ? point : query.From;
                query.Type = found ? type : SurfaceType.None;
                query.Pending = false;
                query.Answers++;
            }
        }
    }
}
