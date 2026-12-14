using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Soft crowd contact and frictionless hero movement (22.12b): physics material, collision matrix, tier pass
    /// shares, sideways displacement clamped by <see cref="ObstacleGrid"/>, surge ramp and reset, canal-safe
    /// depenetration, tight-ring breakouts, boss slide-around, and zero-GC at 300 enemies.
    /// </summary>
    public sealed class HeroCrowdContactTests
    {
        private readonly List<Object> created = new List<Object>();

        private sealed class FakeBoss : EnemyBase
        {
            public override bool IsBoss => true;
        }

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

        private Transform CreateHeroStub(Vector3 pos, float radius = 0.5f)
        {
            var go = Track(new GameObject("CrowdTestHero"));
            go.transform.position = pos;
            go.AddComponent<CapsuleCollider>().radius = radius;
            return go.transform;
        }

        private EnemyData CreateEnemyData(EnemyTier tier, float speed = 3f)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 100;
            data.speed = speed;
            data.tier = tier;
            data.contactDamage = 5;
            return data;
        }

        private EnemyBase SpawnEnemy(EnemyRegistry registry, EnemyData data, Transform hero, Vector3 pos, float radius = 0.5f)
        {
            var go = Track(new GameObject("CrowdTestEnemy"));
            go.transform.position = pos;
            go.AddComponent<CapsuleCollider>().radius = radius;
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, hero, null, new GameEventBus(), 1f);
            registry.Add(enemy);
            return enemy;
        }

        [Test]
        public void HeroPrefab_HasFrictionlessPhysicsMaterial()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Hero.prefab");
            Assert.IsNotNull(prefab);
            CapsuleCollider cap = prefab.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(cap);
            PhysicsMaterial mat = cap.sharedMaterial;
            Assert.IsNotNull(mat, "Hero.prefab CapsuleCollider must assign Hero_Frictionless");
            Assert.AreEqual(0f, mat.staticFriction, 1e-5f);
            Assert.AreEqual(0f, mat.dynamicFriction, 1e-5f);
            Assert.AreEqual(0f, mat.bounciness, 1e-5f);
            Assert.AreEqual(PhysicsMaterialCombine.Minimum, mat.frictionCombine);
            Assert.AreEqual(PhysicsMaterialCombine.Minimum, mat.bounceCombine);
        }

        [Test]
        public void PhysicsMatrix_IgnoresHeroEnemyCollision()
        {
            int hero = LayerMask.NameToLayer("Hero");
            int enemy = LayerMask.NameToLayer("Enemy");
            int obstacles = LayerMask.NameToLayer("Obstacles");
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(hero, enemy), "Hero <-> Enemy must be disabled in matrix");
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(hero, obstacles), "Hero <-> Obstacles must remain enabled");
        }

        [Test]
        public void HeroCrowdConfig_ResourceAsset_ExistsWithExpectedDefaults()
        {
            HeroCrowdConfig cfg = Resources.Load<HeroCrowdConfig>(HeroCrowdConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(cfg, "Resources/HeroCrowdConfig.asset must exist");
            Assert.AreEqual(0.6f, cfg.fodderPass, 1e-4f);
            Assert.AreEqual(0.4f, cfg.regularPass, 1e-4f);
            Assert.AreEqual(0.2f, cfg.heavyPass, 1e-4f);
            Assert.AreEqual(0.2f, cfg.elitePass, 1e-4f);
            Assert.AreEqual(0f, cfg.bossPass, 1e-4f);
            Assert.AreEqual(0.25f, cfg.surgeDelaySeconds, 1e-4f);
            Assert.AreEqual(0.5f, cfg.surgeRampSeconds, 1e-4f);
            Assert.AreEqual(4f, cfg.maxDepenetrationSpeed, 1e-4f);
        }

        [Test]
        public void PassShare_MatchesTierAndTakesMinimumAlongSameDirection()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());

            void AssertHeadOnPass(EnemyTier tier, float expectedPass, bool elite = false, bool miniBoss = false, bool flying = false)
            {
                var reg = new EnemyRegistry();
                var data = CreateEnemyData(tier);
                var go = Track(new GameObject("TierProbe"));
                go.AddComponent<CapsuleCollider>().radius = 0.5f;
                EnemyBase e = flying ? go.AddComponent<FlyingEnemy>() : go.AddComponent<EnemyBase>();
                e.Initialize(data, hero, null, new GameEventBus(), 1f);
                if (elite) e.MakeElite();
                if (miniBoss) e.MakeMiniBoss();
                go.transform.position = new Vector3(e.HeroContactDistance, 0f, 0f);
                reg.Add(e);

                var crowd = new HeroCrowdContact(reg, null, cfg);
                Vector3 vel = crowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);
                Assert.AreEqual(5f * expectedPass, vel.x, 0.05f, $"tier={tier} elite={elite} miniBoss={miniBoss} flying={flying}");
            }

            AssertHeadOnPass(EnemyTier.Fodder, 0.6f);
            AssertHeadOnPass(EnemyTier.Fodder, 0.6f, flying: true);
            AssertHeadOnPass(EnemyTier.Regular, 0.4f);
            AssertHeadOnPass(EnemyTier.Heavy, 0.2f);
            AssertHeadOnPass(EnemyTier.Fodder, 0.2f, elite: true);
            AssertHeadOnPass(EnemyTier.Regular, 0f, miniBoss: true);

            // Multiple enemies along the same direction take the minimum share (NOT multiplicative).
            var multiReg = new EnemyRegistry();
            EnemyData fodder = CreateEnemyData(EnemyTier.Fodder);
            EnemyData heavy = CreateEnemyData(EnemyTier.Heavy);
            for (int i = 0; i < 4; i++)
            {
                SpawnEnemy(multiReg, fodder, hero, new Vector3(1.05f, 0f, (i - 1.5f) * 0.1f));
            }
            var multiCrowd = new HeroCrowdContact(multiReg, null, cfg);
            Vector3 fodderVel = multiCrowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);
            Assert.AreEqual(3.0f, fodderVel.x, 0.05f, "Multiple Fodder along same direction still pass at 0.6 (not 0.6^4)");

            SpawnEnemy(multiReg, heavy, hero, new Vector3(1.05f, 0f, 0f));
            Vector3 mixedVel = multiCrowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);
            Assert.AreEqual(1.0f, mixedVel.x, 0.05f, "Fodder + Heavy along same direction takes min share 0.2");
        }

        [Test]
        public void SlidingAlongChainOfEnemies_PreservesAtLeast90PercentSpeed()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());
            var reg = new EnemyRegistry();
            EnemyData regular = CreateEnemyData(EnemyTier.Regular);

            // Chain of enemies touching along the hero's side (+Z = 1.05 m), hero running along +X.
            for (int i = 0; i < 5; i++)
            {
                SpawnEnemy(reg, regular, hero, new Vector3(i * 0.9f, 0f, 1.05f));
            }

            var crowd = new HeroCrowdContact(reg, null, cfg);
            Vector3 vel = crowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);
            Assert.GreaterOrEqual(vel.x, 5f * 0.9f, "Tangential speed along a chain of enemies must stay >= 90%");
        }

        [Test]
        public void HeroPushesNonBossEnemySideways_ClampedByObstacleGrid_NeverMovesBossOrChargingEnemy()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());

            // Wall at Z = +1.85 (south face Z = 1.35) blocks sideways push into the wall.
            var wall = Track(new GameObject("GridWall"));
            wall.layer = ArenaLayers.SolidLayer;
            wall.transform.position = new Vector3(0.70f, 0f, 1.85f);
            wall.AddComponent<BoxCollider>().size = new Vector3(4f, 2f, 1f);
            Physics.SyncTransforms();
            var grid = ObstacleGrid.Bake(20f, 0.5f, 0.25f, new[] { wall }, ArenaLayers.Solid);

            var reg = new EnemyRegistry();
            EnemyData regular = CreateEnemyData(EnemyTier.Regular);
            EnemyBase freeSide = SpawnEnemy(reg, regular, hero, new Vector3(0.95f, 0f, -0.35f));
            EnemyBase wallBlocked = SpawnEnemy(reg, regular, hero, new Vector3(0.70f, 0f, 0.70f));

            var crowd = new HeroCrowdContact(reg, null, cfg);
            crowd.SetEnvironment(grid, null, null, 9f);
            for (int i = 0; i < 15; i++)
            {
                crowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);
            }

            Assert.Less(freeSide.transform.position.z, -0.35f, "Enemy standing on -Z side is pushed further toward -Z");
            Assert.Greater(wallBlocked.transform.position.z, 0.70f, "Enemy on +Z side still moves slightly until ObstacleGrid limit");
            Assert.Less(wallBlocked.transform.position.z, 1.35f, "Sideways displacement is clamped by ObstacleGrid before the wall");
            Assert.IsFalse(grid.IsBlocked(wallBlocked.transform.position), "Sideways push must not enter blocked ObstacleGrid cell");

            // Boss, MiniBoss and charging ChargerEnemy must never be pushed sideways.
            var bossReg = new EnemyRegistry();
            var bossGo = Track(new GameObject("Boss"));
            bossGo.AddComponent<CapsuleCollider>().radius = 0.9f;
            var boss = bossGo.AddComponent<FakeBoss>();
            boss.Initialize(CreateEnemyData(EnemyTier.Heavy), hero, null, new GameEventBus(), 1f);
            bossGo.transform.position = new Vector3(boss.HeroContactDistance - 0.05f, 0f, 0.2f);
            bossReg.Add(boss);

            EnemyBase mini = SpawnEnemy(bossReg, regular, hero, Vector3.zero);
            mini.MakeMiniBoss();
            mini.transform.position = new Vector3(mini.HeroContactDistance - 0.05f, 0f, -0.3f);

            var chargerData = Track(ScriptableObject.CreateInstance<ChargerEnemyData>());
            chargerData.hp = 100;
            chargerData.speed = 3f;
            chargerData.chargeDistance = 8f;
            chargerData.chargeWindupDuration = 0.5f;
            var chargerGo = Track(new GameObject("ChargingOrc"));
            chargerGo.AddComponent<CapsuleCollider>().radius = 0.5f;
            var charger = chargerGo.AddComponent<ChargerEnemy>();
            charger.Initialize(chargerData, hero, null, new GameEventBus(), 1f);
            chargerGo.transform.position = new Vector3(0.95f, 0f, 0.3f);
            charger.BeginWindup();
            charger.BeginCharge();
            bossReg.Add(charger);

            Vector3 bossBefore = boss.transform.position;
            Vector3 miniBefore = mini.transform.position;
            Vector3 chargerBefore = charger.transform.position;

            var bossCrowd = new HeroCrowdContact(bossReg, null, cfg);
            bossCrowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);

            Assert.AreEqual(bossBefore, boss.transform.position, "Boss must never be pushed");
            Assert.AreEqual(miniBefore, mini.transform.position, "Mini-boss must never be pushed");
            Assert.AreEqual(chargerBefore, charger.transform.position, "Charging ChargerEnemy must never be pushed");
        }

        [Test]
        public void Surge_RampsPassToOneAfterDelay_NeverAffectsBoss_AndResetsOnReleaseOrBreakout()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());
            var reg = new EnemyRegistry();
            EnemyBase heavy = SpawnEnemy(reg, CreateEnemyData(EnemyTier.Heavy), hero, new Vector3(1.05f, 0f, 0f));

            var crowd = new HeroCrowdContact(reg, null, cfg);
            Vector3 desired = new Vector3(5f, 0f, 0f);

            // During the 0.25 s delay, pass stays at heavyPass (0.2 -> 1.0 m/s < 30% of 5 m/s).
            Vector3 v = Vector3.zero;
            for (int i = 0; i < 12; i++) // 0.24s
            {
                heavy.transform.position = new Vector3(1.05f, 0f, 0f);
                v = crowd.Resolve(hero.position, desired, 0.02f);
            }
            Assert.AreEqual(0f, crowd.SurgeFraction, 1e-4f);
            Assert.AreEqual(1.0f, v.x, 0.05f);

            // Ramp completes over the next 0.50 s -> pass reaches 1.0 (5.0 m/s).
            for (int i = 0; i < 28; i++) // +0.56s (total 0.80s > 0.75s)
            {
                heavy.transform.position = new Vector3(1.05f, 0f, 0f);
                v = crowd.Resolve(hero.position, desired, 0.02f);
            }
            Assert.AreEqual(1f, crowd.SurgeFraction, 1e-4f);
            Assert.AreEqual(5.0f, v.x, 0.05f, "Surge must ramp pass up to 1.0");

            // A boss still blocks 100% even at full surge.
            var bossGo = Track(new GameObject("SurgeBoss"));
            bossGo.AddComponent<CapsuleCollider>().radius = 0.9f;
            var boss = bossGo.AddComponent<FakeBoss>();
            boss.Initialize(CreateEnemyData(EnemyTier.Heavy), hero, null, new GameEventBus(), 1f);
            bossGo.transform.position = new Vector3(boss.HeroContactDistance, 0f, 0f);
            reg.Add(boss);
            Vector3 bossBlockedVel = crowd.Resolve(hero.position, desired, 0.02f);
            Assert.LessOrEqual(bossBlockedVel.x, 0.01f, "Surge must never let hero push through a boss");
            reg.Remove(boss);

            // Releasing input resets surge immediately.
            crowd.Resolve(hero.position, Vector3.zero, 0.02f);
            Assert.AreEqual(0f, crowd.SurgeFraction, 1e-4f, "Releasing input resets surge");

            // Ramp again and verify turning >60 deg or breaking out clears surge.
            for (int i = 0; i < 40; i++)
            {
                heavy.transform.position = new Vector3(1.05f, 0f, 0f);
                crowd.Resolve(hero.position, desired, 0.02f);
            }
            Assert.Greater(crowd.SurgeFraction, 0.9f);
            crowd.Resolve(hero.position, new Vector3(0f, 0f, 5f), 0.02f);
            Assert.AreEqual(0f, crowd.SurgeFraction, 1e-4f, "Changing direction resets surge");

            for (int i = 0; i < 40; i++)
            {
                heavy.transform.position = new Vector3(1.05f, 0f, 0f);
                crowd.Resolve(hero.position, desired, 0.02f);
            }
            Assert.Greater(crowd.SurgeFraction, 0.9f);
            crowd.Resolve(new Vector3(10f, 0f, 0f), desired, 0.02f);
            Assert.AreEqual(0f, crowd.SurgeFraction, 1e-4f, "Breaking out of the crowd resets surge");
        }

        [Test]
        public void OverlapSeparation_IsCappedAt4Ms_MovesEnemyMoreThanHero_AndNeverPushesIntoCanal()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());
            var reg = new EnemyRegistry();
            // Deeply overlapping enemy at 0.10 m from hero (overlap ~ 0.9 m).
            EnemyBase enemy = SpawnEnemy(reg, CreateEnemyData(EnemyTier.Regular), hero, new Vector3(0.10f, 0f, 0f));

            var crowd = new HeroCrowdContact(reg, null, cfg);
            Vector3 enemyBefore = enemy.transform.position;
            Vector3 sepVel = crowd.Resolve(hero.position, Vector3.zero, 0.02f);
            float heroSpeed = sepVel.magnitude;
            float enemyMoved = (enemy.transform.position - enemyBefore).magnitude;
            float heroMoved = heroSpeed * 0.02f;

            Assert.Greater(heroSpeed, 0.1f, "Overlapping bodies separate smoothly");
            Assert.LessOrEqual(heroSpeed, cfg.maxDepenetrationSpeed + 1e-4f, "Hero separation speed capped at 4 m/s");
            Assert.Greater(enemyMoved, heroMoved, "Enemy must move further out of overlap than hero");

            // Canal safety: place hero on a bank right beside open canal water (to the left / -X) and a boss overlapping
            // on +X pushing hero toward -X into the canal. Separation must NOT push hero into canal liquid.
            ArenaConfig swamp = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Swamp.asset");
            Assert.IsNotNull(swamp);
            CanalLayout layout = CanalLayout.Generate(swamp.Canals, swamp.ArenaSize, 12345);
            Assert.IsTrue(TryFindDryBankBesideWater(layout, out Vector3 bankPos, out Vector3 towardWaterDir));

            hero.position = bankPos;
            var bossReg = new EnemyRegistry();
            var bossGo = Track(new GameObject("CanalBoss"));
            bossGo.transform.position = bankPos - towardWaterDir * 0.35f; // pushes hero toward water!
            bossGo.AddComponent<CapsuleCollider>().radius = 0.9f;
            var boss = bossGo.AddComponent<FakeBoss>();
            boss.Initialize(CreateEnemyData(EnemyTier.Heavy), hero, null, new GameEventBus(), 1f);
            bossReg.Add(boss);

            var canalCrowd = new HeroCrowdContact(bossReg, null, cfg);
            canalCrowd.SetEnvironment(null, layout, swamp.Canals, 247f);
            Vector3 pos = bankPos;
            for (int i = 0; i < 30; i++)
            {
                Vector3 v = canalCrowd.Resolve(pos, Vector3.zero, 0.02f);
                pos += v * 0.02f;
                Assert.IsFalse(layout.IsLiquid(pos.x, pos.z), $"Step {i}: separation moved hero into canal liquid at {pos}");
                Assert.IsFalse(layout.IsLiquidAround(pos.x, pos.z, swamp.Canals.HeroFallMargin),
                    $"Step {i}: separation moved hero into canal fall margin at {pos}");
            }
        }

        [Test]
        public void DenseRingBreakout_FodderUnder1s_RegularUnder1_5s()
        {
            AssertRingBreakout(EnemyTier.Fodder, maxSeconds: 1.0f);
            AssertRingBreakout(EnemyTier.Regular, maxSeconds: 1.5f);
        }

        private void AssertRingBreakout(EnemyTier tier, float maxSeconds)
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());
            var reg = new EnemyRegistry();
            EnemyData data = CreateEnemyData(tier, speed: 3f);

            const float ringRadius = 1.05f;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * (Mathf.PI * 2f / 8f);
                Vector3 pos = new Vector3(Mathf.Cos(angle) * ringRadius, 0f, Mathf.Sin(angle) * ringRadius);
                SpawnEnemy(reg, data, hero, pos);
            }

            var crowd = new HeroCrowdContact(reg, null, cfg);
            const float dt = 0.02f;
            const float heroSpeed = 5f;
            float targetExitX = ringRadius + 1.5f;
            float elapsed = 0f;
            bool escaped = false;

            for (int step = 0; step < 150; step++)
            {
                Vector3 v = crowd.Resolve(hero.position, new Vector3(heroSpeed, 0f, 0f), dt);
                hero.position += v * dt;
                elapsed += dt;
                if (hero.position.x >= targetExitX)
                {
                    escaped = true;
                    break;
                }
            }

            Assert.IsTrue(escaped, $"{tier} ring breakout did not reach +{targetExitX} m (final X = {hero.position.x:F2})");
            Assert.Less(elapsed, maxSeconds, $"{tier} ring breakout took {elapsed:F2}s (limit {maxSeconds:F2}s)");
        }

        [Test]
        public void BossAndMiniBoss_BlockHeadOn_AllowSmoothSliding()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());

            void AssertBlocksAndSlides(bool miniBoss)
            {
                var reg = new EnemyRegistry();
                var go = Track(new GameObject(miniBoss ? "SlideMiniBoss" : "SlideBoss"));
                go.transform.position = new Vector3(1.4f, 0f, 0f);
                go.AddComponent<CapsuleCollider>().radius = 0.9f;
                EnemyBase boss = miniBoss ? go.AddComponent<EnemyBase>() : go.AddComponent<FakeBoss>();
                boss.Initialize(CreateEnemyData(EnemyTier.Heavy), hero, null, new GameEventBus(), 1f);
                if (miniBoss) boss.MakeMiniBoss();
                reg.Add(boss);

                var crowd = new HeroCrowdContact(reg, null, cfg);
                Vector3 headOn = crowd.Resolve(hero.position, new Vector3(5f, 0f, 0f), 0.02f);
                Assert.LessOrEqual(headOn.x, 0.01f, "Head-on movement into boss/mini-boss must stop");

                // 45 deg diagonal: hero slides around along +/-Z at >= 0.65 * speed.
                Vector3 diag = new Vector3(1f, 0f, 1f).normalized * 5f;
                Vector3 slid = crowd.Resolve(hero.position, diag, 0.02f);
                Assert.GreaterOrEqual(slid.magnitude, 5f * 0.65f, "Diagonal slide past boss/mini-boss must keep >= 65% speed");
                Assert.Greater(slid.z, 3.0f, "Slides tangentially along the boss");
            }

            AssertBlocksAndSlides(miniBoss: false);
            AssertBlocksAndSlides(miniBoss: true);
        }

        [Test]
        public void Resolve_AllocatesZeroGc_With300ActiveEnemies()
        {
            Transform hero = CreateHeroStub(Vector3.zero);
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());
            var reg = new EnemyRegistry();
            EnemyData fodder = CreateEnemyData(EnemyTier.Fodder);
            EnemyData regular = CreateEnemyData(EnemyTier.Regular);

            for (int i = 0; i < 300; i++)
            {
                float angle = i * 0.37f;
                float r = i < 12 ? 1.05f : 4f + (i % 25);
                EnemyData d = (i % 2 == 0) ? fodder : regular;
                SpawnEnemy(reg, d, hero, new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r));
            }
            Assert.AreEqual(300, reg.Count);

            var crowd = new HeroCrowdContact(reg, null, cfg);
            Vector3 desired = new Vector3(5f, 0f, 0f);
            // Warm up all branches once
            for (int i = 0; i < 20; i++) crowd.Resolve(hero.position, desired, 0.02f);

            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder must be active");
            var sw = Stopwatch.StartNew();
            GcAllocs.Begin();
            for (int i = 0; i < 100; i++)
            {
                crowd.Resolve(hero.position, desired, 0.02f);
            }
            int allocs = GcAllocs.End();
            sw.Stop();

            double msPerCall = sw.Elapsed.TotalMilliseconds / 100.0;
            UnityEngine.Debug.Log($"[HeroCrowdContact] 300 enemies: {msPerCall:F4} ms/call, allocs={allocs}");
            Assert.AreEqual(0, allocs, $"HeroCrowdContact.Resolve must allocate 0 GC with 300 enemies (got {allocs})");
            Assert.Less(msPerCall, 0.5, "Sanity guard: Editor Mono call time should be well under 0.5 ms");
        }

        private static bool TryFindDryBankBesideWater(CanalLayout layout, out Vector3 bankPos, out Vector3 towardWater)
        {
            foreach (RectInt leg in layout.Legs)
            {
                if (leg.width > leg.height) continue;
                for (int z = leg.yMin + 2; z < leg.yMax - 2; z++)
                {
                    float xWater = leg.xMin + 0.5f;
                    float xBank = leg.xMin - 0.5f;
                    if (!layout.IsLiquid(xWater, z + 0.5f)) continue;
                    if (layout.IsLiquid(xBank, z + 0.5f)) continue;
                    if (layout.IsLiquidAround(xBank, z + 0.5f, 0.3f)) continue;
                    bankPos = new Vector3(xBank, 1f, z + 0.5f);
                    towardWater = Vector3.right;
                    return true;
                }
            }
            bankPos = default;
            towardWater = default;
            return false;
        }
    }
}
