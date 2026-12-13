using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Combat;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Systemic coverage for 21.20h: shared "Weapon" passive slot for all four weapon upgrade cards
    /// (slot requirement, shared level up to MaxAbilityLevel, HUD socket without Overdrive, popup stats,
    /// melee/ranged hero restrictions) and the two slotless hero buffs ("XP +10%" and "Bag of Coins").
    /// </summary>
    public class WeaponSlotAndHeroBuffsTests
    {
        private const string CardsDir = "Assets/_ScriptableObjects/Cards/";
        private const string AbilitiesDir = "Assets/_ScriptableObjects/Abilities/";

        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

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
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"Missing asset: {path}");
            return asset;
        }

        private (HeroHealth health, HeroAbilities abilities, HeroCombat combat, WeaponController controller) CreateHeroRig(
            bool melee,
            HeroRuntimeStats stats = null,
            GameEventBus bus = null,
            RunRulesConfig rules = null)
        {
            stats ??= new HeroRuntimeStats();
            bus ??= new GameEventBus();
            var go = Track(new GameObject(melee ? "MeleeHero_2120h" : "RangedHero_2120h"));
            var health = go.AddComponent<HeroHealth>();
            if (rules == null)
            {
                rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
                rules.postHitInvulnerabilityDuration = 0f;
            }
            health.SetRunRulesConfig(rules);
            health.Construct(stats, bus, null, rules);
            health.IncreaseMaxHealth(500);

            var abilities = go.AddComponent<HeroAbilities>();
            abilities.Construct(stats, bus, null, health, null, null, rules);

            var weapon = Track(ScriptableObject.CreateInstance<WeaponData>());
            weapon.damage = 10;
            weapon.attackCooldown = 0.5f;
            weapon.range = 6f;
            weapon.projectileSpeed = 10f;
            if (melee)
            {
                weapon.attackMode = WeaponAttackMode.MeleeSweep;
                weapon.meleeRadius = 2f;
            }
            else
            {
                weapon.projectilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Projectiles/RangerArrowProjectile.prefab");
            }

            var combat = go.AddComponent<HeroCombat>();
            combat.Construct(health, stats, null, null);
            combat.EnsureInitialized();
            combat.AddWeapon(weapon);
            WeaponController controller = combat.ActiveWeapons[combat.ActiveWeapons.Count - 1];
            return (health, abilities, combat, controller);
        }

        [Test]
        public void WeaponSlot_AndNewBuffAssets_MatchSpec()
        {
            var weaponPassive = Resources.Load<WeaponPassiveAbilityData>(WeaponPassiveAbilityData.RESOURCE_PATH);
            Assert.IsNotNull(weaponPassive, "WeaponPassiveData must exist in Resources/Abilities");
            Assert.AreEqual(WeaponPassiveAbilityData.ABILITY_ID, weaponPassive.id);
            Assert.AreEqual(AbilityType.Passive, weaponPassive.type);
            Assert.AreEqual(CardRarity.Common, weaponPassive.rarity);
            Assert.IsTrue(weaponPassive.unlockedByDefault);
            Assert.IsNotNull(weaponPassive.icon);

            var abilityCatalog = Load<AbilityCatalog>(AbilitiesDir + "AbilityCatalog.asset");
            Assert.IsFalse(abilityCatalog.abilities.Contains(weaponPassive),
                "Shared Weapon slot must not pollute MainMenu unlock AbilityCatalog");

            var xpCard = Load<StatUpgradeCardData>(CardsDir + "Stat_XpBonus.asset");
            Assert.AreEqual(CardRarity.Common, xpCard.rarity);
            Assert.AreEqual(StatType.XpBonusPercent, xpCard.statType);
            Assert.AreEqual(10f, xpCard.value, 0.001f);
            Assert.IsFalse(xpCard.isConsumable);
            Assert.IsNotNull(xpCard.icon);

            var coinCard = Load<StatUpgradeCardData>(CardsDir + "Stat_CoinBag.asset");
            Assert.AreEqual(CardRarity.Common, coinCard.rarity);
            Assert.AreEqual(StatType.CoinBag, coinCard.statType);
            Assert.AreEqual(0f, coinCard.value, 0.001f);
            Assert.IsFalse(coinCard.isConsumable);
            Assert.IsNotNull(coinCard.icon);

            foreach (string name in new[] { "WeaponMod_FireRate", "WeaponMod_Multishot", "WeaponMod_Power", "WeaponMod_Radius" })
            {
                var wc = Load<WeaponUpgradeCardData>(CardsDir + name + ".asset");
                Assert.AreEqual(0, wc.maxStacks, $"{name}: per-card maxStacks must be 0");
            }

            var cardCatalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.AreEqual(113, cardCatalog.cards.Count);
            Assert.Contains(xpCard, cardCatalog.cards);
            Assert.Contains(coinCard, cardCatalog.cards);

            var rules = Resources.Load<RunRulesConfig>(RunRulesConfig.DEFAULT_RESOURCE_PATH);
            Assert.AreEqual(20, rules.coinBagBaseCoins);
            Assert.AreEqual(6, rules.coinBagCoinsPerMinute);
        }

        [Test]
        public void WeaponSlot_FirstPickOccupiesPassiveSlot_RequiresFreeSlot_AndSubsequentPicksShareSlot()
        {
            var powerCard = Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Power.asset");
            var fireRateCard = Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_FireRate.asset");
            var multishotCard = Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Multishot.asset");
            var radiusCard = Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Radius.asset");
            var ironSkin = Load<AbilityData>(AbilitiesDir + "IronSkinData.asset");
            var titanHeart = Load<AbilityData>(AbilitiesDir + "TitanHeartData.asset");

            // 1. Full passive slots (2/2) block any weapon upgrade offer and refuse direct application.
            var fullStats = new HeroRuntimeStats();
            var fullBus = new GameEventBus();
            var (fullHealth, fullHa, fullCombat, _) = CreateHeroRig(melee: false, fullStats, fullBus);
            Assert.IsTrue(fullHa.AddAbility(ironSkin));
            Assert.IsTrue(fullHa.AddAbility(titanHeart));
            Assert.IsFalse(fullHa.CanAddPassive());

            var fullApplier = new UpgradeApplier(fullHealth, fullStats, fullHa, fullBus, fullCombat);
            var fullMgrGo = Track(new GameObject("UpgradeMgr_Full"));
            var fullMgr = fullMgrGo.AddComponent<UpgradeManager>();
            fullMgr.cardPool = new List<CardData> { powerCard, fireRateCard, multishotCard, radiusCard };
            fullMgr.Construct(null, null, null, fullHa, fullApplier, null, fullStats, fullCombat, null, null, fullBus);
            fullMgr.InitializeRunPool();

            Assert.IsEmpty(fullMgr.GetRandomCards(4), "With 0 free passive slots, no weapon upgrade can appear");
            fullApplier.ApplyCard(powerCard, fullMgr);
            Assert.IsFalse(fullHa.HasAbility(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.AreEqual(0, fullCombat.GetWeaponUpgradeStacks(WeaponUpgradeType.Power));

            // 2. With a free passive slot, first weapon pick occupies 1 slot (Lv 1), next picks raise that same slot.
            var stats = new HeroRuntimeStats();
            var bus = new GameEventBus();
            var (health, ha, combat, controller) = CreateHeroRig(melee: false, stats, bus);
            var applier = new UpgradeApplier(health, stats, ha, bus, combat);
            var mgrGo = Track(new GameObject("UpgradeMgr_Share"));
            var mgr = mgrGo.AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { powerCard, fireRateCard, multishotCard, radiusCard };
            mgr.Construct(null, null, null, ha, applier, null, stats, combat, null, null, bus);
            mgr.InitializeRunPool();

            // Knight vs Ranged restriction still holds.
            List<CardData> rangedOffer = mgr.GetRandomCards(4);
            CollectionAssert.Contains(rangedOffer, powerCard);
            CollectionAssert.Contains(rangedOffer, fireRateCard);
            CollectionAssert.Contains(rangedOffer, multishotCard);
            CollectionAssert.DoesNotContain(rangedOffer, radiusCard, "Ranged hero cannot roll Wide Sweep");

            applier.ApplyCard(powerCard, mgr);
            Assert.IsTrue(ha.HasAbility(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.AreEqual(1, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.AreEqual(1, ha.PassiveAbilities.Count);
            Assert.AreEqual(1.2f, controller.DamageMultiplier, 0.001f);

            // Fill remaining second passive slot: Weapon upgrades must keep dropping because Weapon slot is already owned.
            Assert.IsTrue(ha.AddAbility(ironSkin));
            Assert.IsFalse(ha.CanAddPassive());
            rangedOffer = mgr.GetRandomCards(4);
            CollectionAssert.Contains(rangedOffer, fireRateCard);
            CollectionAssert.Contains(rangedOffer, multishotCard);

            applier.ApplyCard(fireRateCard, mgr);
            applier.ApplyCard(multishotCard, mgr);
            Assert.AreEqual(3, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.AreEqual(2, ha.PassiveAbilities.Count, "All weapon cards share the single Weapon passive slot");
            Assert.AreEqual(2, controller.ProjectilesPerVolley);

            // Knight restriction: Radius eligible, Multishot excluded.
            var (kHealth, kHa, kCombat, _) = CreateHeroRig(melee: true, new HeroRuntimeStats(), bus);
            var kApplier = new UpgradeApplier(kHealth, new HeroRuntimeStats(), kHa, bus, kCombat);
            var kMgrGo = Track(new GameObject("UpgradeMgr_Knight"));
            var kMgr = kMgrGo.AddComponent<UpgradeManager>();
            kMgr.cardPool = new List<CardData> { multishotCard, radiusCard, powerCard };
            kMgr.Construct(null, null, null, kHa, kApplier, null, null, kCombat, null, null, bus);
            kMgr.InitializeRunPool();
            List<CardData> meleeOffer = kMgr.GetRandomCards(3);
            CollectionAssert.Contains(meleeOffer, radiusCard);
            CollectionAssert.Contains(meleeOffer, powerCard);
            CollectionAssert.DoesNotContain(meleeOffer, multishotCard, "Knight cannot roll Multishot");

            fullBus.Dispose();
            bus.Dispose();
        }

        [Test]
        public void WeaponSlot_RespectsLevelCap_AndNeverTriggersOverdrive()
        {
            var powerCard = Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Power.asset");
            var bus = new GameEventBus();
            var overdrives = new List<AbilityOverdriveEvent>();
            bus.Subscribe<AbilityOverdriveEvent>(e => overdrives.Add(e));

            var stats = new HeroRuntimeStats();
            var (health, ha, combat, _) = CreateHeroRig(melee: false, stats, bus);
            var applier = new UpgradeApplier(health, stats, ha, bus, combat);
            var mgrGo = Track(new GameObject("UpgradeMgr_Cap"));
            var mgr = mgrGo.AddComponent<UpgradeManager>();
            mgr.cardPool = new List<CardData> { powerCard };
            mgr.Construct(null, null, null, ha, applier, null, stats, combat, null, null, bus);
            mgr.InitializeRunPool();

            // Unowned card shows NEW PASSIVE and 0 -> 1 progress.
            string firstBadge = CardSelectionUI.FormatLevelBadge(powerCard, ha, out _);
            Assert.AreEqual(Loc.Get("ui.card.new_passive", "NEW PASSIVE"), firstBadge);
            CardSelectionUI.GetLevelProgress(powerCard, ha, out int c0, out int n0, out int cap0);
            Assert.AreEqual((0, 1, 5), (c0, n0, cap0));

            // Base cap Lv 5 stops weapon upgrades at Lv 5.
            for (int i = 0; i < 4; i++) applier.ApplyCard(powerCard, mgr);
            Assert.AreEqual(4, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            string maxBadge = CardSelectionUI.FormatLevelBadge(powerCard, ha, out _);
            StringAssert.Contains(Loc.Get("ui.card.max", "MAX"), maxBadge);
            StringAssert.Contains("5", maxBadge);

            applier.ApplyCard(powerCard, mgr);
            Assert.AreEqual(5, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.IsEmpty(mgr.GetRandomCards(3), "At MaxAbilityLevel, weapon cards stop dropping");

            // Extra pick rejected when capped.
            applier.ApplyCard(powerCard, mgr);
            Assert.AreEqual(5, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.AreEqual(5, combat.GetWeaponUpgradeStacks(WeaponUpgradeType.Power));

            // Raise cap to 20: verify Lv 10 and Lv 20 produce zero Overdrive events, badges, or HUD overdrive tiers.
            ha.SetAbilityLevelCapOverride(20);
            for (int i = 5; i < 9; i++) applier.ApplyCard(powerCard, mgr);
            Assert.AreEqual(9, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            string lv10Badge = CardSelectionUI.FormatLevelBadge(powerCard, ha, out _);
            Assert.AreEqual(Loc.Format("ui.card.lv_progress", 9, 10), lv10Badge);
            StringAssert.DoesNotContain("OVERDRIVE", lv10Badge);

            for (int i = 9; i < 20; i++) applier.ApplyCard(powerCard, mgr);
            Assert.AreEqual(20, ha.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID));
            Assert.IsEmpty(overdrives, "Weapon passive slot must never trigger AbilityOverdriveEvent");

            // HUD slot renders Weapon at Lv 10 and Lv 20 with OverdriveTier == 0.
            var weaponData = Resources.Load<WeaponPassiveAbilityData>(WeaponPassiveAbilityData.RESOURCE_PATH);
            var slotGo = Track(new GameObject("WeaponHudSlot", typeof(RectTransform), typeof(Image), typeof(AbilityHudSlotUI)));
            var slot = slotGo.GetComponent<AbilityHudSlotUI>();
            slot.SetAbility(weaponData, 10);
            Assert.AreEqual(0, slot.OverdriveTier);
            slot.SetAbility(weaponData, 20);
            Assert.AreEqual(0, slot.OverdriveTier);

            bus.Dispose();
        }

        [Test]
        public void WeaponSlot_DisplaysInHudPassiveRow_AndPopupShowsAccumulatedStats()
        {
            var bus = new GameEventBus();
            var stats = new HeroRuntimeStats();
            var (health, ha, combat, _) = CreateHeroRig(melee: true, stats, bus);
            var applier = new UpgradeApplier(health, stats, ha, bus, combat);

            applier.ApplyCard(Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Power.asset"), null);
            applier.ApplyCard(Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_FireRate.asset"), null);
            applier.ApplyCard(Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Radius.asset"), null);

            // HUD passive row contains the Weapon slot.
            var hudGo = Track(new GameObject("AbilityHud_2120h", typeof(RectTransform), typeof(Canvas)));
            var activeRow = Track(new GameObject("Actives", typeof(RectTransform)));
            var passiveRow = Track(new GameObject("Passives", typeof(RectTransform)));
            activeRow.transform.SetParent(hudGo.transform, false);
            passiveRow.transform.SetParent(hudGo.transform, false);

            var prefabGo = Track(new GameObject("SlotPrefab", typeof(RectTransform), typeof(Image), typeof(AbilityHudSlotUI)));
            var border = new GameObject("Border", typeof(RectTransform), typeof(Image));
            border.transform.SetParent(prefabGo.transform, false);
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(prefabGo.transform, false);
            var lvlTmp = new GameObject("Level", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            lvlTmp.font = UiTheme.Current.displayFont;
            lvlTmp.transform.SetParent(prefabGo.transform, false);
            var initialsTmp = new GameObject("Initials", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            initialsTmp.font = UiTheme.Current.bodyBoldFont;
            initialsTmp.transform.SetParent(prefabGo.transform, false);
            var slotPrefab = prefabGo.GetComponent<AbilityHudSlotUI>();
            SetField(slotPrefab, "borderImage", border.GetComponent<Image>());
            SetField(slotPrefab, "iconImage", icon.GetComponent<Image>());
            SetField(slotPrefab, "levelText", lvlTmp);
            SetField(slotPrefab, "initialsText", initialsTmp);

            var hud = hudGo.AddComponent<AbilityHudUI>();
            SetField(hud, "activeSlotsContainer", activeRow.transform);
            SetField(hud, "passiveSlotsContainer", passiveRow.transform);
            SetField(hud, "slotPrefab", slotPrefab);
            hud.Construct(ha);
            hud.Refresh();

            var weaponData = Resources.Load<WeaponPassiveAbilityData>(WeaponPassiveAbilityData.RESOURCE_PATH);
            Assert.IsNotNull(hud.PassiveSlots[0].CurrentData);
            Assert.AreSame(weaponData, hud.PassiveSlots[0].CurrentData);
            Assert.AreEqual(0, hud.PassiveSlots[0].OverdriveTier);
            var slotLvl = (TMP_Text)GetField(hud.PassiveSlots[0], "levelText");
            slotLvl.ForceMeshUpdate(true);
            Assert.AreEqual("Lv3", slotLvl.GetParsedText());

            // AbilityCardPopup displays Weapon slot stats cleanly.
            var popupRoot = Track(new GameObject("PopupRoot", typeof(RectTransform)));
            MethodInfo createMethod = typeof(AbilityCardPopup).GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo showMethod = typeof(AbilityCardPopup).GetMethod("Show", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(createMethod);
            Assert.IsNotNull(showMethod);
            var popup = (AbilityCardPopup)createMethod.Invoke(null, new object[] { popupRoot.transform });
            showMethod.Invoke(popup, new object[] { weaponData, ha, null });
            var popupStats = (TMP_Text)GetField(popup, "stats");
            StringAssert.Contains("+20%", popupStats.text);
            StringAssert.Contains("+15%", popupStats.text);

            bus.Dispose();
        }

        [Test]
        public void XpBonusCard_Slotless_IncreasesXpMultiplierAndRunXpGain()
        {
            var xpCard = Load<StatUpgradeCardData>(CardsDir + "Stat_XpBonus.asset");
            var ironSkin = Load<AbilityData>(AbilitiesDir + "IronSkinData.asset");
            var titanHeart = Load<AbilityData>(AbilitiesDir + "TitanHeartData.asset");

            var bus = new GameEventBus();
            var stats = new HeroRuntimeStats();
            var (health, ha, combat, _) = CreateHeroRig(melee: false, stats, bus);
            // Fill both passive slots to prove XP +10% is slotless.
            Assert.IsTrue(ha.AddAbility(ironSkin));
            Assert.IsTrue(ha.AddAbility(titanHeart));
            Assert.IsFalse(ha.CanAddPassive());

            var exp = health.gameObject.AddComponent<HeroExperience>();
            exp.Construct(stats, bus);
            exp.EnsureStatsInitialized();

            int lastXpGained = 0;
            bus.Subscribe<XpCollectedEvent>(e => lastXpGained = e.Amount);

            Assert.AreEqual(1.0f, stats.XpMultiplier, 0.0001f);
            var applier = new UpgradeApplier(health, stats, ha, bus, combat);
            applier.ApplyCard(xpCard, null);
            Assert.AreEqual(1.1f, stats.XpMultiplier, 0.0001f);
            Assert.AreEqual(2, ha.PassiveAbilities.Count, "XP card must not consume a passive slot");

            exp.AddExperience(100);
            Assert.AreEqual(110, lastXpGained);

            applier.ApplyCard(xpCard, null);
            Assert.AreEqual(1.2f, stats.XpMultiplier, 0.0001f);
            exp.AddExperience(100);
            Assert.AreEqual(120, lastXpGained);

            bus.Dispose();
        }

        [Test]
        public void CoinBagCard_UsesConfigFormula_AndRoutesThroughHeroEconomyAndQuests()
        {
            var coinCard = Load<StatUpgradeCardData>(CardsDir + "Stat_CoinBag.asset");
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.coinBagBaseCoins = 20;
            rules.coinBagCoinsPerMinute = 6;

            Assert.AreEqual(20, RunRulesConfig.CalculateCoinBagAmount(rules, 0f));
            Assert.AreEqual(20, RunRulesConfig.CalculateCoinBagAmount(rules, 59f));
            Assert.AreEqual(26, RunRulesConfig.CalculateCoinBagAmount(rules, 60f));
            Assert.AreEqual(80, RunRulesConfig.CalculateCoinBagAmount(rules, 600f)); // 10:00 -> 80

            StringAssert.Contains("+20", CardSelectionUI.FormatCardDescription(coinCard, rules, 0f));
            StringAssert.Contains("+80", CardSelectionUI.FormatCardDescription(coinCard, rules, 600f));

            // Custom config numbers must take effect without touching code.
            rules.coinBagBaseCoins = 35;
            rules.coinBagCoinsPerMinute = 10;
            Assert.AreEqual(65, RunRulesConfig.CalculateCoinBagAmount(rules, 180f));
            StringAssert.Contains("+65", CardSelectionUI.FormatCardDescription(coinCard, rules, 180f));

            // Restore starter numbers and test full run coin pipeline: HeroEconomy -> CoinMultiplier + Quests + Victory bonus.
            rules.coinBagBaseCoins = 20;
            rules.coinBagCoinsPerMinute = 6;
            var clock = new RunClock();
            clock.JumpTo(600f); // 10:00 -> base 80 coins
            var stats = new HeroRuntimeStats();
            stats.AddCoinBonusPercent(50f); // 1.5x -> 80 * 1.5 = 120 coins
            var bus = new GameEventBus();
            var runStats = new RunStatistics(clock);
            var (health, ha, combat, _) = CreateHeroRig(melee: false, stats, bus, rules);

            var economy = health.gameObject.AddComponent<HeroEconomy>();
            economy.Construct(runStats, bus, stats, null);

            using var save = new SaveManager(new InMemorySaveStorage());
            var retention = Track(RetentionConfig.CreateRuntimeDefault());
            var qCatalog = Track(QuestCatalog.CreateRuntimeDefault());
            var quests = new QuestService(save, retention, qCatalog, new System.Random(1));
            quests.Initialize();
            save.Data.quests.Clear();
            save.Data.quests.Add(new QuestSlotData { id = "collect_coins", target = 500 });
            using var questTracker = new QuestRunTracker(bus, quests, clock, runStats, null, rules);
            questTracker.Start();

            // Works even when slots are completely full.
            Assert.IsTrue(ha.AddAbility(Load<AbilityData>(AbilitiesDir + "IronSkinData.asset")));
            Assert.IsTrue(ha.AddAbility(Load<AbilityData>(AbilitiesDir + "TitanHeartData.asset")));
            var applier = new UpgradeApplier(health, stats, ha, bus, combat, economy, clock, rules);
            applier.ApplyCard(coinCard, null);

            Assert.AreEqual(120, runStats.CoinsEarned, "80 coins at 10:00 scaled by 1.5x coin bonus = 120");
            Assert.AreEqual(120, quests.GetSlot(0).progress, "CollectCoins quest must receive HeroEconomy CoinCollectedEvent");

            Assert.IsTrue(runStats.RecordVictory(null, 5f, 1.5f));
            Assert.AreEqual(180, runStats.CoinsEarned, "Victory bonus must multiply Coin Bag coins too");

            foreach (QuestDefinition def in qCatalog.quests)
            {
                if (def != null) Object.DestroyImmediate(def);
            }
            bus.Dispose();
        }

        [Test]
        public void HeroDamagePath_RemainsZeroGc_WithWeaponSlotAndNewBuffsEquipped()
        {
            var bus = new GameEventBus();
            var stats = new HeroRuntimeStats();
            stats.AddXpBonusPercent(20f);
            var (health, ha, combat, _) = CreateHeroRig(melee: true, stats, bus);
            var applier = new UpgradeApplier(health, stats, ha, bus, combat);
            applier.ApplyCard(Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Power.asset"), null);
            applier.ApplyCard(Load<WeaponUpgradeCardData>(CardsDir + "WeaponMod_Radius.asset"), null);

            // Warmup JIT & delegates before measuring GC allocations.
            health.TakeDamage(10, "enemy", fromBoss: false);

            Assert.IsTrue(GcAllocs.CanCount(), "GcAllocs must be available");
            GcAllocs.Begin();
            for (int i = 0; i < 64; i++)
            {
                health.TakeDamage(5, "enemy", fromBoss: false);
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Hero damage path must remain zero-GC with Weapon passive & XP buff active");

            bus.Dispose();
        }

        private static void SetField(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            f.SetValue(target, value);
        }

        private static object GetField(object target, string field)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            return f.GetValue(target);
        }
    }
}
