using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.4c: element statuses on the hero (<see cref="HeroElementStatus"/>) on the shared rules. Damage in health
    /// points × the enemy damage of the run time (Burning 3/s, Poisoned 2/s, current 3 a tick, Explosion 8 at 0:00;
    /// ×2.2 at 15:00), Wildfire ×3, Freeze and Stun as strong slows, water puts fire out, elemental protection cuts
    /// damage and control time, i-frames and armour stay out of it, Aegis blocks, Second Wind saves, no allocations in
    /// the frame. 22.4e: own puddles, clouds and fronts hurt the hero by the same numbers under <c>_self</c> death
    /// causes, while <see cref="ReactionConfig.ownSurfacesHurtHero"/> is on.
    /// </summary>
    public class HeroElementStatusTests
    {
        private const int MaxHp = 200;
        private const float HeroSpeed = 6f;
        private const float Step = 0.125f;

        private ElementConfig cfg;
        private ReactionConfig rc;
        private ElementPowerConfig powerTable;
        private HeroStatusConfig heroCfg;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        private sealed class Rig
        {
            public HeroHealth Hero;
            public HeroMovement Movement;
            public HeroRuntimeStats Stats;
            public RunRulesConfig Rules;
            public GameEventBus Bus;
            public ElementalSystem System;
            public HeroElementStatus Status;
            public EnemyScaling Scaling;
            public readonly List<HeroDamagedEvent> Damage = new List<HeroDamagedEvent>();

            public int Lost => MaxHp - Hero.CurrentHp;

            public int DamageFrom(string source)
            {
                int total = 0;
                for (int i = 0; i < Damage.Count; i++)
                {
                    if (Damage[i].SourceId == source) total += Damage[i].Damage;
                }
                return total;
            }
        }

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets: the numbers below follow the brief.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            powerTable = Track(ScriptableObject.CreateInstance<ElementPowerConfig>());
            heroCfg = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- damage in health points × run time

        [Test]
        public void Numbers_AreHealthPoints_TimesTheEnemyDamageOfTheRunTime()
        {
            Rig start = NewRig(runSeconds: 0f);
            Assert.AreEqual(1f, start.Status.EnemyFactor, 1e-4f, "×1 at 0:00");
            Assert.AreEqual(3f, start.Status.BurningPerSecond, 1e-4f);
            Assert.AreEqual(2f, start.Status.PoisonedPerSecond, 1e-4f);
            Assert.AreEqual(3, start.Status.CurrentPerTick);
            Assert.AreEqual(8, start.Status.ExplosionDamage);

            Rig boss = NewRig(runSeconds: 900f);
            float factor = boss.Scaling.Schedule.EvaluateDamage(900f);
            Assert.AreEqual(2.2f, factor, 0.01f, "Enemy damage at 15:00");
            Assert.AreEqual(factor, boss.Status.EnemyFactor, 1e-4f);
            Assert.AreEqual(3f * factor, boss.Status.BurningPerSecond, 1e-3f, "6.6 a second at 15:00");
            Assert.AreEqual(2f * factor, boss.Status.PoisonedPerSecond, 1e-3f, "4.4 a second at 15:00");
            Assert.AreEqual(Mathf.RoundToInt(3f * factor), boss.Status.CurrentPerTick, "7 a tick at 15:00");
            Assert.AreEqual(Mathf.RoundToInt(8f * factor), boss.Status.ExplosionDamage, "18 at 15:00");
        }

        [Test]
        public void EnemyFire_BurnsThreeASecond_AndTheBurningOutlastsThePuddle()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning), "Enemy fire sets the hero alight at once");

            int before = r.Lost;
            Advance(r, 2f);
            Assert.AreEqual(6, r.Lost - before, 1, "3 a second in the fire");
            Assert.AreEqual(r.Lost, r.DamageFrom("enemy_fire_test"), "The puddle's source is the death cause");

            r.System.Surfaces.Clear();
            int left = r.Lost;
            Advance(r, cfg.burningDuration + 0.5f);
            // The status lasts burningDuration from its last refresh in the fire; damage lands on dotTickInterval
            // ticks, so leaving the fire costs 5-6 more ticks of 1.5: 7-9 at 0:00.
            int after = r.Lost - left;
            float tick = cfg.dotTickInterval * 3f;
            Assert.That(after, Is.InRange(Mathf.FloorToInt(cfg.burningDuration * 3f - tick - 1f), Mathf.CeilToInt(cfg.burningDuration * 3f)),
                "Burning goes on for burningDuration after the fire");
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Burning));
            int burnt = r.Lost;
            Advance(r, 1f);
            Assert.AreEqual(burnt, r.Lost, "Then it is over");
        }

        [Test]
        public void AtFifteenMinutes_TheSameFireBurnsTwoPointTwoTimesAsHard()
        {
            Rig r = NewRig(runSeconds: 900f);
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            int before = r.Lost;
            Advance(r, 4f);
            Assert.AreEqual(4f * r.Status.BurningPerSecond, r.Lost - before, 3.5f, "6.6 a second at 15:00");
            Assert.AreEqual(r.Lost, r.DamageFrom(StatusDamageIds.Burning), "Fire without a source of its own");
        }

        [Test]
        public void EnemyPoison_TwoASecond_ForPoisonedDuration()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 0.3f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Poisoned));
            Advance(r, cfg.poisonedDuration + 1f);
            Assert.AreEqual(cfg.poisonedDuration * 2f, r.Lost, 1f, "2 a second for 4 s");
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Poisoned));
        }

        [Test]
        public void Wildfire_BurnsThreeTimesAsHard_AndArmourDoesNotHelp()
        {
            Rig r = NewRig();
            r.Stats.AddArmor(100f); // halves every bite; element damage ignores it
            r.Status.ApplyElementHit(Element.Tar, 0, null);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Tarred));
            Assert.AreEqual(1f - cfg.tarredSlow, r.Status.SpeedFactor, 1e-4f, "Tarred slows the hero by tarredSlow");

            HitOutcome o = r.Status.ApplyElementHit(Element.Fire, 0, null);
            Assert.AreEqual(ReactionId.Wildfire, o.Reaction, "Fire on a tarred hero is Wildfire");
            int before = r.Lost;
            Advance(r, 2f);
            Assert.AreEqual(2f * 3f * rc.wildfireBurnMultiplier, r.Lost - before, 1f, "9 a second, armour or not");
            Assert.AreEqual(r.Lost, r.DamageFrom(ReactionIds.DamageSourceId(ReactionId.Wildfire)));
        }

        [Test]
        public void WaterAndSteam_PutTheFireOut_AndFireOnAWetHeroIsOnlyAPuff()
        {
            Rig r = NewRig();
            r.Status.ApplyElementHit(Element.Fire, 0, null);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning));
            r.System.Clouds.Create(CloudType.Steam, Vector3.zero, 2f, 5f, ElementOwner.Enemy);
            Advance(r, 0.25f);
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Burning), "Enemy steam puts the hero's fire out");
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Wet), "Steam wets the hero");
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Blinded), "The hero is never Blinded");

            r.System.Clouds.Clear();
            Advance(r, 0.5f);
            HitOutcome o = r.Status.ApplyElementHit(Element.Fire, 0, null);
            Assert.IsTrue(o.SteamPuff, "Fire on a wet hero boils the water off");
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Burning));

            Advance(r, 0.5f);
            r.Status.ApplyElementHit(Element.Fire, 0, null);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning));
            Advance(r, 0.5f);
            r.Status.ApplyElementHit(Element.Water, 0, null);
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Burning), "Water puts it out");
        }

        // ---------------------------------------------------------------- slows instead of stops

        [Test]
        public void EnemyIceChills_AndEnemyTarSticks_SlowingTheHero()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Ice, Vector3.zero, 2f, 3.5f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Chilled), "Enemy ice chills at once");
            Assert.AreEqual(1f - cfg.chilledSlow, r.Status.SpeedFactor, 1e-4f, "0.65 on enemy ice");
            Assert.AreEqual(HeroSpeed * (1f - cfg.chilledSlow), r.Movement.EffectiveMoveSpeed, 1e-3f);
            Assert.AreEqual(0, r.Lost, "Ice does not hurt");

            r.System.Surfaces.Clear();
            Advance(r, cfg.chilledDuration + 0.25f);
            Assert.AreEqual(1f, r.Status.SpeedFactor, "The chill runs out");
            Assert.AreEqual(HeroSpeed, r.Movement.EffectiveMoveSpeed, 1e-3f);

            r.System.Surfaces.Create(SurfaceType.Tar, Vector3.zero, 2f, 6f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            Assert.AreEqual(1f - cfg.tarredSlow, r.Status.SpeedFactor, 1e-4f, "0.7 in enemy tar");
        }

        [Test]
        public void FreezingAWetHero_IsAStrongSlow_WithImmunityAfterwards()
        {
            Rig r = NewRig();
            r.Status.ApplyElementHit(Element.Water, 0, null);
            HitOutcome o = r.Status.ApplyElementHit(Element.Frost, 0, null);
            Assert.AreEqual(ReactionId.Freeze, o.Reaction);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Frozen));
            Assert.AreEqual(heroCfg.frozenDuration, r.Status.State.FrozenTime, 1e-4f);
            Assert.AreEqual(heroCfg.frozenSpeed, r.Status.SpeedFactor, 1e-4f, "Frozen: ×0.3, not a stop");
            Assert.Greater(r.Movement.EffectiveMoveSpeed, 0f, "The hero keeps moving");

            Advance(r, heroCfg.frozenDuration + Step);
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Frozen));
            Assert.AreEqual(heroCfg.controlImmunity, r.Status.State.FreezeImmunity, 2f * Step + 1e-3f);
            Assert.AreEqual(1f, r.Status.SpeedFactor);

            r.Status.ApplyElementHit(Element.Water, 0, null);
            Advance(r, 0.5f);
            r.Status.ApplyElementHit(Element.Frost, 0, null);
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Frozen), "Immune for controlImmunity");
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Chilled), "Only chilled meanwhile");
        }

        [Test]
        public void LightningOnAWetHero_StunIsAStrongSlow_AndADryHeroIsOnlyShocked()
        {
            Rig r = NewRig();
            r.Status.ApplyElementHit(Element.Lightning, 0, null);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Shocked), "A dry hero is only Shocked");
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Stunned));
            Assert.AreEqual(1f, r.Status.SpeedFactor);
            Advance(r, 0.5f);
            r.Status.ApplyElementHit(Element.Lightning, 0, null);
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Stunned), "Every enemy source is one source: no escalation");

            r.Status.ApplyElementHit(Element.Water, 0, null);
            Advance(r, 0.5f);
            HitOutcome o = r.Status.ApplyElementHit(Element.Lightning, 0, null);
            Assert.AreEqual(ReactionId.Stun, o.Reaction);
            Assert.AreEqual(heroCfg.stunnedDuration, r.Status.State.StunnedTime, 1e-4f);
            Assert.AreEqual(heroCfg.stunnedSpeed, r.Status.SpeedFactor, 1e-4f, "Stunned: ×0.4, not a stop");
        }

        [Test]
        public void EnemyCurrent_StunsTheHeroOnce_AndJoltsThreeEveryTick()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.ElectrifiedWater, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Stunned), "Wet + lightning at once");
            Assert.AreEqual(3, r.DamageFrom(HeroElementStatus.CurrentSourceId), "One jolt on stepping in");

            Advance(r, 1.9375f); // 2 s in all: ticks at 0, 0.5, 1.0, 1.5 (polled every 0.15 s)
            int ticks = r.DamageFrom(HeroElementStatus.CurrentSourceId) / 3;
            Assert.AreEqual(0, r.DamageFrom(HeroElementStatus.CurrentSourceId) % 3, "3 a tick");
            Assert.That(ticks, Is.InRange(4, 5), "One jolt every surfaceTickInterval");
        }

        // ---------------------------------------------------------------- explosions

        [Test]
        public void EnemyExplosion_HitsTheHeroOncePerFront_ForEight_AndSetsItAlight()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Poison, new Vector3(0.6f, 0f, 0f), 1.4f, 10f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Poisoned), "The hero stands in the enemy poison");

            r.System.Surfaces.Touch(Element.Fire, new Vector3(1.5f, 0f, 0f), 0.6f, ElementOwner.Enemy);
            Advance(r, 1f);
            Assert.AreEqual(1, r.System.Surfaces.ExplosionsTotal);
            Assert.AreEqual(8, r.DamageFrom(ReactionIds.DamageSourceId(ReactionId.Explosion)), "8 once, however many cells blew up");
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning), "The blast sets the hero alight");
        }

        // ---------------------------------------------------------------- protection and defences

        [Test]
        public void ElementalProtection_CutsDamageAndControlTime()
        {
            Rig r = NewRig();
            Assert.AreEqual(0f, r.Stats.ElementalProtection, "No protection until the star (22.4g)");
            Assert.AreEqual(1f, r.Status.TakenMultiplier);

            r.Stats.SetElementalProtection(0.5f);
            Assert.AreEqual(1.5f, r.Status.BurningPerSecond, 1e-4f);
            Assert.AreEqual(1f, r.Status.PoisonedPerSecond, 1e-4f);
            Assert.AreEqual(2, r.Status.CurrentPerTick, "1.5 rounds to 2");
            Assert.AreEqual(4, r.Status.ExplosionDamage, "Half of 8");

            r.Status.ApplyElementHit(Element.Water, 0, null);
            r.Status.ApplyElementHit(Element.Frost, 0, null);
            Assert.AreEqual(heroCfg.frozenDuration * 0.5f, r.Status.State.FrozenTime, 1e-4f, "Half the freeze");
            Assert.AreEqual(heroCfg.frozenSpeed, r.Status.SpeedFactor, 1e-4f, "The slow itself is as strong");

            r.Status.ClearStatuses();
            r.Status.ApplyElementHit(Element.Fire, 0, null);
            int before = r.Lost;
            Advance(r, 2f);
            Assert.AreEqual(3, r.Lost - before, 1, "1.5 a second");
        }

        /// <summary>
        /// Plan 22.4g: the Constellation star "Elemental Protection" at its last level (5 × 10 %) halves the fire
        /// under the hero — Burning 1.5 a second instead of 3 — through the run stats, not a hand-set share.
        /// </summary>
        [Test]
        public void ProtectionStar_FiveLevels_HalveTheBurningUnderTheHero()
        {
            var tree = ConstellationTestUtil.Tree(created,
                ConstellationTestUtil.Leveled(created, "def_elements", TalentEffectType.ElementProtectionPercent, 10f, maxLevel: 5));
            var save = new ProjectB.Meta.SaveManager(new ProjectB.Meta.InMemorySaveStorage());
            disposables.Add(save);
            var talents = new ProjectB.Meta.TalentTreeManager(save, tree, null);
            disposables.Add(talents);
            save.SetTalentLevel("def_elements", 5, saveImmediately: false);

            Rig plain = NewRig();
            Rig shielded = NewRig(stats: new HeroRuntimeStats(null, talents));
            Assert.AreEqual(0.5f, shielded.Stats.ElementalProtection, 1e-5f, "5 levels × 10 %");
            Assert.AreEqual(3f, plain.Status.BurningPerSecond, 1e-4f);
            Assert.AreEqual(1.5f, shielded.Status.BurningPerSecond, 1e-4f, "−50 % Burning");

            plain.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy);
            shielded.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy);
            Advance(plain, 0.0625f);
            Advance(shielded, 0.0625f);
            int plainBefore = plain.Lost, shieldedBefore = shielded.Lost;
            Advance(plain, 4f);
            Advance(shielded, 4f);
            Assert.AreEqual(12, plain.Lost - plainBefore, 1, "3 a second in the fire without the star");
            Assert.AreEqual(6, shielded.Lost - shieldedBefore, 1, "1.5 a second with 5 levels of the star");
        }

        [Test]
        public void CodexFigures_InARun_AreWhatTheHeroTakes_AtTheStart_At15Minutes_AndWithProtection()
        {
            // 22.4b: the reaction codex in the pause reads the hero's own numbers, so it shows the damage he takes.
            Rig start = NewRig(0f);
            ProjectB.UI.ReactionCodexFigures atStart = ProjectB.UI.ReactionCodexFigures.InRun(start.System.Power,
                start.Status, start.Scaling);
            Assert.IsTrue(atStart.Live);
            Assert.AreEqual(0f, atStart.RunSeconds, 1e-4f);
            Assert.AreEqual(3f, atStart.HeroBurningPerSecond, 1e-4f, "Burning 3 a second at 0:00");
            Assert.AreEqual(2f, atStart.HeroPoisonedPerSecond, 1e-4f);
            Assert.AreEqual(3, atStart.HeroCurrentPerTick);
            Assert.AreEqual(8, atStart.HeroExplosionDamage);
            Assert.AreEqual(0f, atStart.HeroProtection, 1e-4f);
            Assert.IsTrue(atStart.OwnPuddlesHurtHero, "Own puddles hurt the hero by default (22.4e)");
            Assert.AreEqual(900f, atStart.BossSeconds, 1e-3f, "The boss of the forest at 15:00");
            Assert.AreEqual(2.2f, atStart.EnemyFactorAtBoss, 0.01f);

            Rig late = NewRig(900f);
            late.Stats.SetElementalProtection(0.3f);
            late.System.OwnSurfacesHurtHero = false;
            ProjectB.UI.ReactionCodexFigures shielded = ProjectB.UI.ReactionCodexFigures.InRun(late.System.Power,
                late.Status, late.Scaling);
            Assert.AreEqual(900f, shielded.RunSeconds, 1e-3f);
            Assert.AreEqual(late.Status.BurningPerSecond, shielded.HeroBurningPerSecond, 1e-4f);
            Assert.AreEqual(late.Status.PoisonedPerSecond, shielded.HeroPoisonedPerSecond, 1e-4f);
            Assert.AreEqual(late.Status.CurrentPerTick, shielded.HeroCurrentPerTick);
            Assert.AreEqual(late.Status.ExplosionDamage, shielded.HeroExplosionDamage);
            Assert.AreEqual(3f * 2.2f * 0.7f, shielded.HeroBurningPerSecond, 0.02f, "×2.2 at 15:00, −30 % protection");
            Assert.AreEqual(0.3f, shielded.HeroProtection, 1e-4f);
            Assert.IsFalse(shielded.OwnPuddlesHurtHero, "The run's switch reaches the codex");
        }

        [Test]
        public void StatusDamage_NeitherStartsNorRespectsIFrames()
        {
            Rig r = NewRig();
            r.Rules.postHitInvulnerabilityDuration = 1f;
            r.Hero.TakeStatusDamage(3, StatusDamageIds.Burning);
            Assert.AreEqual(3, r.Lost);
            Assert.IsFalse(r.Hero.IsPostHitInvulnerable, "Status damage starts no i-frames");

            r.Hero.TakeDamage(10, "bite");
            Assert.IsTrue(r.Hero.IsPostHitInvulnerable);
            r.Hero.TakeStatusDamage(3, StatusDamageIds.Burning);
            Assert.AreEqual(16, r.Lost, "and i-frames of a bite do not block it");
            r.Hero.TakeDamage(10, "bite");
            Assert.AreEqual(16, r.Lost, "Bites still respect them");
        }

        [Test]
        public void Aegis_BlocksNewStatusesAndTheirDamage_TheTimersRunOn()
        {
            Rig r = NewRig();
            r.Status.ApplyElementHit(Element.Fire, 0, null);
            r.Hero.SetInvulnerable(true);
            float burning = r.Status.State.BurningTime;
            Advance(r, 1f);
            Assert.AreEqual(0, r.Lost, "No status damage under Aegis");
            Assert.AreEqual(burning - 1f, r.Status.State.BurningTime, 1e-3f, "The burning keeps counting down");

            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.5f);
            Assert.IsFalse(r.Status.Flags.HasFlag(StatusFlags.Poisoned), "No new status under Aegis");

            r.Hero.SetInvulnerable(false);
            Advance(r, 0.75f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Poisoned), "Lands again when Aegis ends");
        }

        [Test]
        public void SecondWind_SavesTheHeroFromABurningDeath()
        {
            Rig r = NewRig();
            typeof(HeroRuntimeStats).GetProperty(nameof(HeroRuntimeStats.HasSecondWind))
                .SetValue(r.Stats, true);
            r.Hero.TakeStatusDamage(MaxHp - 2, "setup");
            Assert.AreEqual(2, r.Hero.CurrentHp);

            r.Status.ApplyElementHit(Element.Fire, 0, null);
            Advance(r, 2f);
            Assert.IsFalse(r.Hero.IsDead, "Second Wind triggers on status damage too");
            Assert.IsTrue(r.Hero.SecondWindUsed);
            Assert.AreEqual(Mathf.RoundToInt(MaxHp * r.Hero.SecondWindHpPercent), r.Hero.CurrentHp,
                "The revive invulnerability holds the burning off");
        }

        [Test]
        public void DeadHero_LosesItsStatuses()
        {
            Rig r = NewRig();
            r.Status.ApplyElementHit(Element.Tar, 0, null);
            r.Status.ApplyElementHit(Element.Poison, 0, null);
            Assert.Less(r.Status.SpeedFactor, 1f);
            r.Hero.DebugKill("test");
            Advance(r, Step);
            Assert.AreEqual(StatusFlags.None, r.Status.Flags);
            Assert.AreEqual(1f, r.Movement.StatusSpeedFactor);
        }

        // ---------------------------------------------------------------- who hurts the hero

        [Test]
        public void OwnFire_BurnsTheHeroThreeASecond_AsOwnFire()
        {
            Rig r = NewRig();
            Assert.IsTrue(r.Status.Hurts(ElementOwner.Hero), "22.4e: own puddles hurt the hero by default");
            Assert.IsTrue(r.Status.Hurts(ElementOwner.Enemy));
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Hero, "fireball");
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning), "Own fire sets the hero alight at once");

            int before = r.Lost;
            Advance(r, 2f);
            Assert.AreEqual(6, r.Lost - before, 1, "3 a second, the same as enemy fire");
            Assert.AreEqual(r.Lost, r.DamageFrom(HeroElementStatus.BurningSelfSourceId), "Death cause: own fire");
            Assert.AreEqual(0, r.DamageFrom("fireball"), "The ability that made the puddle is not a death cause");
        }

        [Test]
        public void OwnPoison_TwoASecond_AsOwnPoison()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 0.3f, ElementOwner.Hero, "poison_flask");
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Poisoned));
            Advance(r, cfg.poisonedDuration + 1f);
            Assert.AreEqual(cfg.poisonedDuration * 2f, r.Lost, 1f, "2 a second for 4 s");
            Assert.AreEqual(r.Lost, r.DamageFrom(HeroElementStatus.PoisonedSelfSourceId));
        }

        [Test]
        public void OwnCurrent_StunsTheHero_AndJoltsThreeATick_AsOwnCurrent()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.ElectrifiedWater, Vector3.zero, 2f, 10f, ElementOwner.Hero, "rain_cloud");
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Stunned), "Wet + lightning at once");
            Assert.AreEqual(3, r.DamageFrom(HeroElementStatus.CurrentSelfSourceId), "One jolt on stepping in");
            Assert.AreEqual(0, r.DamageFrom(HeroElementStatus.CurrentSourceId));

            r.System.Surfaces.Clear();
            r.System.Clouds.Create(CloudType.ElectrifiedSteam, Vector3.zero, 2f, 10f, ElementOwner.Hero);
            Advance(r, 1f);
            Assert.Greater(r.DamageFrom(HeroElementStatus.CurrentSelfSourceId), 3, "Own steam under current jolts too");
        }

        [Test]
        public void OwnExplosion_HitsTheHeroOncePerFront_ForEight_AsOwnExplosion()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Poison, new Vector3(0.6f, 0f, 0f), 1.4f, 10f, ElementOwner.Hero);
            Advance(r, 0.0625f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Poisoned), "The hero stands in his own poison");

            r.System.Surfaces.Touch(Element.Fire, new Vector3(1.5f, 0f, 0f), 0.6f, ElementOwner.Hero);
            Advance(r, 1f);
            Assert.AreEqual(1, r.System.Surfaces.ExplosionsTotal);
            Assert.AreEqual(8, r.DamageFrom(HeroElementStatus.ExplosionSelfSourceId), "8 once, however many cells blew up");
            Assert.AreEqual(0, r.DamageFrom(ReactionIds.DamageSourceId(ReactionId.Explosion)));
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning), "The blast sets the hero alight");
            Assert.Greater(r.DamageFrom(HeroElementStatus.BurningSelfSourceId), 0, "and that fire is his own");
        }

        [Test]
        public void OwnWildfire_BurnsThreeTimesAsHard_AsOwnWildfire()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Tar, Vector3.zero, 2f, 20f, ElementOwner.Hero, "tar_flask");
            Advance(r, 0.25f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Tarred), "Own tar sticks to the hero");

            r.System.Surfaces.Touch(Element.Fire, new Vector3(1f, 0f, 0f), 0.6f, ElementOwner.Hero);
            Advance(r, 2f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning));
            Assert.Greater(r.DamageFrom(HeroElementStatus.WildfireSelfSourceId), 0, "Death cause: own Wildfire");
            Assert.AreEqual(0, r.DamageFrom(ReactionIds.DamageSourceId(ReactionId.Wildfire)));
        }

        [Test]
        public void TheLastOwnerToFeedTheFire_NamesTheDeathCause()
        {
            Rig r = NewRig();
            r.Status.ApplyElementHit(Element.Fire, 0, "shaman");
            Advance(r, 1f);
            int enemy = r.DamageFrom("shaman");
            Assert.Greater(enemy, 0, "An enemy hit lit it: the enemy's burning");

            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 0.5f, ElementOwner.Hero);
            Advance(r, 1f);
            Assert.Greater(r.DamageFrom(HeroElementStatus.BurningSelfSourceId), 0, "Own fire fed it: now his own");
            int own = r.DamageFrom(HeroElementStatus.BurningSelfSourceId);

            r.System.Surfaces.Clear();
            r.Status.ApplyElementHit(Element.Fire, 0, "shaman");
            Advance(r, 1f);
            Assert.Greater(r.DamageFrom("shaman"), enemy, "The enemy fed it again: the enemy's again");
            Assert.AreEqual(own, r.DamageFrom(HeroElementStatus.BurningSelfSourceId));
        }

        [Test]
        public void SwitchedOff_OwnPuddlesCloudsAndExplosions_LeaveTheHeroAlone()
        {
            rc.ownSurfacesHurtHero = false;
            Rig r = NewRig();
            Assert.IsFalse(r.Status.Hurts(ElementOwner.Hero));
            Assert.IsTrue(r.Status.Hurts(ElementOwner.Enemy));
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 10f, ElementOwner.Hero);
            r.System.Surfaces.Create(SurfaceType.Ice, new Vector3(4f, 0f, 0f), 2f, 10f, ElementOwner.Hero);
            r.System.Clouds.Create(CloudType.ElectrifiedSteam, Vector3.zero, 2f, 10f, ElementOwner.Hero);
            r.System.Surfaces.Create(SurfaceType.Poison, new Vector3(0f, 0f, 3f), 2f, 10f, ElementOwner.Hero);
            Advance(r, 2f);
            Assert.Greater(r.System.Surfaces.ExplosionsTotal, 0, "Own fire blew up own poison next to the hero");
            Assert.AreEqual(StatusFlags.None, r.Status.Flags);
            Assert.AreEqual(0, r.Lost);
            Assert.AreEqual(1f, r.Status.SpeedFactor);

            // The DEV menu switch overrides the asset for this run only.
            r.System.OwnSurfacesHurtHero = true;
            Assert.IsTrue(r.Status.Hurts(ElementOwner.Hero));
            Assert.IsFalse(rc.ownSurfacesHurtHero, "The asset is untouched");
            r.System.Surfaces.Clear();
            r.System.Clouds.Clear();
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 10f, ElementOwner.Hero);
            Advance(r, 0.25f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning), "Switched on: own fire under him burns");
        }

        [Test]
        public void Counters_SplitOwnAndEnemyElementDamage_AndCountSlowedTime()
        {
            Rig r = NewRig();
            r.System.OwnSurfacesHurtHero = true;
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 10f, ElementOwner.Hero);
            Advance(r, 2f);
            int own = r.Status.OwnDamageTaken;
            Assert.Greater(own, 0, "Own fire burned the hero");
            Assert.AreEqual(own, r.Status.DamageTaken, "All of it was his own");
            Assert.AreEqual(r.Lost, r.Status.DamageTaken, "The counter is the health he lost");
            Assert.AreEqual(0f, r.Status.SlowedSeconds, "Burning does not slow");

            r.System.Surfaces.Clear();
            r.Status.ClearStatuses();
            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 2f);
            Assert.Greater(r.Status.DamageTaken, own, "Enemy poison adds to the total");
            Assert.AreEqual(own, r.Status.OwnDamageTaken, "…but not to his own share");

            r.System.Surfaces.Clear();
            r.Status.ClearStatuses();
            r.System.Surfaces.Create(SurfaceType.Ice, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 1f);
            Assert.That(r.Status.SlowedSeconds, Is.GreaterThan(0.6f).And.LessThanOrEqualTo(1.01f),
                "Chilled on the ice: the slowed time runs");
        }

        [Test]
        public void ApplyElementHit_SixElements_StatusesAndTheHitThroughArmour()
        {
            var expected = new (Element element, StatusFlags status)[]
            {
                (Element.Fire, StatusFlags.Burning), (Element.Water, StatusFlags.Wet), (Element.Frost, StatusFlags.Chilled),
                (Element.Lightning, StatusFlags.Shocked), (Element.Poison, StatusFlags.Poisoned), (Element.Tar, StatusFlags.Tarred)
            };
            foreach (var (element, status) in expected)
            {
                Rig r = NewRig();
                r.Status.ApplyElementHit(element, 10, "shaman");
                Assert.IsTrue(r.Status.Flags.HasFlag(status), $"{element} → {status}");
                Assert.AreEqual(10, r.DamageFrom("shaman"), $"{element}: the hit itself");
            }

            Rig wet = NewRig();
            wet.Stats.AddArmor(100f);
            wet.Status.ApplyElementHit(Element.Water, 0, null);
            wet.Status.ApplyElementHit(Element.Lightning, 20, "shaman");
            int boosted = Mathf.RoundToInt(20 * (1f + cfg.wetDamageBonus));
            Assert.AreEqual(25, boosted);
            Assert.AreEqual(wet.Stats.CalculateMitigatedDamage(boosted), wet.DamageFrom("shaman"),
                "Wet +25 %, then armour: a hit is still a hit");
            Assert.Less(wet.DamageFrom("shaman"), boosted);
        }

        [Test]
        public void AttractFight_HasNoHeroStatuses()
        {
            var launch = new RunLaunchContext();
            launch.SetAttract();
            Rig r = NewRig(launch: launch);
            Assert.IsFalse(r.Status.Enabled);
            Assert.IsNull(r.System.HeroStatus, "The surfaces never reach for the hero");
            r.System.Surfaces.Create(SurfaceType.Ice, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.5f);
            Assert.AreEqual(StatusFlags.None, r.Status.Flags);
            Assert.AreEqual(1f, r.Movement.StatusSpeedFactor);
        }

        [Test]
        public void PerElementResistance_IsolatesElements_AndHundredPercentGivesImmunity()
        {
            Rig r = NewRig();
            r.Stats.AddElementResistancePercent(Element.Fire, 100f);

            Assert.AreEqual(0f, r.Status.BurningPerSecond, 1e-4f);
            Assert.AreEqual(0, r.Status.ExplosionDamage);
            Assert.AreEqual(2f, r.Status.PoisonedPerSecond, 1e-4f);
            Assert.AreEqual(3, r.Status.CurrentPerTick);

            r.System.Surfaces.Create(SurfaceType.Poison, new Vector3(0.6f, 0f, 0f), 1.4f, 10f, ElementOwner.Enemy);
            Advance(r, 0.0625f);
            r.System.Surfaces.Touch(Element.Fire, new Vector3(1.5f, 0f, 0f), 0.6f, ElementOwner.Enemy);
            Advance(r, 1f);

            Assert.AreEqual(0, r.DamageFrom(ReactionIds.DamageSourceId(ReactionId.Explosion)), "100% fire resist ignores Explosion");
            Assert.AreEqual(0, r.DamageFrom(StatusDamageIds.Burning), "100% fire resist ignores Burning");
            Assert.AreEqual(0, r.Status.HealedTotal, "100% does not heal");
            Assert.IsFalse(r.Hero.IsHitFlashing, "No hit flash at 100%");
            Assert.Greater(r.DamageFrom(StatusDamageIds.Poisoned), 0, "Poison still hurts without poison resist");
        }

        [Test]
        public void ResistanceOverHundredPercent_HealsOnFireWildfireExplosionPoisonAndCurrent_WithoutDamageEvents()
        {
            // Fire at 150%: Burning (3/s -> +1.5/s), Explosion (8 -> +4), Wildfire (9/s -> +4.5/s)
            Rig fire = NewRig();
            fire.Hero.TakeStatusDamage(150, "setup");
            Assert.AreEqual(50, fire.Hero.CurrentHp);
            int damageEventsBefore = fire.Damage.Count;
            var healedEvents = new List<HeroHealedEvent>();
            fire.Bus.Subscribe<HeroHealedEvent>(healedEvents.Add);

            fire.Stats.AddElementResistancePercent(Element.Fire, 150f);
            fire.Stats.AddElementResistancePercent(Element.Poison, 100f); // isolate fire blast + burning from poison ticks
            Assert.AreEqual(-1.5f, fire.Status.SignedBurningPerSecond, 1e-4f);
            Assert.AreEqual(-4, fire.Status.SignedExplosionDamage);

            // Explosion heals 4 HP and sets Burning which heals 1.5 HP/s
            fire.System.Surfaces.Create(SurfaceType.Poison, new Vector3(0.6f, 0f, 0f), 1.4f, 10f, ElementOwner.Enemy);
            Advance(fire, 0.0625f);
            int hpBeforeBlast = fire.Hero.CurrentHp;
            fire.System.Surfaces.Touch(Element.Fire, new Vector3(1.5f, 0f, 0f), 0.6f, ElementOwner.Enemy);
            Advance(fire, 2f);

            Assert.Greater(fire.Hero.CurrentHp, hpBeforeBlast, "Fire explosion and burning heal at 150%");
            Assert.GreaterOrEqual(fire.Status.HealedTotal, 6, "At least 4 from explosion + 2*1.5 from burning");
            Assert.AreEqual(damageEventsBefore, fire.Damage.Count, "Healing emits no HeroDamagedEvent");
            Assert.IsFalse(fire.Hero.IsHitFlashing, "Healing triggers no hit flash");
            Assert.Greater(healedEvents.Count, 0, "Emits HeroHealedEvent");

            // Wildfire heals 3x as fast (4.5 HP/s)
            Rig wildfire = NewRig();
            wildfire.Hero.TakeStatusDamage(150, "setup");
            wildfire.Stats.AddElementResistancePercent(Element.Fire, 150f);
            wildfire.Status.ApplyElementHit(Element.Tar, 0, null);
            wildfire.Status.ApplyElementHit(Element.Fire, 0, null);
            int hpBeforeWildfire = wildfire.Hero.CurrentHp;
            Advance(wildfire, 2f);
            Assert.AreEqual(9, wildfire.Hero.CurrentHp - hpBeforeWildfire, 1, "Wildfire heals 4.5 HP/s at 150% fire resist");

            // Poison at 150%: 2/s -> +1 HP/s
            Rig poison = NewRig();
            poison.Hero.TakeStatusDamage(100, "setup");
            poison.Stats.AddElementResistancePercent(Element.Poison, 150f);
            poison.Status.ApplyElementHit(Element.Poison, 0, null);
            int hpBeforePoison = poison.Hero.CurrentHp;
            Advance(poison, 2f);
            Assert.AreEqual(2, poison.Hero.CurrentHp - hpBeforePoison, 1, "Poison heals 1 HP/s at 150% poison resist");

            // Lightning at 150%: 3/tick -> +1.5 -> rounds to +2 HP/tick
            Rig shock = NewRig();
            shock.Hero.TakeStatusDamage(100, "setup");
            shock.Stats.AddElementResistancePercent(Element.Lightning, 150f);
            shock.System.Surfaces.Create(SurfaceType.ElectrifiedWater, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            int hpBeforeShock = shock.Hero.CurrentHp;
            Advance(shock, 0.0625f);
            Assert.AreEqual(2, shock.Hero.CurrentHp - hpBeforeShock, "150% lightning heals 0.5*3=1.5 -> 2 HP on tick");
        }

        [Test]
        public void ElementalHealing_DoesNotTriggerVignette_Glow_OrBreakNoDamageAchievements()
        {
            Rig r = NewRig();
            r.Hero.TakeStatusDamage(100, "setup");
            r.Stats.AddElementResistancePercent(Element.Fire, 150f);

            var vignette = Track(new GameObject("Vignette")).AddComponent<ProjectB.UI.DamageVignetteUI>();
            vignette.Construct(r.Hero);

            var glowGo = Track(new GameObject("Glow"));
            var glowImg = glowGo.AddComponent<UnityEngine.UI.Image>();
            var glow = glowGo.AddComponent<ProjectB.UI.HeroStatusGlowUI>();
            glow.EditorSetup(glowImg);
            glow.Construct(r.Status, cfg, heroCfg);

            var clock = new RunClock();
            clock.Tick(10f, GameState.Playing);
            using var save = new ProjectB.Meta.SaveManager(new ProjectB.Meta.InMemorySaveStorage());
            var achievements = new ProjectB.Meta.AchievementManager(save);
            var tracker = new AchievementRunTracker(r.Bus, achievements, null, null, null, r.Hero, r.Rules, clock);
            tracker.Start();
            try
            {
                clock.Tick(20f, GameState.Playing);
                Assert.AreEqual(20, tracker.NoDamageSeconds);

                r.Status.ApplyElementHit(Element.Fire, 0, null);
                Advance(r, 1f);
                glow.Tick(ProjectB.UI.HeroStatusGlowUI.FilterDamagingStatuses(r.Status), HeroStatusFeedback.Quiet, 0.5f);

                Assert.AreEqual(0f, vignette.CurrentAlpha, 1e-5f, "Healing triggers no damage vignette");
                Assert.AreEqual(StatusFlags.None, glow.GlowStatus, "Healing fire shows no damaging status edge glow");
                Assert.AreEqual(20, tracker.NoDamageSeconds, "Elemental healing does not break no-damage stretch");
            }
            finally
            {
                tracker.Dispose();
            }
        }

        [Test]
        public void ElementalHealing_StandingInFirePoisonAndLightning_IsZeroGcAfterWarmup()
        {
            Rig r = NewRig();
            r.Stats.AddElementResistancePercent(Element.Fire, 150f);
            r.Stats.AddElementResistancePercent(Element.Poison, 150f);
            r.Stats.AddElementResistancePercent(Element.Lightning, 150f);
            r.Damage.Capacity = 8192;

            void Frame(int frame)
            {
                if (frame % 40 == 0)
                {
                    r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy, "fire");
                    r.System.Surfaces.Create(SurfaceType.Poison, new Vector3(1.2f, 0f, 0f), 1.5f, 1.5f, ElementOwner.Enemy);
                    r.System.Surfaces.Create(SurfaceType.ElectrifiedWater, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy);
                }
                r.System.TickEnvironment(0.05f);
                r.Status.Tick(0.05f);
                if (r.Hero.CurrentHp > MaxHp - 20) r.Hero.TakeStatusDamage(50, "drain");
            }

            for (int frame = 0; frame < 160; frame++) Frame(frame);
            Assert.Greater(r.Status.HealedTotal, 0, "Warmup must enter elemental healing paths");
            int warmHealed = r.Status.HealedTotal;

            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder required");
            GcAllocs.Begin();
            for (int frame = 160; frame < 480; frame++) Frame(frame);
            int allocations = GcAllocs.End();

            Assert.Greater(r.Status.HealedTotal, warmHealed, "Hero keeps healing while measured");
            Assert.AreEqual(0, allocations, "Elemental healing path must not allocate");
        }

        // ---------------------------------------------------------------- frame cost

        [Test]
        public void StandingInEnemyAndOwnPuddles_AllocatesNothingAfterWarmup()
        {
            Rig r = NewRig();
            r.Damage.Capacity = 8192; // the test's own list must not grow while measured
            void Frame(int frame)
            {
                switch (frame % 80)
                {
                    case 0: r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy, "fire"); break;
                    case 10: r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 0.4f, ElementOwner.Hero, "fireball"); break;
                    case 30: r.System.Surfaces.Create(SurfaceType.ElectrifiedWater, Vector3.zero, 2f, 0.4f, ElementOwner.Hero); break;
                    case 20: r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy); break;
                    case 40: r.System.Surfaces.Create(SurfaceType.ElectrifiedWater, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy); break;
                    case 50: r.System.Clouds.Create(CloudType.Steam, Vector3.zero, 2f, 1f, ElementOwner.Enemy); break;
                    case 60: r.System.Surfaces.Create(SurfaceType.Ice, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy); break;
                    case 70: r.System.Surfaces.Create(SurfaceType.Tar, Vector3.zero, 2f, 1.5f, ElementOwner.Enemy); break;
                }
                r.System.TickEnvironment(0.05f);
                r.Status.Tick(0.05f);
                if (r.Hero.CurrentHp < MaxHp / 2) r.Hero.Heal(MaxHp);
            }

            for (int frame = 0; frame < 160; frame++) Frame(frame);
            Assert.Greater(r.Damage.Count, 0, "The warmup must reach the damage paths");
            int warm = r.Damage.Count;

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int frame = 160; frame < 480; frame++) Frame(frame);
            int allocations = GcAllocs.End();

            Assert.Greater(r.Damage.Count, warm, "The hero keeps taking element damage while measured");
            Assert.AreEqual(0, allocations, "Hero statuses, their damage and the ground look-up must not allocate");
        }

        // ---------------------------------------------------------------- plumbing

        private Rig NewRig(float runSeconds = 0f, RunLaunchContext launch = null, HeroRuntimeStats stats = null)
        {
            var r = new Rig { Bus = new GameEventBus(), Stats = stats ?? new HeroRuntimeStats() };
            r.Bus.Subscribe<HeroDamagedEvent>(r.Damage.Add);

            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = MaxHp;
            heroData.moveSpeed = HeroSpeed;
            heroData.passiveValue = 0f; // the default passive is +100% max HP

            var go = Track(new GameObject("StatusHero"));
            r.Hero = go.AddComponent<HeroHealth>();
            r.Movement = go.AddComponent<HeroMovement>();
            SetPrivateField(r.Hero, "heroData", heroData);
            r.Rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            r.Rules.postHitInvulnerabilityDuration = 0f;
            r.Hero.SetRunRulesConfig(r.Rules);
            r.Hero.Construct(r.Stats, r.Bus, null, r.Rules);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Hero, null);
            SetPrivateField(r.Movement, "heroData", heroData);
            r.Movement.Construct(null, r.Stats, null);
            typeof(HeroMovement).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Movement, null);

            r.Scaling = new EnemyScaling(new RunScheduleProvider(), new RunClock());
            r.Scaling.PinSeconds(runSeconds);
            var power = new ElementPower(powerTable, rc, r.Stats, null, r.Scaling);
            r.System = new ElementalSystem(cfg, rc, r.Bus, null, r.Stats, null, r.Hero, null, null, power);
            disposables.Insert(0, r.System);
            r.Status = new HeroElementStatus(r.System, r.Hero, r.Movement, r.Stats, heroCfg, launch);
            return r;
        }

        /// <summary>Surfaces, the hero's statuses and invulnerability timers, in steps of 1/8 s.</summary>
        private static void Advance(Rig r, float seconds)
        {
            float left = seconds;
            while (left > 0.0001f)
            {
                float dt = Mathf.Min(Step, left);
                r.System.TickEnvironment(dt);
                r.Status.Tick(dt);
                r.Hero.TickInvulnerability(dt);
                left -= dt;
            }
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            FieldInfo field = null;
            for (Type type = target.GetType(); type != null && field == null; type = type.BaseType)
                field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"Field {name}");
            field.SetValue(target, value);
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
