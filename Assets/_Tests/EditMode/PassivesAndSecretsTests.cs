using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    public class PassivesAndSecretsTests
    {
        private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            created.Add(obj);
            return obj;
        }

        [Test]
        public void StatPassiveAbility_AppliesAndStacksStatsOnHeroRuntimeStats()
        {
            var stats = new HeroRuntimeStats();
            var heroGo = Track(new GameObject("TestHero"));
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(stats, new GameEventBus(), null, null);

            var furyData = Track(ScriptableObject.CreateInstance<StatPassiveAbilityData>());
            furyData.id = "BattleFury";
            furyData.abilityName = "Damage Up";
            furyData.effectType = PassiveEffectType.DamagePercent;
            furyData.baseValue = 15f;

            var armorData = Track(ScriptableObject.CreateInstance<StatPassiveAbilityData>());
            armorData.id = "IronSkin";
            armorData.abilityName = "Iron Skin";
            armorData.effectType = PassiveEffectType.ArmorFlat;
            armorData.baseValue = 20f;

            Assert.IsTrue(heroAbilities.AddAbility(furyData));
            Assert.IsTrue(heroAbilities.AddAbility(armorData));
            Assert.AreEqual(2, heroAbilities.PassiveAbilities.Count);
            Assert.AreEqual(1.15f, stats.GlobalDamageMultiplier, 0.001f);
            Assert.AreEqual(20f, stats.Armor, 0.001f);

            heroAbilities.UpgradeAbility("BattleFury", ModifierType.Damage, 10f);
            heroAbilities.UpgradeAbility("IronSkin", ModifierType.Area, 15f);

            Assert.AreEqual(1.25f, stats.GlobalDamageMultiplier, 0.001f);
            Assert.AreEqual(35f, stats.Armor, 0.001f);
        }

        [Test]
        public void SecretItemSpawner_ChestAndCrystalGrantExpectedRewards()
        {
            var stats = new HeroRuntimeStats();
            var runStats = new RunStatistics();
            var bus = new GameEventBus();

            var heroGo = Track(new GameObject("TestHero"));
            var economy = heroGo.AddComponent<HeroEconomy>();
            economy.Construct(runStats, bus);
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(stats, bus, null, null);

            var rareAbility = Track(ScriptableObject.CreateInstance<StatPassiveAbilityData>());
            rareAbility.id = "SwiftBoots";
            rareAbility.abilityName = "Swift Boots";
            rareAbility.rarity = CardRarity.Rare;
            rareAbility.effectType = PassiveEffectType.MoveSpeedFlat;
            rareAbility.baseValue = 1f;

            var rareCard = Track(ScriptableObject.CreateInstance<AbilityCardData>());
            rareCard.abilityData = rareAbility;
            rareCard.rarity = CardRarity.Rare;
            rareCard.isConsumable = true;

            var applier = new UpgradeApplier(null, stats, heroAbilities);
            var mgrGo = Track(new GameObject("TestUpgradeMgr"));
            var mgr = mgrGo.AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { rareCard };
            mgr.Construct(null, null, null, heroAbilities, applier, null);
            mgr.InitializeRunPool();

            var spawnerGo = Track(new GameObject("TestSecretSpawner"));
            var spawner = spawnerGo.AddComponent<SecretItemSpawner>();
            spawner.Construct(null, null, economy, null, mgr, null, bus);

            // Treasure Chest -> +100 coins
            string chestMsg = spawner.ApplySecretReward(SecretItemType.TreasureChest);
            Assert.AreEqual(100, runStats.CoinsEarned);
            Assert.IsTrue(chestMsg.Contains("100"));

            // Mystery Crystal -> grants SwiftBoots rare ability directly
            string crystalMsg = spawner.ApplySecretReward(SecretItemType.MysteryCrystal);
            Assert.IsTrue(heroAbilities.HasAbility("SwiftBoots"));
            Assert.IsTrue(crystalMsg.Contains("Swift Boots"));
        }

        [Test]
        public void ChronoTomeAndCooldownStar_ShareFiftyPercentCooldownReductionCap()
        {
            var cooldownStar = AssetDatabase.LoadAssetAtPath<TalentNodeData>("Assets/_ScriptableObjects/Talents/atk_cooldown.asset");
            Assert.IsNotNull(cooldownStar);
            var treeData = Track(ScriptableObject.CreateInstance<TalentTreeData>());
            treeData.nodes.Add(cooldownStar);

            using var save = new SaveManager(new InMemorySaveStorage());
            save.SetTalentLevel("atk_cooldown", 5, saveImmediately: false);
            using var tree = new TalentTreeManager(save, treeData);
            var stats = new HeroRuntimeStats(null, tree);
            Assert.AreEqual(0.10f, stats.TalentCooldownReduction, 0.001f);
            Assert.AreEqual(0.90f, stats.CooldownReductionMultiplier, 0.001f);

            var heroGo = Track(new GameObject("ChronoHero"));
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(stats, new GameEventBus(), null, null);
            heroAbilities.SetAbilityLevelCapOverride(20);

            var chronoData = AssetDatabase.LoadAssetAtPath<AbilityData>("Assets/_ScriptableObjects/Abilities/ChronoTomeData.asset");
            var chronoMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/ChronoTomeMod.asset");
            Assert.IsNotNull(chronoData);
            Assert.IsNotNull(chronoMod);

            Assert.IsTrue(heroAbilities.AddAbility(chronoData));
            Assert.AreEqual(0.20f, stats.CooldownReduction, 0.001f);
            Assert.AreEqual(0.80f, stats.CooldownReductionMultiplier, 0.001f);

            for (int i = 0; i < 6; i++)
            {
                Assert.IsTrue(heroAbilities.UpgradeAbility(chronoMod.targetAbilityId, chronoMod.modifierType, chronoMod.value));
            }

            // 10% (star) + 10% (Chrono Tome) + 36% (6 mods) = 56% raw, capped at 50%
            Assert.AreEqual(0.50f, stats.CooldownReduction, 0.001f);
            Assert.AreEqual(0.50f, stats.CooldownReductionMultiplier, 0.001f);
            Assert.AreEqual(5f, stats.GetEffectiveCooldown(10f), 0.001f);
        }

        [Test]
        public void VampiricFang_HealsOneHpPerFiveKills_AndUpgradeAddsOneHp()
        {
            var fangData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/VampiricFangData.asset");
            var fangMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/VampiricFangMod.asset");
            Assert.IsNotNull(fangData);
            Assert.IsNotNull(fangMod);

            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("FangHero"));
            var health = heroGo.AddComponent<HeroHealth>();
            health.IncreaseMaxHealth(100);
            health.TakeDamage(50);
            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(new HeroRuntimeStats(), bus, null, health);

            Assert.IsTrue(heroAbilities.AddAbility(fangData));
            for (int i = 0; i < 4; i++) bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false));
            Assert.AreEqual(50, health.CurrentHp);
            bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false));
            Assert.AreEqual(51, health.CurrentHp);

            Assert.IsTrue(heroAbilities.UpgradeAbility(fangMod.targetAbilityId, fangMod.modifierType, fangMod.value));
            for (int i = 0; i < 4; i++) bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false));
            Assert.AreEqual(51, health.CurrentHp);
            bus.Publish(new EnemyDiedEvent(Vector3.zero, null, false));
            Assert.AreEqual(53, health.CurrentHp);
        }

        [Test]
        public void Cards2120aToC_AssetValuesMatchReviewedSpec()
        {
            var battleFuryData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/BattleFuryData.asset");
            var battleFuryMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/BattleFuryMod.asset");
            Assert.AreEqual("Damage Up", battleFuryData.abilityName);
            Assert.AreEqual(5f, battleFuryData.baseValue, 0.001f);
            Assert.AreEqual(5f, battleFuryMod.value, 0.001f);

            var iceAuraData = AssetDatabase.LoadAssetAtPath<IceAuraAbilityData>("Assets/_ScriptableObjects/Abilities/IceAuraData.asset");
            var iceAuraMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/IceAuraMod_Damage.asset");
            Assert.AreEqual(5f, iceAuraData.baseDamage, 0.001f);
            Assert.AreEqual(0.5f, iceAuraData.tickRate, 0.001f);
            Assert.IsFalse(iceAuraData.description.Contains("Does not put out", StringComparison.Ordinal));
            Assert.AreEqual(3f, iceAuraMod.value, 0.001f);

            var swiftMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/SwiftBootsMod.asset");
            Assert.AreEqual(1f, swiftMod.value, 0.001f);

            var areaData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/AreaTomeData.asset");
            Assert.AreEqual(10f, areaData.baseValue, 0.001f);

            var idolMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/GoldenIdolMod.asset");
            Assert.AreEqual(10f, idolMod.value, 0.001f);

            var critData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/CriticalLensData.asset");
            var critMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/CriticalLensMod.asset");
            Assert.AreEqual(5f, critData.baseValue, 0.001f);
            Assert.AreEqual(5f, critMod.value, 0.001f);

            var overcharge = AssetDatabase.LoadAssetAtPath<WeaponUpgradeCardData>("Assets/_ScriptableObjects/Cards/WeaponMod_Power.asset");
            Assert.AreEqual(20f, overcharge.value, 0.001f);

            var fangData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/VampiricFangData.asset");
            var fangCard = AssetDatabase.LoadAssetAtPath<AbilityCardData>("Assets/_ScriptableObjects/Cards/VampiricFangCard.asset");
            var fangMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/VampiricFangMod.asset");
            Assert.AreEqual(CardRarity.Rare, fangData.rarity);
            Assert.AreEqual(1f, fangData.baseValue, 0.001f);
            Assert.AreEqual(5, fangData.killsPerTrigger);
            Assert.IsFalse(fangData.unlockedByDefault);
            Assert.AreEqual(CardRarity.Rare, fangCard.rarity);
            Assert.AreEqual(1f, fangMod.value, 0.001f);

            var fullHeal = AssetDatabase.LoadAssetAtPath<StatUpgradeCardData>("Assets/_ScriptableObjects/Cards/Stat_FullHeal.asset");
            Assert.AreEqual(CardRarity.Rare, fullHeal.rarity);
            Assert.AreEqual(StatType.FullHeal, fullHeal.statType);

            var reactionConfig = Resources.Load<ReactionConfig>(ReactionConfig.DEFAULT_RESOURCE_PATH);
            Assert.AreEqual(8f, reactionConfig.totemPuddleSearchRadius, 0.001f);

            var shooterData = AssetDatabase.LoadAssetAtPath<ShooterAbilityData>("Assets/_ScriptableObjects/Abilities/ShooterData.asset");
            var ricochetMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/ShooterMod_Ricochet.asset");
            Assert.AreEqual(6f, shooterData.ricochetRadius, 0.001f);
            Assert.AreEqual(CardRarity.Rare, ricochetMod.rarity);
            Assert.AreEqual(ModifierType.RicochetCount, ricochetMod.modifierType);
            Assert.AreEqual(1f, ricochetMod.value, 0.001f);
            Assert.AreEqual(0, ricochetMod.maxPicks);

            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.AreEqual(104, catalog.cards.Count);
            Assert.IsFalse(catalog.cards.Contains(null));
            Assert.Contains(fullHeal, catalog.cards);
            Assert.Contains(ricochetMod, catalog.cards);
        }
    }
}
