using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.4a: element power from one table by hero level (<see cref="ElementPower"/>, <see cref="ElementPowerConfig"/>).
    /// A puddle, a status or a reaction does not remember the hit that made it; its power is the table times the
    /// owner's factor when it lands (brief 22.4, section 14.8).
    /// </summary>
    public class ElementPowerTests
    {
        private ElementConfig cfg;
        private ReactionConfig rc;
        private ElementPowerConfig table;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets: the numbers below are the brief's level 1.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            rc.iceSlipChance = 0f;
            rc.enemyPollFrames = 1;
            table = Track(ScriptableObject.CreateInstance<ElementPowerConfig>());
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
        public void LevelOne_GivesTheNumbersOfTheBrief()
        {
            var power = new ElementPower(table, rc, null, null, null);
            Assert.AreEqual(1, power.HeroLevel);
            Assert.AreEqual(1f, power.Factor(ElementOwner.Hero), 1e-5f);
            Assert.AreEqual(2f, power.BurningPerSecond(ElementOwner.Hero), 1e-5f, "Fire 2 per second");
            Assert.AreEqual(4.5f, power.PoisonedPerSecond(ElementOwner.Hero), 1e-5f, "Poison 4.5 per second");
            Assert.AreEqual(5, power.CurrentPerTick(ElementOwner.Hero), "Current 5 per 0.5 s tick");
            Assert.AreEqual(50, power.ExplosionDamage(ElementOwner.Hero), "Explosion 50");
            Assert.AreEqual(0f, power.StatusDps(Element.Water, ElementOwner.Hero), "Wet has no damage");
        }

        [Test]
        public void TheHit_DoesNotSetTheStatus()
        {
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(new ElementPower(table, rc, null, null, null), bus);
            EnemyBase weak = SpawnEnemy(100_000, bus, new Vector3(0f, 0f, 0f), system);
            EnemyBase strong = SpawnEnemy(100_000, bus, new Vector3(5f, 0f, 0f), system);

            weak.TakeDamageFrom(5, false, Vector3.zero, isAoE: true, knockbackScale: 0f, element: Element.Fire, elementSource: 101);
            strong.TakeDamageFrom(5000, false, Vector3.zero, isAoE: true, knockbackScale: 0f, element: Element.Fire, elementSource: 101);
            Assert.AreEqual(table.burningPerSecond, weak.ElementStateSnapshot.BurningBaseDps, 1e-4f);
            Assert.AreEqual(table.burningPerSecond, strong.ElementStateSnapshot.BurningBaseDps, 1e-4f,
                "A thousand times the hit, the same burning");
        }

        [Test]
        public void APuddleOfLevelOne_BurnsAsTheHeroLevelIsWhenTheEnemyStepsIn()
        {
            var bus = new GameEventBus();
            GameObject heroGo = Track(new GameObject("ElementPowerHero"));
            var experience = heroGo.AddComponent<HeroExperience>();
            var power = new ElementPower(table, rc, null, experience, null);
            ElementalSystem system = NewSystem(power, bus);

            system.Surfaces.Create(SurfaceType.Fire, new Vector3(0f, 0f, 0f), 1.5f, 30f, ElementOwner.Hero);
            for (int i = 0; i < 10; i++) experience.ForceLevelUp();
            Assert.AreEqual(11, power.HeroLevel);
            Assert.AreEqual(1.5f, power.Factor(ElementOwner.Hero), 1e-5f, "+5 % per level after the first");

            EnemyBase enemy = SpawnEnemy(100_000, bus, new Vector3(0f, 0f, 0f), system);
            enemy.Tick(0.01f);
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Burning));
            Assert.AreEqual(3f, enemy.ElementStateSnapshot.BurningBaseDps, 1e-4f,
                "The fire laid at level 1 burns at 3 per second at level 11");
        }

        [Test]
        public void HeroFactor_MultipliesLevelAbilityDamageAndElementalDamage()
        {
            var stats = new HeroRuntimeStats();
            stats.AddGlobalDamagePercent(50f);
            typeof(HeroRuntimeStats).GetProperty(nameof(HeroRuntimeStats.ElementalDamageMultiplier))
                .SetValue(stats, 1.2f);
            var power = new ElementPower(table, rc, stats, null, null);

            Assert.AreEqual(1.5f * 1.2f, power.Factor(ElementOwner.Hero), 1e-4f);
            Assert.AreEqual(2f * 1.8f, power.BurningPerSecond(ElementOwner.Hero), 1e-4f);
            Assert.AreEqual(90, power.ExplosionDamage(ElementOwner.Hero));
            Assert.AreEqual(1f, power.Factor(ElementOwner.Enemy), 1e-5f, "Hero bonuses do not reach enemy puddles");
        }

        [Test]
        public void EnemySide_FollowsTheScheduleDamage_NotTheHero()
        {
            var scaling = new EnemyScaling(new RunScheduleProvider(), new RunClock());
            scaling.PinSeconds(300f);
            var stats = new HeroRuntimeStats();
            stats.AddGlobalDamagePercent(100f);
            var power = new ElementPower(table, rc, stats, null, scaling);

            float atFive = scaling.Schedule.EvaluateDamage(300f);
            Assert.Greater(atFive, 1f, "Enemies hit harder at 5:00 than at the start");
            Assert.AreEqual(atFive, power.Factor(ElementOwner.Enemy), 1e-4f);
            Assert.AreEqual(Mathf.RoundToInt(table.explosionDamage * atFive), power.ExplosionDamage(ElementOwner.Enemy));
            power.PinHeroLevel(40);
            Assert.AreEqual(atFive, power.Factor(ElementOwner.Enemy), 1e-4f, "The hero level does not reach enemy puddles");
        }

        [Test]
        public void Wildfire_IsOneMultiplierOfThree_NotTwoAndAHalfOnTop()
        {
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(new ElementPower(table, rc, null, null, null), bus);
            system.Surfaces.Create(SurfaceType.Tar, new Vector3(0f, 0f, 0f), 1.5f, 30f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Fire, new Vector3(0f, 0f, 0f), 0.5f, ElementOwner.Hero);
            for (int i = 0; i < 40; i++) system.TickEnvironment(0.05f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire), "The tar burns");

            EnemyBase enemy = SpawnEnemy(100_000, bus, new Vector3(0f, 0f, 0f), system);
            enemy.Tick(0.01f);
            Assert.IsTrue(enemy.ElementStateSnapshot.BurnFromWildfire);
            int before = enemy.CurrentHp;
            for (int i = 0; i < 8; i++) enemy.Tick(0.125f);
            int burned = before - enemy.CurrentHp;
            Assert.AreEqual(Mathf.RoundToInt(table.burningPerSecond * rc.wildfireBurnMultiplier), burned,
                "Wildfire burns 2 x 3 = 6 per second at level 1");
        }

        [Test]
        public void PinHeroLevel_OverridesTheHero_AndZeroFollowsItAgain_ButNotOnTheSharedDefault()
        {
            GameObject heroGo = Track(new GameObject("ElementPowerHero"));
            var experience = heroGo.AddComponent<HeroExperience>();
            experience.ForceLevelUp();
            var power = new ElementPower(table, rc, null, experience, null);
            Assert.AreEqual(2, power.HeroLevel);

            power.PinHeroLevel(43);
            Assert.AreEqual(43, power.HeroLevel);
            Assert.AreEqual(43, power.PinnedHeroLevel);
            Assert.AreEqual(1f + 0.05f * 42, power.Factor(ElementOwner.Hero), 1e-4f);
            power.PinHeroLevel(0);
            Assert.AreEqual(2, power.HeroLevel);

            ElementPower.Default.PinHeroLevel(20);
            Assert.AreEqual(1, ElementPower.Default.HeroLevel, "The shared default is the bare table");
        }

        [Test]
        public void StatusDps_AllocatesNothing()
        {
            var stats = new HeroRuntimeStats();
            var scaling = new EnemyScaling(new RunScheduleProvider(), new RunClock());
            var power = new ElementPower(table, rc, stats, null, scaling);
            float sum = 0f;
            for (int i = 0; i < 10; i++) sum += power.StatusDps(Element.Fire, ElementOwner.Enemy);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 1000; i++)
            {
                ElementOwner owner = (i & 1) == 0 ? ElementOwner.Hero : ElementOwner.Enemy;
                sum += power.StatusDps(i % 3 == 0 ? Element.Fire : Element.Poison, owner);
                sum += power.CurrentPerTick(owner) + power.ExplosionDamage(owner);
            }
            int allocations = GcAllocs.End();
            Assert.Greater(sum, 0f);
            Assert.AreEqual(0, allocations, "Reading the table must not allocate");
        }

        // ---------------------------------------------------------------- plumbing

        private ElementalSystem NewSystem(ElementPower power, GameEventBus bus)
        {
            var system = new ElementalSystem(cfg, rc, bus, null, null, null, null, null, null, power);
            disposables.Insert(0, system);
            return system;
        }

        private EnemyBase SpawnEnemy(int hp, GameEventBus bus, Vector3 position, ElementalSystem system)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.speed = 0f;
            data.contactDamage = 5;
            var go = Track(new GameObject("ElementPowerEnemy"));
            go.layer = 8;
            go.transform.position = position;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, bus, 1f);
            enemy.SetElementalSystem(system);
            return enemy;
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
