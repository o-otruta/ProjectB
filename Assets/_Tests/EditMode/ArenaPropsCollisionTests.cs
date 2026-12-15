using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Arena props without collision (22.12a): props and arena lights live on the <c>Props</c> layer (ignored by
    /// hero, enemies and projectiles), while arena walls and bridge rails stay on <c>Obstacles</c>. Placement and
    /// spawning still avoid <c>Obstacles | Props</c>, and <see cref="ArenaConfig.PropsBlockMovement"/> restores the old
    /// solid-props behaviour.
    /// </summary>
    public sealed class ArenaPropsCollisionTests
    {
        private const int Seed = 4242;
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> created = new List<Object>();

        private sealed class FakeHero : MonoBehaviour, IDamageable
        {
            public int DamageTaken { get; private set; }
            public bool IsDead => false;
            public void TakeDamage(int amount) => DamageTaken += amount;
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

        [Test]
        public void PropsLayer_ExistsAtSlot14_AndMatrixIgnoresDynamicLayers()
        {
            int props = LayerMask.NameToLayer(ArenaLayers.PropsLayerName);
            int obstacles = LayerMask.NameToLayer(ArenaLayers.SolidLayerName);
            int hero = LayerMask.NameToLayer("Hero");
            int enemy = LayerMask.NameToLayer("Enemy");
            int heroProjectiles = LayerMask.NameToLayer("HeroProjectiles");
            int enemyProjectiles = LayerMask.NameToLayer("EnemyProjectiles");
            int pickups = LayerMask.NameToLayer("Pickups");

            Assert.AreEqual(14, props, "Props layer must be in slot 14");
            Assert.AreEqual(10, obstacles, "Obstacles layer must remain in slot 10");

            Assert.IsTrue(Physics.GetIgnoreLayerCollision(props, hero), "Props must ignore Hero");
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(props, enemy), "Props must ignore Enemy");
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(props, heroProjectiles), "Props must ignore HeroProjectiles");
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(props, enemyProjectiles), "Props must ignore EnemyProjectiles");
            Assert.IsTrue(Physics.GetIgnoreLayerCollision(props, pickups), "Props must ignore Pickups");

            Assert.IsFalse(Physics.GetIgnoreLayerCollision(obstacles, hero), "Walls and bridge rails must keep blocking Hero");
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(obstacles, enemy), "Walls and bridge rails must keep blocking Enemy");
            Assert.IsFalse(Physics.GetIgnoreLayerCollision(obstacles, enemyProjectiles), "Walls and bridge rails must keep blocking EnemyProjectiles");
        }

        [Test]
        public void ShippedArenaConfigs_DefaultToPropsNotBlocking()
        {
            var forest = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            var swamp = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Swamp.asset");
            var swampAttract = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Swamp_Attract.asset");
            var ice = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Ice.asset");
            var attract = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/Attract/AttractArenaConfig.asset");

            Assert.IsNotNull(forest);
            Assert.IsNotNull(swamp);
            Assert.IsNotNull(swampAttract);
            Assert.IsNotNull(ice);
            Assert.IsNotNull(attract);
            Assert.IsFalse(forest.PropsBlockMovement, "Forest props must default to non-blocking");
            Assert.IsFalse(swamp.PropsBlockMovement, "Swamp props must default to non-blocking");
            Assert.IsFalse(swampAttract.PropsBlockMovement, "Swamp attract props must default to non-blocking");
            Assert.IsFalse(ice.PropsBlockMovement, "Ice Waste props must default to non-blocking");
            Assert.IsFalse(attract.PropsBlockMovement, "Attract props must default to non-blocking");
        }

        [Test]
        public void GeneratedSwampAndForest_PutPropsAndLightsOnProps_WallsAndBridgeRailsOnObstacles()
        {
            AssertGeneratedLayers("Assets/Resources/Maps/ArenaConfig_Swamp.asset", expectBridges: true);
            AssertGeneratedLayers("Assets/_ScriptableObjects/ArenaConfig.asset", expectBridges: false);
        }

        private void AssertGeneratedLayers(string assetPath, bool expectBridges)
        {
            ArenaGenerator gen = GenerateArena(assetPath, propsBlockMovement: false, minObstacles: 40, maxObstacles: 40);
            int propsLayer = ArenaLayers.PropsLayer;
            int solidLayer = ArenaLayers.SolidLayer;

            Transform obstacles = gen.transform.Find("Obstacles");
            Assert.IsNotNull(obstacles);
            Assert.Greater(obstacles.childCount, 0);
            foreach (Transform t in obstacles)
            {
                AssertAllChildrenOnLayer(t.gameObject, propsLayer, "prop " + t.name);
            }

            Transform lights = gen.transform.Find("ArenaLights");
            if (lights != null)
            {
                foreach (Transform t in lights)
                {
                    AssertAllChildrenOnLayer(t.gameObject, propsLayer, "light " + t.name);
                }
            }

            foreach (string wallName in new[] { "Wall_Top", "Wall_Bottom", "Wall_Left", "Wall_Right" })
            {
                Transform wall = gen.transform.Find(wallName);
                Assert.IsNotNull(wall, wallName);
                Assert.AreEqual(solidLayer, wall.gameObject.layer, wallName + " must stay on Obstacles");
            }

            Transform bridges = gen.transform.Find("CanalBridges");
            if (expectBridges)
            {
                Assert.IsNotNull(bridges);
                Assert.Greater(bridges.childCount, 0);
                foreach (Transform bridge in bridges)
                {
                    AssertAllChildrenOnLayer(bridge.gameObject, solidLayer, "bridge " + bridge.name);
                }
            }
        }

        [Test]
        public void SwampObstacleGrid_IsClearUnderProps_BlockedInCanalAndUnderRails()
        {
            ArenaGenerator gen = GenerateArena("Assets/Resources/Maps/ArenaConfig_Swamp.asset", propsBlockMovement: false);
            ObstacleGrid grid = gen.ObstacleGrid;
            Assert.IsNotNull(grid);

            bool checkedProp = false;
            for (int i = 0; i < gen.SpawnedObstacles.Count; i++)
            {
                Vector3 pos = gen.SpawnedObstacles[i].transform.position;
                if (gen.Canals.NearCanal(pos.x, pos.z, 1.5f)) continue;
                Assert.IsFalse(grid.IsBlocked(pos), $"ObstacleGrid must be clear under prop {gen.SpawnedObstacles[i].name} at {pos}");
                checkedProp = true;
                break;
            }
            Assert.IsTrue(checkedProp, "Expected at least one swamp prop away from canals");

            // Canal liquid remains blocked.
            bool checkedWater = false;
            foreach (RectInt leg in gen.Canals.Legs)
            {
                for (int z = leg.yMin; z < leg.yMax && !checkedWater; z++)
                for (int x = leg.xMin; x < leg.xMax && !checkedWater; x++)
                {
                    if (!gen.Canals.IsLiquidAround(x + 0.5f, z + 0.5f, 0.45f)) continue;
                    Assert.IsTrue(grid.IsBlocked(new Vector3(x + 0.5f, 0f, z + 0.5f)), "Canal water must stay blocked");
                    checkedWater = true;
                }
                if (checkedWater) break;
            }
            Assert.IsTrue(checkedWater, "Expected canal water sample");

            // Bridge rail remains blocked.
            Transform bridges = gen.transform.Find("CanalBridges");
            Assert.IsNotNull(bridges);
            Assert.Greater(bridges.childCount, 0);
            Collider railCol = bridges.GetChild(0).GetComponentInChildren<Collider>();
            Assert.IsNotNull(railCol);
            Assert.IsTrue(grid.IsBlocked(railCol.bounds.center), "Bridge rail must remain blocked in ObstacleGrid");
        }

        [Test]
        public void Enemy_WalksStraightThroughProp_AndEnemyProjectile_PassesThroughPropButStopsOnWall()
        {
            int propsLayer = ArenaLayers.PropsLayer;
            int solidLayer = ArenaLayers.SolidLayer;

            var propGo = Track(new GameObject("PropTree"));
            propGo.layer = propsLayer;
            propGo.transform.position = Vector3.zero;
            var propCol = propGo.AddComponent<BoxCollider>();
            propCol.size = new Vector3(2f, 3f, 2f);
            Physics.SyncTransforms();

            var wallGo = Track(new GameObject("SolidWall"));
            wallGo.layer = solidLayer;
            wallGo.transform.position = new Vector3(0f, 0f, 12f);
            var wallCol = wallGo.AddComponent<BoxCollider>();
            wallCol.size = new Vector3(4f, 3f, 1f);
            Physics.SyncTransforms();

            // ObstacleGrid baked with ArenaLayers.Solid ignores the Props collider.
            var grid = ObstacleGrid.Bake(40f, 0.5f, 0.25f, new[] { propGo, wallGo }, ArenaLayers.Solid);
            Assert.IsFalse(grid.IsBlocked(Vector3.zero));
            Assert.IsTrue(grid.IsBlocked(wallGo.transform.position));

            var heroGo = Track(new GameObject("TestHero"));
            heroGo.transform.position = new Vector3(0f, 0f, 5f);
            var fakeHero = heroGo.AddComponent<FakeHero>();

            var enemyData = Track(ScriptableObject.CreateInstance<EnemyData>());
            enemyData.speed = 4f;
            enemyData.hp = 50;
            enemyData.tier = EnemyTier.Regular;

            var enemyGo = Track(new GameObject("WalkThroughEnemy"));
            enemyGo.transform.position = new Vector3(0f, 0f, -5f);
            var enemy = enemyGo.AddComponent<EnemyBase>();
            enemy.Initialize(enemyData, heroGo.transform, null, new GameEventBus(), 1f);

            var arenaGo = Track(new GameObject("StubArena"));
            var arena = arenaGo.AddComponent<ArenaGenerator>();
            typeof(ArenaGenerator).GetProperty(nameof(ArenaGenerator.ObstacleGrid)).SetValue(arena, grid);
            typeof(EnemyBase).GetMethod("SetArenaGenerator", PrivateInstance).Invoke(enemy, new object[] { arena });

            MethodInfo stepAlong = typeof(EnemyBase).GetMethod("StepAlong", PrivateInstance);
            for (int i = 0; i < 120; i++)
            {
                stepAlong.Invoke(enemy, new object[] { enemy.transform.position, Vector3.forward, 0.05f });
                if (enemy.transform.position.z > 0.5f) break;
            }
            Assert.Greater(enemy.transform.position.z, 0.5f, "Enemy must walk straight across the prop at Z=0");
            Assert.AreEqual(0f, enemy.transform.position.x, 0.05f, "Enemy must not steer laterally around a prop");

            // EnemyProjectile passes through PropTree to hit hero at Z=5...
            var projGo = Track(new GameObject("EnemyShot"));
            var proj = projGo.AddComponent<EnemyProjectile>();
            projGo.transform.position = new Vector3(0f, 0.5f, -4f);
            proj.Initialize(10, 20f, Vector3.forward, null, heroGo.transform, fakeHero);
            for (int i = 0; i < 30 && proj.IsActive; i++) proj.Advance(0.05f);
            Assert.AreEqual(10, fakeHero.DamageTaken, "Projectile must pass through Props collider and hit the hero");

            // ...but stops against SolidWall at Z=12 before reaching hero behind it at Z=15.
            heroGo.transform.position = new Vector3(0f, 0f, 15f);
            var projWallGo = Track(new GameObject("EnemyShotWall"));
            var projWall = projWallGo.AddComponent<EnemyProjectile>();
            projWallGo.transform.position = new Vector3(0f, 0.5f, 8f);
            projWall.Initialize(10, 20f, Vector3.forward, null, heroGo.transform, fakeHero);
            for (int i = 0; i < 30 && projWall.IsActive; i++) projWall.Advance(0.05f);
            Assert.IsFalse(projWall.IsActive, "Projectile must deactivate on hitting the Obstacles wall");
            Assert.AreEqual(10, fakeHero.DamageTaken, "Hero behind solid wall must not take another hit");
            Assert.Less(projWall.transform.position.z, 12f, "Projectile must stop at the solid wall");
        }

        [Test]
        public void PlacementAndSpawn_StillAvoidProps()
        {
            var propGo = Track(new GameObject("PropBoulder"));
            propGo.layer = ArenaLayers.PropsLayer;
            propGo.transform.position = new Vector3(12f, 0f, 12f);
            propGo.AddComponent<BoxCollider>().size = new Vector3(2f, 2f, 2f);
            Physics.SyncTransforms();

            var spawnerGo = Track(new GameObject("Spawner"));
            var spawner = spawnerGo.AddComponent<EnemySpawner>();
            Assert.IsTrue(spawner.IsPositionBlocked(new Vector3(12f, 0f, 12f)),
                "EnemySpawner.IsPositionBlocked must reject positions inside Props colliders");
            Assert.IsFalse(spawner.IsPositionBlocked(new Vector3(25f, 0f, 25f)),
                "Clear ground must not be blocked");
        }

        [Test]
        public void BossLandingAndTeleport_IgnoreDecorativeProps_RejectSolidWallsAndCanals()
        {
            ArenaGenerator gen = GenerateArena("Assets/Resources/Maps/ArenaConfig_Swamp.asset",
                propsBlockMovement: false, minObstacles: 0, maxObstacles: 0);
            CanalLayout canals = gen.Canals;
            Assert.IsFalse(canals.IsEmpty, "Expected Swamp canals in generated arena");

            // Find a canal liquid square with dry ground on -X bank away from nearby canals.
            Vector3 canalLiquidPos = default;
            Vector3 nearCanalPos = default;
            Vector3 dryLandPos = default;
            bool found = false;
            foreach (RectInt leg in canals.Legs)
            {
                if (leg.width > leg.height) continue;
                for (int z = leg.yMin + 3; z < leg.yMax - 3 && !found; z++)
                {
                    float xWater = leg.xMin + 0.5f;
                    float xEdge = leg.xMin - 0.6f; // inside 1 m canal margin
                    float xDry = leg.xMin - 6.0f;  // well clear of canals
                    float pz = z + 0.5f;
                    if (!canals.IsLiquid(xWater, pz)) continue;
                    if (canals.IsLiquid(xEdge, pz)) continue;
                    if (canals.NearCanal(xDry, pz, 2.5f)) continue;
                    if (Physics.CheckSphere(new Vector3(xDry, 0.5f, pz), 2.0f, ArenaLayers.Solid, QueryTriggerInteraction.Ignore)) continue;

                    canalLiquidPos = new Vector3(xWater, 0f, pz);
                    nearCanalPos = new Vector3(xEdge, 0f, pz);
                    dryLandPos = new Vector3(xDry, 0f, pz);
                    found = true;
                }
                if (found) break;
            }
            Assert.IsTrue(found, "Expected a straight Swamp canal bank with dry ground beside it");

            // Place a decorative prop on dryLandPos and a solid wall further away on dry ground.
            var propGo = Track(new GameObject("PropOverLanding"));
            propGo.layer = ArenaLayers.PropsLayer;
            propGo.transform.position = dryLandPos;
            propGo.AddComponent<BoxCollider>().size = new Vector3(2.2f, 2.5f, 2.2f);

            Vector3 wallPos = dryLandPos + new Vector3(-4f, 0f, 0f);
            var wallGo = Track(new GameObject("SolidWall"));
            wallGo.layer = ArenaLayers.SolidLayer;
            wallGo.transform.position = wallPos;
            wallGo.AddComponent<BoxCollider>().size = new Vector3(2.5f, 4f, 2.5f);
            Physics.SyncTransforms();

            var spawnerGo = Track(new GameObject("BossLandingSpawner"));
            var spawner = spawnerGo.AddComponent<EnemySpawner>();
            typeof(EnemySpawner).GetField("arenaGenerator", PrivateInstance).SetValue(spawner, gen);
            spawner.EnsurePoolsInitialized();

            // 1. Decorative prop: GetValidPositionNear / IsPositionBlocked avoid Props, boss landing allows it.
            Assert.IsTrue(spawner.IsPositionBlocked(dryLandPos), "Normal spawn/placement must still avoid Props");
            Vector3? propLanding = spawner.GetBossLandingNear(dryLandPos, 0f, 0f, 1.0f);
            Assert.IsTrue(propLanding.HasValue, "Boss landing must ignore decorative Props");
            Assert.IsFalse(EnemySpawner.IsBossLandingBlocked(dryLandPos, 1.0f, ArenaLayers.Solid, canals),
                "Boss fallback check must ignore decorative Props");

            // 2. Solid wall: blocked.
            Assert.IsNull(spawner.GetBossLandingNear(wallPos, 0f, 0f, 1.0f),
                "Boss landing must reject ArenaLayers.Solid walls");
            Assert.IsTrue(EnemySpawner.IsBossLandingBlocked(wallPos, 1.0f, ArenaLayers.Solid, canals),
                "Boss fallback check must reject ArenaLayers.Solid walls");

            // 3. Inside canal or within 1 m of canal: blocked.
            Assert.IsNull(spawner.GetBossLandingNear(canalLiquidPos, 0f, 0f, 1.0f),
                "Boss landing must reject canal liquid");
            Assert.IsNull(spawner.GetBossLandingNear(nearCanalPos, 0f, 0f, 1.0f),
                "Boss landing must reject points within 1 m of a canal");
            Assert.IsTrue(EnemySpawner.IsBossLandingBlocked(canalLiquidPos, 1.0f, ArenaLayers.Solid, canals));
            Assert.IsTrue(EnemySpawner.IsBossLandingBlocked(nearCanalPos, 1.0f, ArenaLayers.Solid, canals));

            // 4. NecromancerBoss teleport near a canal never lands inside or within 1 m of canal.
            BossData necroSource = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/NecromancerBossData.asset");
            Assert.IsNotNull(necroSource);
            BossData necroData = Track(Object.Instantiate(necroSource));
            GameObject necroGo = Track(Object.Instantiate(necroData.modelPrefab, dryLandPos, Quaternion.identity));
            var necro = necroGo.GetComponent<NecromancerBoss>();
            var heroStub = Track(new GameObject("HeroBesideCanal"));
            heroStub.transform.position = canalLiquidPos;
            necro.InitializeBoss(necroData, heroStub.transform, null, new GameEventBus(), null, null, spawner.GetBossLandingNear);

            MethodInfo performTeleport = typeof(NecromancerBoss).GetMethod("PerformTeleport", PrivateInstance);
            Assert.IsNotNull(performTeleport);
            int succeeded = 0;
            for (int i = 0; i < 20; i++)
            {
                if ((bool)performTeleport.Invoke(necro, null))
                {
                    succeeded++;
                    Vector3 dest = necro.transform.position;
                    Assert.IsFalse(canals.NearCanal(dest.x, dest.z, EnemySpawner.BOSS_LANDING_CANAL_MARGIN),
                        $"Necromancer teleport landed in/near canal at {dest}");
                }
            }
            Assert.Greater(succeeded, 0, "Expected Necromancer teleport to find valid bank points beside canal");
        }

        [Test]
        public void InteractablePrefabs_HaveNoSolidColliderBlockingHero()
        {
            string[] paths =
            {
                "Assets/_Prefabs/Arena/ExplosiveBarrel.prefab",
                "Assets/_Prefabs/Arena/ChallengeShrine.prefab",
                "Assets/_Prefabs/Secrets/SecretChest.prefab",
                "Assets/_Prefabs/Secrets/SecretScroll.prefab",
                "Assets/_Prefabs/Secrets/SecretCrystal.prefab",
                "Assets/_Prefabs/Pickups/VacuumMagnetPickup.prefab"
            };

            foreach (string path in paths)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, path);
                Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
                foreach (Collider col in colliders)
                {
                    if (!col.enabled) continue;
                    Assert.IsTrue(col.isTrigger, $"{path} collider '{col.name}' must be a trigger so it never blocks hero movement");
                }
            }
        }

        [Test]
        public void PropsBlockMovementTrue_RestoresObstaclesLayerAndObstacleGridBlocking()
        {
            ArenaGenerator gen = GenerateArena("Assets/_ScriptableObjects/ArenaConfig.asset",
                propsBlockMovement: true, minObstacles: 12, maxObstacles: 12);
            int solidLayer = ArenaLayers.SolidLayer;

            Assert.Greater(gen.SpawnedObstacles.Count, 0);
            for (int i = 0; i < gen.SpawnedObstacles.Count; i++)
            {
                AssertAllChildrenOnLayer(gen.SpawnedObstacles[i], solidLayer, gen.SpawnedObstacles[i].name);
            }

            Vector3 firstPropPos = gen.SpawnedObstacles[0].transform.position;
            Assert.IsTrue(gen.ObstacleGrid.IsBlocked(firstPropPos),
                "With PropsBlockMovement = true, ObstacleGrid must block spawned props as before");
        }

        private ArenaGenerator GenerateArena(string arenaPath, bool propsBlockMovement, int? minObstacles = null, int? maxObstacles = null)
        {
            ArenaConfig source = AssetDatabase.LoadAssetAtPath<ArenaConfig>(arenaPath);
            Assert.IsNotNull(source, arenaPath);
            ArenaConfig cfg = Track(Object.Instantiate(source));
            cfg.PropsBlockMovement = propsBlockMovement;
            if (minObstacles.HasValue) cfg.MinObstacles = minObstacles.Value;
            if (maxObstacles.HasValue) cfg.MaxObstacles = maxObstacles.Value;
            cfg.MinDecorations = cfg.MaxDecorations = 0;
            cfg.MinSeamGrass = cfg.MaxSeamGrass = 0;
            cfg.MinEdgeGrass = cfg.MaxEdgeGrass = 0;
            cfg.MinPropDecorations = cfg.MaxPropDecorations = 0;
            cfg.MinExplosiveBarrels = cfg.MaxExplosiveBarrels = 0;
            cfg.ChallengeShrinePrefab = null;

            var go = Track(new GameObject("TestPropsCollisionArena"));
            var gen = go.AddComponent<ArenaGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("_config").objectReferenceValue = cfg;
            so.FindProperty("_generateOnStart").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            gen.GenerateArena(overrideSeed: Seed);
            return gen;
        }

        private static void AssertAllChildrenOnLayer(GameObject root, int expectedLayer, string label)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                Assert.AreEqual(expectedLayer, child.gameObject.layer, $"{label} child '{child.name}' layer mismatch");
            }
        }
    }
}
