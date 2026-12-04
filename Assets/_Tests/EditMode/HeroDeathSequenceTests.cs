using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 20.10e: hero death beat before the Game Over panel.</summary>
    public sealed class HeroDeathSequenceTests
    {
        private const BindingFlags NonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> objects = new();
        private float originalScale;
        private GameEventBus bus;
        private GameManager game;
        private HeroHealth hero;
        private MeshRenderer body;
        private HeroDeathConfig config;
        private HitStopService time;
        private DeathDebrisSystem debris;
        private HeroDeathSequence sequence;
        private CameraController controller;
        private int presentedCount;

        [SetUp]
        public void SetUp()
        {
            originalScale = Time.timeScale;
            Time.timeScale = 1f;
            presentedCount = 0; // NUnit reuses the fixture instance between tests
            bus = new GameEventBus();

            var heroObject = Track(new GameObject("Hero"));
            var visuals = new GameObject("Visuals");
            visuals.transform.SetParent(heroObject.transform, false);
            var model = GameObject.CreatePrimitive(PrimitiveType.Cube);
            model.name = "KnightModel";
            Object.DestroyImmediate(model.GetComponent<Collider>());
            model.transform.SetParent(visuals.transform, false);
            body = model.GetComponent<MeshRenderer>();
            hero = heroObject.AddComponent<HeroHealth>();
            hero.Construct(new HeroRuntimeStats(), bus, null);
            Method<HeroHealth>("Start").Invoke(hero, null);

            game = Track(new GameObject("Game")).AddComponent<GameManager>();
            game.Construct(hero, null, null, null, null, bus);
            Method<GameManager>("Start").Invoke(game, null);
            game.OnGameOverPresented += (_, _) => presentedCount++;

            config = Track(ScriptableObject.CreateInstance<HeroDeathConfig>());
            var hitFeel = Resources.Load<HitFeelConfig>("HitFeelConfig");
            time = new HitStopService(hitFeel, game);
            debris = new DeathDebrisSystem(hitFeel, new HitFeelOptions());

            var camera = Track(new GameObject("Death camera")).AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(new Vector3(0f, 10f, -10f), Quaternion.Euler(45f, 0f, 0f));
            controller = camera.gameObject.AddComponent<CameraController>();
            sequence = new HeroDeathSequence(config, game, hero, time, controller, debris);
        }

        [TearDown]
        public void TearDown()
        {
            sequence?.Dispose();
            debris?.Dispose();
            time?.Dispose();
            bus?.Dispose();
            for (int i = objects.Count - 1; i >= 0; i--) Object.DestroyImmediate(objects[i]);
            objects.Clear();
            Time.timeScale = originalScale;
        }

        [Test]
        public void Death_FiresGameOverAtOnce_ButShowsThePanelAfterTheBeat()
        {
            int gameOverEvents = 0;
            bus.Subscribe<GameOverEvent>(_ => gameOverEvents++);

            Kill();
            Assert.That(game.IsGameOver, Is.True);
            Assert.That(gameOverEvents, Is.EqualTo(1), "save, achievements and telemetry still run at the moment of death");
            Assert.That(presentedCount, Is.Zero);
            Assert.That(game.IsGameOverPresented, Is.False);
            Assert.That(Time.timeScale, Is.Zero, "hit-stop freeze at the killing blow");

            Step(config.hitStopSeconds + 0.05f);
            Assert.That(Time.timeScale, Is.EqualTo(config.slowMotionScale));
            Assert.That(body.enabled, Is.False, "the live model is replaced by the falling proxy");
            Assert.That(sequence.VisibleProxyCount, Is.EqualTo(1));
            Assert.That(controller.DeathFocus, Is.GreaterThan(0f));

            Step(config.shatterSeconds);
            Assert.That(sequence.VisibleProxyCount, Is.Zero, "the hero shattered into voxels");
            Assert.That(presentedCount, Is.Zero);

            Step(config.panelDelaySeconds);
            Assert.That(presentedCount, Is.EqualTo(1));
            Assert.That(game.IsGameOverPresented, Is.True);
            Assert.That(Time.timeScale, Is.Zero, "the world stays frozen under the Game Over panel");

            Step(1f);
            Assert.That(presentedCount, Is.EqualTo(1), "the panel is presented once");
        }

        [Test]
        public void LongFrame_DoesNotSkipTheBeat()
        {
            Kill();
            sequence.Tick(5f); // hitch, background tab or editor pause
            Assert.That(presentedCount, Is.Zero);
            Assert.That(sequence.IsPlaying, Is.True);
        }

        [Test]
        public void SecondDeathEvent_DoesNotRestartTheBeat()
        {
            Kill();
            Step(0.3f);
            Method<GameManager>("HandleHeroDeath").Invoke(game, null);
            Step(config.panelDelaySeconds);
            Assert.That(presentedCount, Is.EqualTo(1));
        }

        [Test]
        public void Revive_RestoresTheHeroModelFrameAndTime()
        {
            Kill();
            Step(config.panelDelaySeconds + 0.1f);
            Assert.That(body.enabled, Is.False);

            game.ReviveHero();
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
            Assert.That(body.enabled, Is.True);
            Assert.That(sequence.IsHoldingDeathFrame, Is.False);
            Assert.That(controller.DeathFocus, Is.Zero);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(hero.IsDead, Is.False);
            Assert.That(hero.IsInvulnerable, Is.True, "revive grants invulnerability");
        }

        [Test]
        public void ScreenShakeOff_KeepsTheCameraStill()
        {
            sequence.Dispose();
            var options = new HitFeelOptions();
            options.SetShakeMode(ScreenShakeMode.Off);
            sequence = new HeroDeathSequence(config, game, hero, time, controller, debris, options: options);

            Kill();
            Step(config.cameraFocusSeconds);
            Assert.That(controller.DeathFocus, Is.Zero);
        }

        [Test]
        public void WithoutASequence_ThePanelAppearsImmediately()
        {
            sequence.Dispose();
            sequence = null;
            Kill();
            Assert.That(presentedCount, Is.EqualTo(1));
        }

        private void Kill() => hero.DebugKill("Test");

        private void Step(float seconds)
        {
            const float frame = 1f / 60f;
            for (float t = 0f; t < seconds; t += frame) sequence?.Tick(frame);
        }

        private T Track<T>(T obj) where T : Object
        {
            objects.Add(obj);
            return obj;
        }

        private static MethodInfo Method<T>(string name) => typeof(T).GetMethod(name, NonPublic);
    }
}
