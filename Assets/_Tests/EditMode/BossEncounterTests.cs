using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    public sealed class BossEncounterTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> objects = new();
        private float originalScale;
        private GameManager game;
        private GameEventBus bus;
        private HitStopService hitStop;
        private BossEncounterConfig config;
        private BossEncounter encounter;
        private CameraController framing;
        private Camera camera;
        private HeroHealth hero;
        private SecretCompassIndicatorUI compass;
        private Action<float> tick;
        private Action<float> stepFraming;
        private Func<bool> introPlaying;

        [SetUp]
        public void SetUp()
        {
            originalScale = Time.timeScale;
            Time.timeScale = 1f;
            bus = new GameEventBus();
            game = Create(new GameObject("Game")).AddComponent<GameManager>();
            hero = Create(new GameObject("Hero")).AddComponent<HeroHealth>();
            config = Create(ScriptableObject.CreateInstance<BossEncounterConfig>());
            hitStop = new HitStopService(Create(ScriptableObject.CreateInstance<HitFeelConfig>()), game);
            camera = Create(new GameObject("Game camera")).AddComponent<Camera>();
            framing = camera.gameObject.AddComponent<CameraController>();
            framing.target = hero.transform;
            framing.Construct(null, null, null, null, null, config);
            SetAspect(16f / 9f);

            compass = Create(new GameObject("Compass", typeof(RectTransform))).AddComponent<SecretCompassIndicatorUI>();
            compass.Construct(null, hero, framing);
            encounter = new BossEncounter(config, bus, game, framing, hitStop, null, null, compass);
            encounter.Initialize();
            tick = (Action<float>)typeof(BossEncounter).GetMethod("Tick", PrivateInstance).CreateDelegate(typeof(Action<float>), encounter);
            stepFraming = (Action<float>)typeof(CameraController).GetMethod("UpdateBossFraming", PrivateInstance)
                .CreateDelegate(typeof(Action<float>), framing);
            introPlaying = (Func<bool>)typeof(BossEncounter).GetProperty("IsIntroPlaying", PrivateInstance)
                .GetMethod.CreateDelegate(typeof(Func<bool>), encounter);
        }

        [TearDown]
        public void TearDown()
        {
            encounter?.Dispose();
            hitStop?.Dispose();
            bus?.Dispose();
            for (int i = objects.Count - 1; i >= 0; i--) Object.DestroyImmediate(objects[i]);
            objects.Clear();
            Time.timeScale = originalScale;
        }

        [TestCase("normal")]
        [TestCase("pause")]
        [TestCase("level-up")]
        [TestCase("hit-stop")]
        [TestCase("game-over")]
        public void IntroTimeComposesWithGameState(string interruption)
        {
            Spawn(Vector3.forward * 4f);
            tick(0.02f);
            Assert.That(introPlaying(), Is.True);
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
            Assert.That(Time.timeScale, Is.EqualTo(config.slowMotionScale));

            switch (interruption)
            {
                case "pause": Assert.That(game.PauseGame(), Is.True); break;
                case "level-up": Assert.That(game.PauseForLevelUp(), Is.True); break;
                case "hit-stop": Assert.That(hitStop.TryTrigger(0.04f, Vector3.zero, camera), Is.True); break;
                case "game-over":
                    game.Construct(null, null, null, null, null, bus);
                    typeof(GameManager).GetMethod("HandleHeroDeath", PrivateInstance).Invoke(game, null);
                    break;
            }
            if (interruption != "normal") Assert.That(Time.timeScale, Is.Zero);

            tick(config.introDuration + 0.01f);
            if (interruption == "pause" || interruption == "level-up")
            {
                // The modal freezes the intro: it resumes in slow motion after the modal closes.
                Assert.That(introPlaying(), Is.True);
                Assert.That(Time.timeScale, Is.Zero);
                if (interruption == "pause") game.ResumeGame();
                else game.ResumeFromLevelUp();
                Assert.That(Time.timeScale, Is.EqualTo(config.slowMotionScale));
                tick(config.introDuration + 0.01f);
            }
            Assert.That(introPlaying(), Is.False);
            switch (interruption)
            {
                case "hit-stop": Assert.That(Time.timeScale, Is.Zero); hitStop.Cancel(); break;
                case "game-over":
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.GameOver));
                    Assert.That(Time.timeScale, Is.Zero);
                    game.ReviveHero();
                    break;
            }
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [Test]
        public void FastResumePreservesSlowMotionAndRestoresTheSimulationSpeed()
        {
            game.SetGameplaySpeed(2f);
            Spawn(Vector3.forward * 4f);
            tick(0.02f);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(hitStop.TryTrigger(0.04f, Vector3.zero, camera), Is.True);
            game.PauseForLevelUp();
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(hitStop.IsActive, Is.False);
            game.ResumeFromLevelUp();
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            tick(config.introDuration + 0.01f);
            Assert.That(Time.timeScale, Is.EqualTo(2f));
        }

        [Test]
        public void IntroWaitsForEntryAndRunsOncePerRealBoss()
        {
            BossBase mini = Spawn(Vector3.zero, mini: true);
            tick(config.entryTimeout + 0.01f);
            Assert.That(introPlaying(), Is.False);
            mini.Despawn();

            BossBase boss = Spawn(Vector3.right * 100f);
            tick(0.02f);
            Assert.That(introPlaying(), Is.False);
            boss.transform.position = Vector3.forward * 4f;
            tick(0.02f);
            Assert.That(introPlaying(), Is.True);
            tick(config.introDuration + 0.01f);
            bus.Publish(new BossSpawnedEvent(boss.BossId, "Demon Lord", 100, 100, false, boss));
            tick(config.entryTimeout + 0.01f);
            Assert.That(introPlaying(), Is.False);

            boss.Despawn();
            Spawn(Vector3.right * 100f);
            tick(config.entryTimeout + 0.01f);
            Assert.That(introPlaying(), Is.True);
        }

        [Test]
        public void CompassShowsOnlyOffscreenRealBossAndClearsItOnReturnToPool()
        {
            Spawn(Vector3.right * 100f, mini: true);
            compass.RefreshIndicators();
            Assert.That(compass.ActiveVisibleSlotCount, Is.Zero);
            Assert.That(SecretCompassIndicatorUI.GetPoiPriority(CompassPoiType.Boss),
                Is.GreaterThan(SecretCompassIndicatorUI.GetPoiPriority(CompassPoiType.GoldGoblin)));

            var boss = Spawn(Vector3.right * 100f);
            compass.RefreshIndicators();
            Assert.That(compass.GetSlotPoiType(0), Is.EqualTo(CompassPoiType.Boss));
            Assert.That(compass.ActiveVisibleSlotCount, Is.EqualTo(1));
            boss.transform.position = Vector3.forward * 4f;
            compass.RefreshIndicators();
            Assert.That(compass.ActiveVisibleSlotCount, Is.Zero);
            boss.transform.position = Vector3.right * 100f;
            boss.Despawn();
            compass.RefreshIndicators();
            Assert.That(compass.ActiveVisibleSlotCount, Is.Zero);
        }

        [TestCase(9f / 16f)]
        [TestCase(9f / 21f)]
        [TestCase(16f / 9f)]
        [TestCase(21f / 9f)]
        public void PullbackFitsBoundsAndSpawnEnvelopeStaysOutsideView(float aspect)
        {
            SetAspect(aspect);
            float originalSpawnMax = framing.CachedSpawnRadiusMax;
            float originalLeash = framing.CachedLeashSpawnRadiusMax;
            int originalVersion = framing.FrustumCacheVersion;
            var boss = Spawn(Vector3.zero);
            Assert.That(framing.CachedSpawnRadiusMax, Is.GreaterThan(originalSpawnMax));

            var readPullback = typeof(CameraController).GetField("currentPullback", PrivateInstance);
            Bounds bounds = boss.EncounterBounds;
            bounds.Expand(config.framingPadding * 2f);
            // Place the padded box where it needs ten percent more horizontal room.
            float slope = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) * aspect * (1f - 2f * config.viewportPadding);
            float x = (framing.EffectiveOffset.magnitude * 1.1f + Vector3.Dot(camera.transform.forward, bounds.center)
                - Mathf.Abs(camera.transform.forward.y) * bounds.extents.y
                - Mathf.Abs(camera.transform.forward.z) * bounds.extents.z) * slope - bounds.extents.x;
            boss.transform.position = Vector3.right * x;
            for (int i = 0; i < 120; i++) stepFraming(1f / 60f);
            float scale = 1f + (float)readPullback.GetValue(framing);
            Assert.That(scale, Is.EqualTo(1.1f).Within(0.001f));
            camera.transform.position = framing.EffectiveOffset * scale;
            Assert.That(camera.WorldToViewportPoint(boss.EncounterBounds.center).x, Is.InRange(0f, 1f));
            camera.transform.position = framing.EffectiveOffset * (1f + config.maxPullback);
            for (int i = 0; i < 72; i++)
            {
                float angle = i * Mathf.PI * 2f / 72f;
                Vector3 dir = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 point = dir * framing.GetOffscreenSpawnDistance(dir);
                Vector3 vp = camera.WorldToViewportPoint(point);
                Assert.That(vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f, Is.True);
                Assert.That(framing.IsWorldOffsetInsideFrustum(point), Is.False);
            }
            boss.transform.position = Vector3.right * 100f;
            for (int i = 0; i < 120; i++) stepFraming(1f / 60f);
            Assert.That((float)readPullback.GetValue(framing), Is.EqualTo(config.maxPullback).Within(0.001f));
            Assert.That(framing.FrustumCacheVersion, Is.EqualTo(originalVersion + 1));

            boss.Despawn();
            for (int i = 0; i < 180; i++) stepFraming(1f / 60f);
            Assert.That(framing.CachedSpawnRadiusMax, Is.EqualTo(originalSpawnMax));
            Assert.That(framing.CachedLeashSpawnRadiusMax, Is.EqualTo(originalLeash));
            Assert.That(framing.FrustumCacheVersion, Is.EqualTo(originalVersion + 2));
        }

        [Test]
        public void BossPullbackBacksOutFromTheRunFramingAndReturnsToIt()
        {
            var cameraConfig = Create(ScriptableObject.CreateInstance<CameraConfig>());
            framing.Construct(null, null, cameraConfig, null, null, config, new RunClock());
            SetAspect(16f / 9f);
            var updateRunZoom = (Action)typeof(CameraController).GetMethod("UpdateRunZoom", PrivateInstance)
                .CreateDelegate(typeof(Action), framing);
            void Step(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    stepFraming(1f / 60f);
                    updateRunZoom();
                }
            }

            Step(1);
            float runZoom = cameraConfig.EvaluateRunZoom(true);
            Assert.That(runZoom, Is.LessThan(1f));
            Assert.That(framing.RunZoomScale, Is.EqualTo(runZoom));
            float distance = framing.offset.magnitude;
            float BiasFor(float scale) => (framing.DistanceScale * scale - 1f) * distance;

            var boss = Spawn(Vector3.right * 100f);
            Step(120);
            Assert.That(framing.RunZoomScale, Is.EqualTo(runZoom), "the boss fight keeps the run height as its base");
            Assert.That(framing.FogDistanceBias, Is.EqualTo(BiasFor(runZoom * (1f + config.maxPullback))).Within(1e-3f),
                "the pullback backs out from the run height");

            boss.Despawn();
            Step(180);
            Assert.That(framing.FogDistanceBias, Is.EqualTo(BiasFor(runZoom)).Within(1e-3f), "back to the run height");
        }

        [Test]
        public void EncounterFramingAndCompassTicksAllocateNothing()
        {
            config.introDuration = 12f;
            Spawn(Vector3.right * 100f);
            tick(config.entryTimeout + 0.01f);
            for (int i = 0; i < 30; i++) Step();
            Assert.That(GcAllocs.CanCount(), Is.True, "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 600; i++) Step();
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.That(allocations, Is.Zero, $"Encounter, framing and compass ticks allocated {allocations} times");
        }

        [TestCase("PC_Renderer")]
        [TestCase("Mobile_Renderer")]
        public void RendererHasActiveSilhouetteFeature(string rendererName)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/" + rendererName + ".asset");
            var feature = renderer.rendererFeatures.Find(item => item is HeroSilhouetteFeature);
            Assert.That(feature, Is.Not.Null);
            Assert.That(feature.isActive, Is.True);
            var serialized = new SerializedObject(feature);
            Assert.That(serialized.FindProperty("encounterConfig").objectReferenceValue, Is.Not.Null);
            var shader = (Shader)serialized.FindProperty("silhouetteShader").objectReferenceValue;
            Assert.That(shader.isSupported, Is.True);
            Assert.That(shader.passCount, Is.EqualTo(2));
        }

        [Test]
        public void IntroIgnoresTheBossPartHiddenUnderTheTopHud()
        {
            var entered = (Func<Rect, bool>)typeof(BossEncounter).GetMethod("HasEnteredFrame", PrivateInstance)
                .CreateDelegate(typeof(Func<Rect, bool>), encounter);
            float top = config.entryViewportTop;
            // A boss peeking in at the top edge sits under the boss bar: not entered.
            Assert.That(entered(Rect.MinMaxRect(0.4f, top - 0.05f, 0.6f, 1.1f)), Is.False);
            // Mostly below the HUD line: entered.
            Assert.That(entered(Rect.MinMaxRect(0.4f, 0.2f, 0.6f, top + 0.05f)), Is.True);
            // Cut by the side edge below the threshold share: not entered yet.
            Assert.That(entered(Rect.MinMaxRect(0.85f, 0.3f, 1.5f, 0.6f)), Is.False);
        }

        private void Step()
        {
            tick(1f / 60f);
            stepFraming(1f / 60f);
            compass.RefreshIndicators();
        }

        private BossBase Spawn(Vector3 position, bool mini = false)
        {
            var source = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/DemonLordBossData.asset");
            var data = Create(Object.Instantiate(source));
            data.isMiniBoss = mini;
            var go = Create(Object.Instantiate(data.modelPrefab, position, Quaternion.identity));
            var boss = go.GetComponent<BossBase>();
            boss.InitializeBoss(data, hero.transform, null, bus, null, null, null);
            return boss;
        }

        private void SetAspect(float aspect)
        {
            camera.aspect = aspect;
            framing.RefreshForAspect(aspect, force: true);
            camera.transform.SetPositionAndRotation(framing.EffectiveOffset, Quaternion.LookRotation(-framing.offset));
        }

        private T Create<T>(T obj) where T : Object
        {
            objects.Add(obj);
            return obj;
        }
    }
}
