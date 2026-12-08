using NUnit.Framework;
using ProjectB.Elements;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.7g: the look of surfaces. One pooled quad per puddle with the material of its kind; puddles splash
    /// out, cross-fade when they transform, shrink away when removed, melt into neighbours of the same kind and side,
    /// light the scene when they burn or carry current, and allocate nothing once the pool has grown.
    /// </summary>
    public sealed class SurfaceVisualsTests
    {
        private SurfaceVisualConfig config;
        private EffectLightBuffer lights;
        private SurfaceVisuals look;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        [SetUp]
        public void SetUp()
        {
            var source = Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(source, "Resources/SurfaceVisualConfig");
            // A copy keeps the generated materials; the numbers the tests rely on are pinned here.
            config = Object.Instantiate(source);
            config.mergeRadius = 0.7f;
            config.maxLights = 3;
            lights = new EffectLightBuffer();
            look = new SurfaceVisuals(config, lights);
        }

        [TearDown]
        public void TearDown()
        {
            look.Dispose();
            Object.DestroyImmediate(config);
        }

        [Test]
        public void Spawn_SplashesOutToItsRadius_OnOneQuadWithTheMaterialOfItsKind()
        {
            Assert.AreEqual(0, look.Spawn(SurfaceType.None, ElementOwner.Hero, Vector2.zero, 1f), "Nothing to draw");

            int handle = look.Spawn(SurfaceType.Fire, ElementOwner.Hero, new Vector2(3f, -2f), 2f);
            Assert.AreNotEqual(0, handle);
            Assert.AreEqual(1, look.ActiveCount);
            Assert.AreEqual(1, look.AliveCount);
            Assert.AreEqual(1, look.CountAlive(SurfaceType.Fire, ElementOwner.Hero));

            MeshRenderer renderer = look.GetRenderer(handle);
            Assert.IsNotNull(renderer);
            Assert.IsTrue(renderer.gameObject.activeSelf);
            Assert.AreSame(config.fireMaterial, renderer.sharedMaterial);
            Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode, "Puddles cast no shadows");

            Assert.IsTrue(look.TryGetShown(handle, out SurfaceType type, out bool danger, out _, out float radius, out _));
            Assert.AreEqual(SurfaceType.Fire, type);
            Assert.IsFalse(danger);
            Assert.Less(radius, 1f, "The first frame shows the start of the splash, not a full puddle");

            Tick(config.growSeconds + 0.05f);
            look.TryGetShown(handle, out _, out _, out Vector2 center, out radius, out float alpha);
            Assert.AreEqual(2f, radius, 1e-4f);
            Assert.AreEqual(1f, alpha, 1e-4f);
            Assert.AreEqual(new Vector2(3f, -2f), center);

            renderer.GetPropertyBlock(block);
            Vector4 circle = block.GetVector("_Circle");
            Assert.AreEqual(3f, circle.x, 1e-4f);
            Assert.AreEqual(-2f, circle.y, 1e-4f);
            Assert.AreEqual(2f, circle.z, 1e-4f);
            Assert.AreEqual(1f, circle.w, 1e-4f);
            Vector4 info = block.GetVector("_Info");
            Assert.AreEqual(0f, info.y, "The hero's puddle is not dangerous");
            Assert.AreEqual(config.mergeRadius, info.w, 1e-4f);

            Vector3 position = renderer.transform.position;
            Assert.AreEqual(3f, position.x, 1e-4f);
            Assert.AreEqual(config.height, position.y, 1e-4f);
            Assert.AreEqual(-2f, position.z, 1e-4f);
            Assert.Greater(renderer.transform.localScale.x, 2f * (2f + config.edgeMargin),
                "The quad covers the disc, its ragged edge and the melt into neighbours");
        }

        [Test]
        public void SurfaceMaterials_OneShaderVariantPerKind_WithoutInstancing()
        {
            // Each kind is its own keyword variant of one shader; puddles get their circle through a property block.
            // Instanced, every variant compiles twice in the browser (instance arrays of 2 and 32) on the loading
            // screen: +1.9 s to the first load in 21.7g.
            var kinds = new[]
            {
                (SurfaceType.Fire, "_KIND_FIRE"), (SurfaceType.Water, "_KIND_WATER"), (SurfaceType.Ice, "_KIND_ICE"),
                (SurfaceType.ElectrifiedWater, "_KIND_ELECTRIC"), (SurfaceType.Poison, "_KIND_POISON"),
                (SurfaceType.Tar, "_KIND_TAR")
            };
            Shader shader = Shader.Find("ProjectB/ElementSurface");
            Assert.IsNotNull(shader);
            foreach ((SurfaceType type, string keyword) in kinds)
            {
                Material material = config.GetMaterial(type);
                Assert.IsNotNull(material, type.ToString());
                Assert.AreSame(shader, material.shader, type.ToString());
                Assert.IsFalse(material.enableInstancing, $"{material.name}: no GPU instancing");
                Assert.IsTrue(material.IsKeywordEnabled(keyword), $"{material.name}: {keyword}");
                foreach (var (_, other) in kinds)
                {
                    if (other != keyword) Assert.IsFalse(material.IsKeywordEnabled(other), $"{material.name}: {other}");
                }
            }
        }

        [Test]
        public void Restyle_CrossFadesIntoTheNewKind_AndFlares()
        {
            int water = look.Spawn(SurfaceType.Water, ElementOwner.Hero, Vector2.zero, 2f);
            Tick(config.flashSeconds + 0.1f);
            look.GetRenderer(water).GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetVector("_Info").z, 1e-4f, "The splash flash is over");

            int current = look.Restyle(water, SurfaceType.ElectrifiedWater, ElementOwner.Hero);
            Assert.AreNotEqual(0, current);
            Assert.AreNotEqual(water, current, "The new look is a puddle of its own");
            Assert.AreEqual(1, look.AliveCount);
            Assert.AreEqual(2, look.ActiveCount, "The water look fades out under the current");
            Assert.AreEqual(0, look.CountAlive(SurfaceType.Water));
            Assert.AreEqual(1, look.CountAlive(SurfaceType.ElectrifiedWater));

            MeshRenderer renderer = look.GetRenderer(current);
            Assert.AreSame(config.electrifiedWaterMaterial, renderer.sharedMaterial);
            renderer.GetPropertyBlock(block);
            Assert.AreEqual(1f, block.GetVector("_Info").z, 1e-4f, "The new look flares");
            Assert.AreEqual(0f, block.GetVector("_Circle").w, 1e-4f, "...and fades in");
            look.TryGetShown(current, out _, out _, out _, out float radius, out _);
            Assert.AreEqual(2f, radius, 1e-4f, "The puddle keeps its size (no second splash)");

            Tick(config.restyleSeconds + 0.05f);
            Assert.AreEqual(1, look.ActiveCount, "The old look is gone after the cross-fade");
            Assert.IsFalse(look.TryGetShown(water, out _, out _, out _, out _, out _));
            look.TryGetShown(current, out _, out _, out _, out _, out float alpha);
            Assert.AreEqual(1f, alpha, 1e-4f);

            Assert.AreEqual(current, look.Restyle(current, SurfaceType.ElectrifiedWater, ElementOwner.Hero),
                "Same kind and side: nothing changes");
            Assert.AreEqual(0, look.Restyle(water, SurfaceType.Fire, ElementOwner.Hero), "A stale handle restyles nothing");
            Assert.AreEqual(1, look.ActiveCount);
        }

        [Test]
        public void Release_ShrinksAway_ThenFreesTheSlot_WithoutReusingTheHandle()
        {
            int handle = look.Spawn(SurfaceType.Poison, ElementOwner.Hero, Vector2.zero, 1.5f);
            Tick(config.growSeconds + 0.05f);
            int stale = handle;

            look.Release(ref handle);
            Assert.AreEqual(0, handle, "Release clears the handle");
            Assert.AreEqual(0, look.AliveCount);
            Assert.AreEqual(1, look.ActiveCount, "Still shrinking");

            Tick(config.fadeSeconds * 0.5f);
            Assert.IsTrue(look.TryGetShown(stale, out _, out _, out _, out float radius, out _));
            Assert.Greater(radius, 0f);
            Assert.Less(radius, 1.5f, "It shrinks");

            Tick(config.fadeSeconds);
            Assert.AreEqual(0, look.ActiveCount);
            Assert.IsFalse(look.TryGetShown(stale, out _, out _, out _, out _, out _), "A stale handle finds nothing");

            int next = look.Spawn(SurfaceType.Poison, ElementOwner.Hero, Vector2.zero, 1.5f);
            Assert.AreNotEqual(stale, next, "The slot comes back with a new handle");
            look.Release(ref stale);
            Assert.AreEqual(1, look.AliveCount, "Releasing a stale handle leaves the new puddle alone");
        }

        [Test]
        public void EnemyPuddles_AreMarkedAsDanger_AndChangingSidesRestyles()
        {
            int enemy = look.Spawn(SurfaceType.Fire, ElementOwner.Enemy, Vector2.zero, 1f);
            look.GetRenderer(enemy).GetPropertyBlock(block);
            Assert.AreEqual(1f, block.GetVector("_Info").y, "The shader draws enemy fire in the danger colours");
            Assert.AreEqual(1, look.CountAlive(SurfaceType.Fire, ElementOwner.Enemy));
            Assert.AreEqual(0, look.CountAlive(SurfaceType.Fire, ElementOwner.Hero));

            int mine = look.Restyle(enemy, SurfaceType.Fire, ElementOwner.Hero);
            Assert.AreNotEqual(enemy, mine, "Changing sides cross-fades the look");
            look.GetRenderer(mine).GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetVector("_Info").y);
            Assert.AreEqual(1, look.CountAlive(SurfaceType.Fire, ElementOwner.Hero));
            Assert.AreEqual(0, look.CountAlive(SurfaceType.Fire, ElementOwner.Enemy));
        }

        [Test]
        public void NeighboursOfTheSameKindAndSide_MeltTogether_EachPixelDrawnOnce()
        {
            int a = look.Spawn(SurfaceType.Water, ElementOwner.Hero, new Vector2(0f, 0f), 1f);
            int b = look.Spawn(SurfaceType.Water, ElementOwner.Hero, new Vector2(1.8f, 0f), 1f);
            int far = look.Spawn(SurfaceType.Water, ElementOwner.Hero, new Vector2(10f, 0f), 1f);
            int otherKind = look.Spawn(SurfaceType.Poison, ElementOwner.Hero, new Vector2(0.5f, 1.2f), 1f);
            int otherSide = look.Spawn(SurfaceType.Water, ElementOwner.Enemy, new Vector2(0.9f, -1.2f), 1f);
            Tick(config.growSeconds + 0.05f);

            Assert.IsTrue(look.IsNeighbour(a, b));
            Assert.IsTrue(look.IsNeighbour(b, a), "Neighbours are symmetric");
            Assert.AreEqual(1, look.NeighbourCount(a));
            Assert.AreEqual(1, look.NeighbourCount(b));
            Assert.AreEqual(0, look.NeighbourCount(far), "Too far to melt");
            Assert.AreEqual(0, look.NeighbourCount(otherKind), "Other kinds keep their own edge");
            Assert.AreEqual(0, look.NeighbourCount(otherSide), "Enemy puddles never melt into the hero's");

            look.GetRenderer(a).GetPropertyBlock(block);
            Vector4 neighbourOfA = block.GetVector("_N0");
            Assert.AreEqual(1.8f, neighbourOfA.x, 1e-4f);
            Assert.AreEqual(1f, neighbourOfA.z, 1e-4f);
            Assert.AreEqual(-10000f, block.GetVector("_N1").z, "Unused slots are far away");
            look.GetRenderer(b).GetPropertyBlock(block);
            Vector4 neighbourOfB = block.GetVector("_N0");
            Assert.AreEqual(0f, neighbourOfB.x, 1e-4f);
            Assert.AreEqual(1f, neighbourOfA.w + neighbourOfB.w, 1e-4f,
                "Exactly one of the two wins the tie, so the shared pixels are drawn once");

            look.GetRenderer(far).GetPropertyBlock(block);
            Assert.AreEqual(-10000f, block.GetVector("_N0").z);
        }

        [Test]
        public void SoftEdge_HeroAndEnemyPuddlesFadeOut_OnlyTheDangerOutlineDiffers_AndTheOverrideAppliesAtOnce()
        {
            // Author's choice (08.12.2026): a 1.2 m fade for every puddle, no light rim; enemy puddles keep the
            // crisp red danger outline (the shader draws it on the border, outside the fade).
            Assert.AreEqual(1.2f, config.softEdge, 1e-4f, "The hero's puddles fade out over 1.2 m");
            Assert.AreEqual(1.2f, config.dangerSoftEdge, 1e-4f, "...and so do enemy puddles");
            Assert.AreEqual(0f, config.softEdgeRim, "...with no light rim left");

            config.softEdgeRim = 0.25f;
            int mine = look.Spawn(SurfaceType.Water, ElementOwner.Hero, Vector2.zero, 2f);
            int enemy = look.Spawn(SurfaceType.Water, ElementOwner.Enemy, new Vector2(10f, 0f), 2f);
            // Two hero puddles a metre apart: too far to melt, but their fades overlap.
            int left = look.Spawn(SurfaceType.Poison, ElementOwner.Hero, new Vector2(0f, 20f), 1f);
            int right = look.Spawn(SurfaceType.Poison, ElementOwner.Hero, new Vector2(3f, 20f), 1f);
            Tick(config.growSeconds + 0.05f);

            look.GetRenderer(mine).GetPropertyBlock(block);
            Vector4 edge = block.GetVector("_Edge");
            Assert.AreEqual(1.2f, edge.x, 1e-4f, "The hero's puddle fades out over the soft band");
            Assert.AreEqual(0.25f, edge.y, 1e-4f, "...and keeps its share of the rim");
            Assert.AreEqual(0f, block.GetVector("_Info").y, "No danger outline on the hero's own puddle");
            look.GetRenderer(enemy).GetPropertyBlock(block);
            Assert.AreEqual(1.2f, block.GetVector("_Edge").x, 1e-4f, "The enemy puddle fades out the same way");
            Assert.AreEqual(1f, block.GetVector("_Info").y, "...and keeps the red danger outline");

            float soft = look.GetRenderer(mine).transform.localScale.x;
            Assert.AreEqual(soft, look.GetRenderer(enemy).transform.localScale.x, 1e-4f, "Same quad for the same radius");
            Assert.IsTrue(look.IsNeighbour(left, right), "Overlapping fades are drawn once, like melted puddles");

            // The benchmark shoots the same frame with each edge: no tick in between. 0 = the old crisp edge.
            look.SetEdgeOverride(0f, 0f, -1f);
            look.GetRenderer(mine).GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetVector("_Edge").x, "Crisp at once");
            look.GetRenderer(enemy).GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetVector("_Edge").x, "Enemy puddles too");
            float crisp = look.GetRenderer(mine).transform.localScale.x;
            Assert.Greater(soft, crisp + 2f * 0.75f * 1.2f, "The soft quad reaches past the fade and its patches");
            Assert.IsFalse(look.IsNeighbour(left, right), "Crisp puddles a metre apart do not melt");

            look.ClearEdgeOverride();
            look.GetRenderer(enemy).GetPropertyBlock(block);
            Assert.AreEqual(1.2f, block.GetVector("_Edge").x, 1e-4f, "Back to the config");
            Assert.AreEqual(1.2f, look.SoftEdgeWidth(false), 1e-4f);
            Assert.AreEqual(1.2f, look.SoftEdgeWidth(true), 1e-4f);
        }

        [Test]
        public void BurningGroundAndCurrent_LightTheScene_NearestFirst()
        {
            look.SetFocus(null); // around the origin
            look.Spawn(SurfaceType.Fire, ElementOwner.Hero, new Vector2(2f, 0f), 1f);
            look.Spawn(SurfaceType.ElectrifiedWater, ElementOwner.Hero, new Vector2(-3f, 0f), 1f);
            look.Spawn(SurfaceType.Fire, ElementOwner.Hero, new Vector2(0f, 4f), 1f);
            look.Spawn(SurfaceType.Fire, ElementOwner.Hero, new Vector2(40f, 0f), 1f);
            look.Spawn(SurfaceType.Water, ElementOwner.Hero, new Vector2(1f, 0f), 1f);
            Tick(config.growSeconds + 0.05f);

            Assert.AreEqual(3, look.LightsWritten, "Up to maxLights, the nearest ones");
            Assert.AreEqual(3, lights.Count);
            lights.Get(0, out Vector3 first, out float reach, out _, out float intensity, out _);
            Assert.AreEqual(2f, first.x, 1e-4f, "The nearest burning puddle comes first");
            Assert.AreEqual(1f + config.lightReach, reach, 1e-4f);
            Assert.Greater(intensity, 0f);
            for (int i = 0; i < lights.Count; i++)
            {
                lights.Get(i, out Vector3 position, out _, out _, out _, out _);
                Assert.Less(Mathf.Abs(position.x), 20f, "The far fire is left out");
            }
            // A long frame fills every emitter at once (each one emits on its own beat in short frames).
            look.Tick(0.5f);
            Assert.Greater(look.ParticlesEmittedThisFrame, 0, "Flames, embers and sparks rise over the puddles");

            look.Clear();
            Assert.AreEqual(0, look.ActiveCount);
            Assert.AreEqual(0, lights.Count, "Hidden puddles give no light");
        }

        [Test]
        public void SpawnResizeRestyleRelease_AllocateNothingAfterWarmup()
        {
            void Run(int frames)
            {
                for (int i = 0; i < frames; i++) look.Tick(0.05f);
            }

            void Cycle()
            {
                int water = look.Spawn(SurfaceType.Water, ElementOwner.Hero, new Vector2(0f, 0f), 1.5f);
                int fire = look.Spawn(SurfaceType.Fire, ElementOwner.Hero, new Vector2(2.5f, 0f), 1.2f);
                int poison = look.Spawn(SurfaceType.Poison, ElementOwner.Enemy, new Vector2(0f, 3f), 1.2f);
                int tar = look.Spawn(SurfaceType.Tar, ElementOwner.Hero, new Vector2(3f, 3f), 1f);
                int ice = look.Spawn(SurfaceType.Ice, ElementOwner.Hero, new Vector2(-3f, 0f), 1f);
                int fire2 = look.Spawn(SurfaceType.Fire, ElementOwner.Hero, new Vector2(3.6f, 0.4f), 0.8f);
                Run(10);
                look.Resize(water, new Vector2(0.5f, 0f), 2.2f);
                water = look.Restyle(water, SurfaceType.ElectrifiedWater, ElementOwner.Hero);
                poison = look.Restyle(poison, SurfaceType.Fire, ElementOwner.Enemy);
                Run(10);
                look.Release(ref water);
                look.Release(ref fire);
                look.Release(ref poison);
                look.Release(ref tar);
                look.Release(ref ice);
                look.Release(ref fire2);
                Run(20);
            }

            Cycle();
            Cycle();
            Assert.AreEqual(0, look.ActiveCount, "Every puddle left during the warmup");

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            Cycle();
            Cycle();
            Cycle();
            // Read the counter before Assert: boxing its arguments would be counted as an allocation.
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Puddle looks, particles and lights must not allocate once the pool has grown");
        }

        private void Tick(float seconds)
        {
            const float step = 0.05f;
            for (float t = 0f; t < seconds - 0.0001f; t += step) look.Tick(step);
        }
    }
}
