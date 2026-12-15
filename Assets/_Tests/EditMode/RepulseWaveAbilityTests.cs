using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.UI;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    public sealed class RepulseWaveAbilityTests
    {
        [Test]
        public void RepulseWave_PushesTheWholeCrowdInRangeWithoutDamageOrAllocations()
        {
            var root = new GameObject("Repulse Wave test");
            var enemyData = ScriptableObject.CreateInstance<EnemyData>();
            try
            {
                var waveData = AssetDatabase.LoadAssetAtPath<RepulseWaveAbilityData>(
                    "Assets/_ScriptableObjects/Abilities/GuardianShieldData.asset");
                var registry = new EnemyRegistry();
                var bus = new GameEventBus();
                var hero = root.AddComponent<HeroAbilities>();
                hero.Construct(new HeroRuntimeStats(), bus, enemyRegistry: registry);
                Assert.IsTrue(hero.AddAbility(waveData));
                var wave = hero.GetActiveAbility<RepulseWaveAbility>();
                enemyData.hp = 100;
                enemyData.speed = 0f;

                EnemyBase Spawn(Vector3 point)
                {
                    var obj = new GameObject("Enemy") { layer = 8 };
                    obj.transform.SetParent(root.transform, false);
                    obj.transform.position = point;
                    obj.AddComponent<SphereCollider>();
                    var enemy = obj.AddComponent<EnemyBase>();
                    enemy.Initialize(enemyData, root.transform, null, bus, 1f);
                    registry.Add(enemy);
                    return enemy;
                }

                const int crowdSize = 100;
                for (int i = 0; i < crowdSize; i++)
                {
                    float angle = 2f * Mathf.PI * i / crowdSize;
                    Spawn(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 3f);
                }
                EnemyBase outside = Spawn(new Vector3(waveData.radius + 0.3f, 0f, 0f));

                Assert.AreEqual(4f, waveData.baseCooldown);
                Assert.AreEqual(crowdSize, wave.Cast());
                Assert.IsFalse(outside.IsSlowed);
                var card = AssetDatabase.LoadAssetAtPath<AbilityCardData>(
                    "Assets/_ScriptableObjects/Cards/GuardianShieldCard.asset");
                foreach (AbilityModifierCardData modifier in card.unlockedModifiers)
                    Assert.IsTrue(hero.UpgradeAbility(waveData.id, modifier.modifierType, modifier.value));

                Assert.That(wave.Readout.Interval.Value, Is.LessThan(waveData.baseCooldown));
                Assert.That(wave.Readout.Radius.Value, Is.GreaterThan(waveData.radius));
                Assert.That(wave.Readout.Damage, Is.Null);
                Assert.IsFalse(ReactionHints.HasElement(waveData));
                Assert.IsEmpty(ReactionHints.BuildLine(waveData));
                Assert.AreEqual(crowdSize + 1, wave.Cast());
                Assert.IsTrue(GcAllocs.CanCount());
                GcAllocs.Begin();
                int pushed = wave.Cast();
                int allocations = GcAllocs.End();
                Assert.AreEqual(0, allocations);
                Assert.AreEqual(crowdSize + 1, pushed);

                foreach (EnemyBase enemy in registry)
                {
                    Assert.AreEqual(100, enemy.CurrentHp);
                    Assert.AreEqual(0.96f, enemy.CurrentSlowFactor, 0.001f);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(enemyData);
            }
        }

        [Test]
        public void RepulseWave_ThrowsEnemiesToItsEdge_AndLeavesBossesInPlace()
        {
            var root = new GameObject("Repulse Wave edge test");
            var enemyData = ScriptableObject.CreateInstance<EnemyData>();
            try
            {
                var waveData = AssetDatabase.LoadAssetAtPath<RepulseWaveAbilityData>(
                    "Assets/_ScriptableObjects/Abilities/GuardianShieldData.asset");
                var registry = new EnemyRegistry();
                var bus = new GameEventBus();
                var hero = root.AddComponent<HeroAbilities>();
                hero.Construct(new HeroRuntimeStats(), bus, enemyRegistry: registry);
                Assert.IsTrue(hero.AddAbility(waveData));
                var wave = hero.GetActiveAbility<RepulseWaveAbility>();
                enemyData.hp = 100;
                enemyData.speed = 0f;

                EnemyBase Spawn(Vector3 point, bool boss)
                {
                    var obj = new GameObject("Enemy") { layer = 8 };
                    obj.transform.SetParent(root.transform, false);
                    obj.transform.position = point;
                    obj.AddComponent<SphereCollider>();
                    EnemyBase enemy = boss ? obj.AddComponent<HitFeelTestBoss>() : obj.AddComponent<EnemyBase>();
                    enemy.Initialize(enemyData, root.transform, null, bus, 1f);
                    registry.Add(enemy);
                    return enemy;
                }

                EnemyBase near = Spawn(new Vector3(0.8f, 0f, 0f), false);
                EnemyBase middle = Spawn(new Vector3(0f, 0f, -2.5f), false);
                EnemyBase edge = Spawn(new Vector3(-4.2f, 0f, 0f), false);
                EnemyBase boss = Spawn(new Vector3(0f, 0f, 1.5f), true);

                float radius = wave.Readout.Radius.Value;
                Assert.AreEqual(3, wave.Cast());
                for (int i = 0; i < 60; i++)
                    foreach (EnemyBase enemy in registry) enemy.Tick(0.02f);

                float landing = radius + waveData.edgeMargin;
                foreach (EnemyBase enemy in new[] { near, middle, edge })
                {
                    Vector3 flat = enemy.transform.position;
                    flat.y = 0f;
                    Assert.That(flat.magnitude, Is.EqualTo(landing).Within(0.05f), enemy.name);
                }
                Assert.That(Vector3.Distance(boss.transform.position, new Vector3(0f, 0f, 1.5f)), Is.LessThan(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(enemyData);
            }
        }

        [Test]
        public void RepulseWave_CardsCutTheCooldownBy0_3_AddRadiusAndSlow()
        {
            var root = new GameObject("Repulse Wave card test");
            try
            {
                var waveData = AssetDatabase.LoadAssetAtPath<RepulseWaveAbilityData>(
                    "Assets/_ScriptableObjects/Abilities/GuardianShieldData.asset");
                var hero = root.AddComponent<HeroAbilities>();
                hero.Construct(new HeroRuntimeStats(), new GameEventBus());
                Assert.IsTrue(hero.AddAbility(waveData));
                var wave = hero.GetActiveAbility<RepulseWaveAbility>();
                var card = AssetDatabase.LoadAssetAtPath<AbilityCardData>(
                    "Assets/_ScriptableObjects/Cards/GuardianShieldCard.asset");

                AbilityModifierCardData Find(ModifierType type)
                {
                    foreach (AbilityModifierCardData modifier in card.unlockedModifiers)
                        if (modifier.modifierType == type) return modifier;
                    Assert.Fail($"no {type} card");
                    return null;
                }

                AbilityModifierCardData cooldown = Find(ModifierType.Cooldown);
                AbilityModifierCardData radius = Find(ModifierType.Radius);
                AbilityModifierCardData slow = Find(ModifierType.SlowAmount);
                Assert.AreEqual(0.3f, cooldown.value, 0.0001f);
                Assert.AreEqual(0.6f, radius.value, 0.0001f);
                Assert.AreEqual(0.04f, slow.value, 0.0001f);
                StringAssert.StartsWith("card.mod.guardian_shield_mod_cooldown", cooldown.nameKey);
                StringAssert.StartsWith("card.mod.guardian_shield_mod_radius", radius.nameKey);
                StringAssert.StartsWith("card.mod.guardian_shield_mod_slow", slow.nameKey);

                float interval = wave.Readout.Interval.Value;
                float baseRadius = wave.Readout.Radius.Value;
                Assert.AreEqual(4f, interval, 0.0001f);
                Assert.IsTrue(hero.UpgradeAbility(waveData.id, cooldown.modifierType, cooldown.value));
                Assert.IsTrue(hero.UpgradeAbility(waveData.id, radius.modifierType, radius.value));
                Assert.AreEqual(3.7f, wave.Readout.Interval.Value, 0.0001f);
                Assert.AreEqual(baseRadius + 0.6f, wave.Readout.Radius.Value, 0.0001f);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}

