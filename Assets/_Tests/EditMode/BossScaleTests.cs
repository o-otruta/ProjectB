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

        // Bosses migrated to part rigs so far. 19.6.3 adds Demon Lord.
        private static readonly string[] RiggedBosses =
        {
            "Assets/_Prefabs/Enemies/GolemBoss.prefab",
            "Assets/_Prefabs/Enemies/NecromancerBoss.prefab",
            "Assets/_Prefabs/Enemies/FrostLichBoss.prefab",
        };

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
            foreach (string path in new[] { "Assets/_Prefabs/Enemies/NecromancerBoss.prefab", "Assets/_Prefabs/Enemies/FrostLichBoss.prefab" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNull(prefab.GetComponentInChildren<ProjectB.Visuals.VoxelMeshAnimator>(true), $"{path}: flipbook would swap a part's mesh");
                var boss = prefab.GetComponent<BossBase>();
                var so = new SerializedObject(boss);
                foreach (string field in new[] { "meshAnimator", "bodyMeshFilter", "castMesh" })
                    Assert.IsNull(so.FindProperty(field).objectReferenceValue, $"{path}: {field} must be cleared for the part rig");
            }
        }
    }
}
