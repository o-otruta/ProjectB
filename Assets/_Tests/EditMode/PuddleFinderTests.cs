using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Elements;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Puddle search for the goblin shaman (22.3a4): <see cref="SurfaceSystem.TryFindNearestAny"/> finds the cell of any
    /// kind nearest to a point by walking the active chunks, and <see cref="PuddleFinder"/> answers queued requests a few
    /// per frame, without allocations.
    /// </summary>
    public class PuddleFinderTests
    {
        private ElementConfig cfg;
        private ReactionConfig rc;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        [SetUp]
        public void SetUp()
        {
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            rc.iceSlipChance = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- nearest cell

        [Test]
        public void NearestAny_FindsTheNearestPuddle_OfAnyKind()
        {
            ElementalSystem system = NewSystem();
            SurfaceSystem s = system.Surfaces;
            s.Create(SurfaceType.Water, new Vector3(10f, 0f, 0f), 1f, 30f, ElementOwner.Hero);
            s.Create(SurfaceType.Fire, new Vector3(-4f, 0f, 3f), 0.8f, 30f, ElementOwner.Hero);
            s.Create(SurfaceType.Poison, new Vector3(30f, 0f, 30f), 2f, 30f, ElementOwner.Hero);

            Assert.IsTrue(s.TryFindNearestAny(Vector3.zero, 15f, out Vector3 point, out SurfaceType type));
            Assert.AreEqual(SurfaceType.Fire, type, "The fire 5 m away, not the water 10 m away");
            Assert.Less(Vector3.Distance(point, new Vector3(-4f, 0f, 3f)), 1.2f, $"A cell of the fire: {point}");
            AssertSameAsBruteForce(s, Vector3.zero, 15f, point);

            Assert.IsTrue(s.TryFindNearestAny(new Vector3(9f, 0f, 1f), 15f, out _, out type));
            Assert.AreEqual(SurfaceType.Water, type);
        }

        [Test]
        public void NearestAny_OutsideTheRadius_FindsNothing()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Tar, new Vector3(20f, 0f, 0f), 1f, 30f, ElementOwner.Enemy);

            Assert.IsFalse(system.Surfaces.TryFindNearestAny(Vector3.zero, 15f, out _, out SurfaceType type));
            Assert.AreEqual(SurfaceType.None, type);
            Assert.IsTrue(system.Surfaces.TryFindNearestAny(Vector3.zero, 25f, out _, out type));
            Assert.AreEqual(SurfaceType.Tar, type);
            Assert.IsFalse(NewSystem().Surfaces.TryFindNearestAny(Vector3.zero, 15f, out _, out _), "Empty map");
        }

        [Test]
        public void NearestAny_MatchesABruteForceSearch_OnScatteredPuddles()
        {
            // Puddles across many chunks (8 × 8 m), points on chunk borders and in the open: the chunk walk must give the
            // same distance as reading every cell of the area.
            ElementalSystem system = NewSystem();
            SurfaceSystem s = system.Surfaces;
            var random = new System.Random(2234);
            SurfaceType[] kinds = { SurfaceType.Fire, SurfaceType.Water, SurfaceType.Ice, SurfaceType.Poison, SurfaceType.Tar };
            for (int i = 0; i < 30; i++)
            {
                var at = new Vector3((float)(random.NextDouble() * 60.0 - 30.0), 0f, (float)(random.NextDouble() * 60.0 - 30.0));
                s.Create(kinds[i % kinds.Length], at, 0.3f + (float)random.NextDouble() * 1.2f, 60f,
                    i % 3 == 0 ? ElementOwner.Enemy : ElementOwner.Hero);
            }

            int found = 0;
            for (int i = 0; i < 40; i++)
            {
                var from = new Vector3((float)(random.NextDouble() * 70.0 - 35.0), 0f, (float)(random.NextDouble() * 70.0 - 35.0));
                if (i % 5 == 0) from = new Vector3(Mathf.Round(from.x / 8f) * 8f, 0f, Mathf.Round(from.z / 8f) * 8f);
                bool hit = s.TryFindNearestAny(from, 15f, out Vector3 point, out _);
                float expected = BruteForceNearest(s, from, 15f, out _);
                Assert.AreEqual(!float.IsPositiveInfinity(expected), hit, $"From {from}");
                if (!hit) continue;
                found++;
                Assert.AreEqual(expected, Flat(point - from).magnitude, 0.001f, $"From {from}: nearest cell");
            }
            Assert.Greater(found, 25, "Most points have a puddle in reach");
        }

        [Test]
        public void NearestAny_EnemyOnly_SkipsTheHerosPuddles()
        {
            ElementalSystem system = NewSystem();
            SurfaceSystem s = system.Surfaces;
            s.Create(SurfaceType.Fire, new Vector3(2f, 0f, 0f), 0.6f, 30f, ElementOwner.Hero);
            s.Create(SurfaceType.Tar, new Vector3(-7f, 0f, 0f), 1f, 30f, ElementOwner.Enemy);

            Assert.IsTrue(s.TryFindNearestAny(Vector3.zero, 15f, out _, out SurfaceType any));
            Assert.AreEqual(SurfaceType.Fire, any);
            Assert.IsTrue(s.TryFindNearestAny(Vector3.zero, 15f, out _, out SurfaceType enemy, enemyOnly: true));
            Assert.AreEqual(SurfaceType.Tar, enemy, "Only the enemy oil");
            Assert.IsFalse(s.TryFindNearestAny(Vector3.zero, 5f, out _, out _, enemyOnly: true), "No enemy puddle in 5 m");
        }

        [Test]
        public void Query_PreferEnemy_TakesEnemyPuddlesFirst_ThenAny()
        {
            ElementalSystem system = NewSystem();
            SurfaceSystem s = system.Surfaces;
            s.Create(SurfaceType.Fire, new Vector3(2f, 0f, 0f), 0.6f, 30f, ElementOwner.Hero);
            s.Create(SurfaceType.Tar, new Vector3(-7f, 0f, 0f), 1f, 30f, ElementOwner.Enemy);

            var query = new PuddleQuery { From = Vector3.zero, Radius = 15f, PreferEnemy = true };
            PuddleFinder.Answer(s, query);
            Assert.IsTrue(query.Found);
            Assert.AreEqual(SurfaceType.Tar, query.Type);

            query.Radius = 5f;
            PuddleFinder.Answer(s, query);
            Assert.IsTrue(query.Found, "No enemy puddle in reach: any puddle");
            Assert.AreEqual(SurfaceType.Fire, query.Type);

            query.PreferEnemy = false;
            query.Radius = 15f;
            PuddleFinder.Answer(s, query);
            Assert.AreEqual(SurfaceType.Fire, query.Type, "Off: the nearest of anyone");
            Assert.AreEqual(3, query.Answers);
        }

        // ---------------------------------------------------------------- queue

        [Test]
        public void Finder_AttachesToTheElementalSystem()
        {
            ElementalSystem system = NewSystem();
            Assert.IsNull(system.PuddleFinder);
            var finder = new PuddleFinder(system);
            Assert.AreSame(finder, system.PuddleFinder);
        }

        [Test]
        public void Tick_AnswersTheConfiguredNumberOfQueriesPerFrame_OldestFirst()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Water, new Vector3(3f, 0f, 0f), 1f, 30f, ElementOwner.Hero);
            var finder = new PuddleFinder(system);
            Assert.AreEqual(2, rc.puddleQueriesPerFrame, "Starting budget of the brief");

            var queries = new PuddleQuery[5];
            for (int i = 0; i < queries.Length; i++)
            {
                queries[i] = new PuddleQuery { From = new Vector3(i, 0f, 0f), Radius = 15f };
                Assert.IsTrue(finder.Enqueue(queries[i]));
                Assert.IsTrue(queries[i].Pending);
            }
            Assert.AreEqual(5, finder.QueueLength);

            finder.Tick();
            Assert.IsFalse(queries[0].Pending);
            Assert.IsFalse(queries[1].Pending);
            Assert.IsTrue(queries[2].Pending, "Two per frame");
            Assert.AreEqual(3, finder.QueueLength);
            Assert.IsTrue(queries[0].Found);
            Assert.AreEqual(SurfaceType.Water, queries[0].Type);

            rc.puddleQueriesPerFrame = 3;
            finder.Tick();
            Assert.AreEqual(0, finder.QueueLength, "The budget comes from ReactionConfig");
            Assert.AreEqual(5, finder.TotalAnswered);
            for (int i = 0; i < queries.Length; i++) Assert.AreEqual(1, queries[i].Answers);
        }

        [Test]
        public void Enqueue_KeepsOneEntryPerQuery_AndRefusesPastCapacity()
        {
            ElementalSystem system = NewSystem();
            var finder = new PuddleFinder(system);
            var first = new PuddleQuery { Radius = 15f };
            Assert.IsTrue(finder.Enqueue(first));
            first.From = new Vector3(4f, 0f, 4f);
            Assert.IsTrue(finder.Enqueue(first), "Already waiting: fine");
            Assert.AreEqual(1, finder.QueueLength, "Not queued twice");

            for (int i = 1; i < PuddleFinder.Capacity; i++) Assert.IsTrue(finder.Enqueue(new PuddleQuery()));
            Assert.AreEqual(PuddleFinder.Capacity, finder.QueueLength);
            var late = new PuddleQuery();
            Assert.IsFalse(finder.Enqueue(late), "The 65th waits for a free place");
            Assert.IsFalse(late.Pending);

            Assert.AreEqual(PuddleFinder.Capacity, finder.Process(1000));
            Assert.AreEqual(0, finder.QueueLength);
            Assert.IsFalse(first.Found, "No puddles on the map");
            Assert.IsTrue(finder.Enqueue(late), "Room again");
        }

        [Test]
        public void Answer_WithoutSurfaces_FindsNothing()
        {
            var query = new PuddleQuery { From = Vector3.one, Radius = 15f };
            PuddleFinder.Answer(null, query);
            Assert.IsFalse(query.Found);
            Assert.IsFalse(query.Pending);
            Assert.AreEqual(1, query.Answers);
        }

        [Test]
        public void Searches_AllocateNothing()
        {
            ElementalSystem system = NewSystem();
            SurfaceSystem s = system.Surfaces;
            for (int i = 0; i < 12; i++)
                s.Create(i % 2 == 0 ? SurfaceType.Fire : SurfaceType.Tar, new Vector3(i * 5f - 30f, 0f, (i % 3) * 6f), 1f, 60f,
                    i % 2 == 0 ? ElementOwner.Hero : ElementOwner.Enemy);
            var finder = new PuddleFinder(system);
            var queries = new PuddleQuery[10];
            for (int i = 0; i < queries.Length; i++)
                queries[i] = new PuddleQuery { From = new Vector3(i * 3f - 15f, 0f, 2f), Radius = 15f, PreferEnemy = i % 2 == 0 };

            // Warm-up: first use of the profiler marker and the queue.
            for (int i = 0; i < queries.Length; i++) finder.Enqueue(queries[i]);
            finder.Process(PuddleFinder.Capacity);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int round = 0; round < 5; round++)
            {
                for (int i = 0; i < queries.Length; i++) finder.Enqueue(queries[i]);
                for (int frame = 0; frame < 6; frame++) finder.Tick();
                s.TryFindNearestAny(new Vector3(round, 0f, 0f), 15f, out _, out _);
            }
            int allocations = GcAllocs.End();

            Assert.AreEqual(0, finder.QueueLength);
            Assert.IsTrue(queries[0].Found);
            Assert.AreEqual(0, allocations, $"Puddle searches allocated {allocations} times");
        }

        // ---------------------------------------------------------------- plumbing

        private static void AssertSameAsBruteForce(SurfaceSystem s, Vector3 from, float radius, Vector3 point)
        {
            float expected = BruteForceNearest(s, from, radius, out _);
            Assert.AreEqual(expected, Flat(point - from).magnitude, 0.001f, "Same distance as reading every cell");
        }

        /// <summary>Reads every cell centre within the radius (cells of 0.5 m, centres at ±0.25 + 0.5 k).</summary>
        private static float BruteForceNearest(SurfaceSystem s, Vector3 from, float radius, out SurfaceType type)
        {
            type = SurfaceType.None;
            float best = float.PositiveInfinity;
            float x0 = Mathf.Floor((from.x - radius) * 2f) * 0.5f + 0.25f;
            float z0 = Mathf.Floor((from.z - radius) * 2f) * 0.5f + 0.25f;
            for (float x = x0; x <= from.x + radius + 0.5f; x += 0.5f)
            {
                for (float z = z0; z <= from.z + radius + 0.5f; z += 0.5f)
                {
                    float d = new Vector2(x - from.x, z - from.z).magnitude;
                    if (d >= best || d > radius) continue;
                    if (!s.TryGetNewestAt(new Vector3(x, 0f, z), out SurfaceType found, out _)) continue;
                    best = d;
                    type = found;
                }
            }
            return best;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private ElementalSystem NewSystem()
        {
            var system = new ElementalSystem(cfg, rc, new GameEventBus());
            disposables.Insert(0, system);
            return system;
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
