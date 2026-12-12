using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 21.6d: Execute, Regeneration, Banish and mini-boss bonus shards from Constellation stars.</summary>
    public class ConstellationMechanicsTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private bool hadOriginalSave;
        private string originalSaveJson;

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            if (hadOriginalSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        /// <summary>Runtime stats with one bought key star carrying <paramref name="effect"/> = <paramref name="value"/>.</summary>
        private HeroRuntimeStats StatsWithKey(TalentEffectType effect, float value)
        {
            var tree = ConstellationTestUtil.Tree(created, ConstellationTestUtil.Key(created, "star", effect, value, 5));
            var save = new SaveManager();
            save.ResetAll();
            disposables.Add(save);
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.SetTalentLevel("star", 1, saveImmediately: false);
            return new HeroRuntimeStats(null, mgr);
        }

        private HeroRuntimeStats StatsWithLeveled(TalentEffectType effect, float perLevel, int level)
        {
            var tree = ConstellationTestUtil.Tree(created, ConstellationTestUtil.Leveled(created, "star", effect, perLevel, maxLevel: 5));
            var save = new SaveManager();
            save.ResetAll();
            disposables.Add(save);
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.SetTalentLevel("star", level, saveImmediately: false);
            return new HeroRuntimeStats(null, mgr);
        }

        private EnemyBase SpawnEnemy(string name, int hp, GameEventBus bus, EnemyRuntimeModifiers mods)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.speed = 3f;
            data.contactDamage = 5;
            var go = Track(new GameObject(name));
            go.layer = 8;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, bus, 1f);
            enemy.SetRuntimeModifiers(mods);
            return enemy;
        }

        // ---------- Execute ----------

        [Test]
        public void Execute_FinishesRegularAndEliteEnemiesAtThreshold_MiniBossesSurvive()
        {
            var bus = new GameEventBus();
            var mods = new EnemyRuntimeModifiers { ExecuteThreshold = 0.08f };

            var regular = SpawnEnemy("Regular", 100, bus, mods);
            int credited = regular.TakeDamageFrom(93, false, Vector3.forward);
            Assert.IsTrue(regular.IsDead, "7 HP of 100 is at or below the 8% threshold");
            Assert.AreEqual(100, credited, "The executed 7 HP are credited to the same hit (Damage Breakdown)");

            var survivor = SpawnEnemy("Survivor", 100, bus, mods);
            survivor.TakeDamage(91);
            Assert.IsFalse(survivor.IsDead, "9 HP is above the threshold");
            Assert.AreEqual(9, survivor.CurrentHp);

            var elite = SpawnEnemy("Elite", 100, bus, mods);
            elite.MakeElite(EliteArchetype.Berserker, 1f, 1f);
            elite.TakeDamage(elite.MaxHp - 5);
            Assert.IsTrue(elite.IsDead, "Elites can be executed");

            var mini = SpawnEnemy("Mini", 100, bus, mods);
            mini.MakeMiniBoss(1f, 1f, 1f);
            mini.TakeDamage(mini.MaxHp - 7);
            Assert.IsFalse(mini.IsDead, "Mini-bosses (and bosses) are never executed");
            Assert.AreEqual(7, mini.CurrentHp);
        }

        [Test]
        public void Execute_DisabledByDefault_AndThresholdComesFromStarThroughRewardsHandler()
        {
            var bus = new GameEventBus();
            var plain = SpawnEnemy("Plain", 100, bus, new EnemyRuntimeModifiers());
            plain.TakeDamage(99);
            Assert.IsFalse(plain.IsDead, "Without the star nothing is executed");

            var mods = new EnemyRuntimeModifiers();
            var handler = new MetaRunRewardsHandler(bus, new RunStatistics(), null,
                StatsWithKey(TalentEffectType.ExecuteThresholdPercent, 8f), null, null, mods, null);
            handler.Start();
            Assert.AreEqual(0.08f, mods.ExecuteThreshold, 0.0001f);
            handler.Dispose();
            Assert.AreEqual(0f, mods.ExecuteThreshold, "Reset at run end");
        }

        // ---------- Mini-boss shards ----------

        [Test]
        public void MiniBossBonusShards_AddedBeforeMutatorMultiplier()
        {
            var bus = new GameEventBus();
            var runStats = new RunStatistics();
            var mods = new EnemyRuntimeModifiers();
            var handler = new MetaRunRewardsHandler(bus, runStats, null,
                StatsWithKey(TalentEffectType.MiniBossBonusShards, 1f), null, null, mods, null);
            handler.Start();
            disposables.Add(handler);

            bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false, wasMiniBoss: true));
            Assert.AreEqual(2, runStats.BossShardsEarned, "1 base + 1 bonus");

            mods.MutatorMiniBossShardMultiplier = 2;
            bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false, wasMiniBoss: true));
            Assert.AreEqual(6, runStats.BossShardsEarned, "(1 + 1) × 2 = 4 more");
        }

        // ---------- Regeneration ----------

        private HeroHealth CreateHeroHealth(HeroRuntimeStats stats, int maxHp = 100)
        {
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = maxHp;
            heroData.passiveType = HeroPassiveType.None;
            var go = Track(new GameObject("RegenHero"));
            var health = go.AddComponent<HeroHealth>();
            var so = new SerializedObject(health);
            so.FindProperty("heroData").objectReferenceValue = heroData;
            so.ApplyModifiedPropertiesWithoutUndo();
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            health.SetRunRulesConfig(rules);
            health.Construct(stats, new GameEventBus(), null);
            typeof(HeroHealth).GetMethod("Start", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(health, null);
            return health;
        }

        [Test]
        public void Regeneration_HealsWholePointsOverTime_IdleWhenPausedOrFull()
        {
            var stats = StatsWithLeveled(TalentEffectType.RegenPerSecond, 0.2f, 5);
            Assert.AreEqual(1f, stats.TalentRegenPerSecond, 0.0001f, "5 levels × 0.2 HP/s");
            var health = CreateHeroHealth(stats);
            health.TakeDamage(50);
            Assert.AreEqual(50, health.CurrentHp);

            for (int i = 0; i < 5; i++) health.TickTalentRegen(1f);
            Assert.AreEqual(55, health.CurrentHp, "1.0 HP/s for 5 s = +5 HP");

            health.TickTalentRegen(0f);
            Assert.AreEqual(55, health.CurrentHp, "Paused / LevelUp (deltaTime 0) does not heal");

            for (int i = 0; i < 4; i++) health.TickTalentRegen(0.25f);
            Assert.AreEqual(56, health.CurrentHp, "Fractions accumulate into whole points");

            for (int i = 0; i < 100; i++) health.TickTalentRegen(1f);
            Assert.AreEqual(health.MaxHp, health.CurrentHp, "Never above max HP");
        }

        [Test]
        public void Regeneration_ScaledByHealingMultiplier_AndStopsAfterDeath()
        {
            var tree = ConstellationTestUtil.Tree(created,
                ConstellationTestUtil.Leveled(created, "regen", TalentEffectType.RegenPerSecond, 1f, maxLevel: 5),
                ConstellationTestUtil.Leveled(created, "heal", TalentEffectType.HealingPercent, 25f, maxLevel: 5));
            var save = new SaveManager();
            save.ResetAll();
            disposables.Add(save);
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.SetTalentLevel("regen", 1, saveImmediately: false);
            save.SetTalentLevel("heal", 4, saveImmediately: false);
            var stats = new HeroRuntimeStats(null, mgr);
            Assert.AreEqual(2f, stats.HealingMultiplier, 0.0001f);

            var health = CreateHeroHealth(stats);
            health.TakeDamage(50);
            for (int i = 0; i < 5; i++) health.TickTalentRegen(1f);
            Assert.AreEqual(60, health.CurrentHp, "1 HP/s × Healing ×2 over 5 s = +10");

            health.TakeDamage(1000);
            Assert.IsTrue(health.IsDead);
            health.TickTalentRegen(5f);
            Assert.AreEqual(0, health.CurrentHp, "No regeneration after death");
        }

        // ---------- Elemental protection (22.4g) ----------

        [Test]
        public void ElementalProtection_StarLevelsReachTheHeroInARun_TenPercentALevel()
        {
            HeroRuntimeStats none = StatsWithLeveled(TalentEffectType.ElementProtectionPercent, 10f, 0);
            Assert.AreEqual(0f, none.ElementalProtection, "No level, no protection");
            Assert.AreEqual(1f, none.ElementalDamageTakenMultiplier);

            HeroRuntimeStats three = StatsWithLeveled(TalentEffectType.ElementProtectionPercent, 10f, 3);
            Assert.AreEqual(0.3f, three.ElementalProtection, 1e-5f);
            Assert.AreEqual(0.7f, three.ElementalDamageTakenMultiplier, 1e-5f);

            HeroRuntimeStats five = StatsWithLeveled(TalentEffectType.ElementProtectionPercent, 10f, 5);
            Assert.AreEqual(0.5f, five.ElementalProtection, 1e-5f, "−50 % at the last level");
        }

        [Test]
        public void ElementalProtection_ReappliedNotStacked_ClearedWithoutATree_AndOffInTheMenuFight()
        {
            var tree = ConstellationTestUtil.Tree(created,
                ConstellationTestUtil.Leveled(created, "elements", TalentEffectType.ElementProtectionPercent, 10f, maxLevel: 5));
            var save = new SaveManager();
            save.ResetAll();
            disposables.Add(save);
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.SetTalentLevel("elements", 4, saveImmediately: false);

            var stats = new HeroRuntimeStats(null, mgr);
            stats.ApplyTalentBonuses(mgr);
            stats.ApplyTalentBonuses(mgr);
            Assert.AreEqual(0.4f, stats.ElementalProtection, 1e-5f, "Applying the stars again replaces, not stacks");
            stats.ApplyTalentBonuses(null);
            Assert.AreEqual(0f, stats.ElementalProtection, "No tree, no protection");

            // The menu fight takes no Constellation stars (hero statuses are off there anyway).
            var attract = new RunLaunchContext();
            attract.SetAttract();
            var menuFight = new HeroRuntimeStats(null, mgr, attract);
            Assert.AreEqual(0f, menuFight.ElementalProtection, "Attract mode ignores the stars");
        }

        // ---------- Banish ----------

        private List<CardData> MakeCards(int count)
        {
            var cards = new List<CardData>(count);
            for (int i = 0; i < count; i++)
            {
                var card = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
                card.name = card.cardName = "Card" + i;
                card.description = "Test card " + i;
                card.rarity = CardRarity.Common;
                cards.Add(card);
            }
            return cards;
        }

        private UpgradeManager CreateUpgradeManager(List<CardData> pool, HeroRuntimeStats stats, CardSelectionUI ui = null)
        {
            var go = Track(new GameObject("BanishUpgradeManager"));
            var manager = go.AddComponent<UpgradeManager>();
            manager.cardPool = pool;
            manager.Construct(null, ui, null, null, null, null, stats);
            manager.InitializeRunPool();
            return manager;
        }

        [Test]
        public void Banish_RemovesCardForTheRun_FromOffersAndRerolls()
        {
            List<CardData> pool = MakeCards(6);
            var manager = CreateUpgradeManager(pool, StatsWithKey(TalentEffectType.BanishCharges, 3f));
            Assert.AreEqual(3, manager.BanishChargesRemaining);

            List<CardData> offer = manager.GetRandomCards(3);
            CardData banished = offer[0];
            Assert.IsTrue(manager.TryBanish(banished, offer, out CardData replacement));
            Assert.IsNotNull(replacement);
            Assert.IsFalse(offer.Contains(replacement), "Replacement is never a duplicate of the visible offer");
            Assert.AreNotEqual(banished, replacement);
            Assert.AreEqual(2, manager.BanishChargesRemaining);
            Assert.IsTrue(manager.IsBanished(banished));

            for (int i = 0; i < 40; i++)
            {
                CollectionAssert.DoesNotContain(manager.GetRandomCards(6), banished, "Banished card never shows up again");
                CollectionAssert.DoesNotContain(manager.GetRerolledCards(offer, 3), banished, "…nor after a reroll");
            }
            Assert.IsFalse(manager.TryBanish(banished, offer, out _), "A card can be banished only once");

            manager.InitializeRunPool();
            Assert.AreEqual(3, manager.BanishChargesRemaining, "A new run restores the charges");
            Assert.IsFalse(manager.IsBanished(banished), "…and returns banished cards to the pool");
        }

        [Test]
        public void Banish_WithoutChargesOrReplacement_IsRefused()
        {
            List<CardData> pool = MakeCards(4);
            var noStar = CreateUpgradeManager(pool, new HeroRuntimeStats());
            Assert.AreEqual(0, noStar.BanishChargesRemaining);
            List<CardData> offer = noStar.GetRandomCards(3);
            Assert.IsFalse(noStar.TryBanish(offer[0], offer, out _));

            List<CardData> tinyPool = MakeCards(3);
            var tiny = CreateUpgradeManager(tinyPool, StatsWithKey(TalentEffectType.BanishCharges, 3f));
            List<CardData> fullOffer = tiny.GetRandomCards(3);
            Assert.IsFalse(tiny.TryBanish(fullOffer[0], fullOffer, out _), "No card left to take the slot");
            Assert.AreEqual(3, tiny.BanishChargesRemaining, "A refused banish spends no charge");
        }

        [Test]
        public void GameplayScene_LevelUp_BanishButtons_ReplaceCard_AndHideWhenChargesRunOut()
        {
            Scene loaded = SceneManager.GetSceneByPath("Assets/_Scenes/Gameplay.unity");
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene("Assets/_Scenes/Gameplay.unity", OpenSceneMode.Additive) : loaded;
            try
            {
                CardSelectionUI ui = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    ui = root.GetComponentInChildren<CardSelectionUI>(true);
                    if (ui != null) break;
                }
                Assert.IsNotNull(ui, "Gameplay.unity must have a CardSelectionUI");
                ui.Construct();

                List<CardData> pool = MakeCards(10);
                var manager = CreateUpgradeManager(pool, StatsWithKey(TalentEffectType.BanishCharges, 3f), ui);
                CardData picked = null;
                ui.ShowCards(manager.GetRandomCards(3), c => picked = c);
                Assert.IsTrue(ui.IsActive);
                Assert.IsTrue(ui.IsBanishVisible, "Counter is shown while charges remain");
                StringAssert.Contains("3", ui.BanishCounterLabel);
                for (int i = 0; i < 3; i++)
                {
                    var button = ui.GetBanishButton(i);
                    Assert.IsNotNull(button);
                    Assert.IsTrue(button.gameObject.activeInHierarchy, $"Banish button on card {i}");
                    Assert.IsTrue(button.TryGetComponent(out ProjectB.UI.ThemedButton themed));
                    Assert.AreEqual(ProjectB.UI.ButtonStyle.Danger, themed.Style);
                    Assert.IsNotNull(themed.Icon != null ? themed.Icon.sprite : null, "ban icon from UiTheme.iconBan");
                }

                for (int charge = 3; charge > 0; charge--)
                {
                    CardData before = ui.CurrentOfferedCards[1];
                    Assert.IsTrue(ui.TryBanishSlot(1));
                    Assert.AreNotEqual(before, ui.CurrentOfferedCards[1], "A fresh card takes the banished card's slot");
                    Assert.IsTrue(manager.IsBanished(before));
                    Assert.AreEqual(3, ui.CurrentOfferedCards.Count);
                }

                Assert.AreEqual(0, manager.BanishChargesRemaining);
                Assert.IsFalse(ui.IsBanishVisible, "No charges → no counter");
                Assert.IsFalse(ui.GetBanishButton(0).gameObject.activeSelf, "No charges → no buttons");
                Assert.IsFalse(ui.TryBanishSlot(0));
                Assert.IsNull(picked, "Banishing never picks a card");
                ui.Hide();
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
