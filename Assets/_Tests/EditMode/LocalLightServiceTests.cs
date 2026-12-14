using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 20.2: the hero's light pool is fed to the voxel / ground shaders as globals; 20.6: arena lights.</summary>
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
            LocalLightService.LightCap = LocalLightService.MaxLights;
            LocalLightService.CullToFrame = true;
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

        [Test]
        public void ArenaLights_NearestFillFreeSlots_FarOnesAreCulled()
        {
            LightingPreset preset = CreatePreset(intensity: 1f, range: 6f, height: 2f);
            preset.arenaLightScale = 1f;
            var lights = new List<ArenaLightSource>();
            // 12 props on a line away from the hero: only the 7 nearest fit next to the hero light.
            for (int i = 0; i < 12; i++) lights.Add(CreateArenaLight(new Vector3(4f + 3f * i, 0f, -2f), range: 6f));
            lights.Add(CreateArenaLight(new Vector3(400f, 0f, 0f), range: 6f)); // far outside the frame
            service = new LocalLightService(() => preset, hero, () => lights, () => 60f);

            service.Refresh();

            Assert.That(service.ActiveCount, Is.EqualTo(LocalLightService.MaxLights));
            Shader.GetGlobalVectorArray(PositionsId, buffer);
            for (int i = 1; i < LocalLightService.MaxLights; i++)
                Assert.That(buffer[i].x, Is.EqualTo(4f + 3f * (i - 1)).Within(1e-3f), $"slot {i} holds the {i}-th nearest");
        }

        [Test]
        public void LightCap_KeepsTheHeroAndNearestLights()
        {
            LightingPreset preset = CreatePreset(intensity: 1f, range: 6f, height: 2f);
            preset.arenaLightScale = 1f;
            var lights = new List<ArenaLightSource>();
            for (int i = 0; i < 6; i++) lights.Add(CreateArenaLight(new Vector3(4f + 3f * i, 0f, -2f), range: 6f));
            service = new LocalLightService(() => preset, hero, () => lights, () => 60f);

            LocalLightService.LightCap = 3;
            service.Refresh();

            Assert.That(service.ActiveCount, Is.EqualTo(3));
            Assert.That(Shader.GetGlobalFloat(CountId), Is.EqualTo(3f));
            Shader.GetGlobalVectorArray(PositionsId, buffer);
            Assert.That(buffer[0].y, Is.EqualTo(hero.position.y + 2f).Within(1e-3f), "slot 0 is still the hero light");
            Assert.That(buffer[1].x, Is.EqualTo(4f).Within(1e-3f), "then the nearest lantern");

            LocalLightService.LightCap = 99;
            Assert.That(LocalLightService.LightCap, Is.EqualTo(LocalLightService.MaxLights), "clamped to the shader array");
        }

        [Test]
        public void ArenaLights_FadeOutOnlyBeyondTheFrame()
        {
            LightingPreset preset = CreatePreset(intensity: 0f, range: 6f, height: 2f);
            preset.arenaLightScale = 1f;
            ArenaLightSource light = CreateArenaLight(hero.position + new Vector3(20f, 0f, 0f), range: 8f);
            var lights = new List<ArenaLightSource> { light };
            service = new LocalLightService(() => preset, hero, () => lights, () => 20f);

            service.Refresh();
            Assert.That(service.ActiveCount, Is.EqualTo(1), "at the frame edge the pool is fully on");
            Shader.GetGlobalVectorArray(ColorsId, buffer);
            float full = buffer[0].x;

            light.transform.position = hero.position + new Vector3(26f, 0f, 0f); // frame + 3/4 of the range
            service.Refresh();
            Shader.GetGlobalVectorArray(ColorsId, buffer);
            Assert.That(buffer[0].x, Is.InRange(full * 0.05f, full * 0.95f), "fades while the pool leaves the frame");

            light.transform.position = hero.position + new Vector3(29f, 0f, 0f);
            service.Refresh();
            Assert.That(service.ActiveCount, Is.Zero, "gone once the pool cannot reach the frame");
        }

        [Test]
        public void ArenaLights_OnlyThoseReachingTheCameraFrustum()
        {
            // 22.3g4 (task 50): the circle around the frame holds lanterns beside and behind the view as well.
            LightingPreset preset = CreatePreset(intensity: 0f, range: 6f, height: 2f);
            preset.arenaLightScale = 1f;
            Camera camera = CreateRunCamera();
            ArenaLightSource inView = CreateArenaLight(hero.position + new Vector3(3f, 0f, 3f), range: 6f);
            ArenaLightSource beside = CreateArenaLight(hero.position + new Vector3(-40f, 0f, 0f), range: 6f);
            ArenaLightSource behind = CreateArenaLight(hero.position + new Vector3(0f, 0f, -36f), range: 6f);
            ArenaLightSource edge = CreateArenaLight(hero.position + new Vector3(20f, 0f, 0f), range: 8f);
            var lights = new List<ArenaLightSource> { inView, beside, behind, edge };
            service = new LocalLightService(() => preset, hero, () => lights, () => 60f, viewCamera: () => camera);

            service.Refresh();
            Assert.That(service.ActiveCount, Is.EqualTo(2), "the lantern in view and the one whose pool reaches the edge");
            Shader.GetGlobalVectorArray(PositionsId, buffer);
            Assert.That(buffer[0].x, Is.EqualTo(inView.LightPosition.x).Within(1e-3f), "nearest first");
            Assert.That(buffer[1].x, Is.EqualTo(edge.LightPosition.x).Within(1e-3f));

            LocalLightService.CullToFrame = false;
            service.Refresh();
            Assert.That(service.ActiveCount, Is.EqualTo(4), "without the test: every lantern in the circle");
        }

        [Test]
        public void ArenaLights_OffByDay_OnAtNight_InShippedPresets()
        {
            var dusk = AssetDatabase.LoadAssetAtPath<LightingPreset>("Assets/_ScriptableObjects/Lighting/LightingPreset_Dusk.asset");
            var day = AssetDatabase.LoadAssetAtPath<LightingPreset>("Assets/_ScriptableObjects/Lighting/LightingPreset_Day.asset");
            Assert.That(dusk.arenaLightScale, Is.GreaterThan(0f));
            Assert.That(dusk.ambientParticles, Is.Not.Null, "fireflies at night");
            Assert.That(day.arenaLightScale, Is.Zero);
            Assert.That(day.ambientParticles, Is.Null);

            var lights = new List<ArenaLightSource> { CreateArenaLight(hero.position, range: 6f) };
            service = new LocalLightService(() => day, hero, () => lights, () => 30f);
            service.Refresh();
            Assert.That(service.ActiveCount, Is.Zero);
        }

        [Test]
        public void ArenaLights_RefreshAllocatesNothing()
        {
            LightingPreset preset = CreatePreset(intensity: 1f, range: 6f, height: 2f);
            preset.arenaLightScale = 1f;
            var lights = new List<ArenaLightSource>();
            for (int i = 0; i < 40; i++) lights.Add(CreateArenaLight(new Vector3(i * 2f, 0f, i % 5), range: 7f));
            IReadOnlyList<ArenaLightSource> view = lights;
            System.Func<IReadOnlyList<ArenaLightSource>> source = () => view;
            System.Func<float> radius = () => 30f;
            Camera camera = CreateRunCamera();
            System.Func<Camera> viewCamera = () => camera;
            service = new LocalLightService(() => preset, hero, source, radius, viewCamera: viewCamera);
            for (int i = 0; i < 10; i++) service.Refresh();

            Assert.That(GcAllocs.CanCount(), Is.True, "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 300; i++) service.Refresh();
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.That(allocations, Is.Zero, $"LocalLightService.Refresh allocated {allocations} times");
        }

        [Test]
        public void ShippedArena_PlacesLightPropsAsObstaclesWithLightSources()
        {
            var config = AssetDatabase.LoadAssetAtPath<ProjectB.Data.ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.That(config.LightPrefabs, Is.Not.Empty);
            Assert.That(config.MaxLights, Is.GreaterThanOrEqualTo(config.MinLights));
            // 22.3g3: a share of the forest's braziers burn without a light slot (a glow painted on the ground), so the
            // real lights stand about spacing / sqrt(1 - share) apart.
            float realSpacing = config.LightMinSpacing / Mathf.Sqrt(Mathf.Max(0.05f, 1f - config.LightHaloShare));
            Assert.That(realSpacing, Is.GreaterThanOrEqualTo(15f), "few real lights per frame: 8 shader slots");
            foreach (GameObject prefab in config.LightPrefabs)
            {
                if (config.LightHaloShare > 0f)
                {
                    Assert.That(config.GroundDetails, Is.Not.Null, "lights without a slot need the ground details");
                    Assert.That(System.Array.Exists(config.GroundDetails.MushroomHalos, h => h.Prefab == prefab), Is.True,
                        prefab.name + ": a light without a slot glows on the ground");
                }
                Assert.That(prefab.GetComponent<ArenaLightSource>(), Is.Not.Null, prefab.name);
                Assert.That(prefab.GetComponent<Collider>(), Is.Not.Null, prefab.name);
                Assert.That(prefab.transform.Find("Visuals"), Is.Not.Null, prefab.name + ": visuals in a child");
                ArenaLightSource light = prefab.GetComponent<ArenaLightSource>();
                Assert.That(light.color.r, Is.GreaterThanOrEqualTo(light.color.g), "warm");
                Assert.That(light.color.g, Is.GreaterThan(0.5f), "amber or yellow, never red (danger)");
            }
        }

        private ArenaLightSource CreateArenaLight(Vector3 position, float range)
        {
            var go = new GameObject("ArenaLight");
            objects.Add(go);
            go.transform.position = position;
            var light = go.AddComponent<ArenaLightSource>();
            light.range = range;
            light.intensity = 1f;
            light.flicker = 0f;
            return light;
        }

        /// <summary>The run camera's pose: (0; 20; -12) off the hero, looking at it, 16:9, a 32° lens.</summary>
        private Camera CreateRunCamera()
        {
            var go = new GameObject("RunCamera");
            objects.Add(go);
            go.transform.position = hero.position + new Vector3(0f, 20f, -12f);
            go.transform.LookAt(hero.position);
            var camera = go.AddComponent<Camera>();
            camera.fieldOfView = 32f;
            camera.aspect = 16f / 9f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 200f;
            return camera;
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
