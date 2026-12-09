using System;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    public sealed class AbilityVisualTests
    {
        [TestCase(1, 1f)]
        [TestCase(10, 1.15f)]
        [TestCase(30, 1.25f)]
        public void OrbitHitRadiiStillUseTheOriginalOverdriveAndArea(int level, float originalScale)
        {
            var owner = new GameObject("Orbit test");
            try
            {
                var shieldData = AssetDatabase.LoadAssetAtPath<GuardianShieldAbilityData>(
                    "Assets/_ScriptableObjects/Abilities/GuardianShieldData.asset");
                var swordData = AssetDatabase.LoadAssetAtPath<OrbitalCompanionAbilityData>(
                    "Assets/_ScriptableObjects/Abilities/OrbitalSmallSwordData.asset");
                var shield = owner.AddComponent<GuardianShieldAbility>();
                var sword = owner.AddComponent<OrbitalCompanionAbility>();
                shield.Initialize(shieldData);
                sword.Initialize(swordData);
                for (int i = 1; i < level; i++)
                {
                    shield.IncrementLevel();
                    sword.IncrementLevel();
                }

                Assert.That(shield.HitRadius, Is.EqualTo(0.75f * originalScale).Within(0.0001f));
                Assert.That(sword.HitRadius, Is.EqualTo(0.5f * originalScale).Within(0.0001f));

                // Even with a modifier that reaches the visual ceiling, the full area still drives damage.
                sword.ApplyModifier(ModifierType.Area, 6f);
                Assert.That(sword.HitRadius, Is.EqualTo(3.5f * originalScale).Within(0.0001f));
                Assert.That(owner.transform.Find("Orbital_0").localScale.x,
                    Is.EqualTo(AbilityVisualConfig.Default.maxScale).Within(0.0001f));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(1f, 1f)]
        [TestCase(1.15f, 1.0675f)]
        [TestCase(1.25f, 1.1125f)]
        [TestCase(3f, 1.6f)]
        [TestCase(20f, 1.6f)]
        public void VisualScaleUsesTheAuthoredGrowthAndCeiling(float mechanical, float expected)
        {
            var config = Resources.Load<AbilityVisualConfig>(AbilityVisualConfig.ResourcePath);
            Assert.That(config, Is.Not.Null);
            Assert.That(config.EvaluateScale(mechanical), Is.EqualTo(expected).Within(0.0001f));
        }

        [Test]
        public void ReusedProjectileResetsItsChildScaleWithoutResizingTheCollider()
        {
            var root = new GameObject("Projectile test");
            try
            {
                var visual = new GameObject("Visuals").transform;
                visual.SetParent(root.transform, false);
                visual.localScale = Vector3.one * 0.5f;
                var collider = root.AddComponent<SphereCollider>();
                var projectile = root.AddComponent<AbilityProjectile>();

                projectile.Initialize(10f, 5f, null, 0, null);
                projectile.ConfigureCombatContext(null, "Shooter", visualScale: 1.6f);
                Assert.That(visual.localScale.x, Is.EqualTo(0.8f).Within(0.0001f));
                Assert.That(collider.bounds.extents.x, Is.EqualTo(0.5f));

                projectile.Initialize(10f, 5f, null, 0, null);
                Assert.That(root.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(visual.localScale, Is.EqualTo(Vector3.one * 0.5f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [TestCase("DragonWhelp")]
        [TestCase("FireballProjectile")]
        [TestCase("SkyfallSpire")]
        public void PlayerPaletteMaterialsHaveNoDangerRed(string name)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(
                $"Assets/_Materials/Voxels/{name}_Mat.mat");
            var palette = (Texture2D)material.GetTexture("_BaseMap");
            Assert.That(palette, Is.Not.Null);
            foreach (Color32 pixel in palette.GetPixels32()) AssertNoDangerRed(pixel);

            var glow = AssetDatabase.LoadAssetAtPath<Material>(
                $"Assets/_Materials/Voxels/{name}_Glow_Mat.mat");
            Assert.That(glow.GetTexture("_EmissionMap"), Is.SameAs(palette));
            Color emission = glow.GetColor("_EmissionColor");
            Assert.That(emission.maxColorComponent, Is.LessThanOrEqualTo(3f));
        }

        /// <summary>
        /// Demon Lord's fireball reuses the Fireball mesh. It must keep its own red materials, otherwise
        /// recolouring the player palette also recolours the enemy projectile (red = danger, CONTEXT §7.4).
        /// </summary>
        [Test]
        public void DemonFireballDoesNotSharePlayerFireballMaterials()
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Projectiles/FireballProjectile.prefab");
            var demon = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Projectiles/DemonFireballProjectile.prefab");
            Material[] playerMats = player.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
            Material[] demonMats = demon.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
            Assert.That(demonMats, Is.Not.Empty);
            foreach (Material m in demonMats)
            {
                Assert.That(m, Is.Not.Null);
                Assert.That(playerMats, Has.No.Member(m), $"{m.name} is shared with the player Fireball");
                Assert.That(m.mainTexture, Is.Not.SameAs(playerMats[0].mainTexture), "Demon fireball uses the player palette");
            }
        }

        [Test]
        public void ScriptedColorsAndPlayerGroundPalettesHaveNoDangerRed()
        {
            var visual = new SerializedObject(AbilityVisualConfig.Default);
            var property = visual.GetIterator();
            while (property.NextVisible(true))
                if (property.propertyType == SerializedPropertyType.Color) AssertNoDangerRed(property.colorValue);

            var ground = Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH);
            foreach (GroundFxPalette palette in Enum.GetValues(typeof(GroundFxPalette)))
            {
                if (palette is GroundFxPalette.Danger or GroundFxPalette.FrostDanger) continue;
                GroundFxColors colors = ground.GetColors(palette);
                AssertNoDangerRed(colors.Fill);
                AssertNoDangerRed(colors.Rim);
            }
        }

        [TestCase(2.2f, 1f, 0.99f)]
        [TestCase(5f, 1.25f, 2.8125f)]
        public void TornadoKeepsItsOriginalSpiralScaleAndMovesWithoutAllocations(
            float radius, float overdriveScale, float expectedWidth)
        {
            var owner = new GameObject("Tornado test");
            try
            {
                var tornado = owner.AddComponent<TornadoProjectile>();
                tornado.Initialize(Vector3.zero, Vector3.forward, 5f, 0f, 0f, radius, 0f, 60f, 1f, 0f,
                    0, null, null, null, visualScale: overdriveScale);
                var spiral = owner.transform.GetChild(0);
                tornado.StepSimulation(0.01f);
                float startZ = owner.transform.position.z;
                Assert.That(GcAllocs.CanCount(), Is.True, "The GC.Alloc recorder must see allocations");
                GcAllocs.Begin();
                for (int i = 0; i < 600; i++)
                    tornado.StepSimulation(0.01f);
                int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
                Assert.That(allocations, Is.Zero, $"Tornado step allocated {allocations} times");
                Assert.That(owner.transform.position.z, Is.GreaterThan(startZ));
                Assert.That(spiral.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(spiral.localScale.x, Is.EqualTo(expectedWidth).Within(0.0001f));
                Assert.That(spiral.localScale.y, Is.EqualTo(overdriveScale).Within(0.0001f));
                Assert.That(spiral.localScale.z, Is.EqualTo(expectedWidth).Within(0.0001f));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        private static void AssertNoDangerRed(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out _);
            bool dangerRed = saturation > 0.6f && (hue < 12f / 360f || hue > 348f / 360f);
            Assert.That(dangerRed, Is.False, $"Danger red {color}");
        }
    }
}
