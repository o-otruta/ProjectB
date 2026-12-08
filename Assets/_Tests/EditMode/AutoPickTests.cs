using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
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
        public void Score_AddsReactionBonusOnlyWhenOfferedElementReactsWithAnOwnedActive()
        {
            var hero = CreateComponent<HeroAbilities>();
            Assert.IsTrue(hero.AddAbility(CreateActive("owned_fire", Element.Fire)));
            var rules = CreateData<RunRulesConfig>();
            rules.autoPickRarityWeight = 1f;
            rules.autoPickNewRareBonus = 0f;
            rules.autoPickReactionBonus = 40f;

            float poison = Score(CreateAbilityCard("offer_poison", Element.Poison), hero, rules);
            float lightning = Score(CreateAbilityCard("offer_lightning", Element.Lightning), hero, rules);
            float physical = Score(CreateAbilityCard("offer_physical", Element.None), hero, rules);
            float tar = Score(CreateAbilityCard("offer_tar", Element.Tar), hero, rules);

            Assert.That(poison, Is.EqualTo(lightning + 40f).Within(0.001f), "Fire + Poison explode");
            Assert.That(tar, Is.EqualTo(lightning + 40f).Within(0.001f), "Fire + Tar spread a wildfire");
            Assert.That(physical, Is.EqualTo(lightning).Within(0.001f),
                "Physical abilities add no new reaction: the weapon already shatters ice");

            Assert.IsTrue(hero.AddAbility(CreateActive("owned_frost", Element.Frost)));
            float secondFrost = Score(CreateAbilityCard("offer_frost", Element.Frost), hero, rules);
            Assert.That(secondFrost, Is.EqualTo(lightning + 40f).Within(0.001f),
                "A second frost source escalates Chill into Freeze");
            Assert.That(Score(CreateAbilityCard("offer_none_owned", Element.Lightning), null, rules),
                Is.EqualTo(lightning).Within(0.001f), "Without a hero nothing reacts");
        }

        private static float Score(CardData card, HeroAbilities hero, RunRulesConfig rules)
        {
            var policy = typeof(UpgradeManager).Assembly.GetType("ProjectB.LevelUp.AutoPickCardPolicy");
            var score = policy.GetMethod("Score", BindingFlags.Public | BindingFlags.Static);
            return (float)score.Invoke(null, new object[] { card, hero, rules });
        }

        private SeismicHammerAbilityData CreateActive(string id, Element element)
        {
            var data = CreateData<SeismicHammerAbilityData>();
            data.id = id;
            data.abilityName = id;
            data.type = AbilityType.Active;
            data.element = element;
            return data;
        }

        private AbilityCardData CreateAbilityCard(string id, Element element)
        {
            var card = CreateData<AbilityCardData>();
            card.rarity = CardRarity.Common;
            card.abilityData = CreateActive(id, element);
            return card;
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
