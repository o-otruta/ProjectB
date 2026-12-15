using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Oil Slime (22.3a2): bites like a Slime and leaves a small enemy oil puddle (the tar surface) where it dies. The
    /// hero's fire turns the oil into the hero's Wildfire; a mini-boss leaves a bigger puddle; a sweep of the arena
    /// (victory, attract reset) despawns without a death, so it leaves no oil.
    /// </summary>
    public class OilSlimeTests
    {
        private const string PrefabPath = "Assets/_Prefabs/Enemies/OilSlime.prefab";
        private const string DataPath = "Assets/_ScriptableObjects/Enemies/OilSlimeData.asset";

        private ElementConfig cfg;
        private ReactionConfig rc;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        [SetUp]
        public void SetUp()
        {
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            rc.iceSlipChance = 0f;
            rc.enemyPollFrames = 1;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        [Test]
        public void OilSlime_DataAndPrefab_AreTheBriefsStartingNumbers()
        {
            var data = AssetDatabase.LoadAssetAtPath<OilSlimeEnemyData>(DataPath);
            Assert.IsNotNull(data, DataPath);
            Assert.AreEqual(EnemyTier.Regular, data.tier);
            Assert.AreEqual(40, data.hp);
            Assert.AreEqual(3.2f, data.speed, 0.001f);
            Assert.AreEqual(9, data.contactDamage);
            Assert.AreEqual(1f, data.damageCooldown, 0.001f);
            Assert.AreEqual(3, data.xpDrop);
            Assert.AreEqual(0.25f, data.coinDropChance, 0.001f);
            Assert.AreEqual(1f, data.puddleRadius, 0.001f);
            Assert.AreEqual(6f, data.puddleDuration, 0.001f);
            Assert.IsTrue(data.puddleScalesWithBody);
            Assert.AreEqual(new Color(0.541f, 0.612f, 0.753f, 1f), data.deathColor,
                "Debris take the light blue rim, not the near-black body (a hand-picked colour)");
            Assert.IsNotNull(data.icon);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, PrefabPath);
            Assert.AreSame(prefab, data.modelPrefab);
            Assert.AreEqual(typeof(OilSlimeEnemy), prefab.GetComponent<EnemyBase>().GetType());
            Assert.IsNotNull(prefab.transform.Find("Visuals"), "The model is the Visuals child");
        }

        [Test]
        public void Death_LeavesEnemyOil_WithTheRadiusAndTimeOfTheData()
        {
            ElementalSystem system = NewSystem(out GameEventBus bus);
            OilSlimeEnemyData data = LoadData();
            Vector3 at = new Vector3(4f, 0f, -3f);
            OilSlimeEnemy slime = Spawn(data, at, bus, system);

            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Tar));
            Kill(slime);

            Assert.IsTrue(system.Surfaces.TryGetSurfaceAt(at, out SurfaceInfo info), "Oil where the slime died");
            Assert.AreEqual(SurfaceType.Tar, info.Type, "Oil is the tar surface");
            Assert.AreEqual(ElementOwner.Enemy, info.Owner, "Enemy oil: it slows the hero, and enemies too (22.4e)");
            Assert.AreEqual(data.puddleDuration, info.Remaining, 0.001f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Tar, ElementOwner.Enemy), "One puddle");

            float area = system.Surfaces.AreaOf(SurfaceType.Tar, ElementOwner.Enemy);
            float circle = Mathf.PI * data.puddleRadius * data.puddleRadius;
            Assert.That(area, Is.InRange(0.5f * circle, 1.6f * circle), $"A blob of radius {data.puddleRadius} m: {area} m²");
            Assert.IsFalse(system.Surfaces.TryGetSurfaceAt(at + new Vector3(data.puddleRadius + 1f, 0f, 0f), out _),
                "Nothing a metre past the radius");

            for (int i = 0; i < 65; i++) system.TickEnvironment(0.1f);
            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Tar), "The oil dries after its time");
        }

        [Test]
        public void MiniBoss_LeavesABiggerPuddle_ThatGrowsWithTheBody()
        {
            ElementalSystem system = NewSystem(out GameEventBus bus);
            OilSlimeEnemyData data = LoadData();

            OilSlimeEnemy normal = Spawn(data, new Vector3(-10f, 0f, 0f), bus, system);
            Kill(normal);
            float normalArea = system.Surfaces.AreaOf(SurfaceType.Tar, ElementOwner.Enemy);
            Assert.Greater(normalArea, 0f);

            OilSlimeEnemy boss = Spawn(data, new Vector3(10f, 0f, 0f), bus, system);
            boss.MakeMiniBoss(5f, 2f, 1.85f, "Oil test");
            Assert.AreEqual(data.puddleRadius * 1.85f, boss.PuddleRadius, 0.001f);
            Kill(boss);
            float bossArea = system.Surfaces.AreaOf(SurfaceType.Tar, ElementOwner.Enemy) - normalArea;

            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Tar, ElementOwner.Enemy));
            Assert.Greater(bossArea, 2f * normalArea, $"Mini-boss puddle {bossArea} m² against {normalArea} m² (x1.85 radius)");
        }

        [Test]
        public void HeroFire_SetsTheOilAlight_AsTheHerosWildfire()
        {
            ElementalSystem system = NewSystem(out GameEventBus bus);
            Vector3 at = new Vector3(2f, 0f, 2f);
            Kill(Spawn(LoadData(), at, bus, system));
            float oilArea = system.Surfaces.AreaOf(SurfaceType.Tar, ElementOwner.Enemy);

            system.Surfaces.Touch(Element.Fire, at, 0.5f, ElementOwner.Hero);
            for (int i = 0; i < 40; i++) system.TickEnvironment(0.05f);

            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Tar), "The whole oil puddle caught fire");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire, ElementOwner.Hero), "It burns as the hero's fire");
            Assert.AreEqual(0, system.Surfaces.CountOf(SurfaceType.Fire, ElementOwner.Enemy));
            Assert.GreaterOrEqual(system.Surfaces.AreaOf(SurfaceType.Fire, ElementOwner.Hero), oilArea);
        }

        [Test]
        public void EnemyFire_SetsTheOilAlight_AsEnemyWildfire()
        {
            // A Bomb Slime blast is enemy fire that touches the ground (ExploderEnemy.Detonate): no power of its own, the
            // burning oil stays the enemies' (22.4a: its strength comes from the enemy side of the power table).
            ElementalSystem system = NewSystem(out GameEventBus bus);
            Vector3 at = new Vector3(-2f, 0f, 5f);
            Kill(Spawn(LoadData(), at, bus, system));

            system.Surfaces.Touch(Element.Fire, at, 2.5f, ElementOwner.Enemy);
            for (int i = 0; i < 40; i++) system.TickEnvironment(0.05f);

            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Tar));
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire, ElementOwner.Enemy));
            Assert.AreEqual(0, system.Surfaces.CountOf(SurfaceType.Fire, ElementOwner.Hero));
        }

        [Test]
        public void Despawn_LikeTheVictorySweep_LeavesNoOil()
        {
            // RunVictoryService and the attract reset remove enemies with EnemySpawner.DespawnAllActiveEnemies →
            // EnemyBase.Despawn, which never calls OnBeforeDeathBroadcast: no death, no oil.
            ElementalSystem system = NewSystem(out GameEventBus bus);
            OilSlimeEnemy slime = Spawn(LoadData(), Vector3.zero, bus, system);
            slime.Despawn();
            Assert.IsTrue(slime.IsDead);
            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Tar));
        }

        [Test]
        public void Death_WithoutAnElementSystem_LeavesNothingAndDoesNotThrow()
        {
            var bus = new GameEventBus();
            OilSlimeEnemy slime = Spawn(LoadData(), Vector3.zero, bus, null);
            Assert.DoesNotThrow(() => Kill(slime));
            Assert.IsTrue(slime.IsDead);
        }

        [Test]
        public void Death_AllocatesNothing()
        {
            ElementalSystem system = NewSystem(out GameEventBus bus);
            OilSlimeEnemyData data = LoadData();
            Vector3 at = new Vector3(6f, 0f, 6f);
            OilSlimeEnemy slime = Spawn(data, at, bus, system);

            // Warm-up: the first puddle grows the map's chunk and spill pools; then it dries.
            Kill(slime);
            for (int i = 0; i < 70; i++) system.TickEnvironment(0.1f);
            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Tar));
            Revive(slime, data, at, bus);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            slime.TakeDamage(1_000_000);
            int allocations = GcAllocs.End();

            Assert.IsTrue(slime.IsDead);
            Assert.Greater(system.Surfaces.CellsOf(SurfaceType.Tar), 0, "The measured death left its oil");
            Assert.AreEqual(0, allocations, $"An oil slime death allocated {allocations} times");
        }

        [Test]
        public void FrostSlime_LeavesEnemyIcePuddleOnDeath_AndDespawnLeavesNone()
        {
            ElementalSystem system = NewSystem(out GameEventBus bus);
            var data = AssetDatabase.LoadAssetAtPath<OilSlimeEnemyData>("Assets/_ScriptableObjects/Enemies/FrostSlimeData.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/FrostSlime.prefab");
            Assert.IsNotNull(data);
            Assert.IsNotNull(prefab);
            Assert.AreEqual(SurfaceType.Ice, data.puddleType);
            Assert.AreEqual(GroundMarkKind.Slime, data.deathMark);
            Assert.AreSame(prefab, data.modelPrefab);

            Vector3 at = new Vector3(4f, 0f, -3f);
            var go = Track(Object.Instantiate(prefab));
            var slime = go.GetComponent<OilSlimeEnemy>();
            slime.SetElementalSystem(system);
            Revive(slime, data, at, bus);
            Kill(slime);

            Assert.IsTrue(system.Surfaces.TryGetSurfaceAt(at, out SurfaceInfo info), "Ice where FrostSlime died");
            Assert.AreEqual(SurfaceType.Ice, info.Type);
            Assert.AreEqual(ElementOwner.Enemy, info.Owner);
            Assert.AreEqual(data.puddleDuration, info.Remaining, 0.001f);

            for (int i = 0; i < 65; i++) system.TickEnvironment(0.1f);
            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Ice), "The ice melts after its duration");

            var despawnedGo = Track(Object.Instantiate(prefab));
            var despawned = despawnedGo.GetComponent<OilSlimeEnemy>();
            despawned.SetElementalSystem(system);
            Revive(despawned, data, Vector3.zero, bus);
            despawned.Despawn();
            Assert.AreEqual(0, system.Surfaces.CellsOf(SurfaceType.Ice));
        }

        // ---------------------------------------------------------------- plumbing

        private ElementalSystem NewSystem(out GameEventBus bus)
        {
            bus = new GameEventBus();
            var system = new ElementalSystem(cfg, rc, bus);
            disposables.Insert(0, system);
            return system;
        }

        private static OilSlimeEnemyData LoadData()
        {
            var data = AssetDatabase.LoadAssetAtPath<OilSlimeEnemyData>(DataPath);
            Assert.IsNotNull(data, DataPath);
            return data;
        }

        private OilSlimeEnemy Spawn(OilSlimeEnemyData data, Vector3 position, GameEventBus bus, ElementalSystem system)
        {
            var go = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)));
            var slime = go.GetComponent<OilSlimeEnemy>();
            Assert.IsNotNull(slime);
            slime.SetElementalSystem(system);
            Revive(slime, data, position, bus);
            return slime;
        }

        private static void Revive(OilSlimeEnemy slime, OilSlimeEnemyData data, Vector3 position, GameEventBus bus)
        {
            slime.gameObject.SetActive(true);
            slime.PlaceAt(position);
            slime.Initialize(data, null, null, bus, 1f);
        }

        private static void Kill(EnemyBase enemy) => enemy.TakeDamage(1_000_000);

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
