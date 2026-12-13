using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ProjectB.Tests.EditMode
{
    public sealed class BossDeathAndMovementTests
    {
        private const BindingFlags NonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> objects = new();
        private float originalScale;
        private Random.State randomState;
        private GameEventBus bus;
        private GameManager game;
        private GameObject hero;
        private BossEncounterConfig config;
        private HitFeelConfig hitFeel;
        private HitStopService time;
        private DeathDebrisSystem debris;
        private BossDeathSequence sequence;
        private BossEncounter encounter;
        private Action<float> tickEncounter;
        private Action<float> tickDeath;

        [SetUp]
        public void SetUp()
        {
            originalScale = Time.timeScale;
            Time.timeScale = 1f;
            randomState = Random.state;
            Random.InitState(1234);
            bus = new GameEventBus();
            hero = Track(new GameObject("Hero"));
            game = Track(new GameObject("Game")).AddComponent<GameManager>();
            game.Construct(null, null, null, null, null, bus);
            config = Track(ScriptableObject.CreateInstance<BossEncounterConfig>());
            hitFeel = Resources.Load<HitFeelConfig>("HitFeelConfig");
            time = new HitStopService(hitFeel, game);
            debris = new DeathDebrisSystem(hitFeel, new HitFeelOptions());

            var camera = Track(new GameObject("Death camera")).AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(new Vector3(0f, 10f, -10f), Quaternion.Euler(45f, 0f, 0f));
            var controller = camera.gameObject.AddComponent<CameraController>();
            sequence = new BossDeathSequence(config, game, controller, debris, null, null);
            encounter = new BossEncounter(config, bus, game, controller, time, null, null, null, sequence);
            encounter.Initialize();
            tickEncounter = (Action<float>)Method<BossEncounter>("Tick", typeof(float)).CreateDelegate(typeof(Action<float>), encounter);
            tickDeath = (Action<float>)Method<BossDeathSequence>("LateTick", typeof(float)).CreateDelegate(typeof(Action<float>), sequence);
        }

        [TearDown]
        public void TearDown()
        {
            encounter?.Dispose();
            sequence?.Dispose();
            debris?.Dispose();
            time?.Dispose();
            bus?.Dispose();
            for (int i = objects.Count - 1; i >= 0; i--) Object.DestroyImmediate(objects[i]);
            objects.Clear();
            Random.state = randomState;
            Time.timeScale = originalScale;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeathKeepsTheRigVisibleAndThenEmitsTheBurstWithinTheFrameBudget(bool pause)
        {
            var boss = SpawnBoss("DemonLord");
            var source = boss.Rig.GetPart("Body").GetComponent<MeshRenderer>();
            Mesh sourceMesh = source.GetComponent<MeshFilter>().sharedMesh;
            Vector3 sourcePosition = source.transform.position;
            Kill(boss);
            Assert.That(boss.gameObject.activeSelf, Is.False);
            var proxy = Array.Find(ProxyRoot().GetComponentsInChildren<MeshRenderer>(),
                part => part.GetComponent<MeshFilter>().sharedMesh == sourceMesh);
            Assert.That(proxy, Is.Not.Null);
            Assert.That(VisibleProxies(), Is.EqualTo(boss.Rig.PartCount));
            Assert.That(proxy.transform.position, Is.EqualTo(sourcePosition));
            Assert.That(proxy.sharedMaterials, Is.EqualTo(source.sharedMaterials));
            Assert.That(Time.timeScale, Is.EqualTo(config.deathSlowMotionScale));

            var block = new MaterialPropertyBlock();
            proxy.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_HitFlash"), Is.Zero);

            Step(0.2f);
            proxy.GetPropertyBlock(block);
            float flash = block.GetFloat("_HitFlash");
            Assert.That(flash, Is.InRange(0.01f, 0.99f));
            Assert.That(proxy.transform.position.y, Is.LessThan(sourcePosition.y));

            if (pause)
            {
                Assert.That(game.PauseGame(), Is.True);
                Step(1f);
                proxy.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_HitFlash"), Is.EqualTo(flash));
                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(game.ResumeGame(), Is.True);
                Assert.That(Time.timeScale, Is.EqualTo(config.deathSlowMotionScale));
            }

            Step(0.26f);
            Assert.That(VisibleProxies(), Is.Zero);
            Assert.That(Time.timeScale, Is.EqualTo(config.deathSlowMotionScale));
            var particles = GameObject.Find("Enemy Death Debris").GetComponent<ParticleSystem>();
            Assert.That(particles.particleCount, Is.EqualTo(hitFeel.debrisFrameBudget));
            Step(0.05f);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(particles.particleCount, Is.EqualTo(hitFeel.bossDebris));
        }

        [Test]
        public void GameOverClearsTheProxiesAndReviveRestoresTime()
        {
            Kill(SpawnBoss("DemonLord"));
            Step(0.2f);
            Method<GameManager>("HandleHeroDeath").Invoke(game, null);
            Assert.That(VisibleProxies(), Is.Zero);
            Assert.That(Time.timeScale, Is.Zero);
            Step(1f);
            game.ReviveHero();
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(GameObject.Find("Enemy Death Debris").GetComponent<ParticleSystem>().particleCount, Is.Zero);
        }

        [TestCase("despawn")]
        [TestCase("mini")]
        [TestCase("offscreen")]
        public void OnlyAnOnscreenBossDeathStartsTheSequence(string scenario)
        {
            var boss = SpawnBoss("DemonLord", mini: scenario == "mini",
                position: scenario == "offscreen" ? Vector3.right * 1000f : Vector3.zero);
            if (scenario == "despawn") boss.Despawn();
            else Kill(boss);

            Assert.That(VisibleProxies(), Is.Zero);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [Test]
        public void SixHundredActiveDeathTicksAllocateNothing()
        {
            config.deathCollapseDuration = 20f;
            Kill(SpawnBoss("DemonLord"));
            for (int i = 0; i < 10; i++) tickDeath(1f / 60f);

            Assert.That(GcAllocs.CanCount(), Is.True, "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 600; i++) tickDeath(1f / 60f);
            int allocated = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.That(allocated, Is.Zero, $"Boss death ticks allocated {allocated} times");
            Assert.That(VisibleProxies(), Is.GreaterThan(0));
        }

        [Test]
        public void BossXpAndCoinsSpawnInTheBodyAnnulus()
        {
            var xp = Track(new GameObject("XP")).AddComponent<XpManager>();
            var coins = Track(new GameObject("Coins")).AddComponent<CoinManager>();
            var health = hero.AddComponent<HeroHealth>();
            xp.Construct(health, null);
            coins.Construct(health, null);
            xp.EnsureInitialized();
            coins.EnsureInitialized();
            using var loot = new EnemyDeathHandler(xp, coins, null, null, bus, bossEncounterConfig: config);
            loot.Start();
            Vector3 position = new(2f, 0f, 5f);
            var boss = SpawnBoss("DemonLord", position: position);
            float radius = boss.BodyRadius;
            Kill(boss);

            Assert.That(xp.ActiveCount, Is.EqualTo(12));
            Assert.That(coins.ActiveCount, Is.EqualTo(15));
            foreach (var crystal in xp.ActiveCrystals) CheckLoot(crystal.transform.position);
            foreach (var coin in coins.ActiveCoins) CheckLoot(coin.transform.position);

            void CheckLoot(Vector3 point)
            {
                float distance = Vector2.Distance(new Vector2(point.x, point.z), new Vector2(position.x, position.z));
                Assert.That(distance, Is.InRange(radius * 0.5f, radius + 3f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NecromancerTeleportsClearOfATreeOrRetriesAClosedRing(bool blocked)
        {
            var findLanding = LandingProvider();
            var boss = SpawnBoss("Necromancer", findLanding, position: Vector3.back * 5f);
            var data = boss.BossData;
            Vector3 start = boss.transform.position;
            Random.InitState(472);
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float distance = Random.Range(data.teleportMinDistance, data.teleportMaxDistance);
            Vector3 direction = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 firstSample = direction * distance;
            var tree = blocked
                ? Obstacle(Vector3.zero, new Vector3(30f, 3f, 30f))
                : Obstacle(firstSample + Vector3.Cross(Vector3.up, direction), new Vector3(0.4f, 3f, 0.4f));

            Random.InitState(472);
            typeof(NecromancerBoss).GetField("nextTeleportTime", NonPublic).SetValue(boss, Time.time);
            Method<NecromancerBoss>("UpdateAttack").Invoke(boss, null);
            if (blocked)
            {
                Assert.That(boss.transform.position, Is.EqualTo(start));
                float retry = (float)typeof(NecromancerBoss).GetField("nextTeleportTime", NonPublic).GetValue(boss);
                Assert.That(retry - Time.time, Is.EqualTo(1f).Within(0.01f));
            }
            else
            {
                Vector3 landing = boss.transform.position;
                Assert.That(landing.magnitude, Is.InRange(data.teleportMinDistance, data.teleportMaxDistance));
                Assert.That(landing, Is.Not.EqualTo(firstSample));
                Assert.That(Vector3.Distance(tree.ClosestPoint(landing + Vector3.up * 0.5f), landing + Vector3.up * 0.5f),
                    Is.GreaterThanOrEqualTo(boss.BodyRadius));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GolemChecksTheWholeLandingFootprint(bool blocked)
        {
            hero.transform.position = Vector3.forward * 8f;
            var findLanding = LandingProvider();
            var boss = (GolemBoss)SpawnBoss("Golem", findLanding);
            var tree = Obstacle(hero.transform.position + Vector3.right, new Vector3(blocked ? 10f : 0.4f, 3f, blocked ? 10f : 0.4f));
            var phase = typeof(GolemBoss).GetField("leapPhase", NonPublic);
            var phaseEnd = typeof(GolemBoss).GetField("leapPhaseEndTime", NonPublic);
            Method<GolemBoss>("BeginLeap").Invoke(boss, null);
            phaseEnd.SetValue(boss, Time.time);
            Method<GolemBoss>("UpdateLeap").Invoke(boss, null);

            Assert.That(phase.GetValue(boss).ToString(), Is.EqualTo(blocked ? "None" : "Air"));
            if (blocked) return;
            phaseEnd.SetValue(boss, Time.time);
            Method<GolemBoss>("UpdateLeap").Invoke(boss, null);
            Vector3 landing = boss.transform.position + Vector3.up * 0.5f;
            Assert.That(Vector3.Distance(tree.ClosestPoint(landing), landing), Is.GreaterThanOrEqualTo(boss.BodyRadius));
        }

        [TestCase("clear")]
        [TestCase("grazing-start")]
        [TestCase("windup")]
        [TestCase("mid-charge")]
        public void DemonLordChargeSweepsTheBodyWidth(string obstacleTiming)
        {
            hero.transform.position = Vector3.forward * 15f;
            var boss = (DemonLordBoss)SpawnBoss("DemonLord");
            // Point-based steering often leaves the body grazing a tree; the charge must still go out.
            if (obstacleTiming == "grazing-start") Obstacle(new Vector3(1.2f, 0f, 0f), new Vector3(0.3f, 3f, 0.3f));
            if (obstacleTiming == "windup") PlaceChargeObstacle();
            boss.BeginFireChargeWindup();
            if (obstacleTiming == "mid-charge") PlaceChargeObstacle();
            boss.BeginFireCharge();
            var step = (Action<float>)Method<DemonLordBoss>("StepFireCharge", typeof(float)).CreateDelegate(typeof(Action<float>), boss);
            for (int i = 0; i < 90 && boss.transform.position.z < boss.BossData.demonChargeDistance - 0.001f; i++)
            {
                step(1f / 60f);
                if (obstacleTiming != "clear" && obstacleTiming != "grazing-start" &&
                    typeof(DemonLordBoss).GetField("state", NonPublic).GetValue(boss).ToString() != "Charging") break;
            }

            if (obstacleTiming == "clear" || obstacleTiming == "grazing-start")
                Assert.That(boss.transform.position.z, Is.EqualTo(boss.BossData.demonChargeDistance).Within(0.001f));
            else
                Assert.That(boss.transform.position.z, Is.InRange(1f, 3.65f));
        }

        private Transform ProxyRoot() => GameObject.Find("Boss Death Proxies").transform;

        private int VisibleProxies()
        {
            int count = 0;
            foreach (MeshRenderer part in ProxyRoot().GetComponentsInChildren<MeshRenderer>())
                if (part.enabled) count++;
            return count;
        }

        private void Step(float delta)
        {
            tickEncounter(delta);
            tickDeath(delta);
            debris.LateTick();
        }

        private static void Kill(BossBase boss) => Method<EnemyBase>("Die").Invoke(boss, null);

        private BoxCollider Obstacle(Vector3 position, Vector3 size)
        {
            var obj = Track(new GameObject("Tree", typeof(BoxCollider)));
            obj.layer = LayerMask.NameToLayer("Obstacles");
            obj.transform.position = position + Vector3.up * (size.y * 0.5f);
            var collider = obj.GetComponent<BoxCollider>();
            collider.size = size;
            Physics.SyncTransforms();
            return collider;
        }

        private void PlaceChargeObstacle() => Obstacle(new Vector3(1.2f, 0f, 4f), new Vector3(0.3f, 3f, 0.3f));

        private Func<Vector3, float, float, float, Vector3?> LandingProvider()
        {
            var waves = Track(new GameObject("Waves")).AddComponent<EnemySpawner>();
            waves.EnsurePoolsInitialized();
            return (Func<Vector3, float, float, float, Vector3?>)Method<EnemySpawner>("FindBossLandingNear",
                typeof(Vector3), typeof(float), typeof(float), typeof(float))
                .CreateDelegate(typeof(Func<Vector3, float, float, float, Vector3?>), waves);
        }

        private BossBase SpawnBoss(string type, Func<Vector3, float, float, float, Vector3?> landing = null,
            bool mini = false, Vector3 position = default)
        {
            var source = AssetDatabase.LoadAssetAtPath<BossData>($"Assets/_ScriptableObjects/Bosses/{type}BossData.asset");
            var data = Track(Object.Instantiate(source));
            data.isMiniBoss = mini;
            var boss = Track(Object.Instantiate(data.modelPrefab, position, Quaternion.identity)).GetComponent<BossBase>();
            boss.InitializeBoss(data, hero.transform, null, bus, null, null, landing);
            return boss;
        }

        private static MethodInfo Method<T>(string name, params Type[] arguments) => typeof(T)
            .GetMethod(name, NonPublic, null, arguments, null);

        private T Track<T>(T value) where T : Object
        {
            objects.Add(value);
            return value;
        }
    }
}
