using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    public sealed class IceHazardTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--) Object.DestroyImmediate(created[i]);
            created.Clear();
        }

        [TestCase(424242)]
        [TestCase(2233)]
        public void GeysersFitTheSnow_AvoidLakesTheStartAndProps_AndFollowTheSeed(int seed)
        {
            var arena = Resources.Load<ArenaConfig>("Maps/ArenaConfig_Ice");
            var random = new System.Random(unchecked(seed * 43 + 2097));
            var offset = new Vector2((float)random.NextDouble(), (float)random.NextDouble()) * 1000f;
            var assembly = typeof(ArenaGenerator).Assembly;
            Type lakeType = assembly.GetType("ProjectB.Arena.FrozenLakeMap", throwOnError: true);
            using var lakes = (IDisposable)Activator.CreateInstance(lakeType, arena, seed, offset);
            MethodInfo overlaps = lakeType.GetMethod("Overlaps");
            Type layoutType = assembly.GetType("ProjectB.Arena.IceGeyserLayout", throwOnError: true);
            MethodInfo generate = layoutType.GetMethod("Generate");
            PropertyInfo results = layoutType.GetProperty("Positions");
            IReadOnlyList<Vector3> Layout(ArenaConfig config, Vector3[] props, float[] radii)
            {
                object layout = generate.Invoke(null, new object[]
                {
                    config, seed, offset, lakes, props, radii, Array.Empty<ExplosiveBarrel>(), null, Vector3.zero
                });
                return layout != null ? (IReadOnlyList<Vector3>)results.GetValue(layout) : Array.Empty<Vector3>();
            }

            var positions = Layout(arena, Array.Empty<Vector3>(), Array.Empty<float>());
            CollectionAssert.AreEqual(positions, Layout(arena, Array.Empty<Vector3>(), Array.Empty<float>()));
            Assert.That(positions.Count, Is.InRange(280, 430));
            Assert.That(positions.Count(pos => pos.sqrMagnitude <= 105f * 105f), Is.InRange(40, 65));
            Assert.IsTrue(positions.Any(pos => pos.x > 230f) && positions.Any(pos => pos.x < -230f));
            Assert.IsTrue(positions.Any(pos => pos.z > 230f) && positions.Any(pos => pos.z < -230f));
            Assert.That(arena.Geysers.VentPrefab.GetComponentsInChildren<Collider>(true), Is.Empty);
            var withProp = Layout(arena, new[] { positions[0] }, new[] { 2f });
            CollectionAssert.DoesNotContain(withProp, positions[0]);

            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 pos = positions[i];
                Assert.That(pos.magnitude, Is.GreaterThanOrEqualTo(arena.Geysers.SafeRadius));
                Assert.IsFalse((bool)overlaps.Invoke(lakes, new object[] { pos.x, pos.z, arena.Geysers.VentClearance }));
                for (int j = 0; j < i; j++)
                    Assert.That(Vector3.Distance(positions[j], pos), Is.GreaterThanOrEqualTo(arena.Geysers.MinSpacing));
            }

            var forest = Resources.Load<MapData>("Maps/Map_NightForest").arena;
            var swamp = Resources.Load<ArenaConfig>("Maps/ArenaConfig_Swamp");
            if (forest == null) forest = UnityEditor.AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.That(Layout(forest, Array.Empty<Vector3>(), Array.Empty<float>()), Is.Empty);
            Assert.That(Layout(swamp, Array.Empty<Vector3>(), Array.Empty<float>()), Is.Empty);
        }

        [Test]
        public void GeyserWarnsBeforeHittingBothSides_FreezesWithoutStoppingTheHero_ThenLeavesIce()
        {
            var hero = CreateHero();
            var enemy = CreateEnemy();
            using var ground = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            using var elemental = new ElementalSystem(null, null, groundFx: ground);
            var status = new HeroElementStatus(elemental, hero, null, null, null, null);
            var registry = new EnemyRegistry();
            registry.Add(enemy);
            var impact = new FrostHazardImpact(elemental, status, registry);
            using var geysers = new IceGeyserSystem(null, null, null, hero, ground, elemental, impact);
            var config = new GeyserSettings { IdleSeconds = Vector2.one };
            Method<IceGeyserSystem>("Build").Invoke(geysers, new object[] { config, new[] { Vector3.zero }, 123, null });
            var step = (Action<float, Vector3>)Method<IceGeyserSystem>("Advance").CreateDelegate(
                typeof(Action<float, Vector3>), geysers);

            int heroHp = hero.CurrentHp;
            int enemyHp = enemy.CurrentHp;
            step(1.01f, Vector3.zero);
            Assert.AreEqual(IceGeyserSystem.Phase.Warning, geysers.GetPhase(0));
            Assert.AreEqual(1, ground.ActiveCount);
            Assert.AreEqual(heroHp, hero.CurrentHp);
            Assert.AreEqual(enemyHp, enemy.CurrentHp);

            step(config.WarningSeconds, Vector3.zero);
            Assert.AreEqual(IceGeyserSystem.Phase.Eruption, geysers.GetPhase(0));
            Assert.AreEqual(heroHp - elemental.Power.ColdHazardDamage(true, ElementOwner.Enemy), hero.CurrentHp);
            Assert.AreEqual(enemyHp - elemental.Power.ColdHazardDamage(true, ElementOwner.Hero), enemy.CurrentHp);
            Assert.IsTrue(enemy.IsFrozen);
            Assert.IsTrue((status.Flags & StatusFlags.Frozen) != 0);
            Assert.That(status.SpeedFactor, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.AreEqual(IceGeyserSystem.SourceId, hero.LastDamageSourceId);
            Assert.That(elemental.Surfaces.ActiveCount, Is.Zero);

            step(config.EruptionSeconds, Vector3.zero);
            Assert.AreEqual(IceGeyserSystem.Phase.Idle, geysers.GetPhase(0));
            Assert.IsTrue(elemental.Surfaces.HasSurfaceAt(Vector3.zero, SurfaceType.Ice));
            Assert.That(elemental.Surfaces.CountOf(SurfaceType.Ice, ElementOwner.Enemy), Is.Positive);
        }

        [Test]
        public void DistantGeyserKeepsItsClock_SkipsEffectsAndCannotHitOnArrivalMidCycle()
        {
            var hero = CreateHero();
            var enemy = CreateEnemy();
            using var ground = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            using var elemental = new ElementalSystem(null, null, groundFx: ground);
            var status = new HeroElementStatus(elemental, hero, null, null, null, null);
            var registry = new EnemyRegistry();
            registry.Add(enemy);
            using var geysers = new IceGeyserSystem(null, null, null, hero, ground, elemental,
                new FrostHazardImpact(elemental, status, registry));
            var config = new GeyserSettings { IdleSeconds = Vector2.one };
            Method<IceGeyserSystem>("Build").Invoke(geysers, new object[] { config, new[] { Vector3.zero }, 123, null });
            var step = (Action<float, Vector3>)Method<IceGeyserSystem>("Advance").CreateDelegate(
                typeof(Action<float, Vector3>), geysers);
            Vector3 far = Vector3.right * 200f;
            int enemyHp = enemy.CurrentHp;

            step(1.01f, far);
            Assert.AreEqual(IceGeyserSystem.Phase.Warning, geysers.GetPhase(0));
            Assert.That(ground.ActiveCount, Is.Zero);
            step(config.WarningSeconds, Vector3.zero);
            Assert.AreEqual(IceGeyserSystem.Phase.Eruption, geysers.GetPhase(0));
            Assert.That(enemy.CurrentHp, Is.EqualTo(enemyHp));
            step(config.EruptionSeconds, far);
            Assert.AreEqual(IceGeyserSystem.Phase.Idle, geysers.GetPhase(0));
            Assert.That(elemental.Surfaces.ActiveCount, Is.Zero);

            step(1.01f, Vector3.zero);
            Assert.That(ground.ActiveCount, Is.EqualTo(1));
            step(config.WarningSeconds, far);
            Assert.That(ground.ActiveCount, Is.Zero);
            Assert.That(enemy.CurrentHp, Is.EqualTo(enemyHp));
        }

        [Test]
        public void HailWarns_FreezesWater_HitsBothSides_AndReleasesWarningsWhenStopped()
        {
            var hero = CreateHero();
            var enemy = CreateEnemy();
            using var ground = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            using var elemental = new ElementalSystem(null, null, groundFx: ground);
            var status = new HeroElementStatus(elemental, hero, null, null, null, null);
            var registry = new EnemyRegistry();
            registry.Add(enemy);
            var config = Track(ScriptableObject.CreateInstance<HailConfig>());
            config.distanceFromHero = Vector2.zero;
            using var hail = new HailEvent(config, null, null, null, hero, null, null, ground, elemental,
                new FrostHazardImpact(elemental, status, registry));

            var step = (Action<float, Vector3, Vector3, float>)Method<HailEvent>("Advance").CreateDelegate(
                typeof(Action<float, Vector3, Vector3, float>), hail);
            Method<HailEvent>("Begin").Invoke(hail, new object[] { 123 });
            elemental.Surfaces.Create(SurfaceType.Water, Vector3.zero, 2.5f, 5f, ElementOwner.Hero);
            int heroHp = hero.CurrentHp;
            int enemyHp = enemy.CurrentHp;
            step(0.01f, Vector3.zero, Vector3.zero, 500f);
            Assert.AreEqual(1, ground.ActiveCount);
            Assert.IsTrue(elemental.Surfaces.HasSurfaceAt(Vector3.zero, SurfaceType.Water));
            Assert.AreEqual(heroHp, hero.CurrentHp);

            step(config.warning + 0.01f, Vector3.zero, Vector3.zero, 500f);
            Assert.That(hero.CurrentHp, Is.LessThan(heroHp));
            Assert.That(enemy.CurrentHp, Is.LessThan(enemyHp));
            Assert.IsTrue((status.Flags & StatusFlags.Chilled) != 0);
            Assert.AreEqual(HailEvent.SourceId, hero.LastDamageSourceId);
            for (int i = 0; i < 6; i++) elemental.TickEnvironment(0.1f);
            Assert.IsTrue(elemental.Surfaces.HasSurfaceAt(Vector3.zero, SurfaceType.Ice));
            hail.Stop();
            ground.Tick(1f);
            Assert.That(ground.ActiveCount, Is.Zero);
        }

        [Test]
        public void GeysersWaitForTheFirstStep_AndTheBossClearsWarnings()
        {
            var arena = Track(new GameObject("Cold Hazard Arena")).AddComponent<ArenaGenerator>();
            var hero = CreateHero();
            using var bus = new GameEventBus();
            using var ground = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            using var elemental = new ElementalSystem(null, null, groundFx: ground);
            var status = new HeroElementStatus(elemental, hero, null, null, null, null);
            var gate = new RunStartGate(true, new MoveInputService());
            using var geysers = new IceGeyserSystem(arena, null, gate, hero, ground, elemental,
                new FrostHazardImpact(elemental, status, new EnemyRegistry()), bus);
            geysers.Initialize();
            var config = new GeyserSettings { IdleSeconds = Vector2.one };
            Method<IceGeyserSystem>("Build").Invoke(geysers, new object[] { config, new[] { Vector3.zero }, 123, null });
            geysers.Tick();
            Assert.AreEqual(IceGeyserSystem.Phase.Idle, geysers.GetPhase(0));
            Assert.That(ground.ActiveCount, Is.Zero);

            gate.Release();
            Method<IceGeyserSystem>("Advance").Invoke(geysers, new object[] { 1.01f, Vector3.zero });
            Assert.That(ground.ActiveCount, Is.EqualTo(1));
            bus.Publish(new RunPhaseChangedEvent(RunPhase.Horde, RunPhase.Boss, 900f));
            geysers.Tick();
            Assert.That(ground.ActiveCount, Is.Zero);
            Assert.AreEqual(IceGeyserSystem.Phase.Idle, geysers.GetPhase(0));
        }

        [Test]
        public void WarmHazards_AdvanceAcrossAllPhasesWithoutManagedAllocations()
        {
            var hero = CreateHero();
            var enemy = CreateEnemy();
            using var ground = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            using var elemental = new ElementalSystem(null, null, groundFx: ground);
            var status = new HeroElementStatus(elemental, hero, null, null, null, null);
            var registry = new EnemyRegistry();
            registry.Add(enemy);
            var impact = new FrostHazardImpact(elemental, status, registry);
            using var geysers = new IceGeyserSystem(null, null, null, hero, ground, elemental, impact);
            var geyserConfig = new GeyserSettings
            {
                IdleSeconds = Vector2.one,
                SteamMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/SteamCloudMat.mat")
            };
            var positions = new Vector3[360];
            for (int i = 1; i < positions.Length; i++)
                positions[i] = new Vector3(70f + (i % 15) * 12f, 0f, -144f + (i / 15) * 12f);
            Method<IceGeyserSystem>("Build").Invoke(geysers, new object[] { geyserConfig, positions, 123, null });
            var geyserStep = (Action<float, Vector3>)Method<IceGeyserSystem>("Advance").CreateDelegate(
                typeof(Action<float, Vector3>), geysers);
            var hailConfig = Track(ScriptableObject.CreateInstance<HailConfig>());
            hailConfig.distanceFromHero = Vector2.zero;
            using var hail = new HailEvent(hailConfig, null, null, null, hero, null, null, ground, elemental, impact);
            var hailStep = (Action<float, Vector3, Vector3, float>)Method<HailEvent>("Advance").CreateDelegate(
                typeof(Action<float, Vector3, Vector3, float>), hail);
            var begin = (Action<int>)Method<HailEvent>("Begin").CreateDelegate(typeof(Action<int>), hail);
            begin(123);

            void Simulate(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    geyserStep(0.05f, Vector3.zero);
                    hailStep(0.05f, Vector3.zero, Vector3.zero, 500f);
                    elemental.TickEnvironment(0.05f);
                    ground.Tick(0.05f);
                    status.Tick(0.05f);
                    hero.TickInvulnerability(0.05f);
                }
            }

            Simulate(120);
            Assert.IsTrue(GcAllocs.CanCount());
            Assert.That(hero.CurrentHp, Is.LessThan(hero.MaxHp));
            int before = hero.CurrentHp;
            GcAllocs.Begin();
            Simulate(120);
            int allocations = GcAllocs.End();
            Assert.That(hero.CurrentHp, Is.LessThan(before));
            Assert.AreEqual(0, allocations);
        }

        private HeroHealth CreateHero()
        {
            var data = Track(ScriptableObject.CreateInstance<HeroData>());
            data.maxHp = 2000;
            data.passiveValue = 0f;
            var hero = Track(new GameObject("Cold Hazard Hero")).AddComponent<HeroHealth>();
            typeof(HeroHealth).GetField("heroData", Instance).SetValue(hero, data);
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            hero.Construct(new HeroRuntimeStats(), new GameEventBus(), null, rules);
            Method<HeroHealth>("Start").Invoke(hero, null);
            return hero;
        }

        private EnemyBase CreateEnemy()
        {
            var enemy = Track(new GameObject("Cold Hazard Enemy")).AddComponent<EnemyBase>();
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 2000;
            enemy.Initialize(data, null, null, new GameEventBus(), 1f);
            return enemy;
        }

        private static MethodInfo Method<T>(string name) => typeof(T).GetMethod(name, Instance);
        private T Track<T>(T value) where T : Object
        {
            created.Add(value);
            return value;
        }
    }
}
