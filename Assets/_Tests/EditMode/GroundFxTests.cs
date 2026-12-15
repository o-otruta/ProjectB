using System.Reflection;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    public sealed class GroundFxTests
    {
        private GroundFxConfig config;
        private GroundFxSystem fx;
        private Transform poolRoot;
        private GameObject owner;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();

        [SetUp]
        public void SetUp()
        {
            config = UnityEngine.Object.Instantiate(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            config.capacity = 24;
            fx = new GroundFxSystem(config);
            owner = new GameObject("Ground FX test owner");
            int seed = fx.Spawn(new GroundFxRequest(owner.transform, Vector3.zero, 1f, GroundFxPalette.Gold));
            poolRoot = fx.GetVisualTransform(seed).parent;
            fx.Release(seed);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(owner);
            fx.Dispose();
            UnityEngine.Object.DestroyImmediate(config);
        }

        [TestCase(GroundFxShape.Disk)]
        [TestCase(GroundFxShape.Ring)]
        [TestCase(GroundFxShape.Sector)]
        [TestCase(GroundFxShape.Capsule)]
        public void ShapeAndParametersReachTheSharedMaterial(GroundFxShape shape)
        {
            float length = shape == GroundFxShape.Capsule ? 7f : 0f;
            var request = new GroundFxRequest(owner.transform, new Vector3(2f, 4f, -1f), 2f,
                GroundFxPalette.Danger, GroundFxMotion.Telegraph, 2f)
            {
                Shape = shape, InnerRadius = 1.25f, YawDegrees = 35f, AngleDegrees = 90f, Length = length
            };
            int handle = fx.Spawn(request);
            fx.Tick(0.5f);

            Transform visual = fx.GetVisualTransform(handle);
            Assert.AreEqual(config.floorOffset, visual.position.y);
            Assert.AreEqual(new Vector3(4f, 1f, 4f + length), visual.localScale);
            var renderer = visual.GetComponent<MeshRenderer>();
            Assert.AreSame(config.material, renderer.sharedMaterial);
            Assert.That(renderer.sharedMaterial.enableInstancing);
            Assert.AreEqual("ProjectB/GroundFX", renderer.sharedMaterial.shader.name);
            renderer.GetPropertyBlock(properties);
            Assert.AreEqual(new Vector4(2f, 1.25f, length, Mathf.PI / 4f), properties.GetVector("_Geometry"));
            Vector4 state = properties.GetVector("_State");
            Assert.AreEqual((int)shape, state.w);
            Assert.AreEqual(0.25f, state.x);
            Assert.AreEqual(config.voxelSize, properties.GetVector("_Style").x);
            Assert.AreEqual(config.rimWidth, properties.GetVector("_Style").y);
            Assert.IsNull(visual.GetComponent<Collider>());
        }

        [Test]
        public void PoolReusesQuadsAndAReleasedHandleCannotAffectItsReplacement()
        {
            var request = new GroundFxRequest(owner.transform, Vector3.zero, 2f, GroundFxPalette.Gold);
            for (int i = 0; i < 1000; i++)
            {
                int first = fx.Spawn(request);
                Transform visual = fx.GetVisualTransform(first);
                fx.Release(first);
                int second = fx.Spawn(request);
                Assert.AreNotEqual(first, second);
                Assert.AreSame(visual, fx.GetVisualTransform(second));
                fx.Release(first);
                Assert.AreEqual(1, fx.ActiveCount);
                fx.Release(second);
            }
            Assert.AreEqual(fx.Capacity, poolRoot.childCount - 1);
            Assert.AreEqual(0, fx.ActiveCount);
        }

        [Test]
        public void SpawnUpdateReleaseAndSixHundredTicksAllocateZeroBytes()
        {
            var request = new GroundFxRequest(owner.transform, Vector3.zero, 9f, GroundFxPalette.Poison,
                GroundFxMotion.Puddle, 20f);
            int persistent = fx.Spawn(request);
            int warm = fx.Spawn(request);
            fx.Update(warm, Vector3.one, 10f);
            fx.Tick(0.016f);
            fx.Release(warm);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 500; i++)
            {
                int handle = fx.Spawn(request);
                fx.Update(handle, Vector3.one, 10f);
                fx.Tick(0.016f);
                fx.Release(handle);
            }

            for (int i = 0; i < 600; i++)
            {
                fx.Update(persistent, new Vector3(i, 0f, 0f), 9f);
                fx.Tick(0.016f);
            }
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(0, allocations, $"Ground FX spawn, update, release and ticks allocated {allocations} times");
            Assert.AreEqual(1, fx.ActiveCount);
        }

        [Test]
        public void OldLargeFillsYieldToNewerOnesAndRecoverWhenTheyExpire()
        {
            config.maxLargeFills = 1;
            var request = new GroundFxRequest(owner.transform, Vector3.zero, config.largeRadius * 2f,
                GroundFxPalette.Poison);
            int old = fx.Spawn(request);
            int recent = fx.Spawn(request);
            fx.Tick(0.2f);
            Assert.AreEqual(0f, GetColor(old, "_FillColor").a);
            Assert.Greater(GetColor(old, "_RimColor").a, 0f);
            float expected = Mathf.Min(config.poison.Fill.a, config.fieldFillLimit) * 0.5f;
            Assert.AreEqual(expected, GetColor(recent, "_FillColor").a, 0.001f);

            fx.Release(recent);
            fx.Tick(0f);
            Assert.AreEqual(expected, GetColor(old, "_FillColor").a, 0.001f);
        }

        [Test]
        public void GoldUsesConfigAndEnemyTelegraphFlashesWhiteOnlyAtImpact()
        {
            int mine = fx.Spawn(new GroundFxRequest(owner.transform, Vector3.zero, 3f, GroundFxPalette.Gold,
                GroundFxMotion.Outline, 1f));
            int danger = fx.Spawn(new GroundFxRequest(owner.transform, Vector3.zero, 3f, GroundFxPalette.Danger,
                GroundFxMotion.Telegraph, 1f));
            fx.Tick(0.6f);
            Assert.AreEqual(0f, GetColor(mine, "_FillColor").a);
            AssertColor(config.gold.Rim, GetColor(mine, "_RimColor"));
            AssertColor(config.danger.Fill, GetColor(danger, "_FillColor"));
            int impact = danger;
            fx.Impact(ref danger);
            fx.Tick(0f);
            AssertColor(config.impactRim, GetColor(impact, "_RimColor"));
            fx.Tick(config.impactDuration);
            Assert.IsNull(fx.GetVisualTransform(impact));
        }

        [TestCase(GroundFxPalette.Gold, 0.5f)]
        [TestCase(GroundFxPalette.Danger, 1f)]
        [TestCase(GroundFxPalette.FrostDanger, 1f)]
        public void GrowingARingFadesAbilityRimsAndPreservesDangerRims(GroundFxPalette palette, float scale)
        {
            int handle = fx.Spawn(new GroundFxRequest(owner.transform, Vector3.zero, config.rimFadeRadius, palette,
                GroundFxMotion.Outline, 1f));
            fx.Tick(0.6f);
            float originalAlpha = GetColor(handle, "_RimColor").a;
            float radius = config.rimFadeRadius * 2f;
            fx.Update(handle, Vector3.zero, radius);
            fx.Tick(0f);

            Assert.AreEqual(originalAlpha * scale, GetColor(handle, "_RimColor").a, 0.0001f);
            Assert.AreEqual(radius * 2f, fx.GetVisualTransform(handle).localScale.x);
        }

        [TestCase("BlackHoleData", GroundFxShape.Disk)]
        [TestCase("SeismicHammerData", GroundFxShape.Ring)]
        [TestCase("GlacialShatterData", GroundFxShape.Ring)]
        public void AbilityEntryPointsCreateGroundFx(string asset, GroundFxShape shape)
        {
            var data = AssetDatabase.LoadAssetAtPath<AbilityData>($"Assets/_ScriptableObjects/Abilities/{asset}.asset");
            var ability = (ActiveAbility)data.CreateAbility(owner.transform);
            ability.SetGroundFx(fx);
            // The ice of the freeze wave is a surface of the run's element system (21.7d).
            using var elemental = new ElementalSystem(groundFx: fx);
            ability.SetElementalSystem(elemental);
            ability.Initialize(data);
            try
            {
                switch (ability)
                {
                    case SeismicHammerAbility seismic: seismic.TriggerSlam(); break;
                    case GlacialShatterAbility glacial:
                        glacial.TriggerFreezeWave();
                        // The wave leaves ice; puddles are drawn by SurfaceVisuals (21.7g), so the ring is the only quad.
                        // 22.4f: the ice lies in a ring of separate patches round the hero, so there may be several.
                        Assert.Greater(elemental.Surfaces.CountOf(SurfaceType.Ice), 0);
                        elemental.Surfaces.Clear();
                        break;
                }

                Assert.AreEqual(1, fx.ActiveCount);
                AssertShape(shape);
                Assert.IsNull(ability.GetComponentInChildren<Collider>(), "Ground effects have no gameplay colliders");
            }
            finally
            {
                elemental.Surfaces.Clear();
            }
        }

        [Test]
        public void SkyfallSpire_StartsADropWithoutAGroundOutline()
        {
            var data = AssetDatabase.LoadAssetAtPath<SkyfallSpireAbilityData>(
                "Assets/_ScriptableObjects/Abilities/SkyfallSpireData.asset");
            var spire = (SkyfallSpireAbility)data.CreateAbility(owner.transform);
            spire.SetGroundFx(fx);
            spire.Initialize(data);

            Assert.IsTrue(spire.StartStrike(Vector3.zero));
            Assert.AreEqual(1, spire.ActiveStrikeCount);
            Assert.AreEqual(0, fx.ActiveCount);
        }

        [Test]
        public void PoisonFlaskLeavesAPoisonPuddleDrawnBySurfaceVisuals()
        {
            var data = AssetDatabase.LoadAssetAtPath<AbilityData>("Assets/_ScriptableObjects/Abilities/PoisonFlaskData.asset");
            var poison = (PoisonFlaskAbility)data.CreateAbility(owner.transform);
            poison.SetGroundFx(fx);
            var look = Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            using var elemental = new ElementalSystem(groundFx: fx, surfaceVisualConfig: look);
            poison.SetElementalSystem(elemental);
            poison.Initialize(data);
            try
            {
                Assert.AreNotEqual(0, poison.SpawnPuddleAt(Vector3.zero), "The flask leaves a poison surface");
                Assert.AreEqual(1, elemental.Surfaces.CountOf(SurfaceType.Poison));
                Assert.AreEqual(1, elemental.SurfaceVisuals.CountAlive(SurfaceType.Poison, ElementOwner.Hero),
                    "One puddle quad of the hero's poison");
                Assert.AreEqual(0, fx.ActiveCount, "Puddles are no GroundFX quads since 21.7g");
                Assert.IsNull(poison.GetComponentInChildren<Collider>(), "Ground effects have no gameplay colliders");
            }
            finally
            {
                elemental.Surfaces.Clear();
            }
        }

        [TestCase("OrcCharger", "Enemies/OrcChargerData", "BeginWindup", GroundFxShape.Capsule)]
        [TestCase("BombSlime", "Enemies/BombSlimeData", "BeginArming", GroundFxShape.Disk)]
        [TestCase("GolemBoss", "Bosses/GolemBossData", "BeginSlamTelegraph", GroundFxShape.Disk)]
        [TestCase("GolemBoss", "Bosses/GolemBossData", "BeginLeap", GroundFxShape.Disk)]
        [TestCase("FrostLichBoss", "Bosses/FrostLichBossData", "BeginIceSpikesTelegraph", GroundFxShape.Capsule)]
        [TestCase("FrostLichBoss", "Bosses/FrostLichBossData", "BeginBlizzardTelegraph", GroundFxShape.Ring)]
        [TestCase("DemonLordBoss", "Bosses/DemonLordBossData", "BeginFireChargeWindup", GroundFxShape.Capsule)]
        [TestCase("DemonLordBoss", "Bosses/DemonLordBossData", "BeginMeteorBarrageTelegraph", GroundFxShape.Disk)]
        public void EnemyAttackStartsUseGroundFxAndCleanUpOnDespawn(string prefab, string asset, string method, GroundFxShape shape)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Prefabs/Enemies/{prefab}.prefab");
            var enemy = UnityEngine.Object.Instantiate(model, owner.transform).GetComponent<EnemyBase>();
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>($"Assets/_ScriptableObjects/{asset}.asset");
            enemy.SetGroundFx(fx);
            if (enemy is BossBase boss) boss.InitializeBoss((BossData)data, owner.transform, null, null, null, null, null);
            else enemy.Initialize(data, owner.transform, null, null);

            int rendererCount = enemy.GetComponentsInChildren<Renderer>(true).Length;
            enemy.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Invoke(enemy, null);

            Assert.Greater(fx.ActiveCount, 0);
            AssertShape(shape);
            Assert.AreEqual(rendererCount, enemy.GetComponentsInChildren<Renderer>(true).Length);
            enemy.Despawn();
            fx.Tick(0f);
            Assert.AreEqual(0, fx.ActiveCount);
        }

        [Test]
        public void IceAuraWithoutPrefabFallsBackToGroundFx()
        {
            var data = ScriptableObject.CreateInstance<IceAuraAbilityData>();
            try
            {
                var ice = (IceAuraAbility)data.CreateAbility(owner.transform);
                ice.SetGroundFx(fx);
                ice.Initialize(data);
                Assert.AreEqual(1, fx.ActiveCount);
                AssertShape(GroundFxShape.Disk);
                Assert.IsNull(ice.GetComponentInChildren<Collider>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        private static void AssertColor(Color expected, Color actual)
        {
            for (int i = 0; i < 4; i++) Assert.AreEqual(expected[i], actual[i], 0.0001f);
        }

        private Color GetColor(int handle, string property)
        {
            fx.GetVisualTransform(handle).GetComponent<MeshRenderer>().GetPropertyBlock(properties);
            return properties.GetColor(property);
        }

        private MeshRenderer[] ActiveQuads() => poolRoot.GetComponentsInChildren<MeshRenderer>(false);

        private void AssertShape(GroundFxShape shape)
        {
            foreach (MeshRenderer renderer in ActiveQuads())
            {
                renderer.GetPropertyBlock(properties);
                Assert.AreEqual((float)shape, properties.GetVector("_State").w);
                if (shape == GroundFxShape.Ring && properties.GetVector("_Style").w == (float)GroundFxMotion.Telegraph)
                    Assert.Greater(properties.GetVector("_Geometry").y, 0f, "Blizzard keeps the gameplay safe eye");
            }
        }
    }
}
