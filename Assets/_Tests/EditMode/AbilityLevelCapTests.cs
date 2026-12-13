using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Ability level cap: base Lv 5 from <see cref="RunRulesConfig"/>, raised by the Constellation Abilities branch
    /// key stars (Lv 10 / 15 / 20, highest bought star wins), without per-card <c>maxPicks</c> limits.
    /// </summary>
    public class AbilityLevelCapTests
    {
        private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();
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
                if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
            }
            created.Clear();

            if (hadOriginalSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private SaveManager NewSave()
        {
            var save = new SaveManager();
            save.ResetAll();
            disposables.Add(save);
            return save;
        }

        private TalentTreeData BuildMasteryTree()
        {
            var objs = new List<UnityEngine.Object>();
            var lv10 = ConstellationTestUtil.Key(objs, "lv10", TalentEffectType.AbilityMaxLevel, 10f, 1);
            var lv15 = ConstellationTestUtil.Key(objs, "lv15", TalentEffectType.AbilityMaxLevel, 15f, 1, "lv10");
            var lv20 = ConstellationTestUtil.Key(objs, "lv20", TalentEffectType.AbilityMaxLevel, 20f, 1, "lv15");
            var tree = ConstellationTestUtil.Tree(objs, lv10, lv15, lv20);
            foreach (var o in objs) Track(o);
            return tree;
        }

        private HeroAbilities CreateHeroAbilities(HeroRuntimeStats stats, RunRulesConfig rules = null)
        {
            var go = Track(new GameObject("LevelCapHero"));
            var ha = go.AddComponent<HeroAbilities>();
            ha.Construct(stats, new GameEventBus(), null, null, null, null, rules);
            return ha;
        }

        private StatPassiveAbilityData MakePassive(string id)
        {
            var data = Track(ScriptableObject.CreateInstance<StatPassiveAbilityData>());
            data.id = id;
            data.abilityName = id;
            data.type = AbilityType.Passive;
            data.effectType = PassiveEffectType.DamagePercent;
            data.baseValue = 5f;
            return data;
        }

        [Test]
        public void BaseCap_IsFiveFromRunRules_AndUpgradesPastItAreIgnored()
        {
            var rules = Resources.Load<RunRulesConfig>(RunRulesConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(rules);
            Assert.AreEqual(5, rules.baseAbilityMaxLevel, "Base ability cap is Lv 5");

            var ha = CreateHeroAbilities(new HeroRuntimeStats(), rules);
            Assert.AreEqual(5, ha.MaxAbilityLevel);

            Assert.IsTrue(ha.AddAbility(MakePassive("BattleFury")));
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(ha.UpgradeAbility("BattleFury", ModifierType.Damage, 1f));
            }
            Assert.AreEqual(5, ha.GetAbilityLevel("BattleFury"));
            Assert.IsTrue(ha.IsAbilityAtMaxLevel("BattleFury"));
            Assert.IsFalse(ha.UpgradeAbility("BattleFury", ModifierType.Damage, 1f));
            Assert.AreEqual(5, ha.GetAbilityLevel("BattleFury"));

            // Fallback without config uses the same default.
            Assert.AreEqual(RunRulesConfig.DEFAULT_BASE_ABILITY_MAX_LEVEL, CreateHeroAbilities(new HeroRuntimeStats()).MaxAbilityLevel);
        }

        [Test]
        public void MasteryStars_RaiseCap_HighestUnlockedWins_NotSummed()
        {
            var save = NewSave();
            var tree = BuildMasteryTree();
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.AddBossShards(10);

            var stats = new HeroRuntimeStats(null, mgr);
            Assert.AreEqual(0, stats.TalentAbilityLevelCap);
            var ha = CreateHeroAbilities(stats);
            Assert.AreEqual(5, ha.MaxAbilityLevel);

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("lv10"));
            stats.ApplyTalentBonuses(mgr);
            Assert.AreEqual(10, ha.MaxAbilityLevel);

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("lv15"));
            stats.ApplyTalentBonuses(mgr);
            Assert.AreEqual(15, ha.MaxAbilityLevel, "Lv 10 + Lv 15 stars give a Lv 15 cap, not Lv 25");
            Assert.AreEqual(25f, mgr.GetTotalEffect(TalentEffectType.AbilityMaxLevel), 0.001f, "Raw sum stays available, cap uses the max");
        }

        [Test]
        public void MasteryChain_OpensStarByStar_EndGameNeedsItsParent()
        {
            var save = NewSave();
            var tree = BuildMasteryTree();
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.AddBossShards(10);

            Assert.AreEqual(TalentUnlockResult.NotConnected, mgr.CanBuy("lv20"));
            Assert.AreEqual(TalentNodeState.Locked, mgr.GetState("lv20"));
            mgr.TryBuy("lv10");
            mgr.TryBuy("lv15");
            Assert.AreEqual(TalentNodeState.Available, mgr.GetState("lv20"));
            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("lv20"));
            Assert.AreEqual(20, mgr.GetAbilityLevelCapBonus());
        }

        [Test]
        public void UpgradeManager_DropsModifiersOfCappedAbilities_StatCardsRemain()
        {
            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("IronSkin")));

            var mod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            mod.targetAbilityId = "IronSkin";
            mod.modifierType = ModifierType.Damage;
            mod.value = 1f;
            var stat = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
            stat.statType = StatType.MoveSpeed;
            stat.value = 5f;

            var applier = new UpgradeApplier(null, null, ha);
            var mgr = Track(new GameObject("LevelCapUpgradeManager")).AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { mod, stat };
            mgr.Construct(null, null, null, ha, applier, null);
            mgr.InitializeRunPool();
            Assert.AreEqual(2, mgr.GetRandomCards(3).Count);

            for (int i = 0; i < 4; i++) applier.ApplyCard(mod, mgr);
            Assert.AreEqual(5, ha.GetAbilityLevel("IronSkin"));

            var offered = mgr.GetRandomCards(3);
            Assert.AreEqual(1, offered.Count);
            Assert.AreSame(stat, offered[0], "Only the stat card survives once every owned ability is capped");
        }

        [Test]
        public void UpgradeManager_ModifierCardsHaveNoPickLimit_LevelCapStopsThem()
        {
            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("IronSkin")));

            var mod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            mod.targetAbilityId = "IronSkin";
            mod.modifierType = ModifierType.Damage;
            mod.value = 1f;
            mod.maxPicks = 0;

            var applier = new UpgradeApplier(null, null, ha);
            var mgr = Track(new GameObject("UnlimitedModifierManager")).AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { mod };
            mgr.Construct(null, null, null, ha, applier, null);
            mgr.InitializeRunPool();

            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(1, mgr.GetRandomCards(3).Count, $"Offer before Lv {i + 2}");
                applier.ApplyCard(mod, mgr);
            }
            Assert.AreEqual(5, ha.GetAbilityLevel("IronSkin"));
            Assert.AreEqual(0, mgr.GetRandomCards(3).Count, "Level cap stops modifier offers once ability reaches Lv 5");
        }

        [Test]
        public void CardUI_ShowsNoPickLimitCounter_AndKeepsMaxAndOverdriveBadges()
        {
            var cardGo = Track(new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CardUI)));
            var descGo = Track(new GameObject("Desc", typeof(RectTransform), typeof(TextMeshProUGUI)));
            descGo.transform.SetParent(cardGo.transform, false);
            var cardUi = cardGo.GetComponent<CardUI>();
            var descTmp = descGo.GetComponent<TextMeshProUGUI>();
            typeof(CardUI).GetField("descriptionText", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(cardUi, descTmp);

            var mod = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>("Assets/_ScriptableObjects/Cards/FireballMod_Count.asset");
            Assert.IsNotNull(mod);
            cardUi.Setup(mod, _ => { });
            Assert.AreEqual(Loc.Desc(mod), descTmp.text);
            StringAssert.DoesNotContain("1/", descTmp.text);
            StringAssert.DoesNotContain("max ", descTmp.text);

            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("SwiftBoots")));
            var swiftMod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            swiftMod.targetAbilityId = "SwiftBoots";
            for (int i = 0; i < 3; i++) ha.UpgradeAbility("SwiftBoots", ModifierType.Speed, 1f);
            string badge = CardSelectionUI.FormatLevelBadge(swiftMod, ha, out _);
            StringAssert.Contains(Loc.Get("ui.card.max", "MAX"), badge);
            StringAssert.Contains("5", badge);
        }

        [Test]
        public void CardCatalog_NoModifierHasPickLimit_OnlyLevelCapHoldsThem()
        {
            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(catalog);

            var abilityHasModifier = new Dictionary<string, bool>();
            foreach (var card in catalog.cards)
            {
                if (card is AbilityCardData abilityCard && abilityCard.abilityData != null
                    && abilityCard.abilityData.type == AbilityType.Active)
                {
                    abilityHasModifier[abilityCard.abilityData.id] = false;
                }
            }
            Assert.Greater(abilityHasModifier.Count, 0);

            foreach (var card in catalog.cards)
            {
                if (card is AbilityModifierCardData directMod)
                {
                    Assert.AreEqual(0, directMod.maxPicks, $"{directMod.name}: maxPicks must be 0");
                }
                else if (card is WeaponUpgradeCardData weaponCard)
                {
                    Assert.AreEqual(0, weaponCard.maxStacks, $"{weaponCard.name}: maxStacks must be 0 (Weapon slot uses ability cap)");
                }
                if (!(card is AbilityCardData abilityCard) || abilityCard.unlockedModifiers == null) continue;
                foreach (var unlocked in abilityCard.unlockedModifiers)
                {
                    if (!(unlocked is AbilityModifierCardData mod)) continue;
                    Assert.AreEqual(0, mod.maxPicks, $"{mod.name}: maxPicks must be 0");
                    if (abilityHasModifier.ContainsKey(mod.targetAbilityId))
                    {
                        abilityHasModifier[mod.targetAbilityId] = true;
                    }
                }
            }

            foreach (string guid in AssetDatabase.FindAssets("t:AbilityModifierCardData"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>(path);
                Assert.IsNotNull(asset, path);
                Assert.AreEqual(0, asset.maxPicks, $"{path}: maxPicks must be 0");
            }

            foreach (var kv in abilityHasModifier)
            {
                Assert.IsTrue(kv.Value, $"{kv.Key} needs modifiers to level up");
            }
        }

        [Test]
        public void CardBadge_MarksLastUpgradeBeforeCap_AsMax()
        {
            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("SwiftBoots")));
            var mod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            mod.targetAbilityId = "SwiftBoots";

            for (int i = 0; i < 3; i++) ha.UpgradeAbility("SwiftBoots", ModifierType.Damage, 1f);
            Assert.AreEqual(4, ha.GetAbilityLevel("SwiftBoots"));
            string badge = CardSelectionUI.FormatLevelBadge(mod, ha, out _);
            StringAssert.Contains(Loc.Get("ui.card.max", "MAX"), badge, "MAX label in the current language");
            StringAssert.Contains("5", badge);
        }

        [Test]
        public void TalentTreeAsset_HasMaxLevelStars_10_15_20_InTheAbilitiesBranch()
        {
            var tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            Assert.IsNotNull(tree);

            Assert.IsNull(tree.GetById("abl_cap_5"));
            Assert.IsNull(tree.GetById("abl_cap_50"));
            TalentNodeData lv10 = tree.GetById("abl_cap_10");
            TalentNodeData lv15 = tree.GetById("abl_cap_15");
            TalentNodeData lv20 = tree.GetById("abl_cap_20");
            Assert.IsNotNull(lv10);
            Assert.IsNotNull(lv15);
            Assert.IsNotNull(lv20);

            Assert.AreEqual(10f, lv10.GetEffectValue(TalentEffectType.AbilityMaxLevel));
            Assert.AreEqual(15f, lv15.GetEffectValue(TalentEffectType.AbilityMaxLevel));
            Assert.AreEqual(20f, lv20.GetEffectValue(TalentEffectType.AbilityMaxLevel));
            Assert.AreEqual(6, lv10.shardCost);
            Assert.AreEqual(16, lv15.shardCost);
            Assert.AreEqual(40, lv20.shardCost);
            foreach (TalentNodeData n in new[] { lv10, lv15, lv20 })
            {
                Assert.AreEqual(TalentNodeType.Key, n.nodeType, $"{n.id}: key star (shards)");
                Assert.AreEqual(TalentBranch.Abilities, n.branch);
            }
            foreach (TalentNodeData n in tree.nodes)
            {
                Assert.LessOrEqual(n.shardCost, lv20.shardCost, $"{n.id}: Max Level 20 is the priciest star");
            }
        }

        [Test]
        public void AbilityLevelAchievements_Are10_15_20_WithOriginalCoinRewards()
        {
            var lvl10 = Resources.Load<AchievementData>("Achievements/ability_lvl_10");
            var lvl15 = Resources.Load<AchievementData>("Achievements/ability_lvl_15");
            var lvl20 = Resources.Load<AchievementData>("Achievements/ability_lvl_20");
            Assert.IsNull(Resources.Load<AchievementData>("Achievements/ability_lvl_30"));
            Assert.IsNotNull(lvl10);
            Assert.IsNotNull(lvl15);
            Assert.IsNotNull(lvl20);

            Assert.AreEqual(10, lvl10.targetValue);
            Assert.AreEqual(800, lvl10.rewardValue);
            Assert.AreEqual(15, lvl15.targetValue);
            Assert.AreEqual(1500, lvl15.rewardValue);
            Assert.AreEqual(20, lvl20.targetValue);
            Assert.AreEqual(3000, lvl20.rewardValue);

            var save = NewSave();
            var mgr = new AchievementManager(save);
            int coins = save.Data.coins;

            mgr.OnAbilityUpgraded("Fireball", 9);
            Assert.IsFalse(save.Data.completedAchievements.Contains("ability_lvl_10"));

            mgr.OnAbilityUpgraded("Fireball", 10);
            Assert.IsTrue(save.Data.completedAchievements.Contains("ability_lvl_10"));
            Assert.IsFalse(save.Data.completedAchievements.Contains("ability_lvl_15"));
            Assert.AreEqual(coins + 800, save.Data.coins);

            mgr.OnAbilityUpgraded("Fireball", 15);
            Assert.IsTrue(save.Data.completedAchievements.Contains("ability_lvl_15"));
            Assert.IsFalse(save.Data.completedAchievements.Contains("ability_lvl_20"));
            Assert.AreEqual(coins + 800 + 1500, save.Data.coins);

            mgr.OnAbilityUpgraded("Fireball", 20);
            Assert.IsTrue(save.Data.completedAchievements.Contains("ability_lvl_20"));
            Assert.AreEqual(coins + 800 + 1500 + 3000, save.Data.coins);
        }

        [Test]
        public void CappedAbilities_ReachLv20CountWithoutHiddenInternalCaps()
        {
            foreach (string assetName in new[] { "RainCloudData", "TarFlaskData", "ShadowDecoyData", "SkyfallSpireData" })
            {
                var ha = CreateHeroAbilities(new HeroRuntimeStats());
                ha.SetAbilityLevelCapOverride(20);
                var data = AssetDatabase.LoadAssetAtPath<AbilityData>($"Assets/_ScriptableObjects/Abilities/{assetName}.asset");
                Assert.IsNotNull(data, assetName);
                Assert.IsTrue(ha.AddAbility(data), assetName);
                for (int i = 0; i < 19; i++)
                {
                    Assert.IsTrue(ha.UpgradeAbility(data.id, ModifierType.Count, 1f), $"{assetName} pick {i + 1}");
                }
                Assert.AreEqual(20, ha.GetAbilityLevel(data.id));
                ActiveAbility ab = ha.GetActiveAbilityById(data.id);
                Assert.GreaterOrEqual(ab.Readout.Count.GetValueOrDefault(), 20, $"{assetName} should reach 20+ count at Lv 20");
            }
        }

        [Test]
        public void ChakramDisc_Remembers24HitTargets_WithoutForgettingAfter12()
        {
            var go = Track(new GameObject("Disc"));
            var disc = go.AddComponent<ChakramDisc>();
            var targets = new GameObject[24];
            for (int i = 0; i < targets.Length; i++)
            {
                targets[i] = Track(new GameObject($"Enemy_{i}"));
                disc.ExcludeTarget(targets[i].transform);
            }

            Assert.AreEqual(24, disc.HitCount);
            for (int i = 0; i < targets.Length; i++)
            {
                Assert.IsTrue(disc.HasHit(targets[i].transform), $"Disc forgot target {i}");
            }
        }
    }
}
