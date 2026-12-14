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
        private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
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
            var attract = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/Attract/AttractArenaConfig.asset");

            Assert.IsNotNull(forest);
            Assert.IsNotNull(swamp);
            Assert.IsNotNull(attract);
            Assert.IsFalse(forest.PropsBlockMovement, "Forest props must default to non-blocking");
            Assert.IsFalse(swamp.PropsBlockMovement, "Swamp props must default to non-blocking");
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
            MethodInfo bossBlocked = typeof(EnemySpawner).GetMethod("IsBossLandingBlocked", PrivateStatic);
            Assert.IsNotNull(bossBlocked);
            Assert.IsTrue((bool)bossBlocked.Invoke(null, new object[] { new Vector3(12f, 0f, 12f), 1.0f, ArenaLayers.Placement }),
                "Boss landing / teleport must avoid Props colliders");
            Assert.IsFalse(spawner.IsPositionBlocked(new Vector3(25f, 0f, 25f)),
                "Clear ground must not be blocked");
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
