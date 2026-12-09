using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.15: Physics.autoSyncTransforms is off, so an enemy placed from the pool must move its physics body
    /// at once. Otherwise its collider stays at the old spot (the pool's creation point or the last death spot) until
    /// the next physics step, and Update-time queries (Knight sweep, auto-aim) hit an enemy that is far away.
    /// No Physics.SyncTransforms() between placing and querying: that is the frame window the bug lived in.
    /// </summary>
    public class EnemyPlacementTests
    {
        private readonly List<Object> created = new List<Object>();
        private int enemyLayer;
        private int EnemyMask => 1 << enemyLayer;

        [SetUp]
        public void SetUp()
        {
            Assert.IsFalse(Physics.autoSyncTransforms, "The project keeps autoSyncTransforms off; this suite checks the manual path");
            enemyLayer = LayerMask.NameToLayer("Enemy");
            Assert.GreaterOrEqual(enemyLayer, 0, "Enemy layer must exist");
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            GameObject container = GameObject.Find("EnemyContainer");
            if (container != null) Object.DestroyImmediate(container);
            Physics.SyncTransforms();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private (WaveManager waves, EnemyData enemyData, Transform hero) CreateWaves()
        {
            var config = Track(ScriptableObject.CreateInstance<WaveConfig>());
            config.maxActiveEnemies = 300;
            config.maxWaveDuration = 0f;

            // No model prefab: WaveManager builds a capsule with a kinematic Rigidbody, like the real enemy prefabs.
            var enemyData = Track(ScriptableObject.CreateInstance<EnemyData>());
            enemyData.name = "PlacementTestEnemy";
            enemyData.hp = 100;
            enemyData.speed = 2f;
            enemyData.contactDamage = 5;

            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("PlacementTestHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);

            var wavesGo = Track(new GameObject("PlacementTestWaveManager", typeof(WaveManager)));
            var waves = wavesGo.GetComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(waves, config);
            waves.Construct(heroHealth, null, bus, null, null);
            waves.EnsurePoolsInitialized();
            return (waves, enemyData, heroGo.transform);
        }

        private EnemyBase Spawn(WaveManager waves, EnemyData data, Vector3 position)
        {
            EnemyBase enemy = waves.SpawnEnemyForWave(data, position, 1);
            Assert.IsNotNull(enemy);
            enemy.gameObject.layer = enemyLayer;
            Assert.IsNotNull(enemy.GetComponent<Rigidbody>(), "Enemies carry a kinematic Rigidbody");
            return enemy;
        }

        private WeaponController CreateKnightSweep(Transform hero)
        {
            var weapon = Track(ScriptableObject.CreateInstance<WeaponData>());
            weapon.attackMode = WeaponAttackMode.MeleeSweep;
            weapon.damage = 10;
            weapon.attackCooldown = 0.5f;
            weapon.meleeRadius = 2.6f;
            weapon.meleeForwardOffsetRatio = 0f;
            var root = Track(new GameObject("PlacementTestWeaponRoot")).transform;
            return new WeaponController(weapon, EnemyMask, hero, null, root);
        }

        private bool OverlapFinds(Vector3 point, EnemyBase enemy)
        {
            Collider[] hits = Physics.OverlapSphere(point, 1f, EnemyMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] != null && hits[i].transform == enemy.transform) return true;
            }
            return false;
        }

        [Test]
        public void NewPooledEnemy_PlacedFarAway_IsNotHitAtItsCreationPoint()
        {
            // First seconds of a run: every enemy is a new instance, created at the container origin where the hero
            // stands; the spawn then moves it off-screen.
            var (waves, data, hero) = CreateWaves();
            hero.position = Vector3.zero;
            WeaponController sweep = CreateKnightSweep(hero);

            EnemyBase enemy = Spawn(waves, data, new Vector3(20f, 0f, 0f));

            Assert.IsFalse(OverlapFinds(Vector3.zero, enemy), "No ghost collider at the creation point (auto-aim)");
            Assert.AreEqual(0, sweep.Sweep(), "The sweep must not reach an enemy 20 m away");
            Assert.AreEqual(100, enemy.CurrentHp);
            Assert.IsTrue(OverlapFinds(enemy.transform.position, enemy), "The collider is where the enemy is");
        }

        [Test]
        public void ReusedPooledEnemy_IsNotHitAtItsPreviousDeathSpot()
        {
            var (waves, data, hero) = CreateWaves();
            hero.position = Vector3.zero;
            WeaponController sweep = CreateKnightSweep(hero);

            Vector3 deathSpot = new Vector3(1.5f, 0f, 0f);
            EnemyBase first = Spawn(waves, data, deathSpot);
            Physics.SyncTransforms(); // A physics step during its life puts the collider at the death spot.
            waves.DespawnTrackedEnemy(first);

            EnemyBase reused = Spawn(waves, data, new Vector3(-30f, 0f, 10f));
            Assert.AreSame(first, reused, "The pool hands the same instance back");

            Assert.IsFalse(OverlapFinds(deathSpot, reused), "No ghost collider at the previous death spot (auto-aim)");
            Assert.AreEqual(0, sweep.Sweep(), "The sweep must not hit the enemy at its previous death spot");
            Assert.AreEqual(100, reused.CurrentHp);

            hero.position = reused.transform.position;
            Assert.AreEqual(1, sweep.Sweep(), "The sweep hits the enemy where it really is");
        }

        [Test]
        public void Teleport_MovesTheColliderAtOnce()
        {
            var (waves, data, hero) = CreateWaves();
            hero.position = Vector3.zero;
            WeaponController sweep = CreateKnightSweep(hero);

            Vector3 near = new Vector3(0f, 0f, 1.5f);
            EnemyBase enemy = Spawn(waves, data, near);
            Physics.SyncTransforms();

            enemy.Teleport(new Vector3(0f, 0f, 40f));

            Assert.IsFalse(OverlapFinds(near, enemy));
            Assert.AreEqual(0, sweep.Sweep(), "A leashed or pushed enemy is not hit where it used to be");
            Assert.AreEqual(100, enemy.CurrentHp);
        }
    }
}
