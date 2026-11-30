using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.6: rebuilt bosses are big, rigged and their attacks reach past the larger body.</summary>
    public class BossScaleTests
    {
        private const string HeroPrefab = "Assets/_Prefabs/Heroes/KnightVisual.prefab";
        private const string MiniBossBasePrefab = "Assets/_Prefabs/Enemies/Slime.prefab";

        // All four bosses are part rigs since 19.6.3.
        private static readonly string[] RiggedBosses =
        {
            "Assets/_Prefabs/Enemies/GolemBoss.prefab",
            "Assets/_Prefabs/Enemies/NecromancerBoss.prefab",
            "Assets/_Prefabs/Enemies/FrostLichBoss.prefab",
            "Assets/_Prefabs/Enemies/DemonLordBoss.prefab",
        };

        private const string DemonPrefab = "Assets/_Prefabs/Enemies/DemonLordBoss.prefab";
        private const string DemonData = "Assets/_ScriptableObjects/Bosses/DemonLordBossData.asset";

        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in spawned) if (o != null) Object.DestroyImmediate(o);
            spawned.Clear();
        }

        private Bounds RendererBounds(string path, float scale = 1f)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, $"Missing {path}");
            var go = Object.Instantiate(prefab);
            spawned.Add(go);
            go.transform.localScale *= scale;
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            Assert.IsNotEmpty(renderers, $"{path} has no renderers");
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static float TopArea(Bounds b) => b.size.x * b.size.z;

        [TestCaseSource(nameof(RiggedBosses))]
        public void RiggedBoss_IsAtLeastThreeHeroesAndTwoMiniBossesFromAbove(string path)
        {
            float boss = TopArea(RendererBounds(path));
            float hero = TopArea(RendererBounds(HeroPrefab));
            float miniBoss = TopArea(RendererBounds(MiniBossBasePrefab, 1.85f));
            Assert.GreaterOrEqual(boss, hero * 3f, $"{path}: top area {boss:F1} m² vs hero {hero:F1} m²");
            Assert.GreaterOrEqual(boss, miniBoss * 2f, $"{path}: top area {boss:F1} m² vs mini-boss {miniBoss:F1} m²");
        }

        [TestCaseSource(nameof(RiggedBosses))]
        public void RiggedBoss_HasPartRigAndColliderMatchingTheModel(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var rig = prefab.transform.Find("Visuals").GetComponent<BossRig>();
            Assert.IsNotNull(rig, $"{path}: Visuals needs a BossRig");
            Assert.GreaterOrEqual(rig.PartCount, 4, $"{path}: expected separate animated parts");

            Bounds b = RendererBounds(path);
            var capsule = prefab.GetComponent<CapsuleCollider>();
            Assert.IsNotNull(capsule);
            float halfWidth = Mathf.Max(b.size.x, b.size.z) * 0.5f;
            Assert.That(capsule.radius, Is.InRange(halfWidth * 0.55f, halfWidth), $"{path}: collider radius vs model half-width {halfWidth:F2}");
            Assert.GreaterOrEqual(capsule.height, b.size.y * 0.8f, $"{path}: collider height vs model height {b.size.y:F2}");
        }

        [Test]
        public void Golem_AttackRadiiReachWellPastTheBody()
        {
            var data = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/GolemBossData.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/GolemBoss.prefab");
            float body = prefab.GetComponent<CapsuleCollider>().radius;
            Assert.GreaterOrEqual(data.slamRadius - body, 3.0f, "Slam must cover a dodge-worthy ring around the body");
            Assert.GreaterOrEqual(data.leapImpactRadius - body, 2.0f, "Leap impact must reach past the body");
            Assert.GreaterOrEqual(data.rubbleZoneRadius - body, 1.5f, "Rubble must be visible around the body");
            Assert.Greater(data.slamTriggerRange, data.slamRadius, "Golem starts the slam before the hero is inside it");
        }

        [Test]
        public void Necromancer_KeepsItsDistanceFromTheBodyEdge()
        {
            var data = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/NecromancerBossData.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/NecromancerBoss.prefab");
            float body = prefab.GetComponent<CapsuleCollider>().radius;
            Assert.GreaterOrEqual(data.stopDistance - body, 8.0f, "Caster stops well before its body reaches the hero");
            Assert.GreaterOrEqual(data.teleportMinDistance - body, 6.0f, "Teleport must not land the body on the hero");
            Assert.Greater(data.teleportMaxDistance, data.teleportMinDistance);
            Assert.GreaterOrEqual(data.contactRadius, body, "Contact reach covers the body");
        }

        [Test]
        public void FrostLich_SpikesAndBlizzardReachPastTheBody()
        {
            var data = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/FrostLichBossData.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/FrostLichBoss.prefab");
            float body = prefab.GetComponent<CapsuleCollider>().radius;
            Assert.GreaterOrEqual(data.spikeLineLength - body, 9.0f, "Ice spikes reach far past the body");
            Assert.GreaterOrEqual(data.blizzardSafeInnerRadius - body, 2.0f, "Blizzard eye leaves a dodge ring around the body");
            Assert.GreaterOrEqual(data.blizzardOuterRadius - data.blizzardSafeInnerRadius, 5.5f, "Blizzard ring stays wide");
            Assert.Less(data.frostStopDistance, data.blizzardOuterRadius, "Lich stops inside its blizzard reach");
            Assert.Greater(data.frostStopDistance, data.blizzardSafeInnerRadius, "Lich stops outside the safe eye");
            Assert.GreaterOrEqual(data.contactRadius, body, "Contact reach covers the body");
        }

        [Test]
        public void PartRigBosses_HaveNoLegacyFlipbookOrPoseMeshes()
        {
            foreach (string path in new[] { "Assets/_Prefabs/Enemies/NecromancerBoss.prefab", "Assets/_Prefabs/Enemies/FrostLichBoss.prefab", DemonPrefab })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNull(prefab.GetComponentInChildren<ProjectB.Visuals.VoxelMeshAnimator>(true), $"{path}: flipbook would swap a part's mesh");
                var boss = prefab.GetComponent<BossBase>();
                var so = new SerializedObject(boss);
                var fields = path == DemonPrefab
                    ? new[] { "meshAnimator", "bodyMeshFilter", "chargePoseMesh", "castMesh" }
                    : new[] { "meshAnimator", "bodyMeshFilter", "castMesh" };
                foreach (string field in fields)
                    Assert.IsNull(so.FindProperty(field).objectReferenceValue, $"{path}: {field} must be cleared for the part rig");
            }
        }

        [Test]
        public void DemonLord_ChargeAndMeteorsFitTheBody()
        {
            var data = AssetDatabase.LoadAssetAtPath<BossData>(DemonData);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DemonPrefab);
            float body = prefab.GetComponent<CapsuleCollider>().radius;
            // Old body: r 1.0 with hit 1.45, trigger 10.5, distance 11, contact 1.65 — the same reach past the edge.
            Assert.GreaterOrEqual(data.demonChargeHitRadius - body, 0.4f, "Charge hits just past the body edge");
            Assert.GreaterOrEqual(data.demonChargeTriggerRange - body, 9.0f, "Charge starts from far away");
            Assert.GreaterOrEqual(data.demonChargeDistance - body, 9.5f, "Charge travels far past the body");
            Assert.Greater(data.demonChargeDistance, data.demonChargeTriggerRange, "Charge runs through the hero it was aimed at");
            Assert.GreaterOrEqual(data.contactRadius, body, "Contact reach covers the body");
            Assert.GreaterOrEqual(data.demonMeteorSpreadMin, data.demonMeteorRadius, "Outer meteors do not stack on the hero zone");
            Assert.Greater(data.demonMeteorSpreadMax, data.demonMeteorSpreadMin);
            Assert.That(data.demonEnrageScaleMultiplier, Is.InRange(1f, 1.15f), "Phase 2 growth must not make the 7 m body enormous");
            Assert.Greater(data.demonMeteorSpreadMin, body * data.demonEnrageScaleMultiplier + data.demonMeteorRadius * 0.5f,
                "Mirroring a zone away from the body needs the spread to exceed the keep-out radius");
        }

        private DemonLordBoss SpawnDemon(out BossData cfg, out Transform hero)
        {
            var real = AssetDatabase.LoadAssetAtPath<BossData>(DemonData);
            cfg = Object.Instantiate(real);
            cfg.hp = 400;
            spawned.Add(cfg);
            var heroGo = new GameObject("Hero");
            spawned.Add(heroGo);
            hero = heroGo.transform;
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(DemonPrefab), Vector3.zero, Quaternion.identity);
            spawned.Add(go);
            var demon = go.GetComponent<DemonLordBoss>();
            demon.InitializeBoss(cfg, hero, null, new ProjectB.Core.Events.GameEventBus(), null, null, null);
            return demon;
        }

        [Test]
        public void DemonLord_Phase2GrowsBodyAndAttacksTogetherAndHeatsTheGlow()
        {
            DemonLordBoss demon = SpawnDemon(out BossData cfg, out Transform hero);
            float body1 = demon.BodyRadius;
            float charge1 = demon.ChargeHitRadius;
            Assert.AreEqual(demon.GetComponent<CapsuleCollider>().radius, body1, 1e-4f);
            Assert.IsFalse(demon.IsEnragedGlowActive);

            var parts = demon.GetComponentsInChildren<MeshRenderer>(true);
            Material calmGlow = parts[0].sharedMaterials[1];

            demon.TakeDamage(250);
            Assert.IsTrue(demon.IsEnraged);
            Assert.IsTrue(demon.IsEnragedGlowActive, "Phase 2 swaps in the hot glow material");
            foreach (var mr in parts)
                if (mr.sharedMaterials.Length > 1) Assert.AreNotSame(calmGlow, mr.sharedMaterials[1], $"{mr.name} keeps the calm glow");
            Assert.AreEqual(1f, demon.ScaleMultiplier, 1e-4f, "Growth is gradual, not a pop");

            demon.TickEnrageGrowth(cfg.demonEnrageGrowDuration * 0.5f);
            Assert.That(demon.ScaleMultiplier, Is.InRange(1.001f, cfg.demonEnrageScaleMultiplier - 0.001f));
            demon.TickEnrageGrowth(10f);
            float grow = cfg.demonEnrageScaleMultiplier;
            Assert.AreEqual(grow, demon.ScaleMultiplier, 1e-4f);
            Assert.AreEqual(body1 * grow, demon.BodyRadius, 1e-3f, "Collider radius grows with the model");
            Assert.AreEqual(charge1 * grow, demon.ChargeHitRadius, 1e-3f, "Charge reach grows with the body");
            Assert.Greater(demon.ChargeHitRadius - demon.BodyRadius, 0.4f, "Charge still reaches past the grown body");

            // Pool reuse returns to phase 1 size and glow.
            demon.InitializeBoss(cfg, hero, null, new ProjectB.Core.Events.GameEventBus(), null, null, null);
            Assert.AreEqual(1f, demon.ScaleMultiplier, 1e-4f);
            Assert.AreEqual(body1, demon.BodyRadius, 1e-4f);
            Assert.IsFalse(demon.IsEnragedGlowActive);
            Assert.AreSame(calmGlow, parts[0].sharedMaterials[1]);
        }

        [Test]
        public void DemonLord_MeteorZonesNeverHideUnderTheBody()
        {
            DemonLordBoss demon = SpawnDemon(out BossData cfg, out Transform hero);
            hero.position = new Vector3(0f, 0f, 2.5f);                   // hugging the 1.8 m body
            float keepOut = demon.BodyRadius + cfg.demonMeteorRadius * 0.5f;
            for (int run = 0; run < 40; run++)
            {
                int count = demon.BeginMeteorBarrageTelegraph();
                for (int i = 1; i < count; i++)
                {
                    Vector3 p = demon.GetMeteorZonePosition(i);
                    Assert.Greater(new Vector2(p.x, p.z).magnitude, keepOut, $"Zone {i} lands under the boss at {p}");
                }
            }
        }
    }
}
