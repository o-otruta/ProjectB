using System;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Meta;
using ProjectB.Visuals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    public sealed class HitFeelTests
    {
        private GameObject root;
        private Transform hero;
        private Camera camera;
        private HitFeelConfig config;
        private EnemyData data;
        private float previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            root = new GameObject("Hit feel test");
            hero = Child("Hero").transform;
            hero.position = Vector3.left * 5f;
            camera = Child("Camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 100f;
            camera.transform.SetPositionAndRotation(Vector3.up * 25f, Quaternion.Euler(90f, 0f, 0f));
            config = Object.Instantiate(Resources.Load<HitFeelConfig>(HitFeelConfig.DEFAULT_RESOURCE_PATH));
            data = ScriptableObject.CreateInstance<EnemyData>();
            data.hp = 500;
            data.speed = 0;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(config);
            Object.DestroyImmediate(data);
            Time.timeScale = previousTimeScale;
        }

        [TestCase(EnemyTier.Fodder, 0.50f)]
        [TestCase(EnemyTier.Regular, 0.30f)]
        [TestCase(EnemyTier.Heavy, 0.091f)]
        public void DirectHitMovesAwayAndSettles(EnemyTier tier, float distance)
        {
            data.tier = tier;
            var enemy = Spawn();
            enemy.TakeDamageFrom(1, false, hero.position);

            Step(enemy, 20, 0.01f);

            Assert.That(enemy.transform.position.x, Is.EqualTo(distance).Within(0.005f));
            Assert.That(enemy.transform.position.z, Is.EqualTo(0f).Within(0.0001f));
            Vector3 settled = enemy.transform.position;
            Step(enemy, 20, 0.02f);
            Assert.AreEqual(settled, enemy.transform.position);
        }

        [TestCase(1.4f)]
        [TestCase(2.5f)]
        [TestCase(2.6f)]
        [TestCase(3.0f)]
        public void ScriptedPushPreservesDistanceAcrossFrameRates(float distance)
        {
            var enemy = Spawn();
            Assert.IsTrue(enemy.ApplyKnockbackDistance(hero.position, distance, Vector3.right));
            Assert.AreEqual(Vector3.zero, enemy.transform.position);
            Step(enemy, 10, 0.027f);
            Assert.That(enemy.transform.position.x, Is.EqualTo(distance).Within(0.01f));
        }

        [TestCase(1.0f, 0.36f)]
        [TestCase(4.8f, 0.36f)]
        [TestCase(12f, 0.36f)]
        public void PushAwayLandsAtTheDistanceEvenPastTheSpeedCap(float distance, float duration)
        {
            var enemy = Spawn();
            enemy.Tick(0.016f);
            enemy.TakeDamageFrom(1, false, enemy.transform.position + Vector3.left);
            Assert.IsTrue(enemy.PushAway(enemy.transform.position + Vector3.left, distance, duration, Vector3.right));
            Vector3 start = enemy.transform.position;
            Step(enemy, 80, 0.02f);
            Assert.That(enemy.transform.position.x - start.x, Is.EqualTo(distance).Within(0.02f));
        }

        [Test]
        public void PeriodicAndOptedOutHitsDoNotPushAndCoincidentHitUsesHero()
        {
            var enemy = Spawn();
            enemy.TakeDamageFrom(1, false, Vector3.left, isAoE: true);
            enemy.TakeDamageFrom(1, false, Vector3.left, knockbackScale: 0f);
            Step(enemy, 10, 0.02f);
            Assert.AreEqual(Vector3.zero, enemy.transform.position);
            enemy.TakeDamageFrom(1, false, enemy.transform.position);
            Step(enemy, 10, 0.02f);
            Assert.That(enemy.transform.position.x, Is.GreaterThan(0.2f));
        }

        [Test]
        public void BossAndMiniBossIgnoreBothKindsOfPush()
        {
            var boss = Spawn(true);
            var mini = Spawn();
            mini.MakeMiniBoss();
            foreach (var enemy in new[] { boss, mini })
            {
                enemy.TakeDamageFrom(1, false, Vector3.left);
                Assert.IsFalse(enemy.ApplyKnockbackDistance(Vector3.left, 3f, Vector3.right));
                Assert.IsFalse(enemy.PushAway(Vector3.left, 3f, 0.36f, Vector3.right));
                Step(enemy, 15, 0.02f);
                Assert.AreEqual(Vector3.zero, enemy.transform.position);
            }
        }

        [Test]
        public void BurstCapsSpeedAndDoesNotRestartDecayInsideInterval()
        {
            data.tier = EnemyTier.Fodder;
            var enemy = Spawn();
            enemy.TakeDamageFrom(1, false, Vector3.left);
            enemy.Tick(0.04f);
            for (int i = 0; i < 20; i++) enemy.TakeDamageFrom(1, false, Vector3.left);
            Step(enemy, 16, 0.01f);

            float expected = 5f * 0.04f * 0.9f + config.maxHitSpeed * 0.16f * 0.5f;
            Assert.That(enemy.transform.position.x, Is.EqualTo(expected).Within(0.001f));
            var pos = enemy.transform.position;
            enemy.Tick(0.02f);
            Assert.That(enemy.transform.position.x, Is.EqualTo(pos.x).Within(0.0001f));
        }

        [Test]
        public void GridStopsPushAtObstacleAndAtArenaEdge()
        {
            var wall = Child("Obstacle");
            wall.layer = LayerMask.NameToLayer("Obstacles");
            wall.transform.position = new Vector3(2f, 0.5f, 0f);
            wall.AddComponent<BoxCollider>().size = new Vector3(0.4f, 2f, 2f);
            var grid = ObstacleGrid.Bake(10f, 0.5f, 0.25f, new[] { wall }, 1 << wall.layer);
            var enemy = Spawn();
            var clamp = (Func<Vector3, Vector3, float, ObstacleGrid, float>)typeof(EnemyBase)
                .GetMethod("ClampKnockbackStep", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<Vector3, Vector3, float, ObstacleGrid, float>), enemy);

            float blocked = clamp(Vector3.zero, Vector3.right, 4f, grid);
            Assert.That(blocked, Is.InRange(0.5f, 1.8f));
            Assert.IsFalse(grid.IsBlocked(Vector3.right * blocked));
            float edge = clamp(Vector3.left * 4.8f, Vector3.left, 3f, grid);
            Assert.That(edge, Is.InRange(0f, 0.2f));
        }

        [Test]
        public void SquashAffectsVisualsOnlyAndRestoresScaleOnTickAndDespawn()
        {
            var enemy = Spawn();
            enemy.MakeMiniBoss();
            Transform visuals = enemy.transform.Find("Visuals");
            Vector3 rootScale = enemy.transform.localScale;
            Vector3 baseScale = visuals.localScale;
            enemy.TakeDamageFrom(1, false, Vector3.left);
            float normalY = visuals.localScale.y;
            Assert.Less(normalY, baseScale.y);
            enemy.TakeDamageFrom(1, true, Vector3.left);
            Assert.AreEqual(normalY, visuals.localScale.y);
            Step(enemy, 13, 0.01f);
            Assert.AreEqual(baseScale, visuals.localScale);
            enemy.TakeDamageFrom(1, true, Vector3.left);
            Assert.Less(visuals.localScale.y, normalY);
            Assert.AreEqual(rootScale, enemy.transform.localScale);
            enemy.Despawn();
            Assert.AreEqual(baseScale, visuals.localScale);
        }

        [Test]
        public void DebrisUsesTierCountsAndSharesFrameBudgetAcrossVisibleDeaths()
        {
            var options = new HitFeelOptions();
            using var debris = new DeathDebrisSystem(config, options);
            var last = typeof(DeathDebrisSystem).GetProperty("LastEmittedCount", BindingFlags.Instance | BindingFlags.NonPublic);
            var death = new EnemyDiedEvent(Vector3.zero, data, false);
            foreach (EnemyTier tier in new[] { EnemyTier.Fodder, EnemyTier.Regular, EnemyTier.Heavy })
            {
                data.tier = tier;
                debris.Enqueue(in death, camera);
                debris.LateTick();
                int expected = tier == EnemyTier.Fodder ? config.fodderDebris :
                    tier == EnemyTier.Heavy ? config.heavyDebris : config.regularDebris;
                Assert.AreEqual(expected + 1, last.GetValue(debris));
            }

            death.Position = Vector3.right * 1000f;
            debris.Enqueue(in death, camera);
            debris.LateTick();
            Assert.AreEqual(0, last.GetValue(debris));

            death.Position = Vector3.zero;
            for (int i = 0; i < config.debrisFrameBudget + 20; i++) debris.Enqueue(in death, camera);
            debris.LateTick();
            Assert.AreEqual(config.debrisFrameBudget, last.GetValue(debris));
            debris.LateTick();
            Assert.AreEqual(config.debrisFrameBudget, last.GetValue(debris));
        }

        [Test]
        public void DebrisStartsAtTheBodyInsteadOfAtTheEmitterOrigin()
        {
            using var debris = new DeathDebrisSystem(config, new HitFeelOptions());
            var death = new EnemyDiedEvent(new Vector3(12f, 0f, 7f), data, false, bodyRadius: 0.5f, bodyHeight: 1.6f);
            var system = GameObject.Find("Enemy Death Debris").GetComponent<ParticleSystem>();
            debris.Enqueue(in death, camera);
            debris.LateTick();
            var particles = new ParticleSystem.Particle[config.debrisCapacity];
            int count = system.GetParticles(particles);
            Assert.That(count, Is.GreaterThan(1));
            for (int i = 0; i < count; i++)
            {
                Assert.That(particles[i].position.x, Is.InRange(11.49f, 12.51f));
                Assert.That(particles[i].position.y, Is.InRange(-0.01f, 1.61f));
                Assert.That(particles[i].position.z, Is.InRange(6.49f, 7.51f));
            }
        }

        [Test]
        public void GroundMarksMergeAndReuseFixedPool()
        {
            config.marksPerSecond = 1000;
            camera.orthographicSize = 2000f;
            using var marks = new GroundMarkSystem(config, new HitFeelOptions());
            marks.Scorch(Vector3.zero, 1f, camera);
            marks.Scorch(new Vector3(0.4f, 0f, 0.4f), 1f, camera);
            Assert.AreEqual(1, marks.ActiveCount);

            for (int i = 1; i < 1000; i++) marks.Scorch(Vector3.right * i, 1f, camera);
            Assert.AreEqual(64, marks.ActiveCount);
            Assert.AreEqual(64, GameObject.Find("Ground Marks").transform.childCount);
        }

        [Test]
        public void HitStopRespectsVisibilityCooldownAndModalTimeOwnership()
        {
            var game = Child("Game").AddComponent<GameManager>();
            using var stop = new HitStopService(config, game);
            Time.timeScale = 2f;
            Assert.IsFalse(stop.TryTrigger(config.bossStop, Vector3.right * 1000f, camera));
            Assert.IsTrue(stop.TryTrigger(config.bossStop, Vector3.zero, camera));
            Assert.AreEqual(0f, Time.timeScale);
            stop.Cancel();
            Assert.AreEqual(2f, Time.timeScale);
            Assert.IsFalse(stop.TryTrigger(config.bossStop, Vector3.zero, camera));

            using var duringPause = new HitStopService(config, game);
            Assert.IsTrue(duringPause.TryTrigger(config.bossStop, Vector3.zero, camera));
            Assert.IsTrue(game.PauseForLevelUp());
            duringPause.Tick();
            Assert.IsFalse(duringPause.IsActive);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsFalse(duringPause.TryTrigger(config.bossStop, Vector3.zero, camera));
            game.ResumeFromLevelUp();
            Assert.AreEqual(1f, Time.timeScale);
        }

        [Test]
        public void TraumaDecaysHeroHitsAreCappedAndOffClearsCameraOffset()
        {
            var controller = camera.gameObject.AddComponent<CameraController>();
            var options = new HitFeelOptions();
            controller.Construct(null, null, null, config, options);
            controller.target = hero;
            var trauma = typeof(CameraController).GetProperty("Trauma", BindingFlags.Instance | BindingFlags.NonPublic);
            var step = (Action<float>)typeof(CameraController).GetMethod("ApplyTrauma", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<float>), controller);
            var lateUpdate = (Action)typeof(CameraController).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action), controller);

            for (int i = 0; i < 10; i++) controller.AddHeroHitTrauma();
            Assert.That((float)trauma.GetValue(controller), Is.EqualTo(config.heroHitTrauma).Within(0.001f));
            controller.AddTrauma(1f);
            step(0.1f);
            Assert.That((float)trauma.GetValue(controller), Is.EqualTo(1f - config.traumaDecay * 0.1f).Within(0.001f));

            options.SetShakeMode(ScreenShakeMode.Off, persist: false);
            lateUpdate();
            Assert.AreEqual(0f, trauma.GetValue(controller));
            Assert.AreEqual(hero.position + controller.offset, camera.transform.position);
        }

        [Test]
        public void ShakeModePersistsAndOldSavesDefaultToFull()
        {
            var storage = new InMemorySaveStorage();
            storage.SetString(SaveManager.SAVE_KEY, "{\"damageNumberMode\":1}");
            using (var save = new SaveManager(storage))
            {
                var options = new HitFeelOptions(save);
                Assert.AreEqual(ScreenShakeMode.Full, options.ShakeMode);
                options.SetShakeMode(ScreenShakeMode.Reduced);
            }
            using var loaded = new SaveManager(storage);
            Assert.AreEqual(ScreenShakeMode.Reduced, new HitFeelOptions(loaded).ShakeMode);
        }

        private GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            return child;
        }

        private EnemyBase Spawn(bool boss = false)
        {
            var gameObject = Child("Enemy");
            var visuals = new GameObject("Visuals").transform;
            visuals.SetParent(gameObject.transform, false);
            visuals.localScale = new Vector3(1.2f, 0.8f, 1.1f);
            EnemyBase enemy = boss ? gameObject.AddComponent<HitFeelTestBoss>() : gameObject.AddComponent<EnemyBase>();
            enemy.Initialize(data, hero, null, null);
            return enemy;
        }

        private static void Step(EnemyBase enemy, int n, float dt)
        {
            for (int i = 0; i < n; i++) enemy.Tick(dt);
        }
    }

    public sealed class HitFeelTestBoss : EnemyBase
    {
        public override bool IsBoss => true;
    }
}
