using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Poison canals of the swamp (22.5a4): the layout and where its liquid lies (the floor's running-bond tiles and
    /// the bridge decks), the enemies' obstacle grid and their way round by the bridges, the hero who falls in and dies
    /// (only Second Wind saves), the steering bot that keeps off them, and puddles that are not spilled over them.
    /// </summary>
    public sealed class CanalTests
    {
        private const int Seed = 12345;
        private const string SwampArenaPath = "Assets/Resources/Maps/ArenaConfig_Swamp.asset";
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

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

        // ---------------------------------------------------------------- layout

        [Test]
        public void SwampArena_HasCanals_ABridgeModelWithRails_AndACanalFloor()
        {
            ArenaConfig arena = SwampArena();
            Assert.IsTrue(arena.Canals.Enabled, "the swamp has poison canals");
            GameObject bridge = arena.Canals.BridgePrefab;
            Assert.IsNotNull(bridge, "bridge prefab");
            int obstacles = LayerMask.NameToLayer("Obstacles");
            var rails = bridge.GetComponentsInChildren<CapsuleCollider>();
            Assert.AreEqual(2, rails.Length, "two seamless rounded rails");
            foreach (CapsuleCollider rail in rails)
            {
                Assert.AreEqual(obstacles, rail.gameObject.layer, "rails block the hero and enemies");
                Assert.IsFalse(rail.isTrigger);
                Assert.AreEqual(2, rail.direction, "horizontal Z-aligned capsule rail");
            }

            Assert.IsNotNull(arena.FloorMaterial, "swamp floor");
            Assert.IsTrue(arena.FloorMaterial.IsKeywordEnabled("_GROUND_CANALS"), "the floor draws the canals");
        }

        [Test]
        public void Generate_IsDeterministic_KeepsTheCentreDry_AndCrossesEachLegByBridges()
        {
            CanalSettings settings = SwampArena().Canals;
            CanalLayout a = Layout();
            CanalLayout b = Layout();
            CollectionAssert.AreEqual(a.Squares, b.Squares, "one seed, one layout");
            Assert.Greater(a.Legs.Count, 20, "the swamp is crossed by many canals");
            Assert.Greater(a.Bridges.Count, a.Legs.Count / 2, "and as many bridges");
            Assert.IsFalse(a.NearCanal(0f, 0f, settings.SafeRadius), "the hero starts away from every canal");

            foreach (CanalBridge bridge in a.Bridges)
            {
                RectInt leg = LegOf(a, bridge);
                Assert.AreNotEqual(default(RectInt), leg, $"bridge {bridge.Rect} lies in a leg");
                bool legAlongX = leg.width > leg.height;
                Assert.AreEqual(!legAlongX, bridge.AlongX, "a bridge is walked across its canal");
                Assert.AreEqual(legAlongX ? leg.height : leg.width, bridge.Span, "it spans the whole canal");
                for (int z = bridge.Rect.yMin; z < bridge.Rect.yMax; z++)
                for (int x = bridge.Rect.xMin; x < bridge.Rect.xMax; x++)
                    Assert.AreEqual(CanalCell.Bridge, a.Square(x, z));
            }
        }

        [Test]
        public void IsLiquid_FollowsTheFloorTiles_AndTheDeckCoversItsOverhangs()
        {
            CanalLayout layout = Layout();
            int checkedEnds = 0;
            foreach (CanalBridge bridge in layout.Bridges)
            {
                Assert.IsFalse(layout.IsLiquid(bridge.Center.x, bridge.Center.z), "the middle of a deck");
                if (!bridge.AlongX) continue;
                // A bridge walked along x ends at the banks; the floor's odd rows are offset by half a tile, so the
                // tile reaching from the bank onto the bridge is drawn as canal: the deck's overhang covers it.
                for (int z = bridge.Rect.yMin; z < bridge.Rect.yMax; z++)
                {
                    if (CobblestoneGrid.RowOffset(z) < 0.25f) continue;
                    float row = z + 0.5f;
                    Assert.AreEqual(CanalCell.Bridge, layout.AtTile(bridge.Rect.xMin - 0.25f, row));
                    Assert.IsFalse(layout.IsLiquid(bridge.Rect.xMin - 0.25f, row), "under the deck's overhang");
                    Assert.IsFalse(layout.IsLiquid(bridge.Rect.xMax - 0.25f, row), "the far end of the deck");
                    checkedEnds++;
                }
            }
            Assert.Greater(checkedEnds, 0, "the layout has bridges walked along x");

            // Away from bridges liquid is where the floor draws it: by tile, not by square.
            int checkedEdges = 0;
            foreach (RectInt leg in layout.Legs)
            {
                if (leg.width > leg.height) continue;
                for (int z = leg.yMin + 1; z < leg.yMax - 1; z++)
                {
                    if (CobblestoneGrid.RowOffset(z) < 0.25f || layout.Square(leg.xMin, z) != CanalCell.Water) continue;
                    if (layout.Square(leg.xMin - 1, z) != CanalCell.None || layout.Square(leg.xMax, z) != CanalCell.None)
                        continue;
                    float row = z + 0.5f;
                    Assert.IsTrue(layout.IsLiquid(leg.xMin - 0.25f, row), "a canal tile reaches over the bank square");
                    Assert.IsFalse(layout.IsLiquid(leg.xMax - 0.25f, row), "a bank tile reaches over the water square");
                    checkedEdges++;
                }
            }
            Assert.Greater(checkedEdges, 0, "the layout has canals along z");
        }

        // ---------------------------------------------------------------- enemies

        [Test]
        public void ObstacleGrid_BlocksOpenLiquid_ButNotDecksOrBanks()
        {
            CanalLayout layout = Layout();
            ObstacleGrid grid = ObstacleGrid.Bake(500f, 1f, 0.35f, new List<GameObject>(), 0);
            grid.BlockCanals(layout);

            Vector3 water = WaterPoint(layout);
            Assert.IsTrue(grid.IsBlocked(water), "enemies never walk into a canal");
            Assert.IsFalse(grid.IsBlocked(Vector3.zero), "the dry centre");
            CanalBridge bridge = layout.Bridges[0];
            Assert.IsFalse(grid.IsBlocked(bridge.Center), "the middle of a deck");
        }

        [Test]
        public void FlowField_LeadsAnEnemyAcrossTheCanal_ByABridge()
        {
            CanalLayout layout = Layout();
            Assert.IsTrue(TryFindCrossing(layout, out Vector3 hero, out Vector3 enemy), "a canal with banks to stand on");
            var field = new CanalFlowField(null, null);
            field.Tick(layout, hero, 0f);
            Assert.IsTrue(field.IsActive);
            Assert.IsTrue(field.TryGetDetour(enemy, (hero - enemy).normalized, out _),
                "straight across is the canal: the enemy goes round");

            Vector3 position = enemy;
            Vector3 heading = (hero - enemy).normalized;
            bool reached = false;
            bool usedBridge = false;
            for (int step = 0; step < 400 && !reached; step++)
            {
                Vector3 toward = hero - position;
                toward.y = 0f;
                Vector3 direction = toward.normalized;
                if (field.TryGetDetour(position, heading, out Vector3 detour)) direction = detour;
                heading = direction;
                position += direction * 0.25f;
                Assert.IsFalse(layout.IsLiquid(position.x, position.z), $"step {step} at {position} is in the canal");
                usedBridge |= layout.OnBridge(position.x, position.z);
                reached = (hero - position).sqrMagnitude < 1f;
            }
            Assert.IsTrue(reached, "the enemy reaches the hero");
            Assert.IsTrue(usedBridge, "over a bridge");

            Vector3 sameBank = hero + new Vector3(3f, 0f, 0f);
            if (!layout.NearCanal(sameBank.x, sameBank.z, 1.5f))
            {
                Assert.IsFalse(field.TryGetDetour(sameBank, Vector3.left, out _), "nothing in the way: own chase");
            }
        }

        [Test]
        public void FlowField_AndTheFall_DoNotAllocate()
        {
            CanalLayout layout = Layout();
            Assert.IsTrue(TryFindCrossing(layout, out Vector3 hero, out Vector3 enemy));
            var field = new CanalFlowField(null, null);
            HeroRig r = NewHero();
            CanalSettings settings = SwampArena().Canals;
            // Warm every call once: a first call may set up statics, which is not a per-frame allocation.
            field.Tick(layout, hero, 0f);
            field.TryGetDetour(enemy, Vector3.left, out _);
            r.Fall.Check(layout, settings);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 40; i++)
            {
                // The hero walks along the bank: the field is rebuilt for each new cell.
                field.Tick(layout, hero + new Vector3(i * 0.3f, 0f, 0f), i * 0.3f);
                for (int e = 0; e < 50; e++) field.TryGetDetour(enemy + new Vector3(e * 0.1f, 0f, 0f), Vector3.left, out _);
                r.Fall.Check(layout, settings);
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "rebuilding the field, 2 000 detours and 40 fall checks");
        }

        [Test]
        public void FlowField_IsIdle_WithoutCanals()
        {
            var field = new CanalFlowField(null, null);
            field.Tick(CanalLayout.Empty(500f), Vector3.zero, 0f);
            Assert.IsFalse(field.IsActive);
            Assert.IsFalse(field.TryGetDetour(new Vector3(5f, 0f, 5f), Vector3.left, out _));
        }

        // ---------------------------------------------------------------- the hero

        [Test]
        public void Hero_DiesInACanal_WhateverShieldsHim()
        {
            CanalLayout layout = Layout();
            HeroRig r = NewHero();
            r.Hero.SetInvulnerable(true); // Aegis
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.IsFalse(r.Hero.IsDead, "dry ground");

            r.Hero.transform.position = WaterPoint(layout) + Vector3.up;
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.IsTrue(r.Hero.IsDead, "a fall into the canal kills through Aegis");
            Assert.AreEqual(HeroCanalFall.SourceId, r.Hero.LastDamageSourceId, "Game Over names the canal");
        }

        [Test]
        public void Hero_WalksOnTheDeck_AndOnTheBankBesideTheCanal()
        {
            CanalLayout layout = Layout();
            HeroRig r = NewHero();
            CanalBridge bridge = layout.Bridges[0];
            r.Hero.transform.position = bridge.Center + Vector3.up;
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.IsFalse(r.Hero.IsDead, "the deck holds");

            Assert.IsTrue(TryFindCrossing(layout, out Vector3 bank, out _));
            r.Hero.transform.position = bank + Vector3.up;
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.IsFalse(r.Hero.IsDead, "the bank holds");
        }

        [Test]
        public void SecondWind_SavesTheHero_AndPutsHimBackOnFirmGround()
        {
            CanalLayout layout = Layout();
            HeroRig r = NewHero();
            typeof(HeroRuntimeStats).GetProperty(nameof(HeroRuntimeStats.HasSecondWind)).SetValue(r.Stats, true);
            var firm = new Vector3(2f, 1f, 3f);
            r.Hero.transform.position = firm;
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.AreEqual(firm, r.Fall.FirmGround, "the dry point is remembered");

            r.Hero.transform.position = WaterPoint(layout) + Vector3.up;
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.IsFalse(r.Hero.IsDead, "Second Wind saves");
            Assert.IsTrue(r.Hero.SecondWindUsed);
            Assert.AreEqual(firm, r.Hero.transform.position, "back on firm ground, at his height");

            // Still running the same way in the seconds of invulnerability: back again, not a second death.
            r.Hero.transform.position = WaterPoint(layout) + Vector3.up;
            r.Fall.Check(layout, SwampArena().Canals);
            Assert.IsFalse(r.Hero.IsDead);
            Assert.AreEqual(firm, r.Hero.transform.position);
        }

        [Test]
        public void SteeringBot_TurnsOffACanal_AndKeepsAParallelCourse()
        {
            CanalLayout layout = Layout();
            Assert.IsTrue(TryFindCrossing(layout, out Vector3 bank, out Vector3 farBank));
            var steering = new CombatSteeringCore { Canals = layout };
            Vector3 across = farBank - bank;
            across.y = 0f;
            Vector2 intoCanal = new Vector2(across.x, across.z).normalized;
            Vector3 nearEdge = bank + across.normalized * 1.5f;

            Vector2 turned = steering.KeepOffCanals(nearEdge, intoCanal);
            for (float d = 0.5f; d <= 1.4f; d += 0.3f)
            {
                Vector3 q = nearEdge + new Vector3(turned.x, 0f, turned.y) * d;
                Assert.IsFalse(layout.IsLiquid(q.x, q.z), "the bot does not step into the canal");
            }

            Vector2 parallel = new Vector2(-intoCanal.y, intoCanal.x);
            Vector3 middleOfBank = bank;
            if (!layout.NearCanal(middleOfBank.x + parallel.x * 2f, middleOfBank.z + parallel.y * 2f, 1.5f))
            {
                Assert.AreEqual(parallel, steering.KeepOffCanals(middleOfBank, parallel), "along the bank it keeps going");
            }
        }

        // ---------------------------------------------------------------- puddles

        [Test]
        public void Puddles_AreNotSpilledOverTheCanal()
        {
            CanalLayout layout = Layout();
            Assert.IsTrue(TryFindCrossing(layout, out Vector3 bank, out Vector3 farBank));
            Vector3 across = (farBank - bank).normalized;
            Vector3 edgeOfBank = bank + across * 1.5f; // 1 m from the canal
            Vector3 inCanal = edgeOfBank + across * 2f;
            Assert.IsTrue(layout.IsLiquid(inCanal.x, inCanal.z), "test setup: the point is in the canal");

            var cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            var rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            var system = new ElementalSystem(cfg, rc);
            disposables.Add(system);
            system.Canals = layout;

            system.Surfaces.Create(SurfaceType.Poison, edgeOfBank, 2.5f, 10f, ElementOwner.Hero);
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(edgeOfBank, SurfaceType.Poison), "the bank takes the puddle");
            Assert.IsFalse(system.Surfaces.HasSurfaceAt(inCanal, SurfaceType.Poison), "the canal does not");
        }

        // ---------------------------------------------------------------- plumbing

        private sealed class HeroRig
        {
            public HeroHealth Hero;
            public HeroRuntimeStats Stats;
            public HeroCanalFall Fall;
        }

        private HeroRig NewHero()
        {
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = 100;
            var go = Track(new GameObject("CanalHero"));
            var r = new HeroRig { Stats = new HeroRuntimeStats(), Hero = go.AddComponent<HeroHealth>() };
            typeof(HeroHealth).GetField("heroData", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(r.Hero, heroData);
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            r.Hero.SetRunRulesConfig(rules);
            r.Hero.Construct(r.Stats, new GameEventBus(), null, rules);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Hero, null);
            go.transform.position = Vector3.up;
            r.Fall = new HeroCanalFall(r.Hero, null, null);
            disposables.Add(r.Fall);
            return r;
        }

        private static ArenaConfig SwampArena()
        {
            var arena = AssetDatabase.LoadAssetAtPath<ArenaConfig>(SwampArenaPath);
            Assert.IsNotNull(arena, SwampArenaPath);
            return arena;
        }

        private static CanalLayout Layout()
        {
            ArenaConfig arena = SwampArena();
            return CanalLayout.Generate(arena.Canals, arena.ArenaSize, Seed);
        }

        private static RectInt LegOf(CanalLayout layout, CanalBridge bridge)
        {
            foreach (RectInt leg in layout.Legs)
            {
                if (leg.Contains(Vector2Int.FloorToInt(bridge.Rect.center))) return leg;
            }
            return default;
        }

        /// <summary>The middle of a canal, well inside its liquid.</summary>
        private static Vector3 WaterPoint(CanalLayout layout)
        {
            foreach (RectInt leg in layout.Legs)
            {
                for (int z = leg.yMin; z < leg.yMax; z++)
                for (int x = leg.xMin; x < leg.xMax; x++)
                {
                    if (layout.IsLiquidAround(x + 0.5f, z + 0.5f, 0.45f)) return new Vector3(x + 0.5f, 0f, z + 0.5f);
                }
            }
            Assert.Fail("no water");
            return default;
        }

        /// <summary>
        /// Two points 2.5 m from either bank of a straight leg, straight across from each other and 6-10 m along the
        /// canal from the nearest bridge, with no other canal close.
        /// </summary>
        private static bool TryFindCrossing(CanalLayout layout, out Vector3 near, out Vector3 far)
        {
            near = far = default;
            foreach (RectInt leg in layout.Legs)
            {
                bool runsX = leg.width > leg.height;
                float lo = (runsX ? leg.xMin : leg.yMin) + 3f;
                float hi = (runsX ? leg.xMax : leg.yMax) - 3f;
                for (float t = lo + 0.5f; t <= hi; t += 1f)
                {
                    float nearest = float.MaxValue;
                    foreach (CanalBridge bridge in layout.Bridges)
                    {
                        if (LegOf(layout, bridge) != leg) continue;
                        nearest = Mathf.Min(nearest, Mathf.Abs(t - (runsX ? bridge.Center.x : bridge.Center.z)));
                    }
                    if (nearest < 6f || nearest > 10f) continue;
                    Vector3 a = runsX ? new Vector3(t, 0f, leg.yMin - 2.5f) : new Vector3(leg.xMin - 2.5f, 0f, t);
                    Vector3 b = runsX ? new Vector3(t, 0f, leg.yMax + 2.5f) : new Vector3(leg.xMax + 2.5f, 0f, t);
                    if (layout.NearCanal(a.x, a.z, 1.5f) || layout.NearCanal(b.x, b.z, 1.5f)) continue;
                    if (Mathf.Abs(a.x) > 200f || Mathf.Abs(a.z) > 200f) continue;
                    near = a;
                    far = b;
                    return true;
                }
            }
            return false;
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
