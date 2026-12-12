using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Elements;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// 22.4h: the steering hero (BalanceBot, attract pilot) keeps off puddles and clouds that hurt him — the enemy's
    /// always, his own while they hurt him (ReactionConfig.ownSurfacesHurtHero) — and does not run from plain water.
    /// </summary>
    public class CombatSteeringHazardTests
    {
        private ElementConfig cfg;
        private ReactionConfig rc;
        private ElementPowerConfig power;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        private static readonly Vector3 Hero = new Vector3(40f, 0f, 40f);

        [SetUp]
        public void SetUp()
        {
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            power = Track(ScriptableObject.CreateInstance<ElementPowerConfig>());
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

        [Test]
        public void OwnFire_EastOfTheHero_PushesHimWest_WhileOwnPuddlesHurtHim()
        {
            ElementalSystem system = NewSystem();
            system.OwnSurfacesHurtHero = true;
            system.Surfaces.Create(SurfaceType.Fire, Hero + new Vector3(1.5f, 0f, 0f), 1f, 10f, ElementOwner.Hero);

            Vector3 push = Steer(system, Params());

            Assert.That(push.x, Is.LessThan(-1f), "The hero steps away from his own fire");
            Assert.That(Mathf.Abs(push.z), Is.LessThan(0.5f), "Straight away from it");
        }

        [Test]
        public void OwnFire_IsIgnored_WhenOwnPuddlesDoNotHurt_OrTheBotIsToldToIgnoreThem()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Fire, Hero + new Vector3(1.5f, 0f, 0f), 1f, 10f, ElementOwner.Hero);

            system.OwnSurfacesHurtHero = false;
            Assert.AreEqual(Vector3.zero, Steer(system, Params()), "Own puddles are harmless: nothing to avoid");

            system.OwnSurfacesHurtHero = true;
            CombatSteeringParams ignoring = Params();
            ignoring.AvoidOwnSurfaces = false;
            Assert.AreEqual(Vector3.zero, Steer(system, ignoring), "The comparison bot walks through its own fire");
        }

        [Test]
        public void EnemyFire_IsAvoided_EvenWhenOwnPuddlesAreIgnored()
        {
            ElementalSystem system = NewSystem();
            system.OwnSurfacesHurtHero = false;
            system.Surfaces.Create(SurfaceType.Fire, Hero + new Vector3(0f, 0f, 1.5f), 1f, 10f, ElementOwner.Enemy);

            Vector3 push = Steer(system, Params());

            Assert.That(push.z, Is.LessThan(-1f), "Enemy fire pushes the hero away, as before 22.4h");
        }

        [Test]
        public void PlainWater_IsNotAvoided_ButWaterUnderCurrentIs()
        {
            ElementalSystem system = NewSystem();
            system.OwnSurfacesHurtHero = true;
            system.Surfaces.Create(SurfaceType.Water, Hero + new Vector3(1.5f, 0f, 0f), 1f, 10f, ElementOwner.Hero);
            Assert.AreEqual(Vector3.zero, Steer(system, Params()), "Water alone hurts nobody");

            system.Surfaces.Create(SurfaceType.ElectrifiedWater, Hero + new Vector3(-1.5f, 0f, 0f), 1f, 10f, ElementOwner.Hero);
            Vector3 push = Steer(system, Params());
            Assert.That(push.x, Is.GreaterThan(1f), "Live water pushes the hero away");
        }

        [Test]
        public void Ice_PushesLessThanFire_BySlowSurfaceShare()
        {
            Vector3 fire = SingleCellPush(SurfaceType.Fire);
            Vector3 ice = SingleCellPush(SurfaceType.Ice);
            Vector3 tar = SingleCellPush(SurfaceType.Tar);

            Assert.That(fire.magnitude, Is.GreaterThan(1f));
            Assert.AreEqual(fire.magnitude * 0.5f, ice.magnitude, 1e-3f, "Ice: half the push of fire");
            Assert.AreEqual(fire.magnitude * 0.5f, tar.magnitude, 1e-3f, "Tar: half the push of fire");
        }

        [Test]
        public void HazardWeight_FollowsWhatHurtsAndWhatOnlySlows()
        {
            Assert.AreEqual(1f, SurfaceSystem.HazardWeight(SurfaceType.Fire, 0.4f));
            Assert.AreEqual(1f, SurfaceSystem.HazardWeight(SurfaceType.Poison, 0.4f));
            Assert.AreEqual(1f, SurfaceSystem.HazardWeight(SurfaceType.ElectrifiedWater, 0.4f));
            Assert.AreEqual(0.4f, SurfaceSystem.HazardWeight(SurfaceType.Ice, 0.4f));
            Assert.AreEqual(0.4f, SurfaceSystem.HazardWeight(SurfaceType.Tar, 0.4f));
            Assert.AreEqual(0f, SurfaceSystem.HazardWeight(SurfaceType.Water, 0.4f));
            Assert.AreEqual(0f, SurfaceSystem.HazardWeight(SurfaceType.None, 0.4f));
        }

        [Test]
        public void LiveSteam_IsAvoided_PlainSteamIsNot()
        {
            ElementalSystem system = NewSystem();
            system.OwnSurfacesHurtHero = true;
            system.Clouds.Create(CloudType.Steam, Hero + new Vector3(0f, 0f, 1.5f), 1.5f, 5f, ElementOwner.Hero);
            Assert.AreEqual(Vector3.zero, Steer(system, Params()), "Steam only wets");

            system.Clouds.Create(CloudType.ElectrifiedSteam, Hero + new Vector3(0f, 0f, -1.5f), 1.5f, 5f, ElementOwner.Hero);
            Vector3 push = Steer(system, Params());
            Assert.That(push.z, Is.GreaterThan(1f), "Steam under current pushes the hero away");

            system.OwnSurfacesHurtHero = false;
            Assert.AreEqual(Vector3.zero, Steer(system, Params()), "Own live steam is harmless while own puddles do not hurt");
        }

        [Test]
        public void Avoidance_DoesNotAllocate()
        {
            ElementalSystem system = NewSystem();
            system.OwnSurfacesHurtHero = true;
            system.Surfaces.Create(SurfaceType.Fire, Hero + new Vector3(1.5f, 0f, 0f), 1f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Ice, Hero + new Vector3(-1.5f, 0f, 0f), 1f, 10f, ElementOwner.Enemy);
            system.Clouds.Create(CloudType.ElectrifiedSteam, Hero + new Vector3(0f, 0f, 1.5f), 1.5f, 5f, ElementOwner.Hero);
            CombatSteeringParams p = Params();
            SteerMany(system, p, 1);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            SteerMany(system, p, 100);
            // Read the count before Assert: Assert.AreEqual(0, End()) boxes the 0 while the counter still runs.
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "100 steering passes next to fire, ice and live steam");
        }

        private static void SteerMany(ElementalSystem system, CombatSteeringParams p, int times)
        {
            for (int i = 0; i < times; i++)
            {
                Vector3 repulsion = Vector3.zero;
                CombatSteeringCore.AddSurfaceHazardAvoidance(Hero, in p, system, ref repulsion);
            }
        }

        private Vector3 SingleCellPush(SurfaceType type)
        {
            ElementalSystem system = NewSystem();
            system.OwnSurfacesHurtHero = true;
            // The same puddle east of the hero for every type: the push is as long as the worst cell's weight.
            system.Surfaces.Create(type, Hero + new Vector3(1.75f, 0f, 0f), 0.6f, 10f, ElementOwner.Enemy);
            return Steer(system, Params());
        }

        private static Vector3 Steer(ElementalSystem system, CombatSteeringParams p)
        {
            Vector3 repulsion = Vector3.zero;
            CombatSteeringCore.AddSurfaceHazardAvoidance(Hero, in p, system, ref repulsion);
            return repulsion;
        }

        private static CombatSteeringParams Params()
        {
            CombatSteeringParams p = CombatSteeringParams.CreateAttractDefaults(240f);
            p.FrostZoneAvoidWeight = 4f;
            p.SlowSurfaceAvoidShare = 0.5f;
            p.AvoidOwnSurfaces = true;
            return p;
        }

        private ElementalSystem NewSystem()
        {
            var system = new ElementalSystem(cfg, rc, null, null, null, null, null, null, null,
                new ElementPower(power, rc, null, null, null));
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
