using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Combat;
using ProjectB.Elements;
using ProjectB.Enemies;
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
            Assert.AreEqual(113, catalog.cards.Count);
            Assert.IsFalse(catalog.cards.Contains(null));
            Assert.Contains(fullHeal, catalog.cards);
            Assert.Contains(ricochetMod, catalog.cards);
        }

        [Test]
        public void Cards2120d_AssetsAndMechanics_MatchSpec()
        {
            var ironData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/IronSkinData.asset");
            var ironCard = AssetDatabase.LoadAssetAtPath<AbilityCardData>("Assets/_ScriptableObjects/Cards/IronSkinCard.asset");
            var ironMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/IronSkinMod.asset");
            var bossMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/IronSkinMod_BossResist.asset");
            var titanCard = AssetDatabase.LoadAssetAtPath<AbilityCardData>("Assets/_ScriptableObjects/Cards/TitanHeartCard.asset");
            var fireMod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/TitanHeartMod_FireResist.asset");
            var armorStar = AssetDatabase.LoadAssetAtPath<TalentNodeData>("Assets/_ScriptableObjects/Talents/def_armor.asset");
            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);

            Assert.AreEqual(1f, ironData.baseValue, 0.001f);
            Assert.AreEqual(1f, ironMod.value, 0.001f);
            Assert.IsNotNull(bossMod);
            Assert.AreEqual(CardRarity.Rare, bossMod.rarity);
            Assert.AreEqual(ModifierType.BossDamageReduction, bossMod.modifierType);
            Assert.AreEqual(5f, bossMod.value, 0.001f);
            Assert.AreEqual("IronSkin", bossMod.targetAbilityId);
            Assert.Contains(bossMod, ironCard.unlockedModifiers);
            Assert.Contains(bossMod, catalog.cards);

            Assert.IsNotNull(fireMod);
            Assert.AreEqual(CardRarity.Epic, fireMod.rarity);
            Assert.AreEqual(ModifierType.FireResistance, fireMod.modifierType);
            Assert.AreEqual(50f, fireMod.value, 0.001f);
            Assert.AreEqual("TitanHeart", fireMod.targetAbilityId);
            Assert.Contains(fireMod, titanCard.unlockedModifiers);
            Assert.Contains(fireMod, catalog.cards);

            Assert.AreEqual(5, armorStar.MaxLevel);
            Assert.AreEqual(1f, armorStar.GetEffectValue(TalentEffectType.ArmorFlat), 0.001f);
            Assert.AreEqual(150, armorStar.GetCostForLevel(0));

            // End-to-end check: Iron Skin + Boss Resist + Titan Heart Fire Resist + Elemental Protection star
            var tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            using var save = new SaveManager(new InMemorySaveStorage());
            save.SetTalentLevel("def_armor", 5, saveImmediately: false);    // -5 hit damage
            save.SetTalentLevel("def_elements", 5, saveImmediately: false); // +50% elemental resist
            using var talents = new TalentTreeManager(save, tree);

            var stats = new HeroRuntimeStats(null, talents);
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("Hero2120d"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            heroHealth.SetRunRulesConfig(rules);
            heroHealth.Construct(stats, bus, null, rules);
            heroHealth.IncreaseMaxHealth(1000);

            var heroAbilities = heroGo.AddComponent<HeroAbilities>();
            heroAbilities.Construct(stats, bus, null, heroHealth);
            heroAbilities.SetAbilityLevelCapOverride(20);

            Assert.IsTrue(heroAbilities.AddAbility(ironData));
            Assert.IsTrue(heroAbilities.UpgradeAbility(ironMod.targetAbilityId, ironMod.modifierType, ironMod.value));
            // 4x Boss Damage Reduction (-20% from bosses/mini-bosses) + 5 star armor + 1 IronSkin + 1 IronSkinMod = 7 armor
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(heroAbilities.UpgradeAbility(bossMod.targetAbilityId, bossMod.modifierType, bossMod.value));
            }
            Assert.AreEqual(7f, stats.Armor, 0.001f);
            Assert.AreEqual(0.20f, stats.BossDamageReduction, 0.001f);

            // Regular projectile vs boss projectile through EnemyProjectilePool
            var weapon = Track(ScriptableObject.CreateInstance<EnemyWeaponData>());
            weapon.projectileSpeed = 20f;
            weapon.damage = 100;
            var pool = new EnemyProjectilePool();
            try
            {
                int hp0 = heroHealth.CurrentHp;
                var normalShot = pool.Spawn(weapon, Vector3.back, Vector3.forward, 100, heroGo.transform, heroHealth, "normal", fromBoss: false);
                normalShot.Advance(0.2f);
                Assert.AreEqual(93, hp0 - heroHealth.CurrentHp, "Normal shot: 100 - 7 armor = 93");

                int hp1 = heroHealth.CurrentHp;
                var bossShot = pool.Spawn(weapon, Vector3.back, Vector3.forward, 100, heroGo.transform, heroHealth, "boss", fromBoss: true);
                bossShot.Advance(0.2f);
                Assert.AreEqual(73, hp1 - heroHealth.CurrentHp, "Boss shot: 100 * 0.8 - 7 armor = 73");
            }
            finally
            {
                pool.Dispose();
            }

            // Titan Heart + 2x Fire Resistance (+100%) + star (+50%) = 150% fire resistance
            var titanData = AssetDatabase.LoadAssetAtPath<StatPassiveAbilityData>("Assets/_ScriptableObjects/Abilities/TitanHeartData.asset");
            Assert.IsTrue(heroAbilities.AddAbility(titanData));
            Assert.IsTrue(heroAbilities.UpgradeAbility(fireMod.targetAbilityId, fireMod.modifierType, fireMod.value));
            Assert.IsTrue(heroAbilities.UpgradeAbility(fireMod.targetAbilityId, fireMod.modifierType, fireMod.value));
            Assert.AreEqual(1.5f, stats.GetElementResistance(Element.Fire), 0.001f);
            Assert.AreEqual(-0.5f, stats.GetElementDamageMultiplier(Element.Fire), 0.001f);
            bus.Dispose();
        }
    }
}
