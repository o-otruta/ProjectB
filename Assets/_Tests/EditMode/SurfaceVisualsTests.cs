using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Elements;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.18: the look of surfaces drawn from the cell map. One mesh per kind however many puddles there are;
    /// the map texture marks kind, side, edge, splash, drying and cross-fade per cell; burning ground and current light
    /// the scene; nothing uploads while nothing changes; nothing allocates once built.
    /// </summary>
    public sealed class SurfaceVisualsTests
    {
        private static readonly int EdgeId = Shader.PropertyToID("_SurfaceEdge");

        private SurfaceVisualConfig config;
        private ReactionConfig rc;
        private EffectLightBuffer lights;
        private ElementalSystem system;
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        private SurfaceVisuals Look => system.SurfaceVisuals;
        private SurfaceSystem Surfaces => system.Surfaces;

        [SetUp]
        public void SetUp()
        {
            var source = Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(source, "Resources/SurfaceVisualConfig");
            // A copy keeps the generated materials; the numbers the tests rely on are pinned here.
            config = Object.Instantiate(source);
            config.maxLights = 3;
            config.softEdge = 1.2f;
            config.dangerSoftEdge = 1.2f;
            rc = ScriptableObject.CreateInstance<ReactionConfig>();
            lights = new EffectLightBuffer();
            system = new ElementalSystem(null, rc, null, null, null, null, null, config, lights);
            disposables.Add(system);
            // No camera in EditMode: the map window is centred on the focus, here the origin.
            Look.SetFocus(null);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            Object.DestroyImmediate(config);
            Object.DestroyImmediate(rc);
        }

        [Test]
        public void APuddle_IsDrawnByTheMeshOfItsKind_WithTheMaterialOfThatKind()
        {
            Surfaces.Create(SurfaceType.Fire, new Vector3(3f, 0f, -2f), 2f, 10f, ElementOwner.Hero, 5f);
            Tick(0.1f);

            MeshRenderer renderer = Look.GetRenderer(SurfaceType.Fire);
            Assert.IsNotNull(renderer);
            Assert.IsTrue(renderer.enabled);
            Assert.AreSame(config.fireMaterial, renderer.sharedMaterial);
            Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode, "Puddles cast no shadows");
            Assert.Greater(Look.QuadsOf(SurfaceType.Fire), 0);
            Assert.AreEqual(0, Look.QuadsOf(SurfaceType.Water));
            Assert.IsFalse(Look.GetRenderer(SurfaceType.Water).enabled, "Nothing of that kind in view");

            Assert.IsTrue(Look.TryGetTexel(new Vector3(3f, 0f, -2f), out Color32 centre));
            Assert.AreEqual((int)SurfaceType.Fire, centre.r & 7, "The cell holds fire");
            Assert.AreEqual(0, centre.r & 8, "The hero's own fire is not a danger");
            Assert.AreEqual(0, centre.r & 16, "Inside the puddle");
            Assert.Greater(centre.g, 128, "Positive distance inside the edge");

            Assert.IsTrue(Look.TryGetTexel(new Vector3(3f + 2.7f, 0f, -2f), out Color32 past));
            Assert.AreEqual(16, past.r & 16, "Just past the edge: a dry cell that knows the edge");
            Assert.AreEqual((int)SurfaceType.Fire, past.r & 7);
            Assert.Less(past.g, 128, "Negative distance outside");
        }

        [Test]
        public void ManyPuddles_AreStillOneDrawPerKind()
        {
            for (int i = 0; i < 40; i++)
            {
                Surfaces.Create(SurfaceType.Poison, new Vector3(i % 8 * 4f - 14f, 0f, i / 8 * 4f - 8f), 0.8f, 10f,
                    ElementOwner.Hero, 5f);
            }
            Tick(0.1f);

            int enabled = 0;
            foreach (SurfaceType kind in Kinds)
            {
                MeshRenderer renderer = Look.GetRenderer(kind);
                if (renderer != null && renderer.enabled) enabled++;
            }
            Assert.AreEqual(1, enabled, "Forty puddles of one kind, one renderer");
            Assert.AreEqual(40, Look.CountAlive(SurfaceType.Poison, ElementOwner.Hero));
        }

        [Test]
        public void EnemyPuddles_AreMarkedAsDanger_InTheMap()
        {
            Surfaces.Create(SurfaceType.Ice, new Vector3(-5f, 0f, 0f), 1.5f, 10f, ElementOwner.Enemy, 0f);
            Tick(0.1f);
            Assert.IsTrue(Look.TryGetTexel(new Vector3(-5f, 0f, 0f), out Color32 texel));
            Assert.AreEqual((int)SurfaceType.Ice, texel.r & 7);
            Assert.AreEqual(8, texel.r & 8, "The shader draws the red outline around it");
        }

        [Test]
        public void ACell_SplashesOut_DriesAway_AndThenIsGone()
        {
            var at = new Vector3(2f, 0f, 2f);
            Surfaces.Create(SurfaceType.Water, at, 1.5f, 1.5f, ElementOwner.Hero, 5f);
            system.TickEnvironment(0.02f);
            Assert.IsTrue(Look.TryGetTexel(at, out Color32 splash));
            Assert.Less(splash.b, SurfaceVisuals.PresenceFull, "A new puddle starts small and splashes out");

            Tick(0.6f);
            Assert.IsTrue(Look.TryGetTexel(at, out Color32 settled));
            Assert.AreEqual(SurfaceVisuals.PresenceFull, settled.b, 1, "Settled at full size");

            Tick(0.6f); // 0.3 s left of 1.5 s, inside the fade
            Assert.IsTrue(Look.TryGetTexel(at, out Color32 drying));
            Assert.Less(drying.b, settled.b, "Drying cells shrink away before they are gone");

            Tick(0.5f);
            Assert.AreEqual(0, Surfaces.ActiveCount);
            Assert.IsTrue(Look.TryGetTexel(at, out Color32 gone));
            Assert.AreEqual(0, gone.r, "Nothing left in the map");
            Assert.AreEqual(0, Look.QuadsOf(SurfaceType.Water));
            Assert.IsFalse(Look.GetRenderer(SurfaceType.Water).enabled);
        }

        [Test]
        public void AChangeOfKind_CrossFadesFromTheOldLook()
        {
            var at = new Vector3(0f, 0f, 3f);
            Surfaces.Create(SurfaceType.Water, at, 1.5f, 10f, ElementOwner.Hero, 5f);
            Tick(0.6f);
            Surfaces.Touch(Element.Lightning, at, 0.5f, ElementOwner.Hero, 5f);
            Tick(0.1f);
            Assert.IsTrue(Look.TryGetTexel(at, out Color32 fading));
            Assert.AreEqual((int)SurfaceType.ElectrifiedWater, fading.r & 7);
            Assert.AreEqual((int)SurfaceType.Water, fading.r >> 5, "The old kind is kept for the cross-fade");
            Assert.Less(fading.a, 255, "Still cross-fading");
            Assert.Greater(Look.QuadsOf(SurfaceType.Water), 0, "The old look is drawn while it fades out");

            Tick(config.restyleSeconds + 0.1f);
            Assert.IsTrue(Look.TryGetTexel(at, out Color32 done));
            Assert.AreEqual(255, done.a);
            Assert.AreEqual(0, Look.QuadsOf(SurfaceType.Water), "Faded out: no more water to draw");
        }

        [Test]
        public void NothingUploads_WhileNothingChanges()
        {
            Surfaces.Create(SurfaceType.Tar, new Vector3(1f, 0f, 1f), 2f, 30f, ElementOwner.Hero, 5f);
            Tick(1f);
            int uploads = Look.Uploads;
            int builds = Look.MeshBuilds;
            Tick(1f);
            Assert.AreEqual(uploads, Look.Uploads, "A settled puddle is not uploaded again");
            Assert.AreEqual(builds, Look.MeshBuilds, "...nor its mesh rebuilt");
        }

        [Test]
        public void BurningGroundAndCurrent_LightTheScene_NearestFirst()
        {
            Surfaces.Create(SurfaceType.Fire, new Vector3(2f, 0f, 0f), 1f, 10f, ElementOwner.Hero, 5f);
            Surfaces.Create(SurfaceType.Water, new Vector3(-9f, 0f, 0f), 1f, 10f, ElementOwner.Hero, 5f);
            Surfaces.Touch(Element.Lightning, new Vector3(-9f, 0f, 0f), 0.5f, ElementOwner.Hero, 5f);
            Surfaces.Create(SurfaceType.Fire, new Vector3(0f, 0f, 12f), 1f, 10f, ElementOwner.Hero, 5f);
            Surfaces.Create(SurfaceType.Fire, new Vector3(30f, 0f, 0f), 1f, 10f, ElementOwner.Hero, 5f);
            Tick(0.5f);

            Assert.AreEqual(3, Look.LightsWritten, "Up to maxLights, the nearest ones");
            Assert.AreEqual(3, lights.Count);
            lights.Get(0, out Vector3 first, out _, out _, out float intensity, out _);
            Assert.AreEqual(2f, first.x, 0.6f, "The nearest burning ground comes first");
            Assert.Greater(intensity, 0f);
            for (int i = 0; i < lights.Count; i++)
            {
                lights.Get(i, out Vector3 position, out _, out _, out _, out _);
                Assert.Less(Mathf.Abs(position.x), 20f, "The far fire is left out");
            }
            // A long frame fills every emitter at once (each one emits on its own beat in short frames).
            system.TickEnvironment(0.5f);
            Assert.Greater(Look.ParticlesEmittedThisFrame, 0, "Flames, embers and sparks rise over the puddles");

            Look.Clear();
            Assert.AreEqual(0, Look.ActiveCount);
            Assert.AreEqual(0, lights.Count, "Hidden puddles give no light");
        }

        [Test]
        public void EdgeOverride_ChangesTheGlobalEdgeAtOnce()
        {
            Surfaces.Create(SurfaceType.Water, Vector3.zero, 1f, 10f, ElementOwner.Hero, 5f);
            Tick(0.1f);
            Assert.AreEqual(1.2f, Shader.GetGlobalVector(EdgeId).x, 1e-4f);
            Look.SetEdgeOverride(0f, -1f, -1f);
            Assert.AreEqual(0f, Shader.GetGlobalVector(EdgeId).x, 1e-4f, "Crisp edge right away");
            Assert.AreEqual(1.2f, Shader.GetGlobalVector(EdgeId).y, 1e-4f, "Enemy edge keeps the config's");
            Look.ClearEdgeOverride();
            Assert.AreEqual(1.2f, Look.SoftEdgeWidth(false), 1e-4f);
            Assert.AreEqual(1.2f, Shader.GetGlobalVector(EdgeId).x, 1e-4f, "Back to the config");
        }

        [Test]
        public void SpillTransformDry_AllocatesNothingAfterWarmup()
        {
            void Run(float seconds)
            {
                for (float t = 0f; t < seconds; t += 0.05f) system.TickEnvironment(0.05f);
            }

            void Cycle()
            {
                Surfaces.Create(SurfaceType.Water, new Vector3(0f, 0f, 0f), 1.5f, 1.5f, ElementOwner.Hero, 5f);
                Surfaces.Create(SurfaceType.Fire, new Vector3(4f, 0f, 0f), 1.2f, 1.5f, ElementOwner.Hero, 5f);
                Surfaces.Create(SurfaceType.Poison, new Vector3(0f, 0f, 4f), 1.2f, 1.5f, ElementOwner.Enemy, 5f);
                Surfaces.Create(SurfaceType.Tar, new Vector3(4f, 0f, 4f), 1f, 1.5f, ElementOwner.Hero, 5f);
                Surfaces.Create(SurfaceType.Ice, new Vector3(-4f, 0f, 0f), 1f, 1.5f, ElementOwner.Hero, 5f);
                Run(0.5f);
                Surfaces.Touch(Element.Lightning, Vector3.zero, 0.5f, ElementOwner.Hero, 5f);
                Surfaces.Touch(Element.Fire, new Vector3(4f, 0f, 4f), 0.5f, ElementOwner.Hero, 5f);
                Run(2.5f);
            }

            Cycle();
            Cycle();
            Assert.AreEqual(0, Surfaces.ActiveCount, "Every puddle dried during the warmup");

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            Cycle();
            Cycle();
            Cycle();
            // Read the counter before Assert: boxing its arguments would be counted as an allocation.
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "The map texture, meshes, particles and lights must not allocate");
        }

        private static readonly SurfaceType[] Kinds =
        {
            SurfaceType.Fire, SurfaceType.Water, SurfaceType.Ice, SurfaceType.ElectrifiedWater, SurfaceType.Poison,
            SurfaceType.Tar
        };

        private void Tick(float seconds)
        {
            const float step = 0.05f;
            for (float t = 0f; t < seconds - 0.0001f; t += step) system.TickEnvironment(step);
        }
    }
}
