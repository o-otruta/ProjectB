using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    public class HeroRuntimeStatsTests
    {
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

        [Test]
        public void GlobalDamage_StacksMultiplicativelyWithConstellationDamage()
        {
            var saveManager = new SaveManager();
            TalentTreeManager talents = null;
            try
            {
                // atk_damage: +5%/lvl -> lvl 10 = +50% (1.5x) for weapon and abilities alike
                saveManager.SetTalentLevel("atk_damage", 10, saveImmediately: false);
                talents = new TalentTreeManager(saveManager);
                var stats = new HeroRuntimeStats(null, talents);

                Assert.AreEqual(1.5f, stats.WeaponDamageMultiplier, 0.001f);
                Assert.AreEqual(1.5f, stats.AbilityDamageMultiplier, 0.001f);

                stats.AddGlobalDamagePercent(10f);

                // 1.5 * 1.1 = 1.65
                Assert.AreEqual(1.65f, stats.WeaponDamageMultiplier, 0.001f);
                Assert.AreEqual(1.65f, stats.AbilityDamageMultiplier, 0.001f);
            }
            finally
            {
                talents?.Dispose();
                saveManager.Dispose();
            }
        }

        [Test]
        public void ArmorAndBossReduction_ApplyPercentFirstThenFlatMinusOne_WithMinimumOneDamage()
        {
            var stats = new HeroRuntimeStats();

            Assert.AreEqual(50, stats.CalculateMitigatedDamage(50));
            Assert.AreEqual(0, stats.CalculateMitigatedDamage(0));

            stats.AddArmor(3f);
            Assert.AreEqual(47, stats.CalculateMitigatedDamage(50));
            Assert.AreEqual(1, stats.CalculateMitigatedDamage(3));
            Assert.AreEqual(1, stats.CalculateMitigatedDamage(1));

            stats.AddBossDamageReductionPercent(20f); // 100 * 0.8 - 3 = 77 from boss, 97 from regular enemy
            Assert.AreEqual(77, stats.CalculateMitigatedDamage(100, fromBoss: true));
            Assert.AreEqual(97, stats.CalculateMitigatedDamage(100, fromBoss: false));

            stats.AddBossDamageReductionPercent(85f); // capped at 100% reduction, still minimum 1 damage
            Assert.AreEqual(1, stats.CalculateMitigatedDamage(100, fromBoss: true));
        }

        [Test]
        public void PerElementResistance_StacksWithElementalProtection_AndExceedsOneHundredPercent()
        {
            var stats = new HeroRuntimeStats();
            stats.SetElementalProtection(0.5f);
            stats.AddElementResistancePercent(Element.Fire, 50f);
            stats.AddElementResistancePercent(Element.Fire, 50f);

            Assert.AreEqual(1.5f, stats.GetElementResistance(Element.Fire), 1e-4f);
            Assert.AreEqual(-0.5f, stats.GetElementDamageMultiplier(Element.Fire), 1e-4f);
            Assert.AreEqual(0f, stats.GetElementControlDurationMultiplier(Element.Fire), 1e-4f);

            Assert.AreEqual(0.5f, stats.GetElementResistance(Element.Poison), 1e-4f);
            Assert.AreEqual(0.5f, stats.GetElementDamageMultiplier(Element.Poison), 1e-4f);
            Assert.AreEqual(0.5f, stats.GetElementResistance(Element.Lightning), 1e-4f);
            Assert.AreEqual(0f, stats.GetElementResistance(Element.None), 1e-4f);
        }

        [Test]
        public void HeroTakeDamage_WithBossAndArmorMitigation_IsZeroGcAfterWarmup()
        {
            var bus = new GameEventBus();
            var stats = new HeroRuntimeStats();
            stats.AddArmor(2f);
            stats.AddBossDamageReductionPercent(10f);

            var go = new GameObject("GcHeroHealth");
            var health = go.AddComponent<HeroHealth>();
            var rules = ScriptableObject.CreateInstance<RunRulesConfig>();
            rules.postHitInvulnerabilityDuration = 0f;
            health.SetRunRulesConfig(rules);
            health.Construct(stats, bus, null);
            health.IncreaseMaxHealth(10000);
            try
            {
                health.TakeDamage(20, "enemy", fromBoss: false);
                health.TakeDamage(20, "boss", fromBoss: true);

                Assert.IsTrue(GcAllocs.CanCount(), "GcAllocs must be available");
                GcAllocs.Begin();
                for (int i = 0; i < 64; i++)
                {
                    health.TakeDamage(20, "enemy", fromBoss: false);
                    health.TakeDamage(20, "boss", fromBoss: true);
                }
                int allocations = GcAllocs.End();
                Assert.AreEqual(0, allocations, "Hero damage mitigation path must not allocate");
            }
            finally
            {
                Object.DestroyImmediate(rules);
                Object.DestroyImmediate(go);
                bus.Dispose();
            }
        }

        [Test]
        public void ModifyingStats_RaisesOnStatsChangedEvent()
        {
            var stats = new HeroRuntimeStats();
            int notifications = 0;
            stats.OnStatsChanged += () => notifications++;

            stats.AddGlobalDamagePercent(10f);
            stats.AddArmor(20f);
            stats.AddMoveSpeed(1f);
            stats.AddMagnetRadius(1.5f);
            stats.AddMaxHp(20);

            Assert.AreEqual(5, notifications);
            Assert.AreEqual(6f, stats.GetMoveSpeed(5f), 0.001f);
            Assert.AreEqual(4.5f, stats.GetMagnetRadius(3f), 0.001f);
            Assert.AreEqual(120, stats.GetMaxHp(100));
        }

        [Test]
        public void KnightPassive_StacksMultiplicativelyWithConstellationHp()
        {
            var saveManager = new SaveManager();
            var knight = ScriptableObject.CreateInstance<HeroData>();
            knight.id = "knight";
            knight.maxHp = 100;
            knight.passiveType = HeroPassiveType.MaxHpPercent;
            knight.passiveValue = 100f; // +100% Max HP

            TalentTreeManager talents = null;
            try
            {
                // def_hp: +8%/lvl -> lvl 5 = +40% (1.4x)
                saveManager.SetTalentLevel("def_hp", 5, saveImmediately: false);
                talents = new TalentTreeManager(saveManager);
                var stats = new HeroRuntimeStats(null, talents);
                stats.ApplyHeroPassive(knight, notify: false);

                // 100 * 2.0 (Knight passive) * 1.4 (Meta HP) = 280
                Assert.AreEqual(280, stats.GetMaxHp(knight.maxHp));

                stats.AddMaxHp(25);
                Assert.AreEqual(305, stats.GetMaxHp(knight.maxHp));
            }
            finally
            {
                Object.DestroyImmediate(knight);
                talents?.Dispose();
                saveManager.Dispose();
            }
        }

        [Test]
        public void HeroHealth_Invulnerable_BlocksDamageAndDoesNotFireDamageEvent()
        {
            var go = new GameObject("TestHeroHealth");
            var health = go.AddComponent<HeroHealth>();
            var stats = new HeroRuntimeStats();
            health.Construct(stats, null, null);

            // Manually initialize via IncreaseMaxHealth / reflection-free path or Start equivalent:
            // Set invulnerable and verify TakeDamage does not trigger OnDamageTaken
            int damageEvents = 0;
            health.OnDamageTaken += (_, _) => damageEvents++;

            health.SetInvulnerable(true);
            health.TakeDamage(50);

            Assert.IsTrue(health.IsInvulnerable);
            Assert.AreEqual(0, damageEvents);
            Assert.IsFalse(health.IsDead);

            Object.DestroyImmediate(go);
        }
    }
}
