using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Snowman Archer's carrot nose (22.5b2): hides when a carrot shot fires, regrows out of the face socket over
    /// the cooldown, ignores interrupted windups, resets on pool reuse, and allocates nothing.
    /// </summary>
    public class SnowmanCarrotNoseTests
    {
        private const string PrefabPath = "Assets/_Prefabs/Enemies/SnowmanArcher.prefab";
        private const string DataPath = "Assets/_ScriptableObjects/Enemies/SnowmanArcherData.asset";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        private readonly List<Object> created = new List<Object>();
        private readonly List<EnemyProjectilePool> pools = new List<EnemyProjectilePool>();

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
        public void ShotFired_HidesNoseAtOnce_AndRegrowsToFullScaleOverCooldown()
        {
            ShootingEnemy shooter = SpawnSnowman(out SnowmanCarrotNose noseComp, out EnemyProjectilePool projectiles);
            Transform nose = noseComp.NoseTransform;
            Assert.IsNotNull(nose, "SnowmanArcher.prefab must wire Visuals/Nose");
            Renderer noseRenderer = nose.GetComponent<Renderer>();
            Assert.IsNotNull(noseRenderer);
            Assert.AreEqual(Vector3.one, nose.localScale);
            Assert.IsTrue(noseRenderer.enabled);
            Assert.IsFalse(noseComp.IsRegrowing);

            BeginShot(shooter);
            Assert.IsTrue(shooter.IsWindingUp);
            Assert.AreEqual(Vector3.one, nose.localScale, "Nose stays full-size during windup");
            Assert.IsFalse(noseComp.IsRegrowing);

            var data = shooter.EnemyData as ShootingEnemyData;
            shooter.TickWindup(data.windupSeconds + 0.02f);
            Assert.AreEqual(1, projectiles.ActiveProjectiles.Count, "Carrot fired");
            Assert.IsTrue(noseComp.IsRegrowing);
            Assert.AreEqual(Vector3.zero, nose.localScale, "Nose hides at zero scale on shot");
            Assert.IsFalse(noseRenderer.enabled);

            float cooldown = data.weaponData.attackCooldown;
            noseComp.Advance(cooldown * 0.5f);
            Assert.IsTrue(noseComp.IsRegrowing);
            Assert.IsTrue(noseRenderer.enabled);
            Assert.AreEqual(0.5f, nose.localScale.x, 0.02f);
            Assert.AreEqual(0.5f, nose.localScale.y, 0.02f);
            Assert.AreEqual(0.5f, nose.localScale.z, 0.02f);

            noseComp.Advance(cooldown * 0.6f);
            Assert.IsFalse(noseComp.IsRegrowing);
            Assert.IsTrue(noseRenderer.enabled);
            Assert.AreEqual(Vector3.one, nose.localScale);
        }

        [Test]
        public void InterruptedWindup_FreezeStunOrDeath_DoesNotHideNose()
        {
            ShootingEnemy shooter = SpawnSnowman(out SnowmanCarrotNose noseComp, out EnemyProjectilePool projectiles);
            Transform nose = noseComp.NoseTransform;

            // Freeze in windup
            BeginShot(shooter);
            Assert.IsTrue(shooter.IsWindingUp);
            shooter.ApplyFreeze(1f);
            Assert.IsFalse(shooter.IsWindingUp);
            Assert.IsFalse(noseComp.IsRegrowing);
            Assert.AreEqual(Vector3.one, nose.localScale);
            Assert.AreEqual(0, projectiles.ActiveProjectiles.Count);

            // Stun (Water + Lightning) in windup
            shooter.ClearFreeze();
            typeof(ShootingEnemy).GetMethod("CancelShot", Private).Invoke(shooter, null);
            BeginShot(shooter);
            Assert.IsTrue(shooter.IsWindingUp);
            shooter.ApplyEnvironmentElement(Element.Water, ElementOwner.Hero);
            shooter.ApplyEnvironmentElement(Element.Lightning, ElementOwner.Hero);
            Assert.IsTrue(shooter.HasStatus(StatusFlags.Stunned));
            Assert.IsFalse(shooter.IsWindingUp);
            Assert.IsFalse(noseComp.IsRegrowing);
            Assert.AreEqual(Vector3.one, nose.localScale);
            Assert.AreEqual(0, projectiles.ActiveProjectiles.Count);

            // Death in windup
            ShootingEnemy dying = SpawnSnowman(out SnowmanCarrotNose dyingNose, out EnemyProjectilePool dyingPool);
            BeginShot(dying);
            Assert.IsTrue(dying.IsWindingUp);
            dying.TakeDamage(1_000_000);
            dying.TickWindup(1f);
            Assert.IsFalse(dyingNose.IsRegrowing);
            Assert.AreEqual(Vector3.one, dyingNose.NoseTransform.localScale);
            Assert.AreEqual(0, dyingPool.ActiveProjectiles.Count);
        }

        [Test]
        public void PoolReturn_AndReinitialize_ResetsNoseToFullScale()
        {
            ShootingEnemy shooter = SpawnSnowman(out SnowmanCarrotNose noseComp, out _);
            Transform nose = noseComp.NoseTransform;
            Renderer noseRenderer = nose.GetComponent<Renderer>();
            var data = shooter.EnemyData as ShootingEnemyData;

            BeginShot(shooter);
            shooter.TickWindup(data.windupSeconds + 0.02f);
            Assert.IsTrue(noseComp.IsRegrowing);
            Assert.AreEqual(Vector3.zero, nose.localScale);

            // Pool disable / despawn resets nose (Unity calls OnDisable in Play Mode on SetActive(false))
            typeof(SnowmanCarrotNose).GetMethod("OnDisable", Private).Invoke(noseComp, null);
            shooter.gameObject.SetActive(false);
            Assert.IsFalse(noseComp.IsRegrowing);
            Assert.AreEqual(Vector3.one, nose.localScale);
            Assert.IsTrue(noseRenderer.enabled);

            // Re-enable and re-initialize after a shot also resets cleanly
            shooter.gameObject.SetActive(true);
            typeof(SnowmanCarrotNose).GetMethod("OnEnable", Private).Invoke(noseComp, null);
            BeginShot(shooter);
            shooter.TickWindup(data.windupSeconds + 0.02f);
            Assert.IsTrue(noseComp.IsRegrowing);
            shooter.Initialize(data, shooter.transform, null, new GameEventBus(), 1f);
            Assert.IsFalse(noseComp.IsRegrowing);
            Assert.AreEqual(Vector3.one, nose.localScale);
            Assert.IsTrue(noseRenderer.enabled);
        }

        [Test]
        public void RegrowAndShotCycle_AllocatesNothing()
        {
            ShootingEnemy shooter = SpawnSnowman(out SnowmanCarrotNose noseComp, out EnemyProjectilePool projectiles);
            var data = shooter.EnemyData as ShootingEnemyData;
            MethodInfo fire = typeof(ShootingEnemy).GetMethod("Fire", Private);
            FieldInfo nextFireTime = typeof(ShootingEnemy).GetField("nextFireTime", Private);

            var onShot = typeof(SnowmanCarrotNose).GetMethod("HandleShotFired", Private);
            var deleg = (System.Action<float>)System.Delegate.CreateDelegate(typeof(System.Action<float>), noseComp, onShot);

            // Warm up pool and first-use Transform/event paths outside the measurement
            nextFireTime.SetValue(shooter, Time.time + 3f);
            fire.Invoke(shooter, null);
            noseComp.Advance(1.5f);
            noseComp.Advance(2f);
            noseComp.ResetNose();
            for (int i = projectiles.ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                projectiles.ActiveProjectiles[i].Advance(10f);
            }

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 20; i++)
            {
                noseComp.Advance(0.05f);
            }
            for (int i = 0; i < 10; i++)
            {
                deleg(3f);
                for (int s = 0; s < 10; s++) noseComp.Advance(0.35f);
                noseComp.ResetNose();
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, $"Nose hide/regrow/reset allocated {allocations} times");
        }

        private ShootingEnemy SpawnSnowman(out SnowmanCarrotNose noseComp, out EnemyProjectilePool projectiles)
        {
            var bus = new GameEventBus();
            Transform hero = Track(new GameObject("SnowmanTestHero")).transform;
            hero.position = new Vector3(0f, 0f, 8f);

            var data = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<ShootingEnemyData>(DataPath)));
            data.attackTimingJitter = 0f;

            projectiles = new EnemyProjectilePool();
            pools.Add(projectiles);
            projectiles.Prewarm(data.weaponData, 16);

            var go = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)));
            var shooter = go.GetComponent<ShootingEnemy>();
            noseComp = go.GetComponent<SnowmanCarrotNose>();
            Assert.IsNotNull(shooter);
            Assert.IsNotNull(noseComp);
            noseComp.Bind();
            shooter.SetProjectilePool(projectiles);
            shooter.Initialize(data, hero, null, bus, 1f);
            return shooter;
        }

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
