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
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Visuals;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.4d: quiet status damage on the hero. The damage carries its kind (<see cref="HeroDamageKind"/>) in
    /// <see cref="HeroHealth.OnDamageTaken"/> and <see cref="HeroDamagedEvent"/>; in <see cref="HeroStatusFeedback.Quiet"/>
    /// a Burning, Poisoned or current tick gives no shake, no hit sound, no red vignette and no white flash, while an enemy
    /// hit and the Explosion keep all of it; "no damage" achievements still count status damage. The presenter tints the
    /// model, and plays the catch-fire and frozen/stunned sounds at most once per interval.
    /// </summary>
    public class HeroStatusFeedbackTests
    {
        private const int MaxHp = 200;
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
            public GameEventBus Bus;
            public ElementalSystem System;
            public HeroElementStatus Status;
            public HeroStatusPresenter Presenter;
            public readonly List<HeroDamagedEvent> Damage = new List<HeroDamagedEvent>();
            public readonly List<HeroDamageKind> Kinds = new List<HeroDamageKind>();
        }

        [SetUp]
        public void SetUp()
        {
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

        // ---------------------------------------------------------------- kind of damage

        [Test]
        public void Default_IsQuiet()
        {
            Assert.AreEqual(HeroStatusFeedback.Quiet, heroCfg.statusFeedback, "the author's default");
            Rig r = NewRig();
            Assert.AreEqual(HeroStatusFeedback.Quiet, r.Hero.StatusFeedback, "the run takes the config's mode");
        }

        [Test]
        public void StatusTicks_AreMarkedStatus_EnemyHitsAndTheExplosion_AreHits()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(r, 2f);
            Assert.Greater(r.Damage.Count, 0);
            foreach (HeroDamagedEvent e in r.Damage) Assert.AreEqual(HeroDamageKind.Status, e.Kind, e.SourceId);
            foreach (HeroDamageKind k in r.Kinds) Assert.AreEqual(HeroDamageKind.Status, k);

            r.Damage.Clear();
            r.Kinds.Clear();
            r.Hero.TakeDamage(5, "Slime");
            Assert.AreEqual(HeroDamageKind.Hit, r.Damage[0].Kind, "an enemy bite is a hit");
            Assert.AreEqual(HeroDamageKind.Hit, r.Kinds[0]);

            r.Damage.Clear();
            r.Status.ApplyExplosion();
            Assert.AreEqual(1, r.Damage.Count);
            Assert.AreEqual(HeroDamageKind.Hit, r.Damage[0].Kind, "the Explosion keeps full feedback");
        }

        [Test]
        public void HitFlash_OnlyFromHits_InQuiet_StatusTintStays()
        {
            Rig r = NewRig();
            Renderer body = AddBody(r);
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(r, 1.5f);
            Assert.AreEqual(0f, r.Hero.Look.HitFlash, "a burn tick does not flash the model white");
            Assert.AreEqual(StatusFlags.Burning, r.Hero.Look.Status, "the model burns");
            Assert.IsTrue(body.HasPropertyBlock());

            r.Hero.TakeDamage(5, "Slime");
            Assert.AreEqual(1f, r.Hero.Look.HitFlash, 1e-4f, "a bite flashes");
            Assert.AreEqual(StatusFlags.Burning, r.Hero.Look.Status, "and the tint stays under the flash");

            r.Hero.StatusFeedback = HeroStatusFeedback.Full;
            Advance(r, 0.5f);
            r.Hero.TickInvulnerability(1f);
            Advance(r, 1f);
            Assert.Greater(r.Hero.Look.HitFlash, 0f, "Full: each tick flashes as before");
        }

        [Test]
        public void Quiet_StatusTick_NoShakeNoSoundNoVignette_EnemyHit_HasAll()
        {
            Rig r = NewRig();
            var (vfx, trauma) = NewFeedback(r);
            var vignette = NewVignette(r);

            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(r, 5f);
            Assert.Greater(r.Damage.Count, 5, "five seconds of burning");
            Assert.AreEqual(0, vfx.HeroHitFeedbackCount, "no hit sound, no shake");
            Assert.AreEqual(0f, trauma(), 1e-5f, "the camera stays still");
            Assert.AreEqual(0f, vignette.CurrentAlpha, 1e-5f, "no red vignette");

            r.Hero.TakeDamage(10, "Slime");
            Assert.AreEqual(1, vfx.HeroHitFeedbackCount, "an enemy hit plays the sound and shakes");
            Assert.Greater(trauma(), 0f);
            Assert.Greater(vignette.CurrentAlpha, 0f, "and flashes the vignette");
        }

        [Test]
        public void Full_StatusTick_PlaysLikeAHit_BadgeOnly_IsSilentToo()
        {
            Rig r = NewRig();
            r.Hero.StatusFeedback = HeroStatusFeedback.Full;
            var (vfx, trauma) = NewFeedback(r);
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(r, 2f);
            Assert.Greater(vfx.HeroHitFeedbackCount, 0, "Full: as before 22.4d");
            Assert.Greater(trauma(), 0f);

            Rig b = NewRig();
            b.Hero.StatusFeedback = HeroStatusFeedback.BadgeOnly;
            var (vfxB, traumaB) = NewFeedback(b);
            b.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(b, 2f);
            Assert.AreEqual(0, vfxB.HeroHitFeedbackCount);
            Assert.AreEqual(0f, traumaB(), 1e-5f);
            Assert.AreEqual(0f, b.Hero.Look.HitFlash);
        }

        [Test]
        public void NoDamageAchievements_StillCountStatusDamage()
        {
            Rig r = NewRig();
            var save = new SaveManager(new InMemorySaveStorage());
            var manager = new AchievementManager(save);
            var stats = new RunStatistics();
            var tracker = new AchievementRunTracker(r.Bus, manager, stats, save, null, r.Hero);
            tracker.Start();
            disposables.Add(tracker);
            FieldInfo took = typeof(AchievementRunTracker).GetField("tookDamageThisWave", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(took);
            Assert.IsFalse((bool)took.GetValue(tracker));

            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_poison_test");
            Advance(r, 2f);
            Assert.Greater(r.Damage.Count, 0);
            Assert.IsTrue((bool)took.GetValue(tracker), "a quiet poison tick still breaks a no-damage streak");
        }

        // ---------------------------------------------------------------- presenter

        [Test]
        public void Presenter_TintsTheModel_AndClearsOnDeath()
        {
            Rig r = NewRig();
            AddBody(r);
            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_poison_test");
            Advance(r, 0.5f);
            Assert.AreEqual(StatusFlags.Poisoned, r.Hero.Look.Status);
            Assert.AreEqual(cfg.GetStatusTint(StatusFlags.Poisoned), r.Hero.Look.StatusTint);
            Assert.AreEqual(0f, r.Hero.Look.StatusIce);

            r.Hero.DebugKill();
            Advance(r, Step);
            Assert.AreEqual(StatusFlags.None, r.Hero.Look.Status, "a dead hero is not tinted");
            r.Hero.Revive(); // 3 s of invulnerability, as after a real revive: the puddle is still there
            Advance(r, Step);
            Assert.AreEqual(StatusFlags.None, r.Hero.Look.Status, "revive starts clean");
            Assert.AreEqual(StatusFlags.None, r.Status.Flags, "and without statuses");
        }

        [Test]
        public void Presenter_CatchFireSound_AtMostOncePerInterval()
        {
            Rig r = NewRig();
            Assert.AreEqual(1f, heroCfg.statusSoundInterval, 1e-4f);
            r.System.Surfaces.Create(SurfaceType.Fire, Vector3.zero, 2f, 20f, ElementOwner.Enemy, "enemy_fire_test");
            Advance(r, 0.25f);
            Assert.AreEqual(1, r.Presenter.BurningSounds, "catching fire");
            Advance(r, 3f);
            Assert.AreEqual(1, r.Presenter.BurningSounds, "no loop while it burns");

        }

        [Test]
        public void Presenter_Sounds_ThrottledPerKind()
        {
            Rig r = NewRig();
            HeroStatusPresenter p = r.Presenter;
            p.Present(StatusFlags.Burning, 0.1f);
            Assert.AreEqual(1, p.BurningSounds);
            p.Present(StatusFlags.None, 0.2f);
            p.Present(StatusFlags.Burning, 0.2f);
            Assert.AreEqual(1, p.BurningSounds, "flickering in and out of the fire within a second stays quiet");
            p.Present(StatusFlags.None, 0.5f);
            p.Present(StatusFlags.Burning, 0.2f);
            Assert.AreEqual(2, p.BurningSounds, "a new fire after the interval sounds again");

            p.Present(StatusFlags.Frozen | StatusFlags.Burning, 0.1f);
            Assert.AreEqual(1, p.ControlSounds, "frozen");
            p.Present(StatusFlags.Stunned, 0.1f);
            Assert.AreEqual(1, p.ControlSounds, "a stun right after a freeze stays quiet");
            p.Present(StatusFlags.None, 1f);
            p.Present(StatusFlags.Stunned, 0.1f);
            Assert.AreEqual(2, p.ControlSounds);
            Assert.AreEqual(2, p.BurningSounds, "Burning held through the freeze is not new");
        }

        // ---------------------------------------------------------------- plumbing

        private (VfxFeedbackManager vfx, Func<float> trauma) NewFeedback(Rig r)
        {
            var camGo = Track(new GameObject("FeedbackCamera"));
            camGo.AddComponent<Camera>();
            var controller = camGo.AddComponent<CameraController>();
            var hitFeel = Track(ScriptableObject.CreateInstance<HitFeelConfig>());
            controller.Construct(null, null, null, hitFeel, new HitFeelOptions());
            PropertyInfo traumaProp = typeof(CameraController).GetProperty("Trauma", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(traumaProp);

            var go = Track(new GameObject("Vfx"));
            var vfx = go.AddComponent<VfxFeedbackManager>();
            vfx.Construct(r.Bus, null, controller, r.Hero, null, null, null, null, null, null, hitFeel);
            typeof(VfxFeedbackManager).GetMethod("Subscribe", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(vfx, null);
            return (vfx, () => (float)traumaProp.GetValue(controller));
        }

        private DamageVignetteUI NewVignette(Rig r)
        {
            var go = Track(new GameObject("Vignette", typeof(RectTransform), typeof(UnityEngine.UI.Image)));
            var vignette = go.AddComponent<DamageVignetteUI>();
            vignette.Construct(r.Hero);
            return vignette;
        }

        private Renderer AddBody(Rig r)
        {
            var visuals = new GameObject("Visuals");
            visuals.transform.SetParent(r.Hero.transform, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(visuals.transform, false);
            r.Hero.RefreshRenderers();
            return body.GetComponent<MeshRenderer>();
        }

        private Rig NewRig()
        {
            var r = new Rig { Bus = new GameEventBus(), Stats = new HeroRuntimeStats() };
            r.Bus.Subscribe<HeroDamagedEvent>(r.Damage.Add);

            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = MaxHp;
            heroData.moveSpeed = 6f;
            heroData.passiveValue = 0f;

            var go = Track(new GameObject("FeedbackHero"));
            r.Hero = go.AddComponent<HeroHealth>();
            r.Movement = go.AddComponent<HeroMovement>();
            SetPrivateField(r.Hero, "heroData", heroData);
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            r.Hero.SetRunRulesConfig(rules);
            r.Hero.Construct(r.Stats, r.Bus, null);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Hero, null);
            r.Hero.OnDamageTaken += (_, kind) => r.Kinds.Add(kind);
            SetPrivateField(r.Movement, "heroData", heroData);
            r.Movement.Construct(null, r.Stats, null);
            typeof(HeroMovement).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Movement, null);

            var scaling = new EnemyScaling(new RunScheduleProvider(), new RunClock());
            scaling.PinSeconds(0f);
            var power = new ElementPower(powerTable, rc, r.Stats, null, scaling);
            r.System = new ElementalSystem(cfg, rc, r.Bus, null, r.Stats, null, r.Hero, null, null, power);
            disposables.Insert(0, r.System);
            r.Status = new HeroElementStatus(r.System, r.Hero, r.Movement, r.Stats, heroCfg, null);
            r.Presenter = new HeroStatusPresenter(r.Status, r.System, heroCfg, null);
            return r;
        }

        private static void Advance(Rig r, float seconds)
        {
            float left = seconds;
            while (left > 0.0001f)
            {
                float dt = Mathf.Min(Step, left);
                r.System.TickEnvironment(dt);
                r.Status.Tick(dt);
                r.Presenter.Tick(dt);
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
