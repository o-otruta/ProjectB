using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Enemy shots (22.3a3): the Goblin Shooter winds up for <see cref="ShootingEnemyData.windupSeconds"/> and throws a
    /// stone. The stone flies straight and hits as every enemy shot does; only its child model draws the arc, so the hit
    /// does not depend on the arc. Stun or freeze during the windup loses the throw.
    /// </summary>
    public class EnemyProjectileTests
    {
        private const string StonePath = "Assets/_Prefabs/Projectiles/GoblinStone.prefab";
        private const string WeaponPath = "Assets/_ScriptableObjects/Weapons/EnemyGoblinWeaponData.asset";
        private const string GoblinDataPath = "Assets/_ScriptableObjects/Enemies/GoblinData.asset";
        private const string ShooterPrefabPath = "Assets/_Prefabs/Enemies/GoblinShooter.prefab";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float Step = 0.02f;

        private readonly List<Object> created = new List<Object>();
        private readonly List<EnemyProjectilePool> pools = new List<EnemyProjectilePool>();

        private sealed class CountingTarget : IDamageable
        {
            public int Hits;
            public int Damage;
            public bool IsDead => false;
            public void TakeDamage(int amount)
            {
                Hits++;
                Damage += amount;
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < pools.Count; i++) pools[i].Dispose();
            pools.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        [Test]
        public void GoblinWeapon_ThrowsTheStone_WithTheOldNumbersAndAWindup()
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(WeaponPath);
            Assert.IsNotNull(weapon, WeaponPath);
            Assert.AreEqual(8, weapon.damage);
            Assert.AreEqual(3f, weapon.attackCooldown, 0.001f);
            Assert.AreEqual(14f, weapon.range, 0.001f);
            Assert.AreEqual(9f, weapon.projectileSpeed, 0.001f);

            var stone = AssetDatabase.LoadAssetAtPath<GameObject>(StonePath);
            Assert.IsNotNull(stone, StonePath);
            Assert.AreSame(stone, weapon.projectilePrefab);
            var shot = stone.GetComponent<EnemyProjectile>();
            Assert.IsNotNull(shot);
            Assert.AreEqual(1f, shot.ArcHeight, 0.001f, "Arc peak 1 m");
            Transform model = stone.transform.Find("Visuals");
            Assert.IsNotNull(model, "The stone model is the Visuals child");
            var stoneVisual = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/Visuals/Stone_Visual.prefab");
            Assert.AreSame(stoneVisual.GetComponentInChildren<MeshFilter>().sharedMesh, model.GetComponent<MeshFilter>().sharedMesh,
                "The stone of the map 1 models");

            var goblin = AssetDatabase.LoadAssetAtPath<ShootingEnemyData>(GoblinDataPath);
            Assert.IsNotNull(goblin, GoblinDataPath);
            Assert.AreEqual(0.35f, goblin.windupSeconds, 0.001f);
            Assert.AreSame(weapon, goblin.weaponData);
        }

        [Test]
        public void Arc_LiftsOnlyTheModel_TheStoneHitsOnTheSameStepAsAFlatShot()
        {
            Transform hero = Track(new GameObject("ProjectileTestHero")).transform;
            hero.position = new Vector3(0f, 1f, 10f);
            var arcTarget = new CountingTarget();
            var flatTarget = new CountingTarget();

            EnemyProjectile arc = Launch(hero, arcTarget, arcHeight: -1f);
            EnemyProjectile flat = Launch(hero, flatTarget, arcHeight: 0f);
            Transform arcModel = arc.transform.Find("Visuals");
            float modelBase = arcModel.localPosition.y;
            Assert.AreEqual(10f - 0.5f, arc.ArcDistance, 0.01f, "The arc lands where the stone passes the hero");

            float peak = 0f;
            int arcHitStep = -1, flatHitStep = -1;
            for (int i = 0; i < 200 && (arcHitStep < 0 || flatHitStep < 0); i++)
            {
                if (arcHitStep < 0)
                {
                    arc.Advance(Step);
                    if (arcTarget.Hits > 0) arcHitStep = i;
                }
                if (flatHitStep < 0)
                {
                    flat.Advance(Step);
                    if (flatTarget.Hits > 0) flatHitStep = i;
                }
                if (arcHitStep < 0 && flatHitStep < 0)
                {
                    Assert.AreEqual(flat.transform.position, arc.transform.position, "The body flies the same straight line");
                    Assert.AreEqual(1f, arc.transform.position.y, 1e-5f, "The body stays at the throw height");
                    Assert.AreEqual(modelBase + arc.ArcOffset, arcModel.localPosition.y, 1e-4f);
                    peak = Mathf.Max(peak, arc.ArcOffset);
                }
            }

            Assert.GreaterOrEqual(arcHitStep, 0, "The stone hits");
            Assert.AreEqual(flatHitStep, arcHitStep, "The arc does not change when the stone hits");
            Assert.AreEqual(8, arcTarget.Damage);
            Assert.AreEqual(1f, peak, 0.02f, "The model peaks 1 m above the line halfway");
            Assert.AreEqual(0f, flat.ArcOffset);
        }

        [Test]
        public void ArcherWeapon_LaunchesTheBoneArrowAlongItsHeading_WithoutAnArc()
        {
            var archer = AssetDatabase.LoadAssetAtPath<ShootingEnemyData>("Assets/_ScriptableObjects/Enemies/SkeletonArcherData.asset");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/Visuals/BoneArrow_Visual.prefab");
            var pool = new EnemyProjectilePool();
            pools.Add(pool);
            Vector3 heading = new Vector3(-2f, 0f, 3f).normalized;
            Vector3 start = new Vector3(0f, 1f, 0f);
            EnemyProjectile arrow = pool.Spawn(archer.weaponData, start, heading, archer.weaponData.damage, null, null);
            Assert.AreSame(model.GetComponentInChildren<MeshFilter>().sharedMesh,
                arrow.GetComponentInChildren<MeshFilter>().sharedMesh);
            Assert.AreEqual(0f, arrow.ArcHeight);
            for (int i = 0; i < 20; i++) arrow.Advance(Step);
            Assert.Less(Vector3.Distance(arrow.transform.forward, heading), 1e-5f);
            Assert.Less(Vector3.Distance(arrow.transform.position, start + heading * (20 * Step * arrow.Speed)), 1e-4f);
            Assert.AreEqual(0f, arrow.ArcOffset);
        }

        [Test]
        public void SnowmanWeapon_LaunchesTheCarrotAlongItsHeading_WithoutAnArc()
        {
            var snowman = AssetDatabase.LoadAssetAtPath<ShootingEnemyData>("Assets/_ScriptableObjects/Enemies/SnowmanArcherData.asset");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/Visuals/Carrot_Visual.prefab");
            Assert.IsNotNull(snowman, "SnowmanArcherData.asset");
            Assert.IsNotNull(model, "Carrot_Visual.prefab");
            var pool = new EnemyProjectilePool();
            pools.Add(pool);
            Vector3 heading = new Vector3(3f, 0f, -2f).normalized;
            Vector3 start = new Vector3(0f, 1f, 0f);
            EnemyProjectile carrot = pool.Spawn(snowman.weaponData, start, heading, snowman.weaponData.damage, null, null);
            Assert.AreSame(model.GetComponentInChildren<MeshFilter>().sharedMesh,
                carrot.GetComponentInChildren<MeshFilter>().sharedMesh);
            Assert.AreEqual(0f, carrot.ArcHeight);
            for (int i = 0; i < 20; i++) carrot.Advance(Step);
            Assert.Less(Vector3.Distance(carrot.transform.forward, heading), 1e-5f);
            Assert.Less(Vector3.Distance(carrot.transform.position, start + heading * (20 * Step * carrot.Speed)), 1e-4f);
            Assert.AreEqual(0f, carrot.ArcOffset);
        }

        [Test]
        public void Flight_AllocatesNothing()
        {
            Transform hero = Track(new GameObject("ProjectileTestHero")).transform;
            hero.position = new Vector3(40f, 1f, 0f); // off the line: the stone never hits
            EnemyProjectile stone = Launch(hero, new CountingTarget(), arcHeight: -1f);
            stone.Advance(Step);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 200; i++) stone.Advance(Step);
            int allocations = GcAllocs.End();

            Assert.IsTrue(stone.IsActive, "Still flying (4 s of 6)");
            Assert.AreEqual(0, allocations, $"200 steps of a stone allocated {allocations} times");
        }

        [Test]
        public void Windup_ThrowsAfterItsTime_AndAStunInItLosesTheThrow()
        {
            ShootingEnemy shooter = SpawnShooter(0.35f, out EnemyProjectilePool projectiles);

            BeginShot(shooter);
            Assert.IsTrue(shooter.IsWindingUp, "The goblin winds up first");
            Assert.AreEqual(0, projectiles.ActiveProjectiles.Count, "Nothing thrown yet");
            shooter.TickWindup(0.2f);
            Assert.AreEqual(0, projectiles.ActiveProjectiles.Count);
            shooter.TickWindup(0.16f);
            Assert.IsFalse(shooter.IsWindingUp);
            Assert.AreEqual(1, projectiles.ActiveProjectiles.Count, "The stone flies after 0.35 s");

            BeginShot(shooter);
            shooter.TickWindup(0.2f);
            shooter.ApplyFreeze(0.5f); // Frozen, like Stun and Shock, interrupts the enemy
            Assert.IsFalse(shooter.IsWindingUp, "The freeze cancelled the windup");
            shooter.TickWindup(1f);
            Assert.AreEqual(1, projectiles.ActiveProjectiles.Count, "The interrupted throw is lost");
        }

        [Test]
        public void Windup_DeathInItLosesTheThrow()
        {
            ShootingEnemy shooter = SpawnShooter(0.35f, out EnemyProjectilePool projectiles);
            BeginShot(shooter);
            Assert.IsTrue(shooter.IsWindingUp);
            shooter.TakeDamage(1_000_000);
            shooter.TickWindup(1f);
            Assert.AreEqual(0, projectiles.ActiveProjectiles.Count, "A dead goblin throws nothing");
        }

        [Test]
        public void NoWindup_ThrowsAtOnce_AsBefore()
        {
            ShootingEnemy shooter = SpawnShooter(0f, out EnemyProjectilePool projectiles);
            BeginShot(shooter);
            Assert.IsFalse(shooter.IsWindingUp);
            Assert.AreEqual(1, projectiles.ActiveProjectiles.Count, "windupSeconds = 0 fires on the same frame");
        }

        // ---------------------------------------------------------------- plumbing

        private EnemyProjectile Launch(Transform hero, IDamageable target, float arcHeight)
        {
            var go = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(StonePath)));
            var shot = go.GetComponent<EnemyProjectile>();
            if (arcHeight >= 0f) typeof(EnemyProjectile).GetField("arcHeight", Private).SetValue(shot, arcHeight);
            go.transform.position = new Vector3(0f, 1f, 0.5f);
            shot.Initialize(8, 9f, Vector3.forward, null, hero, target, "GoblinData");
            return shot;
        }

        private ShootingEnemy SpawnShooter(float windup, out EnemyProjectilePool projectiles)
        {
            var bus = new GameEventBus();
            Transform hero = Track(new GameObject("ShooterTestHero")).transform;
            hero.position = new Vector3(0f, 0f, 8f);

            var data = Track(ScriptableObject.CreateInstance<ShootingEnemyData>());
            data.hp = 70;
            data.weaponData = AssetDatabase.LoadAssetAtPath<WeaponData>(WeaponPath);
            data.stopDistance = 10f;
            data.attackTimingJitter = 0f;
            data.windupSeconds = windup;

            projectiles = new EnemyProjectilePool();
            pools.Add(projectiles);
            var shooter = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ShooterPrefabPath)))
                .GetComponent<ShootingEnemy>();
            shooter.transform.position = Vector3.zero;
            shooter.SetProjectilePool(projectiles);
            shooter.Initialize(data, hero, null, bus, 1f);
            return shooter;
        }

        /// <summary>The shot is ready and the hero is already in range: the next attack frame begins it.</summary>
        private static void BeginShot(ShootingEnemy shooter)
        {
            typeof(ShootingEnemy).GetField("nextFireTime", Private).SetValue(shooter, Time.time - 5f);
            typeof(ShootingEnemy).GetField("wasInRange", Private).SetValue(shooter, true);
            typeof(ShootingEnemy).GetMethod("UpdateAttack", Private).Invoke(shooter, null);
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
