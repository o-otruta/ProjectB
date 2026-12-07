using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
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
    /// Ability level cap: base Lv 3 from <see cref="RunRulesConfig"/>, raised by the Constellation Abilities branch
    /// key stars (Lv 5 / 20 / 50, highest bought star wins).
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
            var lv20 = ConstellationTestUtil.Key(objs, "lv20", TalentEffectType.AbilityMaxLevel, 20f, 1, "lv10");
            var lv50 = ConstellationTestUtil.Key(objs, "lv50", TalentEffectType.AbilityMaxLevel, 50f, 1, "lv20");
            var tree = ConstellationTestUtil.Tree(objs, lv10, lv20, lv50);
            foreach (var o in objs) Track(o);
            return tree;
        }

        private HeroAbilities CreateHeroAbilities(HeroRuntimeStats stats, RunRulesConfig rules = null)
        {
            var go = Track(new GameObject("LevelCapHero"));
            var ha = go.AddComponent<HeroAbilities>();
            ha.Construct(stats, new GameEventBus(), null, null, null, null, new DefaultSynergyUnlockProvider(), rules);
            ha.SetAvailableSynergies(new List<SynergyData>());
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
        public void BaseCap_IsThreeFromRunRules_AndUpgradesPastItAreIgnored()
        {
            var rules = Resources.Load<RunRulesConfig>(RunRulesConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(rules);
            Assert.AreEqual(3, rules.baseAbilityMaxLevel, "Base ability cap is Lv 3");

            var ha = CreateHeroAbilities(new HeroRuntimeStats(), rules);
            Assert.AreEqual(3, ha.MaxAbilityLevel);

            Assert.IsTrue(ha.AddAbility(MakePassive("BattleFury")));
            for (int i = 0; i < 2; i++)
            {
                Assert.IsTrue(ha.UpgradeAbility("BattleFury", ModifierType.Damage, 1f));
            }
            Assert.AreEqual(3, ha.GetAbilityLevel("BattleFury"));
            Assert.IsTrue(ha.IsAbilityAtMaxLevel("BattleFury"));
            Assert.IsFalse(ha.UpgradeAbility("BattleFury", ModifierType.Damage, 1f));
            Assert.AreEqual(3, ha.GetAbilityLevel("BattleFury"));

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
            Assert.AreEqual(3, ha.MaxAbilityLevel);

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("lv10"));
            stats.ApplyTalentBonuses(mgr);
            Assert.AreEqual(10, ha.MaxAbilityLevel);

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("lv20"));
            stats.ApplyTalentBonuses(mgr);
            Assert.AreEqual(20, ha.MaxAbilityLevel, "Lv 10 + Lv 20 stars give a Lv 20 cap, not Lv 30");
            Assert.AreEqual(30f, mgr.GetTotalEffect(TalentEffectType.AbilityMaxLevel), 0.001f, "Raw sum stays available, cap uses the max");
        }

        [Test]
        public void MasteryChain_OpensStarByStar_EndGameNeedsItsParent()
        {
            var save = NewSave();
            var tree = BuildMasteryTree();
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            save.AddBossShards(10);

            Assert.AreEqual(TalentUnlockResult.NotConnected, mgr.CanBuy("lv50"));
            Assert.AreEqual(TalentNodeState.Locked, mgr.GetState("lv50"));
            mgr.TryBuy("lv10");
            mgr.TryBuy("lv20");
            Assert.AreEqual(TalentNodeState.Available, mgr.GetState("lv50"));
            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("lv50"));
            Assert.AreEqual(50, mgr.GetAbilityLevelCapBonus());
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
            stat.statType = StatType.GlobalDamage;
            stat.value = 5f;

            var applier = new UpgradeApplier(null, null, ha);
            var mgr = Track(new GameObject("LevelCapUpgradeManager")).AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { mod, stat };
            mgr.Construct(null, null, null, ha, applier, null);
            mgr.InitializeRunPool();
            Assert.AreEqual(2, mgr.GetRandomCards(3).Count);

            for (int i = 0; i < 2; i++) applier.ApplyCard(mod, mgr);
            Assert.AreEqual(3, ha.GetAbilityLevel("IronSkin"));

            var offered = mgr.GetRandomCards(3);
            Assert.AreEqual(1, offered.Count);
            Assert.AreSame(stat, offered[0], "Only the stat card survives once every owned ability is capped");
        }

        [Test]
        public void UpgradeManager_DropsModifierAtMaxPicks_KeepsUnlimitedModifier()
        {
            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("IronSkin")));

            var capped = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            capped.targetAbilityId = "IronSkin";
            capped.modifierType = ModifierType.Damage;
            capped.value = 1f;
            capped.maxPicks = 1;
            var unlimited = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            unlimited.targetAbilityId = "IronSkin";
            unlimited.modifierType = ModifierType.Damage;
            unlimited.value = 1f;

            var applier = new UpgradeApplier(null, null, ha);
            var mgr = Track(new GameObject("MaxPicksUpgradeManager")).AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { capped, unlimited };
            mgr.Construct(null, null, null, ha, applier, null);
            mgr.InitializeRunPool();
            Assert.AreEqual(2, mgr.GetRandomCards(3).Count);

            applier.ApplyCard(capped, mgr);
            Assert.AreEqual(1, mgr.GetModifierPickCount(capped));
            Assert.AreEqual(2, ha.GetAbilityLevel("IronSkin"));

            var offered = mgr.GetRandomCards(3);
            Assert.AreEqual(1, offered.Count);
            Assert.AreSame(unlimited, offered[0], "A modifier at its maxPicks leaves the pool; unlimited ones stay");

            mgr.InitializeRunPool();
            Assert.AreEqual(0, mgr.GetModifierPickCount(capped), "Pick counts reset with the run pool");
        }

        [Test]
        public void PickLimitLabel_CountsThisPick_AndSitsBeforeTheFinalPeriod()
        {
            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("IronSkin")));

            var capped = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            capped.targetAbilityId = "IronSkin";
            capped.modifierType = ModifierType.Damage;
            capped.value = 1f;
            capped.maxPicks = 3;
            var unlimited = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            unlimited.targetAbilityId = "IronSkin";

            var applier = new UpgradeApplier(null, null, ha);
            var mgr = Track(new GameObject("PickLimitUpgradeManager")).AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { capped, unlimited };
            mgr.Construct(null, null, null, ha, applier, null);
            mgr.InitializeRunPool();

            Assert.AreEqual(Loc.Format("ui.card.pick_limit", 1, 3), CardSelectionUI.FormatPickLimit(capped, mgr),
                "First offer shows the count after taking it");
            applier.ApplyCard(capped, mgr);
            Assert.AreEqual(Loc.Format("ui.card.pick_limit", 2, 3), CardSelectionUI.FormatPickLimit(capped, mgr));
            Assert.IsNull(CardSelectionUI.FormatPickLimit(unlimited, mgr));
            Assert.IsNull(CardSelectionUI.FormatPickLimit(capped, null));

            Assert.AreEqual("Adds armor (max 2/3).", CardUI.AppendPickLimit("Adds armor.", "max 2/3"));
            Assert.AreEqual("+1 disc (max 1/5)", CardUI.AppendPickLimit("+1 disc", "max 1/5"));
            Assert.AreEqual("Adds armor.", CardUI.AppendPickLimit("Adds armor.", null));
        }

        [Test]
        public void CardCatalog_EveryActiveAbility_KeepsAnUnlimitedModifier_AndCapsCountAndCooldown()
        {
            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(catalog);

            var abilityHasUnlimited = new Dictionary<string, bool>();
            foreach (var card in catalog.cards)
            {
                if (card is AbilityCardData abilityCard && abilityCard.abilityData != null
                    && abilityCard.abilityData.type == AbilityType.Active)
                {
                    abilityHasUnlimited[abilityCard.abilityData.id] = false;
                }
            }
            Assert.Greater(abilityHasUnlimited.Count, 0);

            foreach (var card in catalog.cards)
            {
                if (!(card is AbilityCardData abilityCard) || abilityCard.unlockedModifiers == null) continue;
                foreach (var unlocked in abilityCard.unlockedModifiers)
                {
                    if (!(unlocked is AbilityModifierCardData mod)) continue;
                    if (!abilityHasUnlimited.ContainsKey(mod.targetAbilityId)) continue;

                    if (mod.modifierType == ModifierType.Count || mod.modifierType == ModifierType.Cooldown)
                    {
                        Assert.Greater(mod.maxPicks, 0, $"{mod.name}: count / cooldown modifiers need maxPicks");
                    }
                    if (mod.maxPicks == 0) abilityHasUnlimited[mod.targetAbilityId] = true;
                }
            }

            foreach (var kv in abilityHasUnlimited)
            {
                Assert.IsTrue(kv.Value, $"{kv.Key} needs an unlimited modifier to reach Lv 30 under the Lv 50 star");
            }
        }

        [Test]
        public void CardBadge_MarksLastUpgradeBeforeCap_AsMax()
        {
            var ha = CreateHeroAbilities(new HeroRuntimeStats());
            Assert.IsTrue(ha.AddAbility(MakePassive("SwiftBoots")));
            var mod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            mod.targetAbilityId = "SwiftBoots";

            ha.UpgradeAbility("SwiftBoots", ModifierType.Damage, 1f);
            Assert.AreEqual(2, ha.GetAbilityLevel("SwiftBoots"));
            string badge = CardSelectionUI.FormatLevelBadge(mod, ha, out _);
            StringAssert.Contains(Loc.Get("ui.card.max", "MAX"), badge, "MAX label in the current language");
            StringAssert.Contains("3", badge);
        }

        [Test]
        public void TalentTreeAsset_HasMaxLevelStars_5_20_50_InTheAbilitiesBranch()
        {
            var tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            Assert.IsNotNull(tree);

            TalentNodeData lv5 = tree.GetById("abl_cap_5");
            TalentNodeData lv20 = tree.GetById("abl_cap_20");
            TalentNodeData lv50 = tree.GetById("abl_cap_50");
            Assert.IsNotNull(lv5);
            Assert.IsNotNull(lv20);
            Assert.IsNotNull(lv50);

            Assert.AreEqual(5f, lv5.GetEffectValue(TalentEffectType.AbilityMaxLevel));
            Assert.AreEqual(20f, lv20.GetEffectValue(TalentEffectType.AbilityMaxLevel));
            Assert.AreEqual(50f, lv50.GetEffectValue(TalentEffectType.AbilityMaxLevel));
            foreach (TalentNodeData n in new[] { lv5, lv20, lv50 })
            {
                Assert.AreEqual(TalentNodeType.Key, n.nodeType, $"{n.id}: key star (shards)");
                Assert.AreEqual(TalentBranch.Abilities, n.branch);
            }
            Assert.Greater(lv20.shardCost, lv5.shardCost);
            Assert.Greater(lv50.shardCost, lv20.shardCost);
            foreach (TalentNodeData n in tree.nodes)
            {
                Assert.LessOrEqual(n.shardCost, lv50.shardCost, $"{n.id}: Max Level 50 is the priciest star");
            }
        }
    }
}
