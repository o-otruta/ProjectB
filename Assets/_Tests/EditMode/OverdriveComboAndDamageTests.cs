using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.SceneManagement;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Overdrive tiers, the kill combo and the Damage Breakdown tracker (from Sprint 8).</summary>
    public class OverdriveComboAndDamageTests
    {
        private readonly List<UnityEngine.Object> spawned = new List<UnityEngine.Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly HashSet<GameObject> preExistingRoots = new HashSet<GameObject>();
        private bool hadOriginalSave;
        private string originalSaveJson;

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            Time.timeScale = 1f;

            preExistingRoots.Clear();
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isLoaded)
            {
                foreach (GameObject root in activeScene.GetRootGameObjects())
                {
                    if (root != null) preExistingRoots.Add(root);
                }
            }
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;

            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) UnityEngine.Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();

            for (int i = disposables.Count - 1; i >= 0; i--)
            {
                disposables[i]?.Dispose();
            }
            disposables.Clear();

            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.isLoaded)
            {
                foreach (GameObject root in activeScene.GetRootGameObjects())
                {
                    if (root != null && !preExistingRoots.Contains(root))
                    {
                        UnityEngine.Object.DestroyImmediate(root);
                    }
                }
            }
            preExistingRoots.Clear();
            Physics.SyncTransforms();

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

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) spawned.Add(obj);
            return obj;
        }

        private HeroAbilities CreateHeroAbilities(HeroRuntimeStats stats, GameEventBus bus, RunStatistics runStats, GameObject heroGo)
        {
            var save = new SaveManager();
            save.AddBonusActiveSlots(3, false);
            save.AddBonusPassiveSlots(3, false);
            var slotService = new AbilitySlotService(save);
            disposables.Add(slotService);
            disposables.Add(save);

            var ha = heroGo.AddComponent<HeroAbilities>();
            ha.Construct(stats, bus, null, null, slotService, runStats);
            return ha;
        }

        [Test]
        public void Overdrive_TriggersEveryTenLevelsOnly_Lv10_Lv20_Lv30_AndNotAtLv5()
        {
            var stats = new HeroRuntimeStats();
            var bus = new GameEventBus();
            var runStats = new RunStatistics();
            var overdriveEvents = new List<AbilityOverdriveEvent>();
            bus.Subscribe<AbilityOverdriveEvent>(e => overdriveEvents.Add(e));

            var heroGo = Track(new GameObject("OverdriveHero"));
            var ha = CreateHeroAbilities(stats, bus, runStats, heroGo);
            // Overdrive tiers past Lv 3 need the Constellation Path of Mastery; emulate Mythic Ascension (Lv 50 cap).
            ha.SetAbilityLevelCapOverride(50);

            var fireData = Track(ScriptableObject.CreateInstance<FireballAbilityData>());
            fireData.id = "Fireball";
            fireData.abilityName = "Fireball";
            fireData.type = AbilityType.Active;
            fireData.baseDamage = 20f;
            fireData.projectileCount = 1;
            fireData.explosionRadius = 2.0f;
            fireData.projectileSpeed = 10f;
            fireData.targetLayer = 1 << 8;

            Assert.IsTrue(ha.AddAbility(fireData));
            var fireAbility = ha.GetActiveAbility<FireballAbility>();
            Assert.IsNotNull(fireAbility);

            var modCard = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            modCard.targetAbilityId = "Fireball";
            modCard.modifierType = ModifierType.Damage;
            modCard.value = 1f;

            // Level 1 -> Level 4 -> Level 5: MUST NOT trigger Overdrive!
            for (int i = 0; i < 3; i++) ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(4, fireAbility.Level);
            Assert.AreEqual("Lv 4 -> Lv 5", CardSelectionUI.FormatLevelBadge(modCard, ha, out _));

            ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(5, fireAbility.Level);
            Assert.AreEqual(0, fireAbility.OverdriveTier, "Level 5 must NOT trigger Overdrive");
            Assert.AreEqual(1f, fireAbility.VisualScaleMultiplier, 0.001f);
            Assert.AreEqual(0, overdriveEvents.Count);

            // Level 5 -> Level 9: still Tier 0, badge at Lv 9 predicts Lv 10 OVERDRIVE!
            for (int i = 0; i < 4; i++) ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(9, fireAbility.Level);
            Assert.AreEqual(0, fireAbility.OverdriveTier);
            Assert.AreEqual("Lv 9 -> Lv 10 OVERDRIVE!", CardSelectionUI.FormatLevelBadge(modCard, ha, out _));

            // Level 10 -> Tier 1 OVERDRIVE!
            ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(10, fireAbility.Level);
            Assert.AreEqual(1, fireAbility.OverdriveTier);
            Assert.AreEqual(1.15f, fireAbility.OverdriveSizeMultiplier, 0.001f);
            Assert.AreEqual(1, overdriveEvents.Count);
            Assert.AreEqual("OVERDRIVE!", overdriveEvents[0].TierLabel);

            // Level 15 -> stays Tier 1
            for (int i = 0; i < 5; i++) ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(15, fireAbility.Level);
            Assert.AreEqual(1, fireAbility.OverdriveTier);
            Assert.AreEqual(1, overdriveEvents.Count);

            // Level 20 -> Tier 2 AWAKENED!
            for (int i = 0; i < 5; i++) ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(20, fireAbility.Level);
            Assert.AreEqual(2, fireAbility.OverdriveTier);
            Assert.AreEqual(1.25f, fireAbility.OverdriveSizeMultiplier, 0.001f);
            Assert.AreEqual(2, overdriveEvents.Count);
            Assert.AreEqual("AWAKENED!", overdriveEvents[1].TierLabel);

            // Level 30 -> Tier 3 MYTHIC! (+25% OverdriveDamageMultiplier)
            for (int i = 0; i < 10; i++) ha.UpgradeAbility("Fireball", ModifierType.Damage, 1f);
            Assert.AreEqual(30, fireAbility.Level);
            Assert.AreEqual(3, fireAbility.OverdriveTier);
            Assert.AreEqual(1.25f, fireAbility.OverdriveDamageMultiplier, 0.001f);
            Assert.AreEqual(3, overdriveEvents.Count);
            Assert.AreEqual("MYTHIC!", overdriveEvents[2].TierLabel);
        }

        [Test]
        public void ComboHud_BonusLine_TakesPercentsFromComboConfig()
        {
            var config = Track(ScriptableObject.CreateInstance<ComboConfig>());
            config.milestones = new[]
            {
                new ComboMilestoneConfig { killsRequired = 3, rewardBonusPercent = 12f },
                new ComboMilestoneConfig { killsRequired = 6, rewardBonusPercent = 25f },
            };
            var combo = new RunComboTracker(new GameEventBus(), new RunStatistics(), config);

            var hudGo = Track(new GameObject("ComboHud"));
            var hud = hudGo.AddComponent<ComboHudUI>();
            hud.Construct(combo);
            try
            {
                var labels = (string[])typeof(ComboHudUI)
                    .GetField("cachedBonusLabels", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud);
                Assert.AreEqual(3, labels.Length, "one label per milestone tier plus the empty tier 0");
                Assert.AreEqual(string.Empty, labels[0]);
                Assert.AreEqual(Loc.Format("ui.hud.combo_bonus", 12), labels[1]);
                Assert.AreEqual(Loc.Format("ui.hud.combo_bonus", 25), labels[2]);
            }
            finally
            {
                typeof(ComboHudUI).GetMethod("Unsubscribe", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hud, null);
            }
        }

        [Test]
        public void RunComboTracker_TracksMilestonesScalesXpAndCoins_ExpiresAfter3s_AndAllocatesZeroGc()
        {
            var bus = new GameEventBus();
            var runStats = new RunStatistics();
            var combo = new RunComboTracker(bus, runStats);

            int milestoneEvents = 0;
            bus.Subscribe<ComboMilestoneEvent>(_ => milestoneEvents++);

            var heroGo = Track(new GameObject("ComboHero"));
            var stats = new HeroRuntimeStats();
            var exp = heroGo.AddComponent<HeroExperience>();
            exp.Construct(stats, bus, combo);
            exp.EnsureStatsInitialized();

            var econ = heroGo.AddComponent<HeroEconomy>();
            econ.Construct(runStats, bus, stats, combo);

            // Warmup once
            combo.RegisterKill();
            combo.Tick(0.016f);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            combo.RegisterKill();
            combo.Tick(0.016f);
            int comboAllocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, comboAllocations, $"RunComboTracker steady-state RegisterKill/Tick must not allocate (allocated {comboAllocations} times)");

            // Reach 15 (+10%), 30 (+15%), 50 (+20%), 100 (+30%)
            for (int i = combo.CurrentCombo; i < 15; i++) combo.RegisterKill();
            Assert.AreEqual(1, combo.CurrentMilestoneTier);
            Assert.AreEqual(10f, combo.RewardBonusPercent, 0.001f);

            for (int i = combo.CurrentCombo; i < 30; i++) combo.RegisterKill();
            Assert.AreEqual(2, combo.CurrentMilestoneTier);
            Assert.AreEqual(15f, combo.RewardBonusPercent, 0.001f);

            for (int i = combo.CurrentCombo; i < 50; i++) combo.RegisterKill();
            Assert.AreEqual(3, combo.CurrentMilestoneTier);
            Assert.AreEqual(20f, combo.RewardBonusPercent, 0.001f);

            for (int i = combo.CurrentCombo; i < 100; i++) combo.RegisterKill();
            Assert.AreEqual(4, combo.CurrentMilestoneTier);
            Assert.AreEqual(30f, combo.RewardBonusPercent, 0.001f);
            Assert.AreEqual(4, milestoneEvents);
            Assert.AreEqual(100, runStats.BestCombo);

            // XP and Coin bonus scaling (+30%)
            econ.AddCoin(100);
            Assert.AreEqual(130, runStats.CoinsEarned);
            exp.AddExperience(100);
            Assert.GreaterOrEqual(exp.CurrentLevel, 4, "130 XP should level hero further than 100 base XP");

            // Expiry after 3.0s
            combo.Tick(3.05f);
            Assert.AreEqual(0, combo.CurrentCombo);
            Assert.AreEqual(0, combo.CurrentMilestoneTier);
            Assert.AreEqual(100, combo.BestCombo);
        }

        [TestCase(2, 1.6f)]
        [TestCase(15, 1.3f)]
        [TestCase(30, 1.1f)]
        [TestCase(50, 0.9f)]
        [TestCase(100, 0.5f)]
        public void RunComboTracker_UsesTheNewTierWindowImmediately(int kills, float window)
        {
            var combo = new RunComboTracker(comboConfig: Resources.Load<ComboConfig>(ComboConfig.DEFAULT_RESOURCE_PATH));
            for (int i = 0; i < kills; i++) combo.RegisterKill();

            Assert.That(combo.ComboWindowSeconds, Is.EqualTo(window).Within(0.001f));
            Assert.That(combo.RemainingTime, Is.EqualTo(window).Within(0.001f));
            combo.Tick(window * 0.5f);
            Assert.That(combo.NormalizedRemainingTime, Is.EqualTo(0.5f).Within(0.001f));
            combo.Tick(window * 0.5f);
            Assert.AreEqual(0, combo.CurrentCombo);
            Assert.AreEqual(1, combo.ExpiredSeriesCount);
            Assert.AreEqual(kills, combo.BestCombo);
        }

        [TestCase(15, 1f)]
        [TestCase(50, 0.05f)]
        [TestCase(100, 0f)]
        public void RunComboTracker_RefillsWithinTierWithoutExceedingItsWindow(int kills, float refillFraction)
        {
            var config = Resources.Load<ComboConfig>(ComboConfig.DEFAULT_RESOURCE_PATH);
            var combo = new RunComboTracker(comboConfig: config);
            for (int i = 0; i < kills; i++) combo.RegisterKill();
            float window = combo.ComboWindowSeconds;
            combo.Tick(window * 0.5f);
            combo.RegisterKill();

            float expected = Mathf.Min(window, window * (0.5f + refillFraction));
            Assert.That(combo.RemainingTime, Is.EqualTo(expected).Within(0.001f));
        }

        [Test]
        public void RunDamageTracker_ZeroGc_AndGameOverBreakdownAndSceneWiring_PassValidation()
        {
            var runStats = new RunStatistics();
            runStats.Clock.Tick(60f, GameState.Playing);

            // Warmup sources
            runStats.RecordDamage(DamageSourceIds.Weapon, 100);
            runStats.RecordDamage(DamageSourceIds.Ultimate, 100);
            runStats.RecordDamage("Fireball", 100);
            runStats.RecordDamage("PoisonAlchemist", 100);
            runStats.RecordDamage(DamageSourceIds.Barrel, 100);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 25; i++)
            {
                runStats.RecordDamage(DamageSourceIds.Weapon, 20);
                runStats.RecordDamage("Fireball", 40);
                runStats.RecordDamage("PoisonAlchemist", 60);
            }
            int damageAllocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, damageAllocations, $"RunDamageTracker.RecordDamage must not allocate in steady state (allocated {damageAllocations} times)");

            var results = new List<DamageSourceEntry>(8);
            runStats.GetTopDamageSources(results, 6);
            Assert.AreEqual(5, results.Count);
            Assert.AreEqual("PoisonAlchemist", results[0].SourceId);
            Assert.AreEqual(1600L, results[0].TotalDamage);
            Assert.AreEqual(1600f / 60f, results[0].Dps, 0.05f);

            float totalShare = 0f;
            for (int i = 0; i < results.Count; i++) totalShare += results[i].Share;
            Assert.AreEqual(1f, totalShare, 0.001f);

            // Human-readable RewardDisplayFormatter / GameOverUI.FormatReward
            var laserAch = AssetDatabase.LoadAssetAtPath<AchievementData>("Assets/Resources/Achievements/reach_wave_10.asset");
            var rangerAch = AssetDatabase.LoadAssetAtPath<AchievementData>("Assets/Resources/Achievements/clear_3_shrines.asset");
            var dragonAch = AssetDatabase.LoadAssetAtPath<AchievementData>("Assets/Resources/Achievements/collect_5_abilities.asset");

            Assert.AreEqual("Unlocked: Laser Turret", GameOverUI.FormatReward(laserAch));
            Assert.AreEqual("Hero: Ranger", GameOverUI.FormatReward(rangerAch));
            Assert.AreEqual("Unlocked: Dragon Whelp", GameOverUI.FormatReward(dragonAch));

            // Gameplay.unity & MainMenu.unity wiring
            Scene gp = EditorSceneManager.OpenScene("Assets/_Scenes/Gameplay.unity", OpenSceneMode.Additive);
            try
            {
                ComboHudUI comboHud = null;
                GameOverUI gameOverUi = null;
                foreach (var root in gp.GetRootGameObjects())
                {
                    if (comboHud == null) comboHud = root.GetComponentInChildren<ComboHudUI>(true);
                    if (gameOverUi == null) gameOverUi = root.GetComponentInChildren<GameOverUI>(true);
                }

                Assert.IsNotNull(comboHud, "Gameplay.unity must have ComboHudUI");
                Assert.IsNotNull(gameOverUi, "Gameplay.unity must have GameOverUI");

                var goSo = new SerializedObject(gameOverUi);
                Assert.IsNotNull(goSo.FindProperty("damageBreakdownSection").objectReferenceValue);
                Assert.IsNotNull(goSo.FindProperty("damageBreakdownContainer").objectReferenceValue);
                Assert.IsNotNull(goSo.FindProperty("abilityCatalog").objectReferenceValue);
            }
            finally
            {
                EditorSceneManager.CloseScene(gp, true);
            }

            Scene mm = EditorSceneManager.OpenScene("Assets/_Scenes/MainMenu.unity", OpenSceneMode.Additive);
            try
            {
                AbilitiesScreenUI abScreen = null;
                foreach (var root in mm.GetRootGameObjects())
                {
                    abScreen = root.GetComponentInChildren<AbilitiesScreenUI>(true);
                    if (abScreen != null) break;
                }
                Assert.IsNotNull(abScreen, "MainMenu.unity must have AbilitiesScreenUI");
                var abSo = new SerializedObject(abScreen);
                Assert.IsNotNull(abSo.FindProperty("abilityCatalog").objectReferenceValue, "AbilitiesScreenUI.abilityCatalog must be wired");
            }
            finally
            {
                EditorSceneManager.CloseScene(mm, true);
            }
        }
    }
}
