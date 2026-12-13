using System;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Combat;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEditor;
using UnityEngine;
using UnityEngine.Pool;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Pool lookups run on every spawn and every enemy shot, so they must not allocate (21.13). A lambda that captures a
    /// parameter makes the compiler allocate its closure at method entry, before the "pool already exists" return: the
    /// enemy pools allocated about 20 closures per spawn this way (one per schedule entry and boss), and the enemy
    /// projectile pool one per shot.
    /// </summary>
    public class PoolLookupAllocationTests
    {
        private const string EnemyRulesPath = "Assets/_ScriptableObjects/EnemyRulesConfig.asset";
        private const string EnemyWeaponPath = "Assets/_ScriptableObjects/Weapons/EnemyShooterWeaponData.asset";

        [Test]
        public void EnemySpawner_EnsurePoolsInitialized_WithExistingPools_DoesNotAllocate()
        {
            var config = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>(EnemyRulesPath);
            Assert.IsNotNull(config, EnemyRulesPath);
            var schedule = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(schedule);
            Assert.Greater(schedule.enemies.Length, 5, "The real roster: every spawn checks the run's pools");

            var go = new GameObject("PoolLookupSpawner", typeof(EnemySpawner));
            var manager = go.GetComponent<EnemySpawner>();
            FieldInfo configField = typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo containerField = typeof(EnemySpawner).GetField("enemyContainer", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(configField, "EnemySpawner.enemyRules");
            Assert.IsNotNull(containerField, "EnemySpawner.enemyContainer");
            configField.SetValue(manager, config);
            try
            {
                manager.EnsurePoolsInitialized(); // builds every pool once

                Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
                GcAllocs.Begin();
                for (int i = 0; i < 100; i++) manager.EnsurePoolsInitialized();
                int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

                Assert.AreEqual(0, allocations, $"100 pool checks of a spawn allocated {allocations} times");
            }
            finally
            {
                var container = containerField.GetValue(manager) as Transform;
                if (container != null) Object.DestroyImmediate(container.gameObject);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void EnemyProjectilePool_LookupOfExistingPool_DoesNotAllocate()
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(EnemyWeaponPath);
            Assert.IsNotNull(weapon, EnemyWeaponPath);
            using var projectiles = new EnemyProjectilePool();
            projectiles.Prewarm(weapon, 2);
            projectiles.Prewarm(weapon, Element.Fire, 2); // 22.4i: a pool per weapon and element

            MethodInfo lookup = typeof(EnemyProjectilePool).GetMethod("GetOrCreatePool", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(lookup, "EnemyProjectilePool.GetOrCreatePool");
            var getPool = (Func<WeaponData, Element, IObjectPool<EnemyProjectile>>)Delegate.CreateDelegate(
                typeof(Func<WeaponData, Element, IObjectPool<EnemyProjectile>>), projectiles, lookup);
            getPool(weapon, Element.None);
            getPool(weapon, Element.Fire);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 100; i++)
            {
                getPool(weapon, Element.None);
                getPool(weapon, Element.Fire);
            }
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(0, allocations, $"200 pool lookups of enemy shots allocated {allocations} times");
        }
    }
}
