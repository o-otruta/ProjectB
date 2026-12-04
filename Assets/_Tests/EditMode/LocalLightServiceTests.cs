using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 20.2: the hero's light pool is fed to the voxel / ground shaders as globals.</summary>
    public sealed class LocalLightServiceTests
    {
        private static readonly int PositionsId = Shader.PropertyToID("_PBLocalLightPos");
        private static readonly int ColorsId = Shader.PropertyToID("_PBLocalLightColor");
        private static readonly int CountId = Shader.PropertyToID("_PBLocalLightCount");

        private readonly List<Object> objects = new();
        private readonly List<Vector4> buffer = new();
        private LocalLightService service;
        private Transform hero;

        [SetUp]
        public void SetUp()
        {
            var heroObject = new GameObject("Hero");
            objects.Add(heroObject);
            hero = heroObject.transform;
            hero.position = new Vector3(4f, 1f, -2f);
        }

        [TearDown]
        public void TearDown()
        {
            service?.Dispose();
            for (int i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
            Shader.SetGlobalFloat(CountId, 0f);
        }

        [Test]
        public void ShippedPresets_DuskCarriesHeroLight_DayDoesNot()
        {
            var dusk = AssetDatabase.LoadAssetAtPath<LightingPreset>("Assets/_ScriptableObjects/Lighting/LightingPreset_Dusk.asset");
            var day = AssetDatabase.LoadAssetAtPath<LightingPreset>("Assets/_ScriptableObjects/Lighting/LightingPreset_Day.asset");
            Assert.That(dusk, Is.Not.Null);
            Assert.That(day, Is.Not.Null);
            Assert.That(dusk.heroLightIntensity, Is.GreaterThan(0f));
            Assert.That(dusk.heroLightRange, Is.GreaterThan(1f));
            Assert.That(day.heroLightIntensity, Is.EqualTo(0f));
        }

        [Test]
        public void Refresh_PresetWithHeroLight_WritesPoolAboveHero()
        {
            LightingPreset preset = CreatePreset(intensity: 1.5f, range: 8f, height: 2.5f);
            service = CreateService(preset);

            service.Refresh();

            Assert.That(service.ActiveCount, Is.EqualTo(1));
            Assert.That(Shader.GetGlobalFloat(CountId), Is.EqualTo(1f));
            Shader.GetGlobalVectorArray(PositionsId, buffer);
            Assert.That(buffer[0].x, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(buffer[0].y, Is.EqualTo(3.5f).Within(1e-4f));
            Assert.That(buffer[0].z, Is.EqualTo(-2f).Within(1e-4f));
            Assert.That(buffer[0].w, Is.EqualTo(1f / 64f).Within(1e-6f), "w stores 1 / radius^2");
            Shader.GetGlobalVectorArray(ColorsId, buffer);
            Assert.That(buffer[0].x, Is.GreaterThan(0f));
        }

        [Test]
        public void Refresh_FollowsHeroEveryFrame()
        {
            service = CreateService(CreatePreset(intensity: 1f, range: 6f, height: 2f));
            service.Refresh();
            hero.position = new Vector3(-10f, 0f, 7f);

            service.Refresh();

            Shader.GetGlobalVectorArray(PositionsId, buffer);
            Assert.That(buffer[0].x, Is.EqualTo(-10f).Within(1e-4f));
            Assert.That(buffer[0].z, Is.EqualTo(7f).Within(1e-4f));
        }

        [Test]
        public void Refresh_ZeroIntensityOrNoHero_WritesNoLights()
        {
            service = CreateService(CreatePreset(intensity: 0f, range: 6f, height: 2f));
            service.Refresh();
            Assert.That(service.ActiveCount, Is.EqualTo(0));
            Assert.That(Shader.GetGlobalFloat(CountId), Is.EqualTo(0f));

            service.Dispose();
            LightingPreset lit = CreatePreset(intensity: 1f, range: 6f, height: 2f);
            service = new LocalLightService(() => lit, null);
            service.Refresh();
            Assert.That(service.ActiveCount, Is.EqualTo(0));
        }

        [Test]
        public void Dispose_ClearsLightCount()
        {
            service = CreateService(CreatePreset(intensity: 1f, range: 6f, height: 2f));
            service.Refresh();

            service.Dispose();

            Assert.That(Shader.GetGlobalFloat(CountId), Is.EqualTo(0f));
        }

        [Test]
        public void Shaders_IncludeLocalLights_WithoutErrors()
        {
            foreach (string name in new[] { "ProjectB/VoxelLit", "ProjectB/ArenaGround" })
            {
                Shader shader = Shader.Find(name);
                Assert.That(shader, Is.Not.Null, name);
                Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, name);
            }
        }

        private LocalLightService CreateService(LightingPreset preset)
        {
            return new LocalLightService(() => preset, hero);
        }

        private LightingPreset CreatePreset(float intensity, float range, float height)
        {
            var preset = ScriptableObject.CreateInstance<LightingPreset>();
            objects.Add(preset);
            preset.heroLightIntensity = intensity;
            preset.heroLightRange = range;
            preset.heroLightHeight = height;
            return preset;
        }
    }
}
