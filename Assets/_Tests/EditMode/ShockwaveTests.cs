using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using ShockwaveSource = ProjectB.Data.ShockwaveConfig.ShockwaveSource;

namespace ProjectB.Tests.EditMode
{
    public sealed class ShockwaveTests
    {
        private static readonly int WaveCenterRadiusId = Shader.PropertyToID("_PBShockwaveCenterRadius");
        private static readonly int WaveParamsId = Shader.PropertyToID("_PBShockwaveParams");
        private static readonly int WaveCountId = Shader.PropertyToID("_PBShockwaveCount");
        private static readonly int MaxOffsetId = Shader.PropertyToID("_PBShockwaveMaxOffset");

        private readonly List<Object> tracked = new();
        private ShockwaveConfig config;
        private GameEventBus bus;
        private HitFeelOptions options;
        private Camera camera;
        private CameraController controller;
        private Transform hero;
        private ShockwaveService service;

        [SetUp]
        public void SetUp()
        {
            config = Track(ScriptableObject.CreateInstance<ShockwaveConfig>());
            bus = new GameEventBus();
            options = new HitFeelOptions();

            hero = Track(new GameObject("Hero")).transform;
            var camGo = Track(new GameObject("Camera"));
            camera = camGo.AddComponent<Camera>();
            camera.pixelRect = new Rect(0, 0, 1920, 1080);
            camera.orthographic = false;
            controller = camGo.AddComponent<CameraController>();
            controller.target = hero;
            controller.Construct(null, null, null, null, options);
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 20f, -12f), Quaternion.LookRotation(new Vector3(0f, -20f, 12f)));
        }

        [TearDown]
        public void TearDown()
        {
            service?.Dispose();
            service = null;
            bus?.Dispose();
            Shader.SetGlobalFloat(WaveCountId, 0f);
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();
        }

        [TestCase("Assets/Settings/PC_Renderer.asset")]
        [TestCase("Assets/Settings/Mobile_Renderer.asset")]
        public void RendererHasActiveShockwaveFeatureAndValidShader(string rendererPath)
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            Assert.That(data, Is.Not.Null, rendererPath);

            ExplosionShockwaveFeature feature = null;
            foreach (ScriptableRendererFeature f in data.rendererFeatures)
            {
                if (f is ExplosionShockwaveFeature sw) feature = sw;
            }

            Assert.That(feature, Is.Not.Null, $"{rendererPath}: ExplosionShockwaveFeature missing");
            Assert.That(feature.isActive, Is.True);

            var shader = (Shader)new SerializedObject(feature).FindProperty("shockwaveShader").objectReferenceValue;
            Assert.That(shader, Is.Not.Null, "shockwaveShader reference missing");
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, "ExplosionShockwave shader must compile cleanly");
        }

        [TestCase("Assets/Settings/Web_RPAsset.asset")]
        [TestCase("Assets/Settings/Mobile_RPAsset.asset")]
        public void WebAndMobilePipelinesKeepGlobalOpaqueTextureDisabled(string rpPath)
        {
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpPath);
            Assert.That(asset, Is.Not.Null, rpPath);
            Assert.That(asset.supportsCameraOpaqueTexture, Is.False,
                $"{rpPath} must NOT enable global Opaque Texture");
        }

        [Test]
        public void ShippedConfigsHaveValidShockwaveAndGroundFlashDefaults()
        {
            var shipped = Resources.Load<ShockwaveConfig>(ShockwaveConfig.DEFAULT_RESOURCE_PATH);
            Assert.That(shipped, Is.Not.Null, "Resources/ShockwaveConfig.asset missing");
            Assert.That(shipped.maxConcurrentWaves, Is.InRange(4, ShockwaveConfig.HardMaxActiveWaves));
            Assert.That(shipped.baseDuration, Is.InRange(0.35f, 0.50f));
            Assert.That(shipped.reducedModeScale, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(shipped.maxTotalUvOffset, Is.LessThanOrEqualTo(0.10f), "distortion must stay a punch, not a lens");
            Assert.That(shipped.heroMaskOuterRadius, Is.GreaterThan(shipped.heroMaskInnerRadius));

            var gfx = Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH);
            Assert.That(gfx, Is.Not.Null);
            Assert.That(gfx.waveFlashFraction, Is.GreaterThan(0f));
            Assert.That(gfx.waveFlashBoost, Is.GreaterThan(0f));
        }

        [Test]
        public void ConcurrentLimitCapsWavesMergesNearbyAndRespectsPriorityEviction()
        {
            config.maxConcurrentWaves = 4;
            config.mergeDistance = 1.5f;
            config.mergeWindow = 0.08f;
            service = new ShockwaveService(config, bus, options, controller);

            Assert.IsTrue(service.Spawn(ShockwaveSource.BossImpact, new Vector3(0f, 0f, 0f), 5f));
            // Nearby within mergeDistance & mergeWindow merges instead of taking a slot
            Assert.IsFalse(service.Spawn(ShockwaveSource.Barrel, new Vector3(0.5f, 0f, 0.5f), 4f));
            Assert.AreEqual(1, service.ActiveCount);

            for (int i = 1; i <= 10; i++)
            {
                service.Spawn(ShockwaveSource.SeismicHammer, new Vector3(i * 4f, 0f, 0f), 3f);
            }
            Assert.AreEqual(4, service.ActiveCount, "Active waves must never exceed maxConcurrentWaves");

            // Higher priority wave can replace a lower priority slot when full
            Assert.IsTrue(service.Spawn(ShockwaveSource.BossImpact, new Vector3(-8f, 0f, 0f), 6f));
            Assert.AreEqual(4, service.ActiveCount);

            // Lowest priority wave cannot displace higher-priority waves once all slots are >= priority
            config.maxConcurrentWaves = 2;
            service.Clear();
            Assert.IsTrue(service.Spawn(ShockwaveSource.BossImpact, new Vector3(0f, 0f, 0f), 5f));
            Assert.IsTrue(service.Spawn(ShockwaveSource.BossImpact, new Vector3(6f, 0f, 0f), 5f));
            Assert.IsFalse(service.Spawn(ShockwaveSource.SeismicHammer, new Vector3(-6f, 0f, 0f), 3f));
        }

        [Test]
        public void IdleAndOffscreenWavesUploadZeroAndSkipPass()
        {
            service = new ShockwaveService(config, bus, options, controller);
            Assert.IsFalse(service.HasRenderableWaves);
            Assert.AreEqual(0, service.PrepareAndUpload(camera));

            // Off-screen wave is culled
            Assert.IsFalse(service.Spawn(ShockwaveSource.Barrel, new Vector3(500f, 0f, 500f), 4f));
            Assert.AreEqual(0, service.ActiveCount);

            // On-screen wave uploads, then expires and resets global count to 0
            Assert.IsTrue(service.Spawn(ShockwaveSource.Barrel, Vector3.zero, 4f));
            Assert.IsTrue(service.HasRenderableWaves);
            Assert.AreEqual(1, service.PrepareAndUpload(camera));
            Assert.AreEqual(1f, Shader.GetGlobalFloat(WaveCountId));

            service.Tick(config.baseDuration + 0.5f);
            Assert.AreEqual(0, service.ActiveCount);
            Assert.IsFalse(service.HasRenderableWaves);
            Assert.AreEqual(0f, Shader.GetGlobalFloat(WaveCountId));
        }

        [Test]
        public void HeroMaskIsUploadedAroundHeroWithInnerInsideOuter()
        {
            service = new ShockwaveService(config, bus, options, controller);
            hero.position = new Vector3(0f, 0f, 2f);

            Assert.IsTrue(service.Spawn(ShockwaveSource.HeroUltimate, hero.position, 4f));
            Assert.AreEqual(1, service.PrepareAndUpload(camera));

            Vector4 mask = service.LastHeroMask;
            Vector3 heroVp = camera.WorldToViewportPoint(hero.position + Vector3.up * config.heroMaskHeight);
            Assert.That(mask.x, Is.EqualTo(heroVp.x).Within(1e-4f));
            Assert.That(mask.y, Is.EqualTo(heroVp.y).Within(1e-4f));
            Assert.That(mask.z, Is.GreaterThan(0f), "inner radius must cover the hero");
            Assert.That(mask.w, Is.GreaterThan(mask.z), "outer radius must feather outside the inner one");
            Assert.That(mask.w, Is.LessThan(0.5f), "mask must stay local to the hero");

            controller.target = null;
            service.PrepareAndUpload(camera);
            Assert.AreEqual(Vector4.zero, service.LastHeroMask, "no hero - no mask");
        }

        [Test]
        public void ShakeModeOffDisablesAndReducedHalvesStrength()
        {
            service = new ShockwaveService(config, bus, options, controller);

            options.SetShakeMode(ScreenShakeMode.Full, persist: false);
            Assert.IsTrue(service.Spawn(ShockwaveSource.Barrel, Vector3.zero, 4f));
            Assert.AreEqual(1, service.PrepareAndUpload(camera));
            Vector4[] fullParams = Shader.GetGlobalVectorArray(WaveParamsId);
            float fullStrength = fullParams[0].x;
            float fullMaxOffset = Shader.GetGlobalFloat(MaxOffsetId);

            options.SetShakeMode(ScreenShakeMode.Reduced, persist: false);
            Assert.AreEqual(1, service.PrepareAndUpload(camera));
            Vector4[] reducedParams = Shader.GetGlobalVectorArray(WaveParamsId);
            Assert.That(reducedParams[0].x, Is.EqualTo(fullStrength * config.reducedModeScale).Within(1e-5f));
            Assert.That(Shader.GetGlobalFloat(MaxOffsetId), Is.EqualTo(fullMaxOffset * config.reducedModeScale).Within(1e-5f));

            options.SetShakeMode(ScreenShakeMode.Off, persist: false);
            service.Tick(0.016f);
            Assert.AreEqual(0, service.ActiveCount);
            Assert.IsFalse(service.HasRenderableWaves);
            Assert.IsFalse(service.Spawn(ShockwaveSource.BossImpact, Vector3.zero, 5f));
        }

        [Test]
        public void ExplosionEventsTriggerShockwaves()
        {
            config.maxConcurrentWaves = 8;
            config.mergeWindow = 0f;
            service = new ShockwaveService(config, bus, options, controller);

            bus.Publish(new BarrelExplodedEvent(new Vector3(0f, 0f, 0f), 4f, 3, 0));
            bus.Publish(new EnemyExplodedEvent(new Vector3(3f, 0f, 0f), 2.5f));
            bus.Publish(new BossImpactEvent(new Vector3(-3f, 0f, 0f), 5f, true));
            bus.Publish(new ShieldShockwaveEvent(new Vector3(0f, 0f, 3f), 4.5f));
            bus.Publish(new MeteorImpactEvent(new Vector3(0f, 0f, -3f), 3.5f));
            bus.Publish(new FrostLichNovaEvent(new Vector3(2f, 0f, 2f), 6f, false));
            bus.Publish(new SeismicSlamEvent(new Vector3(-2f, 0f, 2f), 3.5f));
            bus.Publish(new AbilityVfxEvent(AbilityVfxType.SkyfallStrike, new Vector3(2f, 0f, -2f), 3f));

            Assert.AreEqual(8, service.ActiveCount);
            Assert.AreEqual(8, service.PrepareAndUpload(camera));
            Vector4[] centers = Shader.GetGlobalVectorArray(WaveCenterRadiusId);
            Assert.That(centers[0].z, Is.GreaterThan(0f));
        }

        [Test]
        public void HotLoopAllocatesZeroBytes()
        {
            config.mergeWindow = 0.05f;
            config.mergeDistance = 1f;
            service = new ShockwaveService(config, bus, options, controller);

            // Warmup once
            service.Spawn(ShockwaveSource.Barrel, Vector3.zero, 4f);
            service.Tick(0.016f);
            service.PrepareAndUpload(camera);
            service.Clear();

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 600; i++)
            {
                if (i % 30 == 0) service.Spawn(ShockwaveSource.Barrel, Vector3.zero, 4f);
                service.Tick(0.016f);
                service.PrepareAndUpload(camera);
            }
            int allocated = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocated, $"Shockwave hot loop allocated {allocated} times");
        }

        [Test]
        public void CameraFovKickPunchesDecaysAndRespectsShakeMode()
        {
            var updateFovKick = (Action<float>)typeof(CameraController)
                .GetMethod("UpdateFovKick", BindingFlags.Instance | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<float>), controller);

            controller.RefreshForAspect(16f / 9f, force: true);
            float baseFov = camera.fieldOfView;
            Vector3 basePos = camera.transform.position;

            controller.AddFovKick(1.8f, attack: 0.02f, decay: 0.10f, maxAbsDegrees: 2.0f);
            updateFovKick(0.03f);
            Assert.That(camera.fieldOfView, Is.GreaterThan(baseFov + 1.0f));
            Assert.AreEqual(basePos, camera.transform.position);

            for (int i = 0; i < 60; i++) updateFovKick(0.016f);
            Assert.That(camera.fieldOfView, Is.EqualTo(baseFov).Within(0.02f));

            controller.AddFovKick(1.8f, attack: 0.01f, decay: 0.2f, maxAbsDegrees: 2.0f);
            updateFovKick(0.02f);
            options.SetShakeMode(ScreenShakeMode.Off, persist: false);
            updateFovKick(0.016f);
            Assert.That(camera.fieldOfView, Is.EqualTo(baseFov).Within(0.001f));
        }

        [Test]
        public void GroundFxWaveFlashesWhiteAtStartAndCoolsToPaletteRim()
        {
            var gfxConfig = Track(Object.Instantiate(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH)));
            gfxConfig.capacity = 8;
            gfxConfig.waveFlashFraction = 0.25f;
            gfxConfig.waveFlashBoost = 1.0f;
            using var fx = new GroundFxSystem(gfxConfig);
            var props = new MaterialPropertyBlock();

            int handle = fx.SpawnWave(Vector3.zero, 3f, GroundFxPalette.Fire, duration: 0.4f);
            Transform visual = fx.GetVisualTransform(handle);
            var renderer = visual.GetComponent<MeshRenderer>();

            renderer.GetPropertyBlock(props);
            Color startRim = props.GetColor("_RimColor");
            Assert.That(startRim.r, Is.GreaterThan(gfxConfig.fire.Rim.r));
            Assert.That(startRim.b, Is.GreaterThan(gfxConfig.fire.Rim.b * 2f), "leading edge flashes bright white");

            fx.Tick(0.15f);
            renderer.GetPropertyBlock(props);
            Color cooledRim = props.GetColor("_RimColor");
            Assert.That(cooledRim.b, Is.EqualTo(gfxConfig.fire.Rim.b).Within(0.001f));
        }

        private T Track<T>(T obj) where T : Object
        {
            tracked.Add(obj);
            return obj;
        }
    }
}
