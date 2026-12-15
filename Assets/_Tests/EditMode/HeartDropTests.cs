using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.LevelUp;
using ProjectB.Player;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Healing hearts (author 15.12.2026): an enemy drops one with a 2 % chance (5 % until the author lowered it the same day), it heals 10 % of max HP, the magnet
    /// leaves hearts on the ground while HP is full. The star "Heart Chance" is covered in ConstellationTreeTests.
    /// </summary>
    public class HeartDropTests
    {
        private GameEventBus bus;
        private PickupConfig config;
        private GameObject heroGo;
        private HeroHealth hero;
        private HeartDropService service;

        [SetUp]
        public void SetUp()
        {
            bus = new GameEventBus();
            config = ScriptableObject.CreateInstance<PickupConfig>();
            heroGo = new GameObject("TestHero");
            hero = heroGo.AddComponent<HeroHealth>();
            hero.Construct(new HeroRuntimeStats(), bus);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(hero, null);
            service = new HeartDropService(bus, hero, config);
        }

        [TearDown]
        public void TearDown()
        {
            service.Dispose();
            bus.Dispose();
            Object.DestroyImmediate(heroGo);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void ShippedConfig_FivePercentChance_TenPercentHeal_WithPrefab()
        {
            var shipped = Resources.Load<PickupConfig>(PickupConfig.DEFAULT_RESOURCE_PATH);
            Assert.AreEqual(0.02f, shipped.heartDropChance, 1e-6f);
            Assert.AreEqual(0.10f, shipped.heartHealPercent, 1e-6f);
            Assert.IsNotNull(shipped.heartPrefab, "PickupConfig needs HeartPickup.prefab");
            Assert.IsNotNull(shipped.heartPrefab.GetComponent<HeartPickup>());
            Assert.IsNotNull(shipped.heartPrefab.GetComponentInChildren<MeshRenderer>(), "The heart model is a child (logic and visual apart)");
        }

        [Test]
        public void Drop_RollsAgainstTheChance_SummonedAndBossDropNothing()
        {
            Assert.AreEqual(0.02f, service.DropChance, 1e-6f);
            Assert.IsNull(service.TryDrop(Vector3.zero, false, false, 0.02f), "Roll at the chance misses");
            Assert.IsNotNull(service.TryDrop(Vector3.zero, false, false, 0.019f), "Roll under the chance drops");
            Assert.IsNull(service.TryDrop(Vector3.zero, true, false, 0f), "Summoned minions drop no hearts");
            Assert.IsNull(service.TryDrop(Vector3.zero, false, true, 0f), "The map's boss drops no heart");
            Assert.AreEqual(1, service.ActiveCount);
        }

        [Test]
        public void Drop_StopsAtTheArenaCap()
        {
            config.maxActiveHearts = 3;
            for (int i = 0; i < 3; i++) Assert.IsNotNull(service.TryDrop(Vector3.zero, false, false, 0f));
            Assert.IsNull(service.TryDrop(Vector3.zero, false, false, 0f));
            Assert.AreEqual(3, service.ActiveCount);
        }

        [Test]
        public void Heart_InMagnetRadius_HealsTenPercentOfMaxHp_AndShowsIt()
        {
            int healed = 0;
            System.Action<HeroHealedEvent> onHealed = e => healed += e.Amount;
            bus.Subscribe(onHealed);
            hero.TakeDamage(50, "test");
            Assert.AreEqual(50, hero.CurrentHp);

            service.Spawn(new Vector3(1.5f, 0.25f, 0f));
            for (int i = 0; i < 10 && service.ActiveCount > 0; i++) service.Step(0.1f);

            Assert.AreEqual(0, service.ActiveCount, "The heart reached the hero");
            Assert.AreEqual(60, hero.CurrentHp, "10 % of 100 max HP");
            Assert.AreEqual(10, healed, "HeroHealedEvent shows +10");
            bus.Unsubscribe(onHealed);
        }

        [Test]
        public void Heart_WaitsOnTheGround_WhileHpIsFull_AndOutsideTheMagnet()
        {
            HeartPickup near = service.Spawn(new Vector3(1.5f, 0.25f, 0f));
            HeartPickup far = service.Spawn(new Vector3(10f, 0.25f, 0f));
            for (int i = 0; i < 10; i++) service.Step(0.1f);
            Assert.AreEqual(2, service.ActiveCount);
            Assert.IsFalse(near.IsMagnetized, "Full HP: the magnet leaves it");

            hero.TakeDamage(30, "test");
            for (int i = 0; i < 10; i++) service.Step(0.1f);
            Assert.AreEqual(1, service.ActiveCount, "The near heart healed");
            Assert.AreSame(far, service.ActiveHearts[0]);
            Assert.IsFalse(far.IsMagnetized, "Outside the magnet radius");
            Assert.AreEqual(80, hero.CurrentHp);
        }
    }
}
