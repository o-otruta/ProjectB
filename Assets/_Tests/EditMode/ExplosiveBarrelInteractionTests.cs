using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Visuals;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Readability & interaction of explosive barrels: kick + fuse, early detonation on enemy contact,
    /// chain depth for feedback, BOOM labels and BarrelConfig data.
    /// </summary>
    public class ExplosiveBarrelInteractionTests
    {
        private const string BarrelPrefabPath = "Assets/_Prefabs/Arena/ExplosiveBarrel.prefab";
        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            spawned.Add(obj);
            return obj;
        }

        private HeroHealth CreateHero(Vector3 position)
        {
            var heroGo = Track(new GameObject("BarrelTestHero"));
            heroGo.transform.position = position;
            var hero = heroGo.AddComponent<HeroHealth>();
            typeof(HeroHealth).GetField("currentMaxHp", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hero, 200);
            typeof(HeroHealth).GetField("currentHp", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hero, 200);
            return hero;
        }

        private ExplosiveBarrel CreateBarrel(Vector3 position, HeroHealth hero, GameEventBus bus, BarrelConfig config)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPrefabPath);
            Assert.IsNotNull(prefab);
            var go = Track(Object.Instantiate(prefab));
            go.transform.position = position;
            var barrel = go.GetComponent<ExplosiveBarrel>();
            barrel.Initialize(hero, bus, null, config);
            Physics.SyncTransforms();
            return barrel;
        }

        private EnemyBase CreateEnemy(Vector3 position, Transform hero, GameEventBus bus, int hp = 500)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.contactDamage = 5;
            var go = Track(new GameObject("BarrelTestEnemy"));
            go.layer = 8;
            go.transform.position = position;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, hero, null, bus, 1f);
            Physics.SyncTransforms();
            return enemy;
        }

        private BarrelConfig CreateConfig()
        {
            var cfg = Track(ScriptableObject.CreateInstance<BarrelConfig>());
            cfg.fuseDuration = 0.7f;
            cfg.kickSpeed = 7f;
            cfg.kickDeceleration = 10f;
            cfg.detonateOnEnemyContact = true;
            return cfg;
        }

        [Test]
        public void BarrelConfig_ResourceAsset_ExistsWithSaneDefaults()
        {
            var cfg = Resources.Load<BarrelConfig>(BarrelConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(cfg, "Resources/BarrelConfig.asset must exist (registered in GameLifetimeScope)");
            Assert.Greater(cfg.fuseDuration, 0.2f);
            Assert.Less(cfg.fuseDuration, 2f, "Fuse must stay short so the kick feels responsive");
            Assert.Greater(cfg.kickSpeed, 0f);
            Assert.GreaterOrEqual(cfg.boomLabelMinEnemies, 1);
            Assert.Greater(cfg.GetShakeIntensity(3), cfg.GetShakeIntensity(0), "Chain explosions must shake harder");
            Assert.LessOrEqual(cfg.GetShakeIntensity(100), cfg.maxShakeIntensity + 0.0001f);
        }

        [Test]
        public void BarrelPrefab_HasFuseSparkEmitter()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BarrelPrefabPath);
            var barrel = prefab.GetComponent<ExplosiveBarrel>();
            var so = new SerializedObject(barrel);
            var spark = so.FindProperty("fuseSpark").objectReferenceValue as ParticleSystem;
            Assert.IsNotNull(spark, "Barrel prefab must reference a FuseSpark particle system");
            Assert.IsTrue(spark.transform.IsChildOf(prefab.transform.Find("Visuals")), "FuseSpark must live under the Visuals child");
        }

        [Test]
        public void HeroTouch_KicksBarrelAway_LightsFuse_ThenExplodesAfterFuse()
        {
            var bus = new GameEventBus();
            int ignited = 0, exploded = 0;
            bus.Subscribe<BarrelIgnitedEvent>(_ => ignited++);
            bus.Subscribe<BarrelExplodedEvent>(_ => exploded++);

            var cfg = CreateConfig();
            var hero = CreateHero(new Vector3(-1f, 0f, 0f));
            var barrel = CreateBarrel(Vector3.zero, hero, bus, cfg);

            barrel.Tick(0.016f);

            Assert.IsTrue(barrel.IsLit, "Hero touch must light the fuse instead of detonating instantly");
            Assert.IsFalse(barrel.IsDead);
            Assert.AreEqual(1, ignited);
            Assert.AreEqual(0, exploded);
            Assert.Greater(barrel.KickVelocity.x, 0f, "Barrel must be kicked away from the hero (+X)");

            float startX = barrel.transform.position.x;
            for (int i = 0; i < 20; i++) barrel.Tick(0.016f);
            Assert.Greater(barrel.transform.position.x, startX + 0.5f, "Kicked barrel must slide away");
            Assert.IsFalse(barrel.IsDead, "Fuse must still be burning after 0.34s");

            for (int i = 0; i < 40 && !barrel.IsDead; i++) barrel.Tick(0.016f);
            Assert.IsTrue(barrel.IsDead, "Barrel must explode once the fuse burns out");
            Assert.AreEqual(1, exploded);
            Assert.AreEqual(200, hero.CurrentHp, "Barrels never hurt the hero");
        }

        [Test]
        public void KickedBarrel_DetonatesEarly_OnEnemyContact()
        {
            var bus = new GameEventBus();
            var cfg = CreateConfig();
            var hero = CreateHero(new Vector3(-1f, 0f, 0f));
            var barrel = CreateBarrel(Vector3.zero, hero, bus, cfg);
            var enemy = CreateEnemy(new Vector3(1.6f, 0f, 0f), hero.transform, bus);

            Assert.IsTrue(barrel.Kick(Vector3.right));
            float elapsed = 0f;
            while (!barrel.IsDead && elapsed < cfg.fuseDuration)
            {
                barrel.Tick(0.016f);
                Physics.SyncTransforms();
                elapsed += 0.016f;
            }

            Assert.IsTrue(barrel.IsDead);
            Assert.Less(elapsed, cfg.fuseDuration - 0.1f, "Rolling into an enemy must detonate before the fuse ends");
            Assert.Less(enemy.CurrentHp, 500, "Enemy must take explosion damage");
        }

        [Test]
        public void Damage_DetonatesLitBarrelInstantly_AndChainReportsDepth()
        {
            var bus = new GameEventBus();
            var depths = new List<int>();
            var hits = new List<int>();
            bus.Subscribe<BarrelExplodedEvent>(e => { depths.Add(e.ChainDepth); hits.Add(e.EnemiesHit); });

            var cfg = CreateConfig();
            var hero = CreateHero(new Vector3(-20f, 0f, 0f));
            var b1 = CreateBarrel(Vector3.zero, hero, bus, cfg);
            var b2 = CreateBarrel(new Vector3(2.5f, 0f, 0f), hero, bus, cfg);
            var b3 = CreateBarrel(new Vector3(5.0f, 0f, 0f), hero, bus, cfg);
            CreateEnemy(new Vector3(1.2f, 0f, 0f), hero.transform, bus);

            b1.Kick(Vector3.forward);
            Assert.IsTrue(b1.IsLit);
            b1.TakeDamage(1);

            Assert.IsTrue(b1.IsDead && b2.IsDead && b3.IsDead, "Chain reaction must reach all barrels");
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, depths, "Chain depth must grow along the chain, root first");
            Assert.AreEqual(1, hits[0], "Root barrel hits the enemy (adjacent barrels are not counted)");
        }

        [Test]
        public void ReinitializedBarrel_ResetsFuseAndKickState()
        {
            var bus = new GameEventBus();
            var cfg = CreateConfig();
            var hero = CreateHero(new Vector3(-30f, 0f, 0f));
            var barrel = CreateBarrel(Vector3.zero, hero, bus, cfg);

            barrel.Kick(Vector3.right);
            barrel.Detonate();
            Assert.IsTrue(barrel.IsDead);

            barrel.Initialize(hero, bus, null, cfg);
            Assert.IsFalse(barrel.IsDead);
            Assert.IsFalse(barrel.IsLit);
            Assert.AreEqual(Vector3.zero, barrel.KickVelocity);
            Assert.IsTrue(barrel.gameObject.activeSelf);
        }

        [Test]
        public void BoomLabel_IsCachedPerCount()
        {
            string a = VfxFeedbackManager.GetBoomLabel(7);
            string b = VfxFeedbackManager.GetBoomLabel(7);
            Assert.AreEqual("BOOM! x7", a);
            Assert.AreSame(a, b, "BOOM labels must be cached (Zero-GC)");
            Assert.IsNotNull(VfxFeedbackManager.GetBoomLabel(999), "Out-of-range counts must clamp instead of throwing");
            Assert.AreEqual("BOOM! x120", VfxFeedbackManager.GetBoomLabel(120), "A burst can add up far more than one barrel");
        }

        [Test]
        public void BoomTally_OneLabelPerBurst_SumsTheChain_AndSeparatesFarOrLaterExplosions()
        {
            var tally = new BoomLabelTally();
            Vector3 first = new Vector3(5f, 0f, 5f);

            int a = tally.Add(first, 3, 10f, 0.5f, 10f, out int total, out Vector3 anchor);
            int b = tally.Add(first + new Vector3(3f, 0f, 0f), 4, 10f, 0.5f, 10f, out total, out anchor);
            int c = tally.Add(first + new Vector3(6f, 0f, 2f), 1, 10.3f, 0.5f, 10f, out total, out anchor);
            Assert.AreEqual(a, b);
            Assert.AreEqual(a, c, "A chain within the window and radius is one burst");
            Assert.AreEqual(8, total, "The burst label counts every enemy its barrels hit");
            Assert.AreEqual(first, anchor, "The label stands where the burst began");

            int far = tally.Add(first + new Vector3(30f, 0f, 0f), 2, 10.3f, 0.5f, 10f, out total, out _);
            Assert.AreNotEqual(a, far, "A barrel across the arena is its own burst");
            Assert.AreEqual(2, total);

            int later = tally.Add(first, 5, 11.5f, 0.5f, 10f, out total, out anchor);
            Assert.AreEqual(5, total, "After the window a new burst starts from zero");

            tally.Add(first, 2, 20f, 0f, 10f, out total, out _);
            tally.Add(first, 2, 20f, 0f, 10f, out total, out _);
            Assert.AreEqual(2, total, "Window 0: every barrel keeps its own label");
        }

        [Test]
        public void BoomLabel_IsTheSizeOfAReactionLabel_AndGrowsALittleForABiggerBurst()
        {
            const float reaction = 40f, popup = 44f, growth = 0.015f;
            float two = BoomLabelTally.LabelScale(2, reaction, popup, growth);
            float ten = BoomLabelTally.LabelScale(10, reaction, popup, growth);
            Assert.That(two * popup, Is.EqualTo(reaction * 1.03f).Within(0.01f), "Two enemies: a reaction label's size");
            Assert.That(ten * popup, Is.EqualTo(reaction * 1.15f).Within(0.01f), "Ten enemies: 15 % larger");
            Assert.AreEqual(ten, BoomLabelTally.LabelScale(40, reaction, popup, growth), 1e-5f, "Growth stops at ten");

            var barrels = ScriptableObject.CreateInstance<BarrelConfig>();
            var asset = Resources.Load<BarrelConfig>("BarrelConfig");
            try
            {
                Assert.That(asset.boomLabelGrowthPerEnemy, Is.EqualTo(barrels.boomLabelGrowthPerEnemy),
                    "The asset keeps the code default");
                Assert.That(BoomLabelTally.LabelScale(10, ProjectB.Elements.ReactionConfig.Default.labelFontSize, popup,
                    asset.boomLabelGrowthPerEnemy) * popup, Is.LessThan(ProjectB.Elements.ReactionConfig.Default.labelFontSize * 1.2f),
                    "Even a long chain stays near a reaction label (it was 1.6-1.9 times one)");
            }
            finally
            {
                Object.DestroyImmediate(barrels);
            }
        }

        [Test]
        public void BoomTally_ForgetsALabelThePoolGaveToAnotherPopup()
        {
            var tally = new BoomLabelTally();
            var go = new GameObject("BoomLabelItem", typeof(RectTransform));
            try
            {
                var item = go.AddComponent<ProjectB.Visuals.DamageNumberItem>();
                int burst = tally.Add(Vector3.zero, 3, 1f, 0.5f, 10f, out _, out _);
                Assert.IsNull(tally.GetLabel(burst), "No label before it is shown");

                item.ShowText(Vector3.zero, "BOOM! x3", Color.yellow, 1f, 1.5f, null, null);
                tally.SetLabel(burst, item);
                Assert.AreSame(item, tally.GetLabel(burst));

                item.Retext("BOOM! x7", 1.2f);
                Assert.AreSame(item, tally.GetLabel(burst), "Retext keeps the label");

                item.ReturnToPool();
                item.gameObject.SetActive(true);
                item.ShowText(Vector3.zero, "+5 HP", Color.green, 1f, 1f, null, null);
                Assert.IsNull(tally.GetLabel(burst), "The same pooled item now shows another popup");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
