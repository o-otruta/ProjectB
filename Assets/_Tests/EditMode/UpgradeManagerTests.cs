using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    public class UpgradeManagerTests
    {
        private bool hadOriginalSave;
        private string originalSaveJson;
        private SaveManager saveManager;
        private readonly List<Object> createdObjects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            saveManager = new SaveManager();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null)
                {
                    Object.DestroyImmediate(createdObjects[i]);
                }
            }
            createdObjects.Clear();

            saveManager?.Dispose();
            if (hadOriginalSave)
            {
                PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            }
            PlayerPrefs.Save();
        }

        private T Track<T>(T obj) where T : Object
        {
            createdObjects.Add(obj);
            return obj;
        }

        private UpgradeManager CreateStatCardManager(string name, List<CardData> pool)
        {
            var manager = Track(new GameObject(name)).AddComponent<UpgradeManager>();
            manager.cardPool = pool;
            manager.Construct(null, null, null, null, null, saveManager);
            manager.InitializeRunPool();
            return manager;
        }

        private static string Offers(UpgradeManager manager, int rolls)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < rolls; i++)
            {
                foreach (CardData card in manager.GetRandomCards(3)) sb.Append(card.cardName).Append(',');
                sb.Append('|');
            }
            return sb.ToString();
        }

        [Test]
        public void CardOffers_OneRunSeedGivesTheSameOffers_WhateverUnityRandomDrewInBetween()
        {
            var pool = new List<CardData>();
            CardRarity[] rarities = { CardRarity.Common, CardRarity.Rare, CardRarity.Epic, CardRarity.Legendary };
            for (int i = 0; i < 12; i++)
            {
                var card = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
                card.cardName = "Stat" + i;
                card.rarity = rarities[i % rarities.Length];
                pool.Add(card);
            }

            UpgradeManager a = CreateStatCardManager("CardSeedA", pool);
            UpgradeManager b = CreateStatCardManager("CardSeedB", pool);
            UpgradeManager c = CreateStatCardManager("CardSeedC", pool);
            a.SeedCards(1900);
            b.SeedCards(1900);
            c.SeedCards(1901);

            Random.InitState(1);
            string offersA = Offers(a, 10);
            Random.InitState(2);
            for (int i = 0; i < 37; i++) Random.Range(0f, 1f); // VFX, crits and clouds draw in between
            string offersB = Offers(b, 10);
            string offersC = Offers(c, 10);

            Assert.IsTrue(a.CardRng.IsSeeded);
            Assert.AreEqual(offersA, offersB, "The same run seed offers the same cards");
            Assert.AreNotEqual(offersA, offersC, "Another run seed offers other cards");
        }

        [Test]
        public void CardOffers_RaiseNewAbilitiesThatReactWithAnOwnedActive()
        {
            var poison = CreateActiveCard("offer_poison", Element.Poison);
            var pool = new List<CardData> { poison };
            for (int i = 0; i < 3; i++) pool.Add(CreateActiveCard("offer_lightning" + i, Element.Lightning));

            int PoisonOffers(Element owned, float reactiveWeight)
            {
                var hero = Track(new GameObject("ReactiveHero")).AddComponent<HeroAbilities>();
                Assert.IsTrue(hero.AddAbility(CreateActiveData("owned", owned)));
                var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
                rules.reactiveAbilityCardWeight = reactiveWeight;
                var manager = Track(new GameObject("ReactiveOffers")).AddComponent<UpgradeManager>();
                manager.cardPool = pool;
                manager.Construct(null, null, null, hero, null, saveManager, runRulesConfig: rules);
                manager.InitializeRunPool();
                manager.SeedCards(2024);
                int count = 0;
                for (int i = 0; i < 400; i++)
                {
                    if (manager.GetRandomCards(1)[0] == poison) count++;
                }
                return count;
            }

            int plain = PoisonOffers(Element.Fire, 1f);
            int raised = PoisonOffers(Element.Fire, 3f);
            Assert.That(plain, Is.InRange(70, 130), "Rarity alone: one card of four");
            Assert.That(raised, Is.InRange(165, 235), "Fire + Poison explode: weight x3 makes it one of two");
            Assert.AreEqual(PoisonOffers(Element.Tar, 1f), PoisonOffers(Element.Tar, 3f),
                "Tar reacts with neither poison nor lightning: the same seed offers the same cards whatever the weight");
        }

        private AbilityCardData CreateActiveCard(string id, Element element)
        {
            var card = Track(ScriptableObject.CreateInstance<AbilityCardData>());
            card.cardName = id;
            card.rarity = CardRarity.Common;
            card.abilityData = CreateActiveData(id, element);
            return card;
        }

        private SeismicHammerAbilityData CreateActiveData(string id, Element element)
        {
            var data = Track(ScriptableObject.CreateInstance<SeismicHammerAbilityData>());
            data.id = id;
            data.abilityName = id;
            data.type = AbilityType.Active;
            data.element = element;
            data.unlockedByDefault = true;
            return data;
        }

        [Test]
        public void InitializeRunPool_FiltersLockedAbilitiesUntilUnlockedNextRun()
        {
            var unlockedAbility = Track(ScriptableObject.CreateInstance<ShooterAbilityData>());
            unlockedAbility.id = "test_open";
            unlockedAbility.unlockedByDefault = true;

            var lockedAbility = Track(ScriptableObject.CreateInstance<LaserTurretAbilityData>());
            lockedAbility.id = "test_locked";
            lockedAbility.unlockedByDefault = false;

            var openCard = Track(ScriptableObject.CreateInstance<AbilityCardData>());
            openCard.cardName = "Open";
            openCard.abilityData = unlockedAbility;

            var lockedCard = Track(ScriptableObject.CreateInstance<AbilityCardData>());
            lockedCard.cardName = "Locked";
            lockedCard.abilityData = lockedAbility;

            var go = Track(new GameObject("TestUpgradeManager"));
            var manager = go.AddComponent<UpgradeManager>();
            manager.cardPool = new List<CardData> { openCard, lockedCard };
            manager.Construct(null, null, null, null, null, saveManager);

            // Run 1: lockedAbility is not unlocked yet
            manager.InitializeRunPool();
            var run1Cards = manager.GetRandomCards(10);
            Assert.Contains(openCard, run1Cards);
            Assert.IsFalse(run1Cards.Contains(lockedCard));

            // Unlock mid-run: should NOT appear in current run's pool
            saveManager.UnlockAbility("test_locked", saveImmediately: false);
            var sameRunCards = manager.GetRandomCards(10);
            Assert.IsFalse(sameRunCards.Contains(lockedCard));

            // Run 2: InitializeRunPool picks up the newly unlocked ability
            manager.InitializeRunPool();
            var run2Cards = manager.GetRandomCards(10);
            Assert.Contains(openCard, run2Cards);
            Assert.Contains(lockedCard, run2Cards);
        }

        [Test]
        public void FullHeal_IsOfferedOnlyWhileInjured_AndRestoresAllHealthOnPick()
        {
            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            var card = catalog.cards.Find(c => c is StatUpgradeCardData stat && stat.statType == StatType.FullHeal);
            Assert.IsNotNull(card);
            Assert.AreEqual(CardRarity.Rare, card.rarity);
            Assert.IsNotNull(card.icon);

            var health = Track(new GameObject("Hero")).AddComponent<HeroHealth>();
            health.IncreaseMaxHealth(100);
            var applier = new UpgradeApplier(health, null, null);
            var manager = Track(new GameObject("Upgrades")).AddComponent<UpgradeManager>();
            manager.cardPool = new List<CardData> { card };
            manager.Construct(null, upgradeApplier: applier);
            manager.InitializeRunPool();

            Assert.IsEmpty(manager.GetRandomCards(3));
            health.TakeDamage(90);
            CollectionAssert.AreEqual(new[] { card }, manager.GetRandomCards(3));
            CollectionAssert.AreEqual(new[] { card }, manager.GetRerolledCards(null, 3));

            int reportedHp = 0;
            health.OnHealthChanged += (hp, max) => reportedHp = hp;
            applier.ApplyCard(card, manager);
            Assert.AreEqual(100, health.MaxHp);
            Assert.AreEqual(100, health.CurrentHp);
            Assert.AreEqual(100, reportedHp);
            Assert.IsEmpty(manager.GetRandomCards(3));
            Assert.IsEmpty(manager.GetRerolledCards(null, 3));
        }

        [Test]
        public void GetRandomCards_ExcludesOrphanModifierCardsWithoutBaseAbility()
        {
            var statCard = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
            statCard.cardName = "Magnet Range";
            statCard.statType = StatType.MagnetRadius;
            statCard.value = 1.5f;

            var orphanMod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            orphanMod.cardName = "Orphan Mod";
            orphanMod.targetAbilityId = "non_equipped_ability";
            orphanMod.modifierType = ModifierType.Damage;
            orphanMod.value = 5f;

            var heroGo = Track(new GameObject("TestHero"));
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();

            var mgrGo = Track(new GameObject("TestUpgradeManager"));
            var manager = mgrGo.AddComponent<UpgradeManager>();
            manager.cardPool = new List<CardData> { statCard, orphanMod };
            manager.Construct(null, null, null, heroAbilities, null, saveManager);
            manager.InitializeRunPool();

            var offered = manager.GetRandomCards(10);
            Assert.AreEqual(1, offered.Count);
            Assert.AreSame(statCard, offered[0]);
        }
    }
}
