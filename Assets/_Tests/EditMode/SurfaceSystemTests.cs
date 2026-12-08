using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.Visuals;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.7c: surfaces and clouds (brief "Поверхности и облака"): transformations, chains with delays, the
    /// explosion budget and depth limit, merging, eviction, the owner rule, the hero side, enemies standing in
    /// surfaces, and zero allocations in the tick.
    /// </summary>
    public class SurfaceSystemTests
    {
        private ElementConfig cfg;
        private ReactionConfig rc;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets: the numbers below follow the brief.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            rc.iceSlipChance = 0f;
            rc.enemyPollFrames = 1;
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

        // ---------------------------------------------------------------- rules and geometry

        [Test]
        public void Rules_FollowTheDos2Table()
        {
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.Water, Element.Fire));
            Assert.AreEqual(SurfaceChange.Freeze, SurfaceRules.Resolve(SurfaceType.Water, Element.Frost));
            Assert.AreEqual(SurfaceChange.Electrify, SurfaceRules.Resolve(SurfaceType.Water, Element.Lightning));
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.ElectrifiedWater, Element.Fire));
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.Fire, Element.Water));
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.Fire, Element.Frost));
            Assert.AreEqual(SurfaceChange.Thaw, SurfaceRules.Resolve(SurfaceType.Ice, Element.Fire));
            Assert.AreEqual(SurfaceChange.Explode, SurfaceRules.Resolve(SurfaceType.Poison, Element.Fire));
            Assert.AreEqual(SurfaceChange.Wildfire, SurfaceRules.Resolve(SurfaceType.Tar, Element.Fire));

            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Fire, Element.Lightning));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Poison, Element.Water));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Tar, Element.Frost));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Ice, Element.Frost));

            Assert.AreEqual(SurfaceChange.Electrify, SurfaceRules.ResolveCloud(CloudType.Steam, Element.Lightning));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.ResolveCloud(CloudType.Steam, Element.Fire));
            Assert.IsTrue(SurfaceRules.ConsumesNewSurface(SurfaceChange.Steam));
            Assert.IsTrue(SurfaceRules.ConsumesNewSurface(SurfaceChange.Thaw));
            Assert.IsFalse(SurfaceRules.ConsumesNewSurface(SurfaceChange.Freeze));

            Assert.AreEqual(ElementOwner.Hero, SurfaceRules.Combine(ElementOwner.Enemy, ElementOwner.Hero));
            Assert.AreEqual(ElementOwner.Enemy, SurfaceRules.Combine(ElementOwner.Enemy, ElementOwner.Enemy));
            Assert.AreEqual(Element.Frost, SurfaceRules.ElementOf(SurfaceType.Ice));
            Assert.AreEqual(Element.Lightning, SurfaceRules.ElementOf(SurfaceType.ElectrifiedWater));
            Assert.AreEqual(Element.Water, SurfaceRules.ElementOf(CloudType.Steam));
            Assert.AreEqual(ReactionId.Ice, SurfaceRules.ReactionOf(SurfaceChange.Freeze));
        }

        [Test]
        public void Geometry_MergedRadiusIsTheUnionArea_AndARefreshInPlaceDoesNotGrow()
        {
            Vector2 o = Vector2.zero;
            Assert.AreEqual(0f, SurfaceRules.OverlapArea(o, 1f, new Vector2(3f, 0f), 1f));
            Assert.AreEqual(Mathf.PI, SurfaceRules.OverlapArea(o, 1f, new Vector2(0.5f, 0f), 2f), 1e-4f,
                "A disc inside another overlaps with all of its area");
            Assert.AreEqual(2f, SurfaceRules.MergedRadius(2f, 2f, SurfaceRules.OverlapArea(o, 2f, o, 2f), 1.5f), 1e-4f,
                "The same puddle again keeps its size");
            Assert.AreEqual(Mathf.Sqrt(8f), SurfaceRules.MergedRadius(2f, 2f, 0f, 1.5f), 1e-4f,
                "Two puddles side by side: the area of both");
            Assert.AreEqual(2.4f, SurfaceRules.MergedRadius(2f, 2f, 0f, 1.2f), 1e-4f, "Growth is capped");
            Assert.AreEqual(0.6f, SurfaceRules.MergedCenter(o, 2f, new Vector2(3f, 0f), 1f).x, 1e-4f,
                "The centre is weighted by area");
        }

        // ---------------------------------------------------------------- transformations

        [Test]
        public void FireOnWater_BoilsIntoSteam_AndTheFireIsNotPlaced()
        {
            var bus = new GameEventBus();
            var events = new List<ReactionTriggeredEvent>();
            bus.Subscribe<ReactionTriggeredEvent>(events.Add);
            ElementalSystem system = NewSystem(bus: bus);

            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero, 5f);
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Fire, X(0.5f), 1.5f, 6f, ElementOwner.Hero, 9f),
                "Fire landing on water is not placed");
            Assert.AreEqual(0, system.Surfaces.ActiveCount);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.Steam));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Steam));
            Assert.AreEqual(1, events.Count);
            Assert.IsTrue(events[0].IsSurfaceReaction);
            Assert.AreEqual(2f, events[0].Radius, 1e-4f, "The cloud takes the puddle's size");

            // Water landing on fire puts it out the same way.
            system.Surfaces.Create(SurfaceType.Fire, X(20f), 1.5f, 6f, ElementOwner.Hero, 9f);
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Water, X(20f), 1f, 6f, ElementOwner.Hero, 1f));
            Assert.AreEqual(0, system.Surfaces.ActiveCount);
            Assert.AreEqual(2, system.Clouds.CountOf(CloudType.Steam));

            // Frost on fire too.
            system.Surfaces.Create(SurfaceType.Fire, X(40f), 1.5f, 6f, ElementOwner.Hero, 9f);
            system.Surfaces.Touch(Element.Frost, X(40f), 0.5f, ElementOwner.Hero, 3f);
            Assert.AreEqual(3, system.Clouds.CountOf(CloudType.Steam));
            Assert.AreEqual(3, system.GetReactionCount(ReactionId.Steam));
        }

        [Test]
        public void FrostFreezesWater_FireThawsIce_AndAHeroElementMakesTheResultTheHeros()
        {
            ElementalSystem system = NewSystem();
            int key = system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Enemy, 5f);

            system.Surfaces.Touch(Element.Frost, X(0f), 0.5f, ElementOwner.Enemy, 3f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Ice, ElementOwner.Enemy), "Enemy frost on enemy water: enemy ice");
            Assert.AreEqual(-1, system.Surfaces.FindByKey(key), "A transformed surface gets a new key");

            system.Surfaces.Touch(Element.Fire, X(1f), 0.5f, ElementOwner.Hero, 3f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water, ElementOwner.Hero), "Hero fire melts it into hero water");
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Ice));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Thaw));

            // Fire landing on ice melts it and is not placed.
            system.Surfaces.Create(SurfaceType.Ice, X(20f), 2f, 10f, ElementOwner.Hero, 1f);
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Fire, X(20f), 1f, 5f, ElementOwner.Hero, 1f));
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Water));
        }

        [Test]
        public void Lightning_ElectrifiesWater_TheCurrentJumpsFourSteps_AndRunsOut()
        {
            ElementalSystem system = NewSystem();
            for (int i = 0; i < 6; i++) system.Surfaces.Create(SurfaceType.Water, X(i * 1.8f), 1f, 20f, ElementOwner.Hero, 10f);
            Assert.AreEqual(6, system.Surfaces.ActiveCount, "Puddles that barely overlap stay separate");

            system.Surfaces.Touch(Element.Lightning, X(0f), 0.5f, ElementOwner.Hero, 10f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "The touched puddle at once");
            system.TickEnvironment(0.05f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "The next one after the step delay");

            Advance(system, 1f);
            Assert.AreEqual(5, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "Four steps from the touched puddle");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water));
            Assert.AreEqual(5, system.GetReactionCount(ReactionId.Electrify));

            Advance(system, 3.5f);
            Assert.AreEqual(0, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "The current runs out");
            Assert.AreEqual(6, system.Surfaces.CountOf(SurfaceType.Water));
        }

        [Test]
        public void NewSurfaces_ReactWithWhatIsUnderThem()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Fire, X(0f), 2f, 10f, ElementOwner.Hero, 5f);
            system.Surfaces.Create(SurfaceType.Poison, X(1f), 1.5f, 10f, ElementOwner.Hero, 5f);
            Assert.AreEqual(1, system.Surfaces.QueuedSteps, "Poison landing in fire explodes on the next tick");
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);

            system.Surfaces.Create(SurfaceType.Fire, X(20f), 2f, 10f, ElementOwner.Hero, 5f);
            system.Surfaces.Create(SurfaceType.Tar, X(21f), 1.5f, 10f, ElementOwner.Hero, 5f);
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Wildfire), "Tar landing in fire catches fire at once");

            system.Surfaces.Create(SurfaceType.Water, X(40f), 1.5f, 10f, ElementOwner.Hero, 5f);
            system.Surfaces.Touch(Element.Lightning, X(40f), 0.5f, ElementOwner.Hero, 5f);
            system.Surfaces.Create(SurfaceType.Water, X(42.5f), 1.5f, 10f, ElementOwner.Hero, 5f);
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "New water touching current picks it up");
        }

        // ---------------------------------------------------------------- chains

        [Test]
        public void FireOnPoison_Explodes_HurtsEnemiesAround_AndBurnsOnAsFire()
        {
            var bus = new GameEventBus();
            var stats = new RunStatistics();
            ElementalSystem system = NewSystem(bus: bus, stats: stats);
            EnemyBase near = SpawnEnemy(1000, bus, X(0.5f));
            EnemyBase far = SpawnEnemy(1000, bus, X(10f));
            Physics.SyncTransforms();

            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 6f, ElementOwner.Hero, 10f);
            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero, 12f, trigger: 30f);
            Assert.AreEqual(1, system.Surfaces.QueuedSteps, "The explosion waits for the next tick");
            system.TickEnvironment(0.02f);

            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);
            Assert.AreEqual(1000 - 78, near.CurrentHp, "max(10, 12) × 4 + 30 × 1");
            Assert.AreEqual(1000, far.CurrentHp);
            Assert.IsTrue(near.HasStatus(StatusFlags.Burning));
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire, ElementOwner.Hero), "The puddle burns on");
            Assert.AreEqual(78, stats.GetDamageBySource(ReactionIds.DamageSourceId(ReactionId.Explosion)));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Explosion));
        }

        [Test]
        public void Explosions_ChainWithADelayPerStep_AndStopAtTheDepthLimit()
        {
            ElementalSystem system = NewSystem();
            for (int i = 0; i < 9; i++) system.Surfaces.Create(SurfaceType.Poison, X(i * 1.8f), 1f, 30f, ElementOwner.Hero, 5f);

            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero, 5f);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);
            system.TickEnvironment(0.05f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal, "The next explosion waits for the chain delay");
            system.TickEnvironment(0.08f);
            Assert.AreEqual(2, system.Surfaces.ExplosionsTotal);

            Advance(system, 2f);
            Assert.AreEqual(rc.maxChainDepth + 1, system.Surfaces.ExplosionsTotal, "Depth 0…6");
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Poison));
            Assert.AreEqual(0, system.Surfaces.QueuedSteps);
        }

        [Test]
        public void Explosions_AreLimitedPerSecond_TheRestWait()
        {
            rc.explosionsPerSecond = 3;
            ElementalSystem system = NewSystem();
            for (int i = 0; i < 6; i++) system.Surfaces.Create(SurfaceType.Poison, X(i * 6f), 1f, 30f, ElementOwner.Hero, 5f);

            system.Surfaces.Touch(Element.Fire, X(15f), 20f, ElementOwner.Hero, 5f);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(3, system.Surfaces.ExplosionsTotal, "Three per second");
            Assert.AreEqual(3, system.Surfaces.QueuedSteps, "The rest wait in the queue");
            system.TickEnvironment(0.5f);
            Assert.AreEqual(3, system.Surfaces.ExplosionsTotal);
            system.TickEnvironment(0.6f);
            Assert.AreEqual(6, system.Surfaces.ExplosionsTotal);
        }

        [Test]
        public void Wildfire_SpreadsThroughTouchingTar_HotterAndLonger_WithoutCompounding()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Tar, X(0f), 1f, 10f, ElementOwner.Hero, 10f);
            system.Surfaces.Create(SurfaceType.Tar, X(1.8f), 1f, 10f, ElementOwner.Hero, 4f);
            system.Surfaces.Create(SurfaceType.Tar, X(3.6f), 1f, 10f, ElementOwner.Hero, 4f);
            system.Surfaces.Create(SurfaceType.Tar, X(12f), 1f, 10f, ElementOwner.Hero, 4f);

            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero, 6f);
            SurfaceInfo first = SurfaceAt(system, X(0f));
            Assert.AreEqual(SurfaceType.Fire, first.Type);
            float hot = 10f * rc.wildfirePotencyMultiplier;
            Assert.AreEqual(hot, first.Potency, 1e-4f, "max(10, 6) × wildfire potency");
            Assert.AreEqual(10f * rc.wildfireDurationMultiplier, first.Remaining, 1e-4f, "10 s × wildfire duration");

            system.TickEnvironment(0.1f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire), "The next tar after the chain delay");
            system.TickEnvironment(0.1f);
            system.TickEnvironment(0.2f);
            Assert.AreEqual(3, system.Surfaces.CountOf(SurfaceType.Fire));
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Tar), "Tar that does not touch stays");
            Assert.AreEqual(3, system.GetReactionCount(ReactionId.Wildfire));
            Assert.AreEqual(hot, SurfaceAt(system, X(3.6f)).Potency, 1e-4f, "Every step burns at the same boost, it does not compound");
        }

        // ---------------------------------------------------------------- merging and limits

        [Test]
        public void Merging_SameTypeAndOwnerOnly_AndRainOnAPuddleDoesNotGrowIt()
        {
            ElementalSystem system = NewSystem();
            int first = system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero, 5f);
            int second = system.Surfaces.Create(SurfaceType.Water, X(1f), 2f, 12f, ElementOwner.Hero, 8f);
            Assert.AreEqual(first, second, "Overlapping water of the same owner merges");
            Assert.AreEqual(1, system.Surfaces.ActiveCount);

            Assert.IsTrue(system.Surfaces.TryGetSurface(system.Surfaces.FindByKey(first), out SurfaceInfo merged));
            Assert.AreEqual(0.5f, merged.Center.x, 1e-4f);
            Assert.AreEqual(2.293f, merged.Radius, 0.01f, "The disc with the area of the union");
            Assert.AreEqual(12f, merged.Remaining, 1e-4f);
            Assert.AreEqual(8f, merged.Potency, 1e-4f);

            float radius = merged.Radius;
            system.Surfaces.Create(SurfaceType.Water, merged.Center, 2f, 5f, ElementOwner.Hero, 1f);
            Assert.IsTrue(system.Surfaces.TryGetSurface(system.Surfaces.FindByKey(first), out merged));
            Assert.AreEqual(radius, merged.Radius, 1e-4f, "Rain on the same puddle does not grow it");

            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Enemy, 5f);
            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 10f, ElementOwner.Hero, 5f);
            system.Surfaces.Create(SurfaceType.Water, X(20f), 1f, 10f, ElementOwner.Hero, 5f);
            system.Surfaces.Create(SurfaceType.Water, X(21.8f), 1f, 10f, ElementOwner.Hero, 5f);
            Assert.AreEqual(5, system.Surfaces.ActiveCount, "Other owner, other type and a small overlap stay separate");
        }

        [Test]
        public void Eviction_AtTheLimit_RemovesTheOldestHeroSurface_EnemySurfacesStay()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Ice, X(-100f), 1f, 100f, ElementOwner.Enemy, 0f);
            int firstHero = 0;
            for (int i = 0; i < rc.maxSurfaces; i++)
            {
                int key = system.Surfaces.Create(SurfaceType.Water, new Vector3(i % 8 * 10f, 0f, i / 8 * 10f), 1f, 100f,
                    ElementOwner.Hero, 1f);
                if (i == 0) firstHero = key;
                system.TickEnvironment(0.01f);
            }

            Assert.AreEqual(rc.maxSurfaces, system.Surfaces.ActiveCount);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Ice, ElementOwner.Enemy), "Enemy surfaces outlive the hero's");
            Assert.AreEqual(-1, system.Surfaces.FindByKey(firstHero), "The oldest hero puddle went out");
            Assert.AreEqual(rc.maxSurfaces - 1, system.Surfaces.CountOf(SurfaceType.Water, ElementOwner.Hero));
        }

        [Test]
        public void Clouds_LightningElectrifiesSteam_ItRevertsLater_AndTheOldestCloudGoesOverTheLimit()
        {
            ElementalSystem system = NewSystem();
            system.Clouds.Create(CloudType.Steam, X(0f), 2f, 10f, ElementOwner.Hero, 5f);
            system.Surfaces.Touch(Element.Lightning, X(1f), 0.5f, ElementOwner.Enemy, 5f);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.ElectrifiedSteam));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Electrify));
            Advance(system, rc.electrifyDuration + 0.1f);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.Steam));

            for (int i = 1; i <= rc.maxClouds; i++) system.Clouds.Create(CloudType.Steam, X(i * 10f), 2f, 10f, ElementOwner.Hero, 1f);
            Assert.AreEqual(rc.maxClouds, system.Clouds.ActiveCount);
        }

        [Test]
        public void GridQuery_FindsSurfacesAcrossCells_AndNewestElementWins()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Tar, new Vector3(3.9f, 0f, 3.9f), 6f, 10f, ElementOwner.Hero, 1f);
            var buffer = new EnvironmentContact[4];
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(-1.5f, 0f, 3.9f), buffer, 0));
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(9.5f, 0f, 3.9f), buffer, 0));
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(3.9f, 0f, -1.9f), buffer, 0));
            Assert.AreEqual(0, system.Surfaces.Query(new Vector3(9f, 0f, 9f), buffer, 0), "Inside a covered cell, outside the disc");
            Assert.AreEqual(0, system.Surfaces.Query(new Vector3(30f, 0f, 3.9f), buffer, 0));
            Assert.AreEqual(SurfaceType.Tar, buffer[0].Surface);

            system.TickEnvironment(0.1f);
            system.Surfaces.Create(SurfaceType.Water, new Vector3(5f, 0f, 5f), 1.5f, 10f, ElementOwner.Hero, 1f);
            Assert.IsTrue(system.Surfaces.TryGetElementAt(new Vector3(5f, 0f, 5f), out Element element, out _));
            Assert.AreEqual(Element.Water, element, "The newest surface lends its element");

            system.Surfaces.Create(SurfaceType.Water, new Vector3(268f, 0f, -268f), 3f, 10f, ElementOwner.Hero, 1f);
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(270f, 0f, -270f), buffer, 0), "The arena edge");
        }

        // ---------------------------------------------------------------- hero side

        [Test]
        public void HeroSurfacesAndHeroExplosions_NeverHurtTheHero()
        {
            var (hero, _, bus) = CreateHero();
            ElementalSystem system = NewSystem(bus: bus, hero: hero);

            system.Surfaces.Create(SurfaceType.Fire, X(0f), 2f, 10f, ElementOwner.Hero, 20f);
            system.Surfaces.Create(SurfaceType.ElectrifiedWater, X(0f), 2f, 10f, ElementOwner.Hero, 20f);
            Advance(system, 1f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "The hero stands in own fire and current");
            system.Surfaces.Create(SurfaceType.Poison, X(3f), 2f, 10f, ElementOwner.Hero, 20f);
            Advance(system, 1f);

            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal, "Poison next to the hero's fire exploded");
            Assert.AreEqual(200, hero.CurrentHp, "Own surfaces and own explosions never hurt the hero");
        }

        [Test]
        public void EnemySurfaces_HurtOncePerInterval_AndEnemyIceSlowsTheHero()
        {
            var (hero, movement, bus) = CreateHero();
            var damages = new List<HeroDamagedEvent>();
            bus.Subscribe<HeroDamagedEvent>(damages.Add);
            ElementalSystem system = NewSystem(bus: bus, hero: hero);

            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 10f, ElementOwner.Enemy, 7f, "enemy_poison_test");
            Assert.AreEqual(193, hero.CurrentHp, "An enemy surface acts on the hero at once");
            Assert.AreEqual("enemy_poison_test", damages[0].SourceId);

            system.TickEnvironment(0.2f);
            system.TickEnvironment(0.2f);
            Assert.AreEqual(193, hero.CurrentHp, "Once per heroDamageInterval");
            system.TickEnvironment(0.2f);
            Assert.AreEqual(186, hero.CurrentHp);

            Assert.IsFalse(movement.IsSlowed);
            system.Surfaces.Create(SurfaceType.Ice, X(0f), 2f, 5f, ElementOwner.Enemy, 0f, null, 0.55f, 0.35f);
            Assert.IsTrue(movement.IsSlowed, "Enemy ice slows at once");
            Assert.Less(movement.EffectiveMoveSpeed, 6f * 0.7f);

            system.Surfaces.Touch(Element.Fire, X(0f), 2.5f, ElementOwner.Hero, 5f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water, ElementOwner.Hero), "Hero fire melts enemy ice into hero water");
        }

        // ---------------------------------------------------------------- enemies standing in surfaces

        [Test]
        public void Enemies_TakeTheStatusOfHeroSurfaces_OnEntryAndEveryHalfSecond_ButIgnoreEnemySurfaces()
        {
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(bus: bus);
            EnemyBase poisoned = SpawnEnemy(1000, bus, X(0f), system);
            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 10f, ElementOwner.Hero, 10f);

            poisoned.Tick(0.01f);
            Assert.IsTrue(poisoned.HasStatus(StatusFlags.Poisoned), "Stepping in applies at once");
            Assert.AreEqual(1000, poisoned.CurrentHp, "A surface tick is not a hit");
            Assert.AreEqual(10f * rc.poisonSurfaceStrength * cfg.poisonedDpsFraction, poisoned.ElementStateSnapshot.PoisonedDps, 1e-3f);

            system.TickEnvironment(0.3f);
            poisoned.Tick(0.3f);
            Assert.AreEqual(cfg.poisonedDuration - 0.3f, poisoned.ElementStateSnapshot.PoisonedTime, 1e-3f);
            system.TickEnvironment(0.3f);
            poisoned.Tick(0.3f);
            Assert.AreEqual(cfg.poisonedDuration, poisoned.ElementStateSnapshot.PoisonedTime, 1e-3f, "Refreshed every surfaceTickInterval");
            Assert.Less(poisoned.CurrentHp, 1000);

            EnemyBase frozen = SpawnEnemy(1000, bus, X(10f), system);
            system.Surfaces.Create(SurfaceType.Water, X(10f), 1.5f, 10f, ElementOwner.Hero, 5f);
            frozen.Tick(0.01f);
            Assert.IsTrue(frozen.HasStatus(StatusFlags.Wet));
            system.Surfaces.Touch(Element.Frost, X(10f), 0.5f, ElementOwner.Hero, 5f);
            frozen.Tick(0.01f);
            Assert.IsTrue(frozen.IsFrozen, "The puddle froze under a wet enemy");

            EnemyBase shocked = SpawnEnemy(1000, bus, X(20f), system);
            system.Surfaces.Create(SurfaceType.Water, X(20f), 1.5f, 10f, ElementOwner.Hero, 20f);
            system.Surfaces.Touch(Element.Lightning, X(20f), 0.5f, ElementOwner.Hero, 20f);
            shocked.Tick(0.01f);
            Assert.IsTrue(shocked.HasStatus(StatusFlags.Stunned), "Current on a wet enemy stuns");
            Assert.AreEqual(1000 - Mathf.RoundToInt(20f * rc.electrifiedDamageFactor), shocked.CurrentHp);

            EnemyBase steamed = SpawnEnemy(1000, bus, X(30f), system);
            system.Clouds.Create(CloudType.Steam, X(30f), 2f, 5f, ElementOwner.Hero, 5f);
            steamed.Tick(0.01f);
            Assert.IsTrue(steamed.HasStatus(StatusFlags.Wet));
            Assert.IsTrue(steamed.HasStatus(StatusFlags.Blinded));

            EnemyBase untouched = SpawnEnemy(1000, bus, X(40f), system);
            system.Surfaces.Create(SurfaceType.Fire, X(40f), 1.5f, 10f, ElementOwner.Enemy, 50f);
            untouched.Tick(0.01f);
            Assert.AreEqual(StatusFlags.None, untouched.Statuses, "Enemy surfaces do not act on enemies");
        }

        [Test]
        public void IceUnderfoot_CanMakeAnEnemySlip_OncePerPatch()
        {
            rc.iceSlipChance = 1f;
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(bus: bus);
            EnemyBase enemy = SpawnEnemy(1000, bus, X(0f), system);
            system.Surfaces.Create(SurfaceType.Ice, X(0f), 2f, 10f, ElementOwner.Hero, 1f);

            enemy.Tick(0.01f);
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Stunned), "Stepping onto ice slips");
            Advance(system, 1f, enemy);
            Assert.IsFalse(enemy.HasStatus(StatusFlags.Stunned), "No second slip on the same ice");
        }

        // ---------------------------------------------------------------- visuals and budget

        [Test]
        public void Surfaces_DrawOnePuddleEach_AndRestyleWhenTheyTransform()
        {
            var visuals = Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(visuals, "Resources/SurfaceVisualConfig");
            var fx = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            disposables.Add(fx);
            ElementalSystem system = NewSystem(fx: fx, visuals: visuals);
            SurfaceVisuals look = system.SurfaceVisuals;
            Assert.IsNotNull(look, "A run with a look draws its puddles");

            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero, 5f);
            Assert.AreEqual(1, look.AliveCount);
            Assert.AreEqual(1, look.CountAlive(SurfaceType.Water, ElementOwner.Hero));
            Assert.AreEqual(0, fx.ActiveCount, "Puddles are no GroundFX quads since 21.7g");

            system.Surfaces.Touch(Element.Lightning, X(0f), 0.5f, ElementOwner.Hero, 5f);
            Assert.AreEqual(1, look.AliveCount, "Transformed in place");
            Assert.AreEqual(1, look.CountAlive(SurfaceType.ElectrifiedWater, ElementOwner.Hero));
            Assert.AreEqual(2, look.ActiveCount, "The water look fades out under the current");
            Advance(system, visuals.restyleSeconds + 0.1f);
            Assert.AreEqual(1, look.ActiveCount, "The old look is gone after the cross-fade");

            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero, 5f);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.ElectrifiedSteam));
            Assert.AreEqual(1, fx.ActiveCount, "The steam cloud still uses GroundFX");
            Assert.AreEqual(0, look.AliveCount, "The puddle boiled away");
            Advance(system, visuals.fadeSeconds + 0.1f);
            Assert.AreEqual(0, look.ActiveCount, "Its look shrank away");

            system.Clouds.Clear();
            Assert.AreEqual(0, fx.ActiveCount);
        }

        [Test]
        public void Clouds_PuffSoftBillboards_AndOnlyElectrifiedSteamFlashesLightning()
        {
            UseCloudLook();
            UnityEngine.Random.InitState(2117);
            ElementalSystem system = NewSystem();
            CloudSystem clouds = system.Clouds;

            clouds.Create(CloudType.Steam, X(0f), 3f, 10f, ElementOwner.Hero, 5f);
            Advance(system, 1f);
            Assert.Greater(clouds.PuffCount, 0, "Steam puffs");
            Assert.AreEqual(0, clouds.BoltCount, "Plain steam has no lightning");
            Assert.AreEqual(0, clouds.SparkCount, "Plain steam has no sparks");

            clouds.Create(CloudType.ElectrifiedSteam, X(20f), 4f, 10f, ElementOwner.Hero, 5f);
            int maxBolts = 0;
            int maxSparks = 0;
            for (int i = 0; i < 40; i++)
            {
                system.TickEnvironment(0.05f);
                maxBolts = Mathf.Max(maxBolts, clouds.BoltCount);
                maxSparks = Mathf.Max(maxSparks, clouds.SparkCount);
            }
            Assert.Greater(maxBolts, 0, "Electrified steam flashes lightning");
            Assert.Greater(maxSparks, 0, "...and crackles with sparks");

            // 21.7g: camera-facing soft sprites, not voxel cubes, which read as square cells from the top-down camera.
            ParticleSystemRenderer puffs = CloudRenderer("Steam Puffs");
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, puffs.renderMode);
            Assert.IsNotNull(puffs.sharedMaterial.mainTexture, "A soft puff sprite");
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, CloudRenderer("Steam Lightning").renderMode);
        }

        [Test]
        public void SurfacesCloudsAndPolling_AllocateNothingAfterWarmup()
        {
            // The cloud look too: puffs, sparks and lightning are emitted while measured.
            UseCloudLook();
            var bus = new GameEventBus();
            int reactions = 0;
            bus.Subscribe<ReactionTriggeredEvent>(_ => reactions++);
            var fx = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            disposables.Add(fx);
            // With the look (21.7g): puddle quads, splashes, cross-fades, neighbours, particles and lights included.
            var lights = new EffectLightBuffer();
            ElementalSystem system = NewSystem(bus: bus, stats: new RunStatistics(), fx: fx,
                visuals: Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH), lights: lights);
            Assert.IsNotNull(system.SurfaceVisuals);
            var enemies = new EnemyBase[24];
            for (int i = 0; i < enemies.Length; i++) enemies[i] = SpawnEnemy(1_000_000, bus, X(i % 6 * 1.5f, i / 6 * 1.5f), system);
            Physics.SyncTransforms();

            void Frame(int frame)
            {
                switch (frame % 40)
                {
                    case 0: system.Surfaces.Create(SurfaceType.Water, X(1f, 1f), 2.5f, 3f, ElementOwner.Hero, 10f); break;
                    case 5: system.Surfaces.Touch(Element.Lightning, X(1f, 1f), 0.5f, ElementOwner.Hero, 10f); break;
                    case 10: system.Surfaces.Create(SurfaceType.Poison, X(5f, 3f), 2f, 3f, ElementOwner.Hero, 10f); break;
                    case 12: system.Surfaces.Create(SurfaceType.Tar, X(7f, 3f), 1.5f, 3f, ElementOwner.Hero, 10f); break;
                    case 15: system.Surfaces.Touch(Element.Fire, X(5f, 3f), 0.5f, ElementOwner.Hero, 10f, 20f); break;
                    case 20: system.Surfaces.Create(SurfaceType.Fire, X(1f, 1f), 2f, 2f, ElementOwner.Hero, 10f); break;
                    case 25: system.Surfaces.Touch(Element.Lightning, X(1f, 1f), 1f, ElementOwner.Hero, 10f); break;
                    case 30: system.Surfaces.Create(SurfaceType.Ice, X(3f, 4f), 2f, 2f, ElementOwner.Enemy, 0f); break;
                }
                system.TickEnvironment(0.05f);
                fx.Tick(0.05f);
                for (int i = 0; i < enemies.Length; i++) enemies[i].Tick(0.05f);
            }

            for (int frame = 0; frame < 120; frame++) Frame(frame);
            Assert.Greater(reactions, 0, "The warmup must reach the reaction paths");
            int warm = reactions;

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int frame = 120; frame < 360; frame++) Frame(frame);
            int allocations = GcAllocs.End();

            Assert.Greater(reactions, warm, "Reactions keep happening while measured");
            Assert.Greater(system.Surfaces.ExplosionsTotal, 0);
            Assert.Greater(system.SurfaceVisuals.ActiveCount, 0, "Puddles were drawn while measured");
            Assert.Greater(system.Clouds.PuffCount, 0, "Steam puffs were emitted while measured");
            Assert.AreEqual(0, allocations, "Surfaces, clouds, chains and enemy polling must not allocate");
        }

        // ---------------------------------------------------------------- plumbing

        private static Vector3 X(float x, float z = 0f) => new Vector3(x, 0f, z);

        /// <summary>The cloud materials of the tuned asset on the test's field-default config.</summary>
        private void UseCloudLook()
        {
            var look = Resources.Load<ReactionConfig>(ReactionConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(look, "Resources/ReactionConfig");
            Assert.IsNotNull(look.cloudParticleMaterial, "Steam puff material");
            Assert.IsNotNull(look.cloudBoltMaterial, "Lightning material");
            rc.cloudParticleMaterial = look.cloudParticleMaterial;
            rc.cloudSparkMaterial = look.cloudSparkMaterial;
            rc.cloudBoltMaterial = look.cloudBoltMaterial;
            rc.cloudBoltSheetFrames = look.cloudBoltSheetFrames;
        }

        private static ParticleSystemRenderer CloudRenderer(string name)
        {
            // The cloud particles are scene objects (DontSave); prefab assets have no valid scene.
            foreach (ParticleSystemRenderer r in Resources.FindObjectsOfTypeAll<ParticleSystemRenderer>())
            {
                Transform parent = r.transform.parent;
                if (r.gameObject.scene.IsValid() && r.name == name && parent != null && parent.name == "Steam Cloud Particles")
                    return r;
            }
            Assert.Fail($"No cloud particle system '{name}'");
            return null;
        }

        private ElementalSystem NewSystem(GameEventBus bus = null, RunStatistics stats = null, HeroHealth hero = null,
            GroundFxSystem fx = null, SurfaceVisualConfig visuals = null, EffectLightBuffer lights = null)
        {
            var system = new ElementalSystem(cfg, rc, bus, stats, null, fx, hero, visuals, lights);
            disposables.Insert(0, system);
            return system;
        }

        private static void Advance(ElementalSystem system, float seconds, EnemyBase enemy = null)
        {
            const float step = 0.05f;
            for (float t = 0f; t < seconds - 0.0001f; t += step)
            {
                system.TickEnvironment(step);
                if (enemy != null) enemy.Tick(step);
            }
        }

        private static SurfaceInfo SurfaceAt(ElementalSystem system, Vector3 center)
        {
            for (int slot = 0; slot < system.Surfaces.Capacity; slot++)
            {
                if (system.Surfaces.TryGetSurface(slot, out SurfaceInfo info) &&
                    (info.Center - center).sqrMagnitude < 0.0001f) return info;
            }
            Assert.Fail($"No surface at {center}");
            return default;
        }

        private EnemyBase SpawnEnemy(int hp, GameEventBus bus, Vector3 position, ElementalSystem system = null)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.speed = 3f;
            data.contactDamage = 5;
            var go = Track(new GameObject("SurfaceEnemy"));
            go.layer = 8;
            go.transform.position = position;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, bus, 1f);
            if (system != null) enemy.SetElementalSystem(system);
            return enemy;
        }

        private (HeroHealth hero, HeroMovement movement, GameEventBus bus) CreateHero()
        {
            var bus = new GameEventBus();
            var stats = new HeroRuntimeStats();
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = 200;
            heroData.moveSpeed = 6f;
            heroData.passiveValue = 0f; // the default passive is +100% max HP

            var go = Track(new GameObject("SurfaceHero"));
            var health = go.AddComponent<HeroHealth>();
            var movement = go.AddComponent<HeroMovement>();
            SetPrivateField(health, "heroData", heroData);
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            health.SetRunRulesConfig(rules);
            health.Construct(stats, bus, null);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(health, null);

            SetPrivateField(movement, "heroData", heroData);
            movement.Construct(null, stats, null);
            typeof(HeroMovement).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(movement, null);
            return (health, movement, bus);
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            FieldInfo field = null;
            for (Type type = target.GetType(); type != null && field == null; type = type.BaseType)
                field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"Field {name}");
            field.SetValue(target, value);
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
