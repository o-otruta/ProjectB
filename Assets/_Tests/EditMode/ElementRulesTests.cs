using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.7b: element statuses and reactions without surfaces (brief "Статусы врагов", "Правила реального
    /// времени"). The rules are pure functions over <see cref="ElementState"/>; the last tests run them through a
    /// real <see cref="EnemyBase"/>.
    /// </summary>
    public class ElementRulesTests
    {
        private const int SourceA = 101;
        private const int SourceB = 202;
        private const int SourceC = 303;

        private ElementConfig cfg;
        private ReactionConfig rc;
        private readonly List<Object> created = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets: the numbers below follow the brief.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- statuses

        [Test]
        public void NonElementalSource_ChangesNothing()
        {
            var s = new ElementState();
            HitOutcome o = ElementRules.ApplyHit(ref s, Element.Fire, ElementSource.None, 100f, EnemyClass.Normal,
                HitTraits.None, cfg, rc);
            Assert.AreEqual(StatusFlags.None, s.Flags);
            Assert.IsFalse(s.Active);
            Assert.IsFalse(o.Applied);
            Assert.AreEqual(1f, o.DamageMultiplier);
        }

        [Test]
        public void Fire_Ignites_AndBurnsAtTheTableDpsForThreeSeconds()
        {
            var s = new ElementState();
            HitOutcome o = Hit(ref s, Element.Fire, statusDps: 20f);
            Assert.IsTrue(s.Has(StatusFlags.Burning));
            Assert.AreEqual(StatusFlags.Burning, o.Added);
            Assert.AreEqual(20f, s.BurningBaseDps, 0.001f);

            Advance(ref s, 3f, out int burn, out int poison);
            Assert.AreEqual(60, burn, "6 ticks of 10 over 3 s");
            Assert.AreEqual(0, poison);
            Assert.IsFalse(s.Has(StatusFlags.Burning));
        }

        [Test]
        public void Water_SetsWet_AndPutsOutBurning()
        {
            var s = new ElementState();
            Hit(ref s, Element.Fire);
            HitOutcome o = Hit(ref s, Element.Water);
            Assert.IsTrue(o.Extinguished);
            Assert.IsFalse(s.Has(StatusFlags.Burning));
            Assert.IsTrue(s.Has(StatusFlags.Wet));
            Assert.AreEqual(cfg.wetDuration, s.WetTime, 0.001f);
        }

        [Test]
        public void Fire_OnWet_DoesNotIgnite_AndBoilsTheWaterOff()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            HitOutcome o = Hit(ref s, Element.Fire);
            Assert.IsTrue(o.SteamPuff);
            Assert.AreEqual(ReactionId.None, o.Reaction);
            Assert.IsFalse(s.Has(StatusFlags.Burning));
            Assert.IsFalse(s.Has(StatusFlags.Wet));
        }

        [Test]
        public void Frost_OnBurning_PutsTheFireOutWithoutChilling()
        {
            var s = new ElementState();
            Hit(ref s, Element.Fire);
            HitOutcome o = Hit(ref s, Element.Frost);
            Assert.IsTrue(o.Extinguished);
            Assert.IsFalse(s.Has(StatusFlags.Burning));
            Assert.IsFalse(s.Has(StatusFlags.Chilled));
        }

        [Test]
        public void IceAuraFrost_NeverPutsOutFire_AndDoesNotChillABurningEnemy()
        {
            var s = new ElementState();
            Hit(ref s, Element.Fire);
            HitOutcome o = Hit(ref s, Element.Frost, traits: HitTraits.NoExtinguish);
            Assert.IsFalse(o.Extinguished);
            Assert.IsTrue(s.Has(StatusFlags.Burning));
            Assert.IsFalse(s.Has(StatusFlags.Chilled));
        }

        [Test]
        public void Fire_OnChilled_ThawsAndSetsAlight()
        {
            var s = new ElementState();
            Hit(ref s, Element.Frost);
            Assert.IsTrue(s.Has(StatusFlags.Chilled));
            Hit(ref s, Element.Fire);
            Assert.IsFalse(s.Has(StatusFlags.Chilled));
            Assert.IsTrue(s.Has(StatusFlags.Burning));
        }

        [Test]
        public void Poison_KeepsTheStrongestDps_AndTicksItPerSecond()
        {
            var s = new ElementState();
            Hit(ref s, Element.Poison, statusDps: 25f);
            Advance(ref s, 0.5f, out _, out _);
            Hit(ref s, Element.Poison, statusDps: 10f);
            Assert.AreEqual(25f, s.PoisonedDps, 0.001f, "A weaker poisoning refreshes the time, not the strength");
            Assert.AreEqual(cfg.poisonedDuration, s.PoisonedTime, 0.001f);

            Advance(ref s, 1f, out int burn, out int poison);
            Assert.AreEqual(0, burn);
            Assert.AreEqual(25, poison, "2 ticks of 12.5");
        }

        [Test]
        public void Tar_Slows_AndTheStrongestSlowWins()
        {
            var s = new ElementState();
            Hit(ref s, Element.Tar);
            Assert.AreEqual(1f - cfg.tarredSlow, ElementRules.SpeedFactor(in s, EnemyClass.Normal, cfg), 0.001f);
            Hit(ref s, Element.Frost);
            Assert.AreEqual(1f - cfg.chilledSlow, ElementRules.SpeedFactor(in s, EnemyClass.Normal, cfg), 0.001f,
                "Chill 35% and tar 30% do not stack");
        }

        [Test]
        public void DamageOverTime_DropsExtraTicksAfterAFrameHitch()
        {
            var s = new ElementState();
            Hit(ref s, Element.Fire, statusDps: 20f);
            StatusTick tick = ElementRules.Tick(ref s, 5f, EnemyClass.Normal, cfg, rc);
            Assert.AreEqual(10, tick.BurnDamage, "One tick, not ten at once");
            Assert.IsFalse(s.Has(StatusFlags.Burning));
        }

        [Test]
        public void State_GoesInactive_OnceEverythingExpires()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            Hit(ref s, Element.Frost, SourceB);
            Assert.IsTrue(s.Active);
            Advance(ref s, 8f, out _, out _);
            Assert.AreEqual(StatusFlags.None, s.Flags);
            Assert.IsFalse(s.Active, "Frozen → immunity → nothing left to tick");
        }

        // ---------------------------------------------------------------- rules of real time

        [Test]
        public void SameElement_WithinTheApplyInterval_OnlyDamagePasses()
        {
            var s = new ElementState();
            Hit(ref s, Element.Frost, SourceA);
            HitOutcome o = Hit(ref s, Element.Frost, SourceB);
            Assert.IsFalse(o.Applied, "0.35 s per element, from any source");
            Assert.IsFalse(s.Has(StatusFlags.Frozen));

            Advance(ref s, 0.5f, out _, out _);
            o = Hit(ref s, Element.Frost, SourceB);
            Assert.IsTrue(o.Applied);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction);
        }

        [Test]
        public void WetBonus_AppliesToLightningAndFrost_EvenDuringTheApplyInterval()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            HitOutcome fire = Hit(ref s, Element.Fire);
            Assert.AreEqual(1f, fire.DamageMultiplier, 0.001f, "Fire gets no Wet bonus");

            s = new ElementState();
            Hit(ref s, Element.Frost, SourceA);
            Hit(ref s, Element.Water);
            HitOutcome cooled = Hit(ref s, Element.Frost, SourceB);
            Assert.IsFalse(cooled.Applied, "Frost still cooling down");
            Assert.AreEqual(1f + cfg.wetDamageBonus, cooled.DamageMultiplier, 0.001f);
        }

        [Test]
        public void SecondChill_FromTheSameSource_DoesNotFreeze()
        {
            var s = new ElementState();
            Hit(ref s, Element.Frost, SourceA);
            Advance(ref s, 0.5f, out _, out _);
            HitOutcome o = Hit(ref s, Element.Frost, SourceA);
            Assert.AreEqual(ReactionId.None, o.Reaction, "One Ice Aura alone never freezes");
            Assert.IsTrue(s.Has(StatusFlags.Chilled));
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
        }

        [Test]
        public void SecondChill_FromAnotherSource_Freezes_AndSpendsTheChill()
        {
            var s = new ElementState();
            Hit(ref s, Element.Frost, SourceA);
            Advance(ref s, 0.5f, out _, out _);
            HitOutcome o = Hit(ref s, Element.Frost, SourceB);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction);
            Assert.IsTrue(o.Interrupt);
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
            Assert.IsFalse(s.Has(StatusFlags.Chilled));
            Assert.AreEqual(cfg.frozenDuration, s.FrozenTime, 0.001f);
            Assert.IsTrue(ElementRules.IsActionLocked(in s, EnemyClass.Normal));
            Assert.AreEqual(0f, ElementRules.SpeedFactor(in s, EnemyClass.Normal, cfg));
        }

        [Test]
        public void SecondShock_FromAnotherSource_Stuns_AndShockInterrupts()
        {
            var s = new ElementState();
            HitOutcome first = Hit(ref s, Element.Lightning, SourceA);
            Assert.IsTrue(first.Interrupt, "Shock interrupts an attack being prepared");
            Assert.IsTrue(s.Has(StatusFlags.Shocked));

            Advance(ref s, 0.5f, out _, out _);
            HitOutcome same = Hit(ref s, Element.Lightning, SourceA);
            Assert.AreEqual(ReactionId.None, same.Reaction);

            Advance(ref s, 0.5f, out _, out _);
            HitOutcome other = Hit(ref s, Element.Lightning, SourceB);
            Assert.AreEqual(ReactionId.Stun, other.Reaction);
            Assert.IsTrue(s.Has(StatusFlags.Stunned));
            Assert.IsFalse(s.Has(StatusFlags.Shocked), "Stun spends the shock");
            Assert.AreEqual(cfg.stunnedDuration, s.StunnedTime, 0.001f);
        }

        [Test]
        public void Frost_OnWet_FreezesAtOnce_AndSpendsWet()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            HitOutcome o = Hit(ref s, Element.Frost, SourceA);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction, "Wet needs no second source");
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
            Assert.IsFalse(s.Has(StatusFlags.Wet));
            Assert.AreEqual(1f + cfg.wetDamageBonus, o.DamageMultiplier, 0.001f);
        }

        [Test]
        public void Lightning_OnWet_StunsAtOnce_AndSpendsWet()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            HitOutcome o = Hit(ref s, Element.Lightning, SourceA);
            Assert.AreEqual(ReactionId.Stun, o.Reaction);
            Assert.IsTrue(s.Has(StatusFlags.Stunned));
            Assert.IsFalse(s.Has(StatusFlags.Wet));
            Assert.AreEqual(1f + cfg.wetDamageBonus, o.DamageMultiplier, 0.001f);
        }

        [Test]
        public void Surfaces_NeverEscalate_ButKeepTheAbilityAsTheChillSource()
        {
            var s = new ElementState();
            Hit(ref s, Element.Frost, ElementSource.Surface);
            Advance(ref s, 0.5f, out _, out _);
            HitOutcome o = Hit(ref s, Element.Frost, ElementSource.Surface);
            Assert.IsFalse(s.Has(StatusFlags.Frozen), "Ice underfoot alone never freezes");
            Assert.AreEqual(ReactionId.None, o.Reaction);

            s = new ElementState();
            Hit(ref s, Element.Frost, SourceA);
            Advance(ref s, 0.5f, out _, out _);
            Hit(ref s, Element.Frost, ElementSource.Surface);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            Assert.AreEqual(SourceA, s.ChillSource, "The surface does not overwrite the ability's chill");

            Advance(ref s, 0.5f, out _, out _);
            o = Hit(ref s, Element.Frost, SourceB);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction);
        }

        [Test]
        public void Surfaces_StillReactWithWet()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            HitOutcome o = Hit(ref s, Element.Frost, ElementSource.Surface);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction, "Ice freezes the wet");

            s = new ElementState();
            Hit(ref s, Element.Water);
            o = Hit(ref s, Element.Lightning, ElementSource.Surface);
            Assert.AreEqual(ReactionId.Stun, o.Reaction, "Electrified water stuns the wet");
        }

        [Test]
        public void ControlImmunity_StartsWhenTheFreezeEnds_StatusesStillApply()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            Hit(ref s, Element.Frost, SourceA);
            Advance(ref s, 1.75f, out _, out _);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            // The freeze ended at 1.625 s: 2.5 s of immunity, minus the 1/8 s ticks since then.
            Assert.That(s.FreezeImmunity, Is.InRange(2f, cfg.controlImmunity));

            Hit(ref s, Element.Water);
            HitOutcome o = Hit(ref s, Element.Frost, SourceB);
            Assert.AreEqual(ReactionId.None, o.Reaction, "Immune to a new freeze");
            Assert.IsTrue(o.Applied);
            Assert.IsTrue(s.Has(StatusFlags.Chilled), "The chill still lands");
            Assert.IsTrue(s.Has(StatusFlags.Wet));

            Hit(ref s, Element.Lightning, SourceC);
            Assert.IsTrue(s.Has(StatusFlags.Stunned), "Freeze immunity does not block a stun");

            Advance(ref s, 3f, out _, out _);
            Hit(ref s, Element.Water);
            o = Hit(ref s, Element.Frost, SourceA);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction, "Immunity over");
        }

        [Test]
        public void Elites_FreezeShorter_AndStayImmuneLonger()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water, cls: EnemyClass.Elite);
            Hit(ref s, Element.Frost, SourceA, cls: EnemyClass.Elite);
            Assert.AreEqual(cfg.eliteFrozenDuration, s.FrozenTime, 0.001f);
            Advance(ref s, 1f, out _, out _, EnemyClass.Elite);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            Assert.Greater(s.FreezeImmunity, cfg.controlImmunity, "4 s for elites");

            s = new ElementState();
            Hit(ref s, Element.Water, cls: EnemyClass.Elite);
            Hit(ref s, Element.Lightning, SourceA, cls: EnemyClass.Elite);
            Assert.AreEqual(cfg.eliteStunnedDuration, s.StunnedTime, 0.001f);
        }

        [Test]
        public void DoubleFrost_FreezesNormalEnemiesAtOnce_AndOnlyChillsElites()
        {
            var s = new ElementState();
            HitOutcome o = Hit(ref s, Element.Frost, SourceA, traits: HitTraits.DoubleFrost);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction);
            Assert.IsTrue(s.Has(StatusFlags.Frozen));

            s = new ElementState();
            o = Hit(ref s, Element.Frost, SourceA, cls: EnemyClass.Elite, traits: HitTraits.DoubleFrost);
            Assert.AreEqual(ReactionId.None, o.Reaction);
            Assert.IsTrue(s.Has(StatusFlags.Chilled));
        }

        // ---------------------------------------------------------------- reactions

        [Test]
        public void PhysicalHit_ShattersAFrozenEnemy()
        {
            var s = Frozen();
            HitOutcome o = Hit(ref s, Element.None, SourceC);
            Assert.AreEqual(ReactionId.Shatter, o.Reaction);
            Assert.AreEqual(rc.shatterMultiplier, o.DamageMultiplier, 0.001f);
            Assert.AreEqual(1f - 1f / rc.shatterMultiplier, o.ReactionShare, 0.001f, "The extra damage is the reaction's");
            Assert.AreEqual(rc.shatterExecuteBelow, o.ExecuteBelow, 0.001f);
            Assert.AreEqual(rc.shatterShards, o.ShatterShards);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            Assert.AreEqual(cfg.controlImmunity, s.FreezeImmunity, 0.001f);
        }

        [Test]
        public void PhysicalHit_OnAnUnfrozenEnemy_OrFromASurface_DoesNothing()
        {
            var s = new ElementState();
            HitOutcome o = Hit(ref s, Element.None, SourceC);
            Assert.AreEqual(ReactionId.None, o.Reaction);
            Assert.AreEqual(StatusFlags.None, s.Flags);

            s = Frozen();
            o = Hit(ref s, Element.None, ElementSource.Surface);
            Assert.AreEqual(ReactionId.None, o.Reaction, "Ticks are not hits: no Shatter");
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
        }

        [Test]
        public void Fire_OnFrozen_ThermalShock_LeavesTheEnemyWet()
        {
            var s = Frozen();
            HitOutcome o = Hit(ref s, Element.Fire, SourceC);
            Assert.AreEqual(ReactionId.ThermalShock, o.Reaction);
            Assert.AreEqual(1f + rc.thermalShockBonus, o.DamageMultiplier, 0.001f);
            Assert.AreEqual(rc.thermalShockBonus / (1f + rc.thermalShockBonus), o.ReactionShare, 0.001f);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            Assert.IsTrue(s.Has(StatusFlags.Wet));
            Assert.IsFalse(s.Has(StatusFlags.Burning), "The ice turns to water, nothing catches fire");
        }

        [Test]
        public void SurfaceFire_OnFrozen_DoesNotCrackTheIce()
        {
            var s = Frozen();
            HitOutcome o = Hit(ref s, Element.Fire, ElementSource.Surface);
            Assert.AreEqual(ReactionId.None, o.Reaction);
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
        }

        [Test]
        public void Fire_OnTarred_Wildfire_BurnsHarder()
        {
            var plain = new ElementState();
            Hit(ref plain, Element.Fire, statusDps: 20f);
            Advance(ref plain, 1f, out int plainBurn, out _);

            var s = new ElementState();
            Hit(ref s, Element.Tar);
            HitOutcome o = Hit(ref s, Element.Fire, statusDps: 20f);
            Assert.AreEqual(ReactionId.Wildfire, o.Reaction);
            Assert.IsFalse(s.Has(StatusFlags.Tarred), "Wildfire spends the tar");
            Assert.IsTrue(s.BurnFromWildfire);
            Advance(ref s, 1f, out int wildBurn, out _);
            Assert.Greater(rc.wildfireBurnMultiplier, 1f);
            Assert.AreEqual(Mathf.RoundToInt(plainBurn * rc.wildfireBurnMultiplier), wildBurn);
        }

        [Test]
        public void Fire_FromBurningTar_BurnsAsWildfire_WithoutASecondReaction()
        {
            var plain = new ElementState();
            Hit(ref plain, Element.Fire, ElementSource.Surface, statusDps: 20f);
            Advance(ref plain, 1f, out int plainBurn, out _);

            var s = new ElementState();
            HitOutcome o = Hit(ref s, Element.Fire, ElementSource.Surface, statusDps: 20f, traits: HitTraits.Wildfire);
            Assert.AreEqual(ReactionId.None, o.Reaction, "The Wildfire reaction belongs to the puddle, not the enemy");
            Assert.IsTrue(s.BurnFromWildfire);
            Advance(ref s, 1f, out int wildBurn, out _);
            Assert.AreEqual(Mathf.RoundToInt(plainBurn * rc.wildfireBurnMultiplier), wildBurn,
                "One Wildfire multiplier (x3), not the puddle's x2.5 on top");
        }

        [Test]
        public void Tar_OnBurning_FeedsTheFireOnce()
        {
            var s = new ElementState();
            Hit(ref s, Element.Fire);
            Advance(ref s, 1f, out _, out _);
            HitOutcome o = Hit(ref s, Element.Tar);
            Assert.AreEqual(ReactionId.Wildfire, o.Reaction);
            Assert.AreEqual(cfg.burningDuration, s.BurningTime, 0.001f, "Burning refreshed");
            Assert.IsFalse(s.Has(StatusFlags.Tarred));

            Advance(ref s, 0.5f, out _, out _);
            o = Hit(ref s, Element.Tar);
            Assert.AreEqual(ReactionId.None, o.Reaction, "Already a wildfire");
        }

        // ---------------------------------------------------------------- bosses

        [Test]
        public void Bosses_StaggerInsteadOfFreezing_TakeMoreDamage_AndSlowBriefly()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water, cls: EnemyClass.Boss);
            HitOutcome o = Hit(ref s, Element.Frost, SourceA, cls: EnemyClass.Boss);
            Assert.IsTrue(o.Staggered);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            Assert.IsTrue(s.Has(StatusFlags.Staggered));
            Assert.IsFalse(ElementRules.IsActionLocked(in s, EnemyClass.Boss));
            Assert.IsFalse(o.Interrupt, "Bosses keep their attacks");
            Assert.AreEqual(1f + cfg.staggerDamageBonus, ElementRules.DamageTakenMultiplier(in s, cfg), 0.001f);
            Assert.AreEqual(1f - cfg.staggerSlow, ElementRules.SpeedFactor(in s, EnemyClass.Boss, cfg), 0.001f);

            Advance(ref s, 1.25f, out _, out _, EnemyClass.Boss);
            Assert.IsTrue(s.Has(StatusFlags.Staggered));
            Assert.AreEqual(1f, ElementRules.SpeedFactor(in s, EnemyClass.Boss, cfg), 0.001f, "Slow lasts 1 s");
        }

        [Test]
        public void Bosses_StaggerImmunity_StartsWhenTheStaggerEnds()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water, cls: EnemyClass.Boss);
            Hit(ref s, Element.Lightning, SourceA, cls: EnemyClass.Boss);
            Assert.IsTrue(s.Has(StatusFlags.Staggered));

            Advance(ref s, 2.25f, out _, out _, EnemyClass.Boss);
            Assert.IsFalse(s.Has(StatusFlags.Staggered));
            Assert.Greater(s.StaggerImmunity, 0f);

            Hit(ref s, Element.Water, cls: EnemyClass.Boss);
            HitOutcome o = Hit(ref s, Element.Lightning, SourceB, cls: EnemyClass.Boss);
            Assert.IsFalse(o.Staggered);
            Assert.IsTrue(s.Has(StatusFlags.Shocked), "Without a stagger the hit shocks");
            Assert.AreEqual(1f, ElementRules.DamageTakenMultiplier(in s, cfg), 0.001f);
        }

        [Test]
        public void Bosses_CannotBeFrozenOrShattered_AndSlowsAreHalved()
        {
            var s = new ElementState();
            Assert.IsFalse(ElementRules.ForceFreeze(ref s, EnemyClass.Boss, 2f));
            Hit(ref s, Element.Frost, SourceA, cls: EnemyClass.Boss);
            Assert.AreEqual(1f - cfg.chilledSlow * cfg.bossSlowScale, ElementRules.SpeedFactor(in s, EnemyClass.Boss, cfg), 0.001f);

            HitOutcome o = Hit(ref s, Element.None, SourceC, cls: EnemyClass.Boss);
            Assert.AreEqual(ReactionId.None, o.Reaction);
        }

        // ---------------------------------------------------------------- helpers and tables

        [Test]
        public void ForceFreeze_IgnoresImmunity_ForLegacyGlacialShatter()
        {
            var s = Frozen();
            Hit(ref s, Element.None, SourceC);
            Assert.Greater(s.FreezeImmunity, 0f);
            Assert.IsTrue(ElementRules.ForceFreeze(ref s, EnemyClass.Normal, 1f));
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
        }

        [Test]
        public void DominantTint_FollowsTheBriefPriority()
        {
            Assert.AreEqual(StatusFlags.None, ElementRules.DominantTint(StatusFlags.None));
            Assert.AreEqual(StatusFlags.Frozen, ElementRules.DominantTint(StatusFlags.Frozen | StatusFlags.Wet | StatusFlags.Burning));
            Assert.AreEqual(StatusFlags.Stunned, ElementRules.DominantTint(StatusFlags.Stunned | StatusFlags.Burning));
            Assert.AreEqual(StatusFlags.Burning, ElementRules.DominantTint(StatusFlags.Burning | StatusFlags.Poisoned));
            Assert.AreEqual(StatusFlags.Shocked, ElementRules.DominantTint(StatusFlags.Shocked | StatusFlags.Poisoned));
            Assert.AreEqual(StatusFlags.Chilled, ElementRules.DominantTint(StatusFlags.Chilled | StatusFlags.Tarred));
            Assert.AreEqual(StatusFlags.Wet, ElementRules.DominantTint(StatusFlags.Wet));
            Assert.AreEqual(StatusFlags.None, ElementRules.DominantTint(StatusFlags.Blinded | StatusFlags.Staggered));
        }

        [Test]
        public void ReactionBetween_IsSymmetric_AndMatchesTheTable()
        {
            (Element, Element, ReactionId)[] table =
            {
                (Element.Fire, Element.Water, ReactionId.Steam),
                (Element.Fire, Element.Frost, ReactionId.ThermalShock),
                (Element.Fire, Element.Poison, ReactionId.Explosion),
                (Element.Fire, Element.Tar, ReactionId.Wildfire),
                (Element.Water, Element.Frost, ReactionId.Freeze),
                (Element.Water, Element.Lightning, ReactionId.Stun),
                (Element.Frost, Element.Frost, ReactionId.Freeze),
                (Element.Lightning, Element.Lightning, ReactionId.Stun),
                (Element.None, Element.Frost, ReactionId.Shatter),
                (Element.Fire, Element.Fire, ReactionId.None),
                (Element.Poison, Element.Lightning, ReactionId.None),
                (Element.Tar, Element.Water, ReactionId.None),
                (Element.None, Element.None, ReactionId.None),
            };
            foreach (var (a, b, reaction) in table)
            {
                Assert.AreEqual(reaction, ElementRules.ReactionBetween(a, b), $"{a} + {b}");
                Assert.AreEqual(reaction, ElementRules.ReactionBetween(b, a), $"{b} + {a}");
                Assert.AreEqual(reaction != ReactionId.None, ElementRules.Reacts(a, b));
            }
        }

        [Test]
        public void ReactionIds_RoundTrip_AndUseReactionPrefixesForDamageAndText()
        {
            for (int i = 1; i < ReactionIds.Count; i++)
            {
                var reaction = (ReactionId)i;
                string id = ReactionIds.Id(reaction);
                Assert.IsFalse(string.IsNullOrEmpty(id));
                Assert.IsTrue(ReactionIds.TryParse(id, out ReactionId parsed));
                Assert.AreEqual(reaction, parsed);
                Assert.AreEqual("reaction_" + id, ReactionIds.DamageSourceId(reaction));
                Assert.AreEqual("reaction." + id + ".name", ReactionIds.NameKey(reaction));
            }
            Assert.IsFalse(ReactionIds.TryParse("synergy", out _));
            Assert.AreEqual(string.Empty, ReactionIds.Id(ReactionId.None));
        }

        [Test]
        public void ElementSources_AreStablePositive_AndOnlyDifferentHeroSourcesEscalate()
        {
            int fireball = ElementSource.FromId("Fireball");
            Assert.Greater(fireball, 0);
            Assert.AreEqual(fireball, ElementSource.FromId("Fireball"));
            Assert.AreNotEqual(ElementSource.HeroWeapon, ElementSource.HeroUltimate);
            Assert.AreEqual(1, ElementSource.FromId(null));

            Assert.IsTrue(ElementSource.Escalates(SourceA, SourceB));
            Assert.IsFalse(ElementSource.Escalates(SourceA, SourceA));
            Assert.IsFalse(ElementSource.Escalates(SourceA, ElementSource.Surface));
            Assert.IsFalse(ElementSource.Escalates(ElementSource.Surface, SourceA));
            Assert.IsFalse(ElementSource.Escalates(ElementSource.None, SourceA));
            Assert.IsTrue(ElementSource.Escalates(ElementSource.Shatter, SourceA), "Shatter shards count as their own source");
        }

        // ---------------------------------------------------------------- through EnemyBase

        [Test]
        public void Enemy_WetThenFrost_LocksIt_AndAPhysicalHitShattersWithTheReactionShare()
        {
            var bus = new GameEventBus();
            var damaged = new List<EnemyDamagedEvent>();
            bus.Subscribe<EnemyDamagedEvent>(damaged.Add);
            EnemyBase enemy = SpawnEnemy(1000, bus);

            Assert.AreEqual(10, enemy.TakeDamageFrom(10, false, Vector3.zero, element: Element.Water, elementSource: SourceA));
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Wet));
            Assert.AreEqual(10, enemy.TakeDamageFrom(8, false, Vector3.zero, element: Element.Frost, elementSource: SourceB),
                "8 × 1.25 on a wet enemy");
            Assert.IsTrue(enemy.IsFrozen);
            Assert.IsTrue(enemy.IsActionLocked);
            Assert.AreEqual(980, enemy.CurrentHp);
            Assert.AreEqual(StatusFlags.Frozen, ElementRules.DominantTint(enemy.Statuses));

            int share = enemy.TakeDamageFrom(100, false, Vector3.zero, elementSource: SourceC);
            Assert.AreEqual(730, enemy.CurrentHp, "Shatter: 100 × 2.5");
            Assert.AreEqual(100, share, "The caller is credited its own hit, the rest belongs to Shatter");
            Assert.IsFalse(enemy.IsFrozen);
            Assert.IsFalse(enemy.IsActionLocked);
            Assert.IsTrue(damaged.TrueForAll(e => !e.IsStatusDamage));
        }

        [Test]
        public void Enemy_DamageEvent_CarriesTheElementOfTheHit_TicksAndShatter()
        {
            var bus = new GameEventBus();
            var damaged = new List<EnemyDamagedEvent>();
            bus.Subscribe<EnemyDamagedEvent>(damaged.Add);
            EnemyBase enemy = SpawnEnemy(1000, bus);

            enemy.TakeDamageFrom(10, false, Vector3.zero, elementSource: SourceA);
            Assert.AreEqual(Element.None, damaged[^1].Element, "A physical hit stays physical");
            enemy.TakeDamageFrom(100, false, Vector3.zero, element: Element.Fire, elementSource: SourceB);
            Assert.AreEqual(Element.Fire, damaged[^1].Element);
            damaged.Clear();
            for (int i = 0; i < 4; i++) enemy.Tick(0.25f);
            Assert.IsNotEmpty(damaged);
            Assert.IsTrue(damaged.TrueForAll(e => e.IsStatusDamage && e.Element == Element.Fire), "Burning ticks are fire");

            EnemyBase weak = SpawnEnemy(100, bus);
            weak.TakeDamageFrom(10, false, Vector3.zero, element: Element.Water, elementSource: SourceA);
            weak.TakeDamageFrom(8, false, Vector3.zero, element: Element.Frost, elementSource: SourceB);
            damaged.Clear();
            weak.TakeDamageFrom(30, false, Vector3.zero, elementSource: SourceC);
            Assert.IsTrue(weak.IsDead);
            Assert.AreEqual(Element.Frost, damaged[^1].Element, "A Shatter execute is frost");
        }

        [Test]
        public void Enemy_Shatter_ExecutesAWeakenedEnemy()
        {
            var bus = new GameEventBus();
            EnemyBase enemy = SpawnEnemy(100, bus);
            enemy.TakeDamageFrom(10, false, Vector3.zero, element: Element.Water, elementSource: SourceA);
            enemy.TakeDamageFrom(8, false, Vector3.zero, element: Element.Frost, elementSource: SourceB);
            Assert.AreEqual(80, enemy.CurrentHp);

            int share = enemy.TakeDamageFrom(30, false, Vector3.zero, elementSource: SourceC);
            Assert.IsTrue(enemy.IsDead, "75 damage leaves 5 HP (5%), below the 15% execute line");
            Assert.AreEqual(30, share);
        }

        [Test]
        public void Enemy_BurningTicksQuietly_ThroughItsOwnTick()
        {
            var bus = new GameEventBus();
            var damaged = new List<EnemyDamagedEvent>();
            bus.Subscribe<EnemyDamagedEvent>(damaged.Add);
            EnemyBase enemy = SpawnEnemy(1000, bus);

            enemy.TakeDamageFrom(100, false, Vector3.zero, element: Element.Fire, elementSource: SourceA);
            Assert.AreEqual(900, enemy.CurrentHp);
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Burning));
            damaged.Clear();

            // The hit no longer sets the burn: it comes from the element power table (level 1: 2 per second).
            int perTick = Mathf.RoundToInt(ElementPower.Default.BurningPerSecond(ElementOwner.Hero)
                                         * ElementConfig.Default.dotTickInterval);
            for (int i = 0; i < 4; i++) enemy.Tick(0.25f);
            Assert.AreEqual(900 - 2 * perTick, enemy.CurrentHp, "Two ticks of the table burn in 1 s");
            Assert.AreEqual(2, damaged.Count);
            Assert.IsTrue(damaged.TrueForAll(e => e.IsStatusDamage && e.Damage == perTick));

            enemy.TakeDamageFrom(5, false, Vector3.zero, element: Element.Water, elementSource: SourceB);
            Assert.IsFalse(enemy.HasStatus(StatusFlags.Burning), "Water puts it out");
        }

        [Test]
        public void NoteOwner_AStatusOnlyEnemyPuddlesLit_IsTheEnemies_UntilTheHeroFeedsIt()
        {
            // 22.4e: enemy puddles act on enemies; their burning and poison are not the hero's damage.
            var s = new ElementState();
            HitOutcome o = Hit(ref s, Element.Fire, ElementSource.Surface);
            ElementRules.NoteOwner(ref s, in o, Element.Fire, ElementOwner.Enemy);
            Assert.IsTrue(s.BurningFromEnemy, "Lit by an enemy puddle");
            Assert.IsTrue(TickUntilDamage(ref s).BurnFromEnemy, "Its ticks say so");

            Advance(ref s, 0.5f, out _, out _);
            o = Hit(ref s, Element.Fire, SourceA);
            ElementRules.NoteOwner(ref s, in o, Element.Fire, ElementOwner.Hero);
            Assert.IsFalse(s.BurningFromEnemy, "The hero fed it: the hero's");
            Assert.IsFalse(TickUntilDamage(ref s).BurnFromEnemy);

            Advance(ref s, 0.5f, out _, out _);
            o = Hit(ref s, Element.Fire, ElementSource.Surface);
            ElementRules.NoteOwner(ref s, in o, Element.Fire, ElementOwner.Enemy);
            Assert.IsFalse(s.BurningFromEnemy, "Once the hero's, an enemy puddle feeding it does not take it back");

            Hit(ref s, Element.Water, SourceB);
            Assert.IsFalse(s.Has(StatusFlags.Burning));
            o = Hit(ref s, Element.Poison, ElementSource.Surface);
            ElementRules.NoteOwner(ref s, in o, Element.Poison, ElementOwner.Enemy);
            Assert.IsTrue(s.PoisonedFromEnemy, "Poison works the same way");
            Assert.IsTrue(TickUntilDamage(ref s).PoisonFromEnemy);
            Advance(ref s, cfg.poisonedDuration + 0.5f, out _, out _);
            Assert.IsFalse(s.Has(StatusFlags.Poisoned));
            Assert.IsFalse(s.PoisonedFromEnemy, "Forgotten when the poison runs out");

            s = new ElementState(); // dry again

            o = Hit(ref s, Element.Fire, ElementSource.Surface);
            ElementRules.NoteOwner(ref s, in o, Element.Fire, ElementOwner.Enemy);
            Assert.IsTrue(s.BurningFromEnemy);
            Hit(ref s, Element.Water, SourceB);
            Assert.IsFalse(s.BurningFromEnemy, "Forgotten when the fire is put out");
        }

        [Test]
        public void Enemy_ReturnedToThePool_ForgetsItsStatuses()
        {
            var bus = new GameEventBus();
            EnemyBase enemy = SpawnEnemy(1000, bus);
            enemy.TakeDamageFrom(10, false, Vector3.zero, element: Element.Water, elementSource: SourceA);
            enemy.TakeDamageFrom(10, false, Vector3.zero, element: Element.Frost, elementSource: SourceB);
            Assert.IsTrue(enemy.IsFrozen);

            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 1000;
            data.speed = 3f;
            enemy.Initialize(data, null, null, bus, 1f);
            Assert.AreEqual(StatusFlags.None, enemy.Statuses);
            Assert.IsFalse(enemy.IsActionLocked);
            Assert.IsFalse(enemy.ElementStateSnapshot.Active);
            Assert.AreEqual(0f, enemy.ElementStateSnapshot.FreezeImmunity);
            Assert.AreEqual(0f, enemy.ElementStateSnapshot.FrostCooldown);
        }

        [Test]
        public void Elements_HitsTicksAndReactions_AllocateNothingAfterWarmup()
        {
            var bus = new GameEventBus();
            var statistics = new ProjectB.Core.RunStatistics();
            int reactionCount = 0;
            bus.Subscribe<ReactionTriggeredEvent>(_ => reactionCount++);
            using var system = new ElementalSystem(cfg, rc, bus, statistics);
            var enemies = new EnemyBase[8];
            for (int i = 0; i < enemies.Length; i++)
            {
                enemies[i] = SpawnEnemy(1_000_000, bus);
                enemies[i].transform.position = new Vector3(i * 0.8f, 0f, 0f);
                enemies[i].SetElementalSystem(system);
            }
            Physics.SyncTransforms();

            Element[] cycle = { Element.Water, Element.Frost, Element.Fire, Element.Lightning, Element.Poison, Element.Tar, Element.None };
            void Round(int round)
            {
                for (int i = 0; i < enemies.Length; i++)
                {
                    Element element = cycle[(i + round) % cycle.Length];
                    int source = (i + round) % 2 == 0 ? SourceA : SourceB;
                    enemies[i].TakeDamageFrom(40, false, Vector3.zero, isAoE: true, knockbackScale: 0f,
                        element: element, elementSource: source);
                    enemies[i].Tick(0.125f);
                    enemies[i].Tick(0.125f);
                    enemies[i].Tick(0.125f);
                }
            }

            for (int round = 0; round < 28; round++) Round(round);
            Assert.Greater(reactionCount, 0, "The warmup must reach the reaction paths");
            int warmReactions = reactionCount;

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int round = 28; round < 84; round++) Round(round);
            int allocations = GcAllocs.End();

            Assert.Greater(reactionCount, warmReactions, "Reactions keep happening while measured");
            Assert.Greater(system.TotalReactions, 0);
            Assert.AreEqual(0, allocations, "Elemental hits, status ticks and reactions must not allocate");
        }

        // ---------------------------------------------------------------- the hero (22.4c)

        [Test]
        public void Hero_FreezeIsAStrongSlow_WithTheHeroDuration_NotAStop()
        {
            HeroStatusConfig h = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            var s = new ElementState();
            HeroHit(ref s, Element.Water, h);
            HitOutcome o = HeroHit(ref s, Element.Frost, h);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction, "Frost on a wet hero freezes him, as anyone");
            Assert.AreEqual(h.frozenDuration, s.FrozenTime, 0.001f, "The hero's own, shorter freeze");
            Assert.IsFalse(ElementRules.IsActionLocked(in s, EnemyClass.Hero), "The hero is never locked");
            Assert.AreEqual(h.frozenSpeed, ElementRules.SpeedFactor(in s, EnemyClass.Hero, cfg, h), 0.001f);

            HeroAdvance(ref s, h.frozenDuration + 0.125f, h);
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
            Assert.AreEqual(h.controlImmunity, s.FreezeImmunity, 0.3f, "The hero's own immunity after the freeze");
            HeroHit(ref s, Element.Water, h);
            Assert.AreEqual(ReactionId.None, HeroHit(ref s, Element.Frost, h).Reaction, "Immune for controlImmunity");
            HeroAdvance(ref s, h.controlImmunity + 0.25f, h);
            HeroHit(ref s, Element.Water, h);
            Assert.AreEqual(ReactionId.Freeze, HeroHit(ref s, Element.Frost, h).Reaction, "Freezes again afterwards");
        }

        [Test]
        public void Hero_StunIsAStrongSlow_WithTheHeroDuration_AndImmunity()
        {
            HeroStatusConfig h = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            var s = new ElementState();
            HeroHit(ref s, Element.Water, h);
            HitOutcome o = HeroHit(ref s, Element.Lightning, h);
            Assert.AreEqual(ReactionId.Stun, o.Reaction);
            Assert.AreEqual(h.stunnedDuration, s.StunnedTime, 0.001f);
            Assert.IsFalse(ElementRules.IsActionLocked(in s, EnemyClass.Hero));
            Assert.AreEqual(h.stunnedSpeed, ElementRules.SpeedFactor(in s, EnemyClass.Hero, cfg, h), 0.001f);

            HeroAdvance(ref s, h.stunnedDuration + 0.125f, h);
            Assert.IsFalse(s.Has(StatusFlags.Stunned));
            Assert.AreEqual(h.controlImmunity, s.StunImmunity, 0.3f);
        }

        [Test]
        public void Hero_ChillAndTar_SlowAsAnyone_AndTheStrongestSlowWins()
        {
            HeroStatusConfig h = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            var s = new ElementState();
            HeroHit(ref s, Element.Frost, h, ElementSource.Surface);
            Assert.AreEqual(1f - cfg.chilledSlow, ElementRules.SpeedFactor(in s, EnemyClass.Hero, cfg, h), 0.001f);
            HeroHit(ref s, Element.Tar, h, ElementSource.Surface);
            Assert.AreEqual(1f - Mathf.Max(cfg.chilledSlow, cfg.tarredSlow),
                ElementRules.SpeedFactor(in s, EnemyClass.Hero, cfg, h), 0.001f);
        }

        [Test]
        public void Hero_NeverShatters_StaggersSlipsOrIsForceFrozen()
        {
            HeroStatusConfig h = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            var s = new ElementState();
            HeroHit(ref s, Element.Water, h);
            HeroHit(ref s, Element.Frost, h);
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
            HitOutcome physical = HeroHit(ref s, Element.None, h);
            Assert.AreEqual(ReactionId.None, physical.Reaction, "No Shatter on the hero");
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
            Assert.IsFalse(s.Has(StatusFlags.Staggered), "Stagger is the boss reaction");

            var slip = new ElementState();
            Assert.IsFalse(ElementRules.TrySlip(ref slip, EnemyClass.Hero, 1f, cfg));
            Assert.IsFalse(ElementRules.ForceFreeze(ref slip, EnemyClass.Hero, 1f));
            Assert.IsFalse(slip.Has(StatusFlags.Frozen));
        }

        [Test]
        public void Hero_OneEnemySourceNeverEscalates_TheSecondChillFromAnotherAbilityDoes()
        {
            HeroStatusConfig h = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            var s = new ElementState();
            HeroHit(ref s, Element.Frost, h);
            HeroAdvance(ref s, 0.5f, h);
            Assert.AreEqual(ReactionId.None, HeroHit(ref s, Element.Frost, h).Reaction,
                "Every enemy hit carries ElementSource.Enemy: one source, no second chill");
            Assert.IsFalse(s.Has(StatusFlags.Frozen));
        }

        // ---------------------------------------------------------------- plumbing

        private HitOutcome Hit(ref ElementState s, Element element, int source = SourceA, float statusDps = 20f,
            EnemyClass cls = EnemyClass.Normal, HitTraits traits = HitTraits.None)
        {
            return ElementRules.ApplyHit(ref s, element, source, statusDps, cls, traits, cfg, rc);
        }

        private void Advance(ref ElementState s, float seconds, out int burn, out int poison,
            EnemyClass cls = EnemyClass.Normal)
        {
            burn = 0;
            poison = 0;
            // 1/8 s is exact in binary: tick counts do not drift with float error.
            const float step = 0.125f;
            float left = seconds;
            while (left > 0.0001f)
            {
                float dt = Mathf.Min(step, left);
                StatusTick tick = ElementRules.Tick(ref s, dt, cls, cfg, rc);
                burn += tick.BurnDamage;
                poison += tick.PoisonDamage;
                left -= dt;
            }
        }

        /// <summary>Ticks in steps of 1/8 s until a tick deals burning or poison damage.</summary>
        private StatusTick TickUntilDamage(ref ElementState s)
        {
            for (int i = 0; i < 40; i++)
            {
                StatusTick tick = ElementRules.Tick(ref s, 0.125f, EnemyClass.Normal, cfg, rc);
                if (tick.BurnDamage > 0 || tick.PoisonDamage > 0) return tick;
            }
            Assert.Fail("No damage tick in 5 s");
            return default;
        }

        private HitOutcome HeroHit(ref ElementState s, Element element, HeroStatusConfig h, int source = ElementSource.Enemy)
        {
            return ElementRules.ApplyHit(ref s, element, source, 0f, EnemyClass.Hero, HitTraits.None, cfg, rc, h);
        }

        private void HeroAdvance(ref ElementState s, float seconds, HeroStatusConfig h)
        {
            const float step = 0.125f;
            float left = seconds;
            while (left > 0.0001f)
            {
                float dt = Mathf.Min(step, left);
                ElementRules.Tick(ref s, dt, EnemyClass.Hero, cfg, rc, h);
                left -= dt;
            }
        }

        private ElementState Frozen()
        {
            var s = new ElementState();
            Hit(ref s, Element.Water);
            Hit(ref s, Element.Frost, SourceB);
            Assert.IsTrue(s.Has(StatusFlags.Frozen));
            return s;
        }

        private EnemyBase SpawnEnemy(int hp, GameEventBus bus)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.speed = 3f;
            data.contactDamage = 5;
            var go = Track(new GameObject("ElementEnemy"));
            go.layer = 8;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, bus, 1f);
            return enemy;
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
