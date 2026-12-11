using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Flying enemies (22.3a1): the Bat no longer shoots — it is a light fodder biter that flies over obstacles in packs,
    /// and the Frost Wisp flies the same way through the shared <see cref="FlyingEnemy"/>. Walkers still go around.
    /// </summary>
    public class FlyingEnemyTests
    {
        private const string BatPrefabPath = "Assets/_Prefabs/Enemies/Bat.prefab";
        private const string BatDataPath = "Assets/_ScriptableObjects/Enemies/BatData.asset";
        private const string WispPrefabPath = "Assets/_Prefabs/Enemies/FrostWisp.prefab";
        private const string WispDataPath = "Assets/_ScriptableObjects/Enemies/FrostWispData.asset";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        [Test]
        public void Bat_IsAFodderBiterWithoutAGun()
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>(BatDataPath);
            Assert.IsNotNull(data, BatDataPath);
            Assert.AreEqual(typeof(EnemyData), data.GetType(), "The bat's data has no weapon and no stop distance");
            Assert.AreEqual(EnemyTier.Fodder, data.tier);
            Assert.AreEqual(20, data.hp);
            Assert.AreEqual(4.4f, data.speed, 0.001f);
            Assert.AreEqual(6, data.contactDamage);
            Assert.AreEqual(1f, data.damageCooldown, 0.001f);
            Assert.AreEqual(2, data.xpDrop);
            Assert.AreEqual(0.22f, data.coinDropChance, 0.001f);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatPrefabPath);
            Assert.IsNotNull(prefab, BatPrefabPath);
            Assert.AreSame(prefab, data.modelPrefab);
            Assert.IsNull(prefab.GetComponent<ShootingEnemy>(), "The bat does not shoot");
            var enemy = prefab.GetComponent<EnemyBase>();
            Assert.IsNotNull(enemy);
            Assert.AreEqual(typeof(FlyingEnemy), enemy.GetType());
            Transform visuals = prefab.transform.Find("Visuals");
            Assert.IsNotNull(visuals, "The model is the Visuals child");
            Assert.AreEqual(0.7f, visuals.localScale.x, 0.001f, "A smaller bat model: packs and rings must not cover the floor");
            Assert.AreEqual(Vector3.one, prefab.transform.localScale, "The body (collider) keeps its size");
        }

        [Test]
        public void FrostWisp_FliesThroughTheSharedFlyingEnemy()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WispPrefabPath);
            Assert.IsNotNull(prefab, WispPrefabPath);
            var wisp = prefab.GetComponent<FrostWispEnemy>();
            Assert.IsNotNull(wisp);
            Assert.IsInstanceOf<FlyingEnemy>(wisp);
            Assert.AreEqual(typeof(FlyingEnemy), typeof(FrostWispEnemy).GetMethod("UpdateMovement", Private).DeclaringType,
                "The wisp moves by the shared flight, not a copy of its own");
        }

        [Test]
        public void Bat_FliesStraightOverAWall_ThatHoldsAWalker()
        {
            AssertFliesOverWallWhileWalkerIsHeld(BatPrefabPath, AssetDatabase.LoadAssetAtPath<EnemyData>(BatDataPath));
        }

        [Test]
        public void FrostWisp_StillFliesStraightOverAWall()
        {
            AssertFliesOverWallWhileWalkerIsHeld(WispPrefabPath, AssetDatabase.LoadAssetAtPath<EnemyData>(WispDataPath));
        }

        [Test]
        public void Bat_BitesTheHeroOnContact_AndStopsAtItsBody()
        {
            var bus = new GameEventBus();
            var heroGo = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            heroGo.transform.position = new Vector3(0.6f, 0f, 0f);
            var hero = heroGo.AddComponent<HeroHealth>();
            hero.Construct(new HeroRuntimeStats(), bus, null);
            typeof(HeroHealth).GetMethod("Start", Private).Invoke(hero, null); // full health, as at the run start
            int hpBefore = hero.CurrentHp;
            Assert.Greater(hpBefore, 0);

            var data = AssetDatabase.LoadAssetAtPath<EnemyData>(BatDataPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BatPrefabPath);
            var bat = Track(Object.Instantiate(prefab)).GetComponent<EnemyBase>();
            bat.transform.position = new Vector3(-3f, 0f, 0f);
            bat.Initialize(data, heroGo.transform, null, bus, 1f);
            typeof(EnemyBase).GetField("lastDamageTime", Private).SetValue(bat, -100f);

            // Fly at the hero (EditMode has no frame time, so the steps are given), then one frame of the fight.
            for (int i = 0; i < 100; i++) Fly(bat, Vector3.right, 0.05f);
            bat.SimulateFrameTick();

            Assert.AreEqual(hpBefore - data.contactDamage, hero.CurrentHp, "One bite of the bat's contact damage");
            float gap = Vector3.Distance(new Vector3(bat.transform.position.x, 0f, bat.transform.position.z),
                new Vector3(heroGo.transform.position.x, 0f, heroGo.transform.position.z));
            Assert.GreaterOrEqual(gap, bat.HeroContactDistance - 0.01f, "The bat stops at the hero's body instead of pushing into it");
        }

        private void AssertFliesOverWallWhileWalkerIsHeld(string flyerPrefabPath, EnemyData flyerData)
        {
            Assert.IsNotNull(flyerData);

            // A long wall between the enemies and the hero: a walker has no way around it in this time.
            int obstacleLayer = LayerMask.NameToLayer("Obstacles");
            var wall = Track(new GameObject("FlyingTestWall"));
            wall.layer = obstacleLayer;
            wall.transform.position = new Vector3(3f, 0.5f, 0f);
            wall.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 36f);
            var grid = ObstacleGrid.Bake(40f, 0.5f, 0.25f, new[] { wall }, 1 << obstacleLayer);
            Assert.IsTrue(grid.IsBlocked(new Vector3(3f, 0f, 0f)));
            var arena = Track(new GameObject("FlyingTestArena")).AddComponent<ArenaGenerator>();
            typeof(ArenaGenerator).GetProperty(nameof(ArenaGenerator.ObstacleGrid)).SetValue(arena, grid);

            var bus = new GameEventBus();
            var hero = Track(new GameObject("FlyingTestHero")).transform;
            hero.position = new Vector3(12f, 0f, 0f);

            var flyer = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(flyerPrefabPath))).GetComponent<EnemyBase>();
            Assert.IsInstanceOf<FlyingEnemy>(flyer);
            Place(flyer, arena, flyerData, hero, bus);

            var walkerData = Track(ScriptableObject.CreateInstance<EnemyData>());
            walkerData.speed = flyerData.speed;
            var walkerGo = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            var walker = walkerGo.AddComponent<EnemyBase>();
            Place(walker, arena, walkerData, hero, bus);

            // The same steps toward the hero for both (EditMode has no frame time, so the distance is given).
            for (int i = 0; i < 120; i++)
            {
                Fly(flyer, Vector3.right, 0.05f);
                Walk(walker, Vector3.right, 0.05f);
            }

            Assert.Greater(flyer.transform.position.x, 5f, "The flyer crossed the wall straight");
            Assert.AreEqual(0f, flyer.transform.position.z, 0.01f, "It did not steer around anything");
            Assert.Less(walker.transform.position.x, 3f, "The same frames hold a walker at the wall");
        }

        private static void Fly(EnemyBase enemy, Vector3 direction, float distance) =>
            typeof(FlyingEnemy).GetMethod("FlyAlong", Private)
                .Invoke(enemy, new object[] { enemy.transform.position, direction, distance });

        private static void Walk(EnemyBase enemy, Vector3 direction, float distance) =>
            typeof(EnemyBase).GetMethod("StepAlong", Private)
                .Invoke(enemy, new object[] { enemy.transform.position, direction, distance });

        private static void Place(EnemyBase enemy, ArenaGenerator arena, EnemyData data, Transform hero, GameEventBus bus)
        {
            typeof(EnemyBase).GetMethod("SetArenaGenerator", Private).Invoke(enemy, new object[] { arena });
            enemy.transform.position = Vector3.zero;
            enemy.Initialize(data, hero, null, bus, 1f);
        }
    }
}
