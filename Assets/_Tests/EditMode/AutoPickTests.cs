using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.Tests.EditMode
{
    public class AutoPickTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--)
                Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [Test]
        public void SaveRoundTrip_DefaultsOffAndHidesSettingDuringFirstRun()
        {
            var storage = new InMemorySaveStorage();
            storage.SetString(SaveManager.SAVE_KEY, "{\"totalRuns\":1}");
            using var save = new SaveManager(storage);
            Assert.IsTrue(save.AutoPickCardsAvailable);
            Assert.IsFalse(save.AutoPickCardsEnabled);
            save.SetAutoPickCards(true);
            using var reloaded = new SaveManager(storage);
            Assert.IsTrue(reloaded.AutoPickCardsEnabled);
            reloaded.SetAutoPickCards(false);
            save.Load();
            Assert.IsFalse(save.AutoPickCardsEnabled);

            save.ReplaceDataInMemory(new SaveData { autoPickCards = true });
            Assert.IsFalse(save.AutoPickCardsAvailable);
            Assert.IsFalse(save.AutoPickCardsEnabled);
        }

        [Test]
        public void LevelUp_PicksSequentiallyWithoutPausingOrSpendingRerolls()
        {
            using var save = new SaveManager(new InMemorySaveStorage());
            save.ReplaceDataInMemory(new SaveData { totalRuns = 1, autoPickCards = true });
            var game = CreateComponent<GameManager>();
            var selection = CreateComponent<CardSelectionUI>();
            var panel = new GameObject("LevelUp panel");
            panel.transform.SetParent(selection.transform);
            panel.SetActive(false);
            typeof(CardSelectionUI).GetField("selectionPanel", PrivateInstance).SetValue(selection, panel);
            var hero = CreateComponent<HeroAbilities>();
            hero.SetAbilityLevelCapOverride(3);
            var experience = hero.gameObject.AddComponent<HeroExperience>();
            experience.EnsureStatsInitialized();
            Assert.IsTrue(hero.AddAbility(CreatePassive("armor")));
            Assert.IsTrue(hero.AddAbility(CreatePassive("area")));
            Assert.IsTrue(hero.UpgradeAbility("armor", ModifierType.Damage, 1));
            Assert.IsTrue(hero.UpgradeAbility("armor", ModifierType.Damage, 1));

            var capped = CreateModifier("armor", CardRarity.Legendary);
            var limited = CreateModifier("area", CardRarity.Epic);
            limited.maxPicks = 1;
            var fallback = CreateData<StatUpgradeCardData>();
            var bus = new GameEventBus();
            var picked = new List<CardSelectedEvent>();
            bus.Subscribe<CardSelectedEvent>(picked.Add);
            var manager = CreateComponent<UpgradeManager>();
            manager.cardPool = new List<CardData> { capped, limited, fallback };
            manager.Construct(game, selection, experience, hero, new UpgradeApplier(null, null, hero), save, eventBus: bus);
            typeof(UpgradeManager).GetMethod("Start", PrivateInstance).Invoke(manager, null);

            float originalScale = Time.timeScale;
            try
            {
                Time.timeScale = 0.75f;
                experience.AddExperience(experience.XPToNextLevel * 4);
                Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                Assert.That(Time.timeScale, Is.EqualTo(0.75f));
                Assert.IsFalse(selection.IsActive);
                Assert.That(manager.FreeRerollsRemaining, Is.EqualTo(1));
                Assert.That(picked.Count, Is.EqualTo(2));
                Assert.That(picked[0].SelectedCard, Is.SameAs(limited));
                Assert.That(picked[1].SelectedCard, Is.SameAs(fallback));
                Assert.That(picked[0].HeroLevel, Is.EqualTo(2));
                Assert.That(picked[1].HeroLevel, Is.EqualTo(3));
                Assert.IsTrue(picked.TrueForAll(pick => pick.WasAutoPicked && !pick.WasRerolled));
                Assert.That(manager.GetModifierPickCount(limited), Is.EqualTo(1));
                Assert.That(manager.GetModifierPickCount(capped), Is.Zero);
            }
            finally
            {
                Time.timeScale = originalScale;
            }
        }

        [Test]
        public void Policy_CompletesAnUnlockedPairButSkipsAdGatedSlots()
        {
            var hero = CreateComponent<HeroAbilities>();
            Assert.IsTrue(hero.AddAbility(CreatePassive("owned")));
            var partner = CreateData<AbilityCardData>();
            partner.abilityData = CreatePassive("partner");
            partner.rarity = CardRarity.Common;
            var legendary = CreateData<StatUpgradeCardData>();
            legendary.rarity = CardRarity.Legendary;
            var synergy = CreateData<SynergyData>();
            synergy.id = "pair";
            synergy.requiredAbilityIds.AddRange(new[] { "owned", "partner" });
            hero.SetAvailableSynergies(new[] { synergy });

            var manager = CreateComponent<UpgradeManager>();
            manager.Construct(null, null, null, hero, null, null);
            var find = typeof(UpgradeManager).GetMethod("FindAutoPick", PrivateInstance);
            var offer = new[] { legendary, (CardData)partner };
            Assert.That(find.Invoke(manager, new object[] { offer, 2 }), Is.EqualTo(1));
            Assert.That(find.Invoke(manager, new object[] { offer, 1 }), Is.EqualTo(0));
        }

        private StatPassiveAbilityData CreatePassive(string id)
        {
            var data = CreateData<StatPassiveAbilityData>();
            data.id = id;
            return data;
        }

        private AbilityModifierCardData CreateModifier(string target, CardRarity rarity)
        {
            var card = CreateData<AbilityModifierCardData>();
            card.targetAbilityId = target;
            card.rarity = rarity;
            return card;
        }

        private T CreateData<T>() where T : ScriptableObject
        {
            var data = ScriptableObject.CreateInstance<T>();
            objects.Add(data);
            return data;
        }

        private T CreateComponent<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name);
            objects.Add(go);
            return go.AddComponent<T>();
        }
    }
}
