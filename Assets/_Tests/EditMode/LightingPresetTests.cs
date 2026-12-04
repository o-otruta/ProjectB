using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Enemies;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.7.1: lighting presets (D3) and the shared post-processing base.</summary>
    public sealed class LightingPresetTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly List<Object> objects = new();
        private LightingConfig config;
        private LightingPresetService service;
        private Light sun;
        private WaveEventManager events;

        private AmbientMode ambientMode;
        private Color ambientSky, ambientEquator, ambientGround, fogColor;
        private bool fog;
        private FogMode fogMode;
        private float fogStart, fogEnd;

        [SetUp]
        public void SetUp()
        {
            ambientMode = RenderSettings.ambientMode;
            ambientSky = RenderSettings.ambientSkyColor;
            ambientEquator = RenderSettings.ambientEquatorColor;
            ambientGround = RenderSettings.ambientGroundColor;
            fog = RenderSettings.fog;
            fogMode = RenderSettings.fogMode;
            fogColor = RenderSettings.fogColor;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
            ResetSessionPreset();

            config = Resources.Load<LightingConfig>(LightingConfig.ResourcePath);
            var sunObject = Track(new GameObject("Sun"));
            sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            events = Track(new GameObject("Events")).AddComponent<WaveEventManager>();
            events.SetDirectionalLight(sun);
        }

        [TearDown]
        public void TearDown()
        {
            service?.Dispose();
            service = null;
            for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
            ResetSessionPreset();

            RenderSettings.ambientMode = ambientMode;
            RenderSettings.ambientSkyColor = ambientSky;
            RenderSettings.ambientEquatorColor = ambientEquator;
            RenderSettings.ambientGroundColor = ambientGround;
            RenderSettings.fog = fog;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
        }

        [Test]
        public void ConfigHasDayAndDuskPresetsWithGrading()
        {
            Assert.That(config, Is.Not.Null, "Resources/LightingConfig is missing");
            Assert.That(config.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(config.defaultPreset, Is.InRange(0, config.Count - 1));
            var ids = new HashSet<string>();
            foreach (LightingPreset preset in config.presets)
            {
                Assert.That(preset, Is.Not.Null);
                Assert.That(ids.Add(preset.id), Is.True, $"duplicate preset id {preset.id}");
                Assert.That(preset.grading, Is.Not.Null, $"{preset.id}: grading profile missing");
                Assert.That(preset.sunIntensity, Is.GreaterThan(0f));
            }
            Assert.That(ids, Does.Contain("day").And.Contain("dusk"));
            Assert.That(config.Get(config.defaultPreset).id, Is.EqualTo("dusk"), "D3 (04.12.2026): runs start at night");
        }

        [Test]
        public void SharedPostFxUsesNeutralTonemappingAndEmissionOnlyBloom()
        {
            var shared = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/ProjectB_PostFX.asset");
            Assert.That(shared.TryGet(out Tonemapping tone) && tone.active, Is.True);
            Assert.That(tone.mode.overrideState && tone.mode.value == TonemappingMode.Neutral, Is.True);
            Assert.That(shared.TryGet(out Bloom bloom) && bloom.threshold.overrideState, Is.True);
            Assert.That(bloom.threshold.value, Is.GreaterThanOrEqualTo(1.1f), "lit albedo must stay under the bloom threshold");
        }

        [Test]
        public void ApplySetsLightAmbientFogAndGradingVolume()
        {
            service = new LightingPresetService(config, events);
            LightingPreset dusk = Preset("dusk", out int index);
            service.Apply(index);

            Assert.That(service.Current, Is.SameAs(dusk));
            Assert.That(sun.color, Is.EqualTo(dusk.sunColor));
            Assert.That(sun.intensity, Is.EqualTo(dusk.sunIntensity));
            Assert.That(Quaternion.Angle(sun.transform.rotation, Quaternion.Euler(dusk.sunEuler)), Is.LessThan(0.01f));
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight));
            Assert.That(RenderSettings.ambientSkyColor, Is.EqualTo(dusk.ambientSky));
            Assert.That(RenderSettings.fog, Is.EqualTo(dusk.fog));
            Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(dusk.fogEnd));

            Volume grading = GradingVolume();
            Assert.That(grading, Is.Not.Null);
            Assert.That(grading.isGlobal, Is.True);
            Assert.That(grading.priority, Is.EqualTo(config.gradingPriority));
            Assert.That(grading.sharedProfile, Is.SameAs(dusk.grading));

            service.Dispose();
            Assert.That(GradingVolume() == null, Is.True, "grading volume must go with the run scope");
            service = null;
        }

        [Test]
        public void WaveEventsBlendOverThePresetBase()
        {
            service = new LightingPresetService(config, events);
            LightingPreset dusk = Preset("dusk", out int index);
            service.Apply(index);

            Assert.That(typeof(WaveEventManager).GetField("originalLightColor", Private).GetValue(events), Is.EqualTo(dusk.sunColor));
            Assert.That(typeof(WaveEventManager).GetField("originalLightIntensity", Private).GetValue(events), Is.EqualTo(dusk.sunIntensity));
            Assert.That(typeof(WaveEventManager).GetField("originalFogColor", Private).GetValue(events), Is.EqualTo(dusk.fogColor));
        }

        [Test]
        public void CycleWrapsAndHoldsForTheNextRun()
        {
            service = new LightingPresetService(config, events);
            service.Start();
            Assert.That(service.CurrentIndex, Is.EqualTo(config.defaultPreset));
            for (int i = 0; i < config.Count; i++) service.Cycle();
            Assert.That(service.CurrentIndex, Is.EqualTo(config.defaultPreset), "a full cycle returns to the start");
            service.Cycle();
            int chosen = service.CurrentIndex;
            service.Dispose();

            service = new LightingPresetService(config, events);
            service.Start();
            Assert.That(service.CurrentIndex, Is.EqualTo(chosen), "the DEV choice carries into the next run");
        }

        [Test]
        public void ApplyUploadsTheGroundPaletteInLinearSpace()
        {
            service = new LightingPresetService(config, events);
            LightingPreset day = Preset("day", out int index);
            service.Apply(index);
            Color expected = QualitySettings.activeColorSpace == ColorSpace.Linear ? day.groundBase.linear : day.groundBase;
            Color actual = Shader.GetGlobalColor("_GroundBase");
            Assert.That(actual.a, Is.EqualTo(1f), "alpha 1 tells ArenaGround the preset palette is set");
            Assert.That(Vector3.Distance(new Vector3(actual.r, actual.g, actual.b), new Vector3(expected.r, expected.g, expected.b)), Is.LessThan(0.001f));

            Color expectedMoss = QualitySettings.activeColorSpace == ColorSpace.Linear ? day.groundMoss.linear : day.groundMoss;
            Color actualMoss = Shader.GetGlobalColor("_GroundMoss");
            Assert.That(actualMoss.a, Is.EqualTo(1f), "alpha 1 tells ArenaGround the preset moss colour is set");
            Assert.That(Vector3.Distance(new Vector3(actualMoss.r, actualMoss.g, actualMoss.b), new Vector3(expectedMoss.r, expectedMoss.g, expectedMoss.b)), Is.LessThan(0.001f));
        }

        [Test]
        public void GroundOcclusionDarkensObstacleBasesOnly()
        {
            const float arena = 100f;
            const int resolution = 100;
            var positions = new List<Vector3> { new(10f, 0f, -20f) };
            var radii = new List<float> { 2f };
            byte[] pixels = ProjectB.Arena.GroundOcclusionMap.BakePixels(arena, positions, radii, resolution, 0.5f, 0.5f, 1.5f);

            byte At(float x, float z) => pixels[Mathf.FloorToInt(z + arena * 0.5f) * resolution + Mathf.FloorToInt(x + arena * 0.5f)];
            Assert.That(At(10f, -20f), Is.EqualTo(128).Within(2), "full darkening at the base");
            Assert.That(At(11.5f, -20f), Is.InRange(129, 254), "falloff between inner and outer radius");
            Assert.That(At(14f, -20f), Is.EqualTo(255), "open ground stays untouched");
            Assert.That(At(-30f, 30f), Is.EqualTo(255));
        }

        [Test]
        public void FloorUsesTheVoxelGroundShader()
        {
            var floor = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/FloorMat.mat");
            Assert.That(floor.shader.name, Is.EqualTo("ProjectB/ArenaGround"));
            Assert.That(floor.shader.isSupported, Is.True);
            Assert.That(ShaderUtil.GetShaderMessages(floor.shader), Is.Empty, "ArenaGround compiles without errors");
            Assert.That(floor.GetFloat("_OcclusionStrength"), Is.GreaterThan(0f));
        }

        private LightingPreset Preset(string id, out int index)
        {
            for (index = 0; index < config.Count; index++)
                if (config.presets[index].id == id) return config.presets[index];
            Assert.Fail($"preset {id} missing");
            return null;
        }

        private static Volume GradingVolume()
        {
            GameObject go = GameObject.Find("Lighting Preset Grading");
            return go != null ? go.GetComponent<Volume>() : null;
        }

        private static void ResetSessionPreset() =>
            typeof(LightingPresetService).GetField("sessionPreset", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, null);

        private T Track<T>(T obj) where T : Object
        {
            objects.Add(obj);
            return obj;
        }
    }
}
