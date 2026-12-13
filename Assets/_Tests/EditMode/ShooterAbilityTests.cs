using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    public class ShooterAbilityTests
    {
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--) Object.DestroyImmediate(created[i]);
            created.Clear();
            Physics.SyncTransforms();
        }

        [Test]
        public void CountAndRicochetUpgrades_PrewarmTheNextOverlappingVolley()
        {
            var go = Track(new GameObject("Shooter test hero"));
            var shooter = go.AddComponent<ShooterAbility>();
            var data = AssetDatabase.LoadAssetAtPath<ShooterAbilityData>("Assets/_ScriptableObjects/Abilities/ShooterData.asset");
            shooter.Initialize(data);
            var container = (Transform)typeof(ProjectileAbilityBase<ShooterAbilityData>)
                .GetField("projectileContainer", InstanceFields).GetValue(shooter);

            var bus = new GameEventBus();
            var registry = new EnemyRegistry();
            for (int i = 1; i <= 12; i++) Spawn(registry, bus, null, i * 0.7f);
            Physics.SyncTransforms();

            var fire = (Action)typeof(ShooterAbility).GetMethod("Fire", InstanceFields).CreateDelegate(typeof(Action), shooter);
            // Warm target lookup with multiple targets before measuring the newly created bolts.
            shooter.ApplyModifier(ModifierType.Count, 1f);
            fire();
            var previousShot = container.GetComponentInChildren<ShooterProjectile>();
            Assert.That(previousShot, Is.Not.Null);
            int initialCapacity = container.childCount;

            shooter.ApplyModifier(ModifierType.Count, 9f);
            shooter.ApplyModifier(ModifierType.RicochetCount, 9f);
            while (shooter.Level < 20) shooter.IncrementLevel();
            int upgradedCapacity = container.childCount;
            Assert.That(upgradedCapacity, Is.GreaterThan(initialCapacity));
            Assert.That(shooter.Readout.Count, Is.EqualTo(12));
            Assert.That(GcAllocs.CanCount(), Is.True);

            GcAllocs.Begin();
            fire();
            fire();
            int allocations = GcAllocs.End();

            Assert.That(allocations, Is.Zero);
            Assert.That(previousShot.gameObject.activeSelf, Is.True);
            Assert.That(container.GetComponentsInChildren<ShooterProjectile>().Length, Is.EqualTo(26));
            Assert.That(container.childCount, Is.EqualTo(upgradedCapacity));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void RicochetCard_ReusesDamageAndElement_AndHitsTheNearestUnhitEnemy(int picks)
        {
            var registry = new EnemyRegistry();
            var elementConfig = Track(ScriptableObject.CreateInstance<ElementConfig>());
            var reactionConfig = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            var bus = new GameEventBus();
            using var elements = new ElementalSystem(elementConfig, reactionConfig, bus);
            var hero = Track(new GameObject("Shooter test hero")).AddComponent<HeroAbilities>();
            hero.Construct(new HeroRuntimeStats(), bus, elemental: elements, enemyRegistry: registry);

            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            var card = (AbilityCardData)catalog.cards.Find(c => c is AbilityCardData item && item.abilityData.id == "Shooter");
            var modifier = (AbilityModifierCardData)card.unlockedModifiers.Find(c => c is AbilityModifierCardData item && item.modifierType == ModifierType.RicochetCount);
            Assert.Contains(modifier, catalog.cards);
            Assert.AreEqual(CardRarity.Rare, modifier.rarity);
            Assert.AreEqual(0, modifier.maxPicks);
            Assert.IsNotNull(modifier.icon);
            var applier = new UpgradeApplier(null, null, hero);
            applier.ApplyCard(card, null);
            for (int i = 0; i < picks; i++) applier.ApplyCard(modifier, null);
            Assert.AreEqual(picks + 1, hero.GetAbilityLevel("Shooter"));
            var shooter = hero.GetActiveAbility<ShooterAbility>();
            var container = (Transform)typeof(ProjectileAbilityBase<ShooterAbilityData>).GetField("projectileContainer", InstanceFields).GetValue(shooter);
            Track(container.gameObject);

            var first = Spawn(registry, bus, elements, 1f);
            var further = Spawn(registry, bus, elements, 5f);
            var next = Spawn(registry, bus, elements, 3f);
            var outside = Spawn(registry, bus, elements, 12f);
            elements.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 0.8f, 10f, ElementOwner.Hero);
            elements.Surfaces.Create(SurfaceType.Water, next.transform.position, 0.8f, 10f, ElementOwner.Enemy);
            Physics.SyncTransforms();

            typeof(ShooterAbility).GetMethod("Fire", InstanceFields).Invoke(shooter, null);
            var shot = container.GetComponentInChildren<ShooterProjectile>();
            Assert.IsNotNull(shot);
            var find = (Func<Vector3, EnemyBase>)typeof(ShooterProjectile).GetMethod("FindRicochetTarget", InstanceFields)
                .CreateDelegate(typeof(Func<Vector3, EnemyBase>), shot);

            shot.StepSimulation(1f);
            int damage = 100 - first.CurrentHp;
            Assert.Greater(damage, 0);
            Assert.AreEqual(Element.Fire, shot.CurrentElement);
            Assert.AreEqual(100, next.CurrentHp);

            if (picks > 0)
            {
                Vector3 origin = first.transform.position;
                Assert.AreSame(next, find(origin));
                Assert.IsTrue(GcAllocs.CanCount());
                EnemyBase found = null;
                GcAllocs.Begin();
                for (int i = 0; i < 100; i++) found = find(origin);
                int allocations = GcAllocs.End();
                Assert.AreSame(next, found);
                Assert.AreEqual(0, allocations);
            }

            shot.StepSimulation(1f);
            shot.StepSimulation(1f);
            Assert.AreEqual(100 - damage, first.CurrentHp);
            Assert.AreEqual(100 - (picks >= 1 ? damage : 0), next.CurrentHp);
            Assert.AreEqual(100 - (picks >= 2 ? damage : 0), further.CurrentHp);
            Assert.AreEqual(100, outside.CurrentHp);
            Assert.AreEqual(Element.Fire, shot.CurrentElement);
            Assert.IsFalse(shot.gameObject.activeSelf);
        }

        private EnemyBase Spawn(EnemyRegistry registry, GameEventBus bus, ElementalSystem elements, float x)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 100;
            var go = Track(new GameObject("Shooter test enemy"));
            go.layer = LayerMask.NameToLayer("Enemy");
            go.transform.position = Vector3.right * x;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, bus, 1f);
            enemy.SetElementalSystem(elements);
            registry.Add(enemy);
            return enemy;
        }

        private T Track<T>(T item) where T : Object
        {
            created.Add(item);
            return item;
        }
    }
}
