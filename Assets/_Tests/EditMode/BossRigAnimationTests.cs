using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.6.4: procedural part-rig animation of the rebuilt bosses.</summary>
    public class BossRigAnimationTests
    {
        private const float Dt = 1f / 60f;

        private static readonly string[] Bosses =
        {
            "Assets/_Prefabs/Enemies/GolemBoss.prefab",
            "Assets/_Prefabs/Enemies/NecromancerBoss.prefab",
            "Assets/_Prefabs/Enemies/FrostLichBoss.prefab",
            "Assets/_Prefabs/Enemies/DemonLordBoss.prefab",
        };

        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in spawned) if (o != null) Object.DestroyImmediate(o);
            spawned.Clear();
        }

        private BossRig SpawnRig(string path, out GameObject go)
        {
            go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            spawned.Add(go);
            var rig = go.GetComponentInChildren<BossRig>(true);
            Assert.IsNotNull(rig, $"{path}: no BossRig");
            return rig;
        }

        private static void Step(BossRig rig, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt) rig.Tick(Dt);
        }

        private static float MaxDeviation(BossRig rig, string[] names, Quaternion[] rest)
        {
            float max = 0f;
            for (int i = 0; i < names.Length; i++)
                max = Mathf.Max(max, Quaternion.Angle(rest[i], rig.GetPart(names[i]).localRotation));
            return max;
        }

        [TestCaseSource(nameof(Bosses))]
        public void Profile_CoversExistingPartsOnly(string path)
        {
            var rig = SpawnRig(path, out _);
            Assert.IsNotNull(rig.Profile, $"{path}: rig profile missing");
            Assert.GreaterOrEqual(rig.Profile.parts.Length, 4, $"{path}: too few animated parts");
            foreach (var m in rig.Profile.parts)
                Assert.IsNotNull(rig.GetPart(m.part), $"{path}: profile animates missing part {m.part}");
        }

        [TestCaseSource(nameof(Bosses))]
        public void Rig_AttackPosesMoveThePartsAndSettleBackToRest(string path)
        {
            var rig = SpawnRig(path, out _);
            var names = new List<string>();
            foreach (var m in rig.Profile.parts) names.Add(m.part);
            var rest = new Quaternion[names.Count];
            for (int i = 0; i < names.Count; i++) rest[i] = rig.GetPart(names[i]).localRotation;

            rig.ResetPose();
            rig.PlayCast();
            rig.SetWindup(true);
            Step(rig, 0.8f);
            Assert.Greater(MaxDeviation(rig, names.ToArray(), rest), 8f, $"{path}: windup / cast barely moves the rig");
            rig.PlayStrike();
            Assert.AreEqual(1f, rig.StrikeWeight, 1e-4f);
            Assert.AreEqual(0f, rig.WindupWeight, 1e-4f, "Strike snaps out of the windup");
            Step(rig, 3f);
            Assert.Less(rig.StrikeWeight, 0.02f, "Strike decays");
            Assert.Less(rig.CastWeight, 0.02f, "Cast decays");

            rig.ResetPose();
            Assert.Less(MaxDeviation(rig, names.ToArray(), rest), 0.01f, $"{path}: ResetPose restores the rest pose");
        }

        [Test]
        public void HeavyBossesStep_FloatingBossesDoNot()
        {
            var golem = SpawnRig(Bosses[0], out _);
            golem.SetLocomotion(1f);
            Step(golem, 3f);
            int steps = golem.ConsumeSteps();
            Assert.GreaterOrEqual(steps, 2, "Golem stomps while walking");
            Assert.AreEqual(0, golem.ConsumeSteps(), "Steps are consumed");

            golem.SetRush(true);
            Step(golem, 1f);
            golem.ConsumeSteps();
            Step(golem, 1f);
            Assert.AreEqual(0, golem.ConsumeSteps(), "No footsteps in the air");

            var lich = SpawnRig(Bosses[2], out _);
            lich.SetLocomotion(1f);
            Step(lich, 3f);
            Assert.AreEqual(0, lich.ConsumeSteps(), "Hovering Lich has no footsteps");
        }

        [Test]
        public void GlowPulses_AndFlaresOnStrike()
        {
            var rig = SpawnRig(Bosses[3], out _);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < 180; i++)
            {
                rig.Tick(Dt);
                min = Mathf.Min(min, rig.GlowMultiplier);
                max = Mathf.Max(max, rig.GlowMultiplier);
            }
            Assert.Greater(max - min, 0.1f, "Glow pulses");
            rig.PlayStrike();
            rig.Tick(Dt);
            Assert.Greater(rig.GlowMultiplier, max, "Strike flares the glow above the idle pulse");
        }

        [Test]
        public void RigAndBossTick_AllocateNothing()
        {
            var real = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/DemonLordBossData.asset");
            var cfg = Object.Instantiate(real);
            spawned.Add(cfg);
            var hero = new GameObject("Hero");
            spawned.Add(hero);
            var go = Object.Instantiate(real.modelPrefab);
            spawned.Add(go);
            var demon = go.GetComponent<DemonLordBoss>();
            demon.InitializeBoss(cfg, hero.transform, null, new GameEventBus(), null, null, null);
            var rig = demon.Rig;
            Assert.IsNotNull(rig);

            // Warm up every channel once, including the first footstep (about 0.8 s in): the first publish of its event
            // makes Mono create the event's type object once.
            rig.SetWindup(true);
            rig.PlayCast();
            for (int i = 0; i < 120; i++) { go.transform.position += Vector3.forward * 0.05f; demon.TickRig(Dt); }

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 600; i++)
            {
                if (i == 100) rig.PlayStrike();
                if (i == 200) rig.SetRush(true);
                if (i == 300) { rig.SetRush(false); rig.PlayCast(); }
                go.transform.position += Vector3.forward * 0.05f;
                demon.TickRig(Dt);
            }
            int allocated = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocated, $"Boss rig tick must not allocate (allocated {allocated} times)");
        }

        [Test]
        public void Boss_GlowPulseOverridesTheGlowEmissionOnly()
        {
            var real = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/GolemBossData.asset");
            var cfg = Object.Instantiate(real);
            spawned.Add(cfg);
            var hero = new GameObject("Hero");
            spawned.Add(hero);
            var go = Object.Instantiate(real.modelPrefab);
            spawned.Add(go);
            var golem = go.GetComponent<GolemBoss>();
            golem.InitializeBoss(cfg, hero.transform, null, new GameEventBus(), null, null, null);

            var renderer = golem.Rig.GetPart("Body").GetComponent<MeshRenderer>();
            Color baseEmission = renderer.sharedMaterials[1].GetColor("_EmissionColor");
            golem.Rig.PlayStrike();
            golem.TickRig(Dt);

            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            Color emission = block.GetColor("_EmissionColor");
            float k = golem.Rig.GlowMultiplier;
            Assert.Greater(k, 1.2f, "Strike flare");
            Assert.AreEqual(baseEmission.r * k, emission.r, 1e-3f, "Emission = glow material emission x rig pulse");
            Assert.IsFalse(renderer.sharedMaterials[0].IsKeywordEnabled("_EMISSION"), "Base material must not compile emission");
        }

        [Test]
        public void DemonLord_AttacksDriveTheRigPoses()
        {
            var real = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/DemonLordBossData.asset");
            var cfg = Object.Instantiate(real);
            spawned.Add(cfg);
            var hero = new GameObject("Hero");
            spawned.Add(hero);
            hero.transform.position = new Vector3(0f, 0f, 6f);
            var go = Object.Instantiate(real.modelPrefab);
            spawned.Add(go);
            var demon = go.GetComponent<DemonLordBoss>();
            demon.InitializeBoss(cfg, hero.transform, null, new GameEventBus(), null, null, null);
            var rig = demon.Rig;

            demon.BeginFireChargeWindup();
            for (int i = 0; i < 30; i++) demon.TickRig(Dt);
            Assert.Greater(rig.WindupWeight, 0.9f, "Charge windup raises the arms");

            demon.BeginFireCharge();
            for (int i = 0; i < 30; i++) demon.TickRig(Dt);
            Assert.Greater(rig.RushWeight, 0.9f, "Charging leans into the rush pose");
            Assert.Less(rig.WindupWeight, 0.1f);

            demon.BeginMeteorBarrageTelegraph();
            demon.ExecuteMeteorBarrage();
            Assert.AreEqual(1f, rig.StrikeWeight, 1e-4f, "Meteors land with a strike");

            demon.InitializeBoss(cfg, hero.transform, null, new GameEventBus(), null, null, null);
            Assert.AreEqual(0f, rig.StrikeWeight, 1e-4f, "Pool reuse clears the rig");
            Assert.AreEqual(0f, rig.RushWeight, 1e-4f);
        }
    }
}
