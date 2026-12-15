using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Visuals;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Enemy attack motion (22.3f): a biting enemy lunges its model at the target and comes back, a thrower leans back
    /// over the windup and kicks forward on the throw, and models with attack frames show them meanwhile. Only the child
    /// model moves; the root, its collider and the logic stay put.
    /// </summary>
    public class EnemyAttackMotionTests
    {
        private const string RaiderPrefabPath = "Assets/_Prefabs/Enemies/GoblinRaider.prefab";
        private const string BatPrefabPath = "Assets/_Prefabs/Enemies/Bat.prefab";
        private const string BatDataPath = "Assets/_ScriptableObjects/Enemies/BatData.asset";
        private const string ShooterPrefabPath = "Assets/_Prefabs/Enemies/GoblinShooter.prefab";
        private const string ChargerPrefabPath = "Assets/_Prefabs/Enemies/OrcCharger.prefab";
        private const string GoblinWeaponPath = "Assets/_ScriptableObjects/Weapons/EnemyGoblinWeaponData.asset";
        private const string EnemyDataFolder = "Assets/_ScriptableObjects/Enemies/";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float Step = 0.01f;

        private readonly List<Object> created = new List<Object>();
        private readonly List<EnemyProjectilePool> pools = new List<EnemyProjectilePool>();
        private readonly Dictionary<EnemyBase, Action<float>> motionTicks = new Dictionary<EnemyBase, Action<float>>();
        private AttackMotionConfig config;

        private sealed class FakeHero : MonoBehaviour, IDamageable
        {
            public int Bites;
            public bool IsDead => false;
            public void TakeDamage(int amount) => Bites++;
        }

        [SetUp]
        public void SetUp()
        {
            config = Track(ScriptableObject.CreateInstance<AttackMotionConfig>());
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < pools.Count; i++) pools[i].Dispose();
            pools.Clear();
            motionTicks.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- lunge

        [Test]
        public void Bite_LungesOnlyTheModel_AtTheTarget_AndBringsItBack()
        {
            EnemyBase enemy = SpawnBiter(out FakeHero hero, out Transform visuals);
            enemy.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // the model's local axes differ from the world's
            Vector3 rootBefore = enemy.transform.position;
            Vector3 restLocal = visuals.localPosition;
            Vector3 toHero = (hero.transform.position - rootBefore).normalized;

            float peak = 0f;
            for (int i = 0; i < 40; i++)
            {
                enemy.Tick(Step);
                Assert.AreEqual(rootBefore, enemy.transform.position, "The root (and its collider) never moves");
                peak = Mathf.Max(peak, Vector3.Dot(visuals.position - enemy.transform.position - RestOffset(enemy, restLocal), toHero));
            }

            Assert.AreEqual(1, hero.Bites, "One bite in this time");
            Assert.AreEqual(config.lungeDistance, peak, 0.01f, "The model reached the lunge distance towards the hero");
            Assert.AreEqual(restLocal, visuals.localPosition, "The model is back at rest");
            Assert.IsFalse(enemy.AttackMotion.IsPlaying);
        }

        [Test]
        public void Lunge_IsFastOut_AndSoftBack()
        {
            EnemyBase enemy = SpawnBiter(out _, out _);
            enemy.Tick(Step); // the bite
            float outTime = 0f;
            while (enemy.AttackMotion.CurrentPhase == EnemyAttackMotion.Phase.LungeOut && outTime < 1f)
            {
                Animate(enemy, Step);
                outTime += Step;
                if (outTime <= Step + 1e-4f)
                    Assert.Greater(enemy.AttackMotion.Offset, config.lungeDistance * 0.25f, "A snap: a quarter of the way in the first step");
            }
            Assert.AreEqual(config.lungeOut, outTime, Step + 1e-4f);
            float backTime = 0f;
            while (enemy.AttackMotion.IsPlaying && backTime < 1f)
            {
                Animate(enemy, Step);
                backTime += Step;
            }
            Assert.AreEqual(config.lungeBack, backTime, Step + 1e-4f);
        }

        [Test]
        public void Lunge_ScalesWithTheEnemyType_AndBossesAndZeroScaleDoNotMove()
        {
            EnemyBase small = SpawnBiter(out FakeHero hero, out Transform visuals, scale: 0.8f);
            float peak = PeakOffset(small);
            Assert.AreEqual(config.lungeDistance * 0.8f, peak, 0.01f);

            EnemyBase still = SpawnBiter(out _, out Transform stillVisuals, scale: 0f);
            Vector3 rest = stillVisuals.localPosition;
            for (int i = 0; i < 10; i++) still.Tick(Step);
            Assert.IsFalse(still.AttackMotion.IsPlaying, "attackMotionScale 0 = no motion");
            Assert.AreEqual(rest, stillVisuals.localPosition);

            EnemyBase boss = SpawnBiter(out FakeHero bossTarget, out Transform bossVisuals, boss: true);
            rest = bossVisuals.localPosition;
            for (int i = 0; i < 10; i++) boss.Tick(Step);
            Assert.AreEqual(1, bossTarget.Bites, "The boss bit");
            Assert.IsFalse(boss.AttackMotion.IsPlaying, "Bosses have their own animation");
            Assert.AreEqual(rest, bossVisuals.localPosition);

            config.enabled = false;
            EnemyBase off = SpawnBiter(out _, out _);
            off.Tick(Step);
            Assert.IsFalse(off.AttackMotion.IsPlaying, "The config switch turns it off");
        }

        [Test]
        public void FrozenOrStunned_DropsTheLunge_AndStartsNone()
        {
            EnemyBase enemy = SpawnBiter(out FakeHero hero, out Transform visuals);
            Vector3 rest = visuals.localPosition;
            enemy.Tick(Step);
            Animate(enemy, Step * 3f);
            Assert.AreNotEqual(rest, visuals.localPosition, "Mid-lunge");

            enemy.ApplyFreeze(1f);
            enemy.Tick(Step);
            Assert.IsFalse(enemy.AttackMotion.IsPlaying, "The freeze drops the lunge");
            Assert.AreEqual(rest, visuals.localPosition, "The frozen model stands at rest");

            EnemyBase stunned = SpawnBiter(out FakeHero stunnedTarget, out Transform stunnedVisuals);
            stunned.ApplyEnvironmentElement(Element.Water, ElementOwner.Hero);
            stunned.ApplyEnvironmentElement(Element.Lightning, ElementOwner.Hero);
            Assert.IsTrue(stunned.HasStatus(StatusFlags.Stunned), "Lightning on a wet enemy stuns it");
            for (int i = 0; i < 10; i++) stunned.Tick(Step);
            Assert.AreEqual(0, stunnedTarget.Bites, "A stunned enemy does not bite");
            Assert.IsFalse(stunned.AttackMotion.IsPlaying, "...and does not lunge");
            Assert.AreEqual(rest, stunnedVisuals.localPosition);
        }

        [Test]
        public void PoolReturn_PutsTheModelBackAtRest()
        {
            EnemyBase raider = SpawnPrefabBiter(RaiderPrefabPath, out _, out Transform visuals);
            VoxelMeshAnimator animator = visuals.GetComponentInChildren<VoxelMeshAnimator>(true);
            Vector3 rest = visuals.localPosition;
            raider.Tick(Step);
            Animate(raider, Step * 2f);
            Assert.IsTrue(animator.IsShowingAction, "Mid-attack");

            raider.Despawn();
            Assert.IsFalse(raider.AttackMotion.IsPlaying);
            Assert.AreEqual(rest, visuals.localPosition);
            Assert.IsFalse(animator.IsShowingAction, "The walk frames are back");
        }

        [Test]
        public void FlyingEnemy_LungeAddsToItsBobbing()
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>(BatDataPath);
            EnemyBase bat = SpawnPrefabBiter(BatPrefabPath, out _, out Transform visuals, data);
            VoxelMeshAnimator bob = visuals.GetComponentInChildren<VoxelMeshAnimator>(true);
            Assert.IsTrue(bob.EnableBobbing && bob.BobbingTransform == visuals, "The bat's animator bobs its model");

            bob.Advance(0.1f);
            Vector3 bobbed = visuals.localPosition;
            bat.Tick(Step);
            Animate(bat, config.lungeOut);
            Vector3 lunge = bob.AdditionalOffset;
            Assert.AreEqual(config.lungeDistance * data.attackMotionScale, lunge.magnitude, 0.01f, "The lunge goes through the animator");
            AssertNear(bobbed + lunge, visuals.localPosition, "Lunge on top of the bob");

            bob.Advance(0.1f);
            Assert.AreNotEqual(bobbed.y, visuals.localPosition.y, "The bob goes on during the lunge");
            Assert.AreEqual(lunge.x, visuals.localPosition.x - bobbed.x, 0.0001f, "...and keeps the lunge");

            Animate(bat, 1f);
            Assert.AreEqual(Vector3.zero, bob.AdditionalOffset);
            bob.Advance(0.1f);
            Assert.AreEqual(bobbed.x, visuals.localPosition.x, 0.0001f, "Only the bob is left");
            Assert.AreEqual(bobbed.z, visuals.localPosition.z, 0.0001f);
        }

        // ---------------------------------------------------------------- windup

        [Test]
        public void Windup_LeansBackAndStretches_ThenKicksForwardOnTheThrow()
        {
            ShootingEnemy shooter = SpawnShooter(0.35f, out EnemyProjectilePool projectiles, out Transform hero);
            Transform visuals = shooter.transform.Find("Visuals");
            VoxelMeshAnimator animator = visuals.GetComponentInChildren<VoxelMeshAnimator>(true);
            MeshFilter filter = animator.TargetMeshFilter;
            Vector3 rest = visuals.localPosition;
            Vector3 restScale = visuals.localScale;
            Vector3 toHero = (hero.position - shooter.transform.position).normalized;

            BeginShot(shooter);
            Assert.AreEqual(EnemyAttackMotion.Phase.Windup, shooter.AttackMotion.CurrentPhase);
            Assert.AreSame(animator.ActionFrames[0], filter.sharedMesh, "The wind-up frame: stone over the head");
            Animate(shooter, 0.35f);
            Assert.AreEqual(-config.windupLean, Vector3.Dot(visuals.localPosition - rest, LocalDir(shooter, toHero)), 0.01f, "Leaned back");
            Assert.AreEqual(restScale.y * (1f + config.windupStretch), visuals.localScale.y, 0.001f, "Stretched up");

            shooter.TickWindup(0.36f);
            Assert.AreEqual(1, projectiles.ActiveProjectiles.Count, "Thrown");
            Assert.AreEqual(EnemyAttackMotion.Phase.ReleaseOut, shooter.AttackMotion.CurrentPhase);
            Assert.AreSame(animator.ActionFrames[1], filter.sharedMesh, "The throw frame");
            Animate(shooter, config.lungeOut);
            Assert.AreEqual(config.releaseKick, Vector3.Dot(visuals.localPosition - rest, LocalDir(shooter, toHero)), 0.01f, "Kicked forward");
            Animate(shooter, 1f);
            Assert.AreEqual(rest, visuals.localPosition);
            Assert.AreEqual(restScale, visuals.localScale);
            Assert.IsFalse(animator.IsShowingAction);
        }

        [Test]
        public void Windup_CutByAFreeze_DropsAtOnce_AndAShockEasesBack()
        {
            ShootingEnemy shooter = SpawnShooter(0.35f, out _, out _);
            Transform visuals = shooter.transform.Find("Visuals");
            Vector3 rest = visuals.localPosition;
            Vector3 restScale = visuals.localScale;

            BeginShot(shooter);
            Animate(shooter, 0.2f);
            shooter.ApplyFreeze(0.5f);
            Animate(shooter, Step);
            Assert.IsFalse(shooter.AttackMotion.IsPlaying);
            Assert.AreEqual(rest, visuals.localPosition);
            Assert.AreEqual(restScale, visuals.localScale);

            shooter.ClearFreeze();
            typeof(ShootingEnemy).GetMethod("CancelShot", Private).Invoke(shooter, null);
            BeginShot(shooter);
            Animate(shooter, 0.2f);
            typeof(ShootingEnemy).GetMethod("CancelShot", Private).Invoke(shooter, null);
            Assert.AreEqual(EnemyAttackMotion.Phase.Settle, shooter.AttackMotion.CurrentPhase, "A called-off windup eases back");
            Animate(shooter, 1f);
            Assert.AreEqual(rest, visuals.localPosition);
            Assert.AreEqual(restScale, visuals.localScale);
        }

        // ---------------------------------------------------------------- frames

        [Test]
        public void AttackFrames_ReplaceTheWalkFrames_AndGiveThemBack()
        {
            EnemyBase raider = SpawnPrefabBiter(RaiderPrefabPath, out _, out Transform visuals);
            VoxelMeshAnimator animator = visuals.GetComponentInChildren<VoxelMeshAnimator>(true);
            MeshFilter filter = animator.TargetMeshFilter;
            var walk = new HashSet<Mesh>(animator.Frames);

            raider.Tick(Step);
            Assert.AreSame(animator.ActionFrames[0], filter.sharedMesh, "Wind-up frame as the lunge starts");
            animator.Advance(0.05f);
            Assert.AreSame(animator.ActionFrames[0], filter.sharedMesh, "The walk loop does not overwrite it");
            Animate(raider, config.lungeOut + Step * 0.5f);
            Assert.AreSame(animator.ActionFrames[1], filter.sharedMesh, "Strike frame from the peak on");
            Animate(raider, 1f);
            Assert.IsTrue(walk.Contains(filter.sharedMesh), "Back to a walk frame");
            animator.Advance(0.1f);
            Assert.IsTrue(walk.Contains(filter.sharedMesh));
        }

        [Test]
        public void ChargePose_TakesOverFromALunge()
        {
            EnemyBase charger = SpawnPrefabBiter(ChargerPrefabPath, out _, out Transform visuals,
                AssetDatabase.LoadAssetAtPath<EnemyData>(EnemyDataFolder + "OrcChargerData.asset"));
            MeshFilter filter = visuals.GetComponentInChildren<VoxelMeshAnimator>(true).TargetMeshFilter;
            Mesh chargePose = (Mesh)typeof(ChargerEnemy).GetField("chargePoseMesh", Private).GetValue(charger);
            Assert.IsNotNull(chargePose);

            charger.Tick(Step);
            Assert.IsTrue(charger.AttackMotion.IsPlaying, "The orc bit and lunges");
            ((ChargerEnemy)charger).BeginWindup();
            Assert.IsFalse(charger.AttackMotion.IsPlaying, "The charge drops the lunge");
            Animate(charger, 1f);
            Assert.AreSame(chargePose, filter.sharedMesh, "The charge pose stays");
        }

        [Test]
        public void Prefabs_CarryTheirAttackFrames_AndTypesTheirMotionScale()
        {
            AssertFrames("GoblinRaider", "GoblinRaider_Attack_00", "GoblinRaider_Attack_01");
            AssertFrames("OrcCharger", "OrcCharger_Attack_00", "OrcCharger_Attack_01");
            AssertFrames("ShieldOrc", "ShieldOrc_Attack_00", "ShieldOrc_Attack_01");
            AssertFrames("GoblinShooter", "GoblinShooter_Throw_00", "GoblinShooter_Throw_01");
            AssertFrames("GoblinShaman", "GoblinShaman_Cast_00", "GoblinShaman_Cast_01");
            AssertFrames("SwampZombie", "SwampZombie_Attack_00", "SwampZombie_Attack_01");
            AssertFrames("BloatedCorpse", "BloatedCorpse_Attack_00", "BloatedCorpse_Attack_01");
            AssertFrames("SkeletonArcher", "SkeletonArcher_Shoot_00", "SkeletonArcher_Shoot_01");
            AssertFrames("BogWitch", "BogWitch_Cast_00", "BogWitch_Cast_01");
            AssertFrames("Snowling", "Snowling_Attack_00", "Snowling_Attack_01");
            AssertFrames("Yeti", "Yeti_Attack_00", "Yeti_Attack_01");
            AssertFrames("SnowmanArcher", "SnowmanArcher_Shoot_00", "SnowmanArcher_Shoot_01");
            AssertFrames("IceMage", "IceMage_Cast_00", "IceMage_Cast_01");

            AssertScale("OrcChargerData", 1.3f);
            AssertScale("ShieldOrcData", 1.3f);
            AssertScale("SlimeData", 0.8f);
            AssertScale("BatData", 0.8f);
            AssertScale("GoblinRaiderData", 0.8f);
            AssertScale("BombSlimeData", 0f);
        }

        [Test]
        public void CorpseSpitFrames_ReleaseCancelAndReturnToMelee_WithoutAllocating()
        {
            EnemyBase corpse = SpawnPrefabBiter("Assets/_Prefabs/Enemies/BloatedCorpse.prefab", out _, out Transform visuals);
            var animator = visuals.GetComponentInChildren<VoxelMeshAnimator>();
            EnemyAttackMotion motion = corpse.AttackMotion;
            Transform root = corpse.transform;
            Vector3 target = Vector3.forward * 4f;
            animator.Play();

            motion.BeginWindup(root, target, 0.6f, 1f, secondary: true);
            StringAssert.Contains("BloatedCorpse_Spit_00", AssetDatabase.GetAssetPath(animator.TargetMeshFilter.sharedMesh));
            motion.Release();
            StringAssert.Contains("BloatedCorpse_Spit_01", AssetDatabase.GetAssetPath(animator.TargetMeshFilter.sharedMesh));
            motion.Cancel();
            Assert.IsFalse(animator.IsShowingAction);
            motion.Lunge(root, target, 1f);
            Assert.AreSame(animator.ActionFrames[0], animator.TargetMeshFilter.sharedMesh);
            motion.Tick(config.lungeOut + Step);
            Assert.AreSame(animator.ActionFrames[1], animator.TargetMeshFilter.sharedMesh);
            motion.Stop();
            animator.Advance(Step);

            Assert.IsTrue(GcAllocs.CanCount());
            GcAllocs.Begin();
            for (int i = 0; i < 100; i++)
            {
                motion.BeginWindup(root, target, 0.6f, 1f, secondary: true);
                motion.Release();
                motion.Cancel();
                motion.Lunge(root, target, 1f);
                motion.Tick(config.lungeOut + Step);
                motion.Stop();
                animator.Advance(Step);
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations);
            Assert.IsFalse(animator.IsShowingAction);
        }

        // ---------------------------------------------------------------- cost

        [Test]
        public void Motion_DoesNotAllocate()
        {
            EnemyBase raider = SpawnPrefabBiter(RaiderPrefabPath, out FakeHero hero, out _);
            ShootingEnemy shooter = SpawnShooter(0.35f, out _, out Transform shooterTarget);
            Cycle(raider, hero.transform, shooter, shooterTarget); // first-use work outside the measurement

            Assert.IsTrue(GcAllocs.CanCount(), "The allocation counter works");
            GcAllocs.Begin();
            for (int i = 0; i < 20; i++) Cycle(raider, hero.transform, shooter, shooterTarget);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, $"20 lunges and windups allocated {allocations} times");
        }

        // The hooks in the attack code are single calls into the motion: the cycle drives the motion directly, so the
        // reflection that resets attack cooldowns stays out of the count.
        private void Cycle(EnemyBase biter, Transform biterTarget, ShootingEnemy shooter, Transform shooterTarget)
        {
            biter.AttackMotion.Lunge(biter.transform, biterTarget.position, 1f);
            for (int i = 0; i < 25; i++) Animate(biter, Step);
            shooter.AttackMotion.BeginWindup(shooter.transform, shooterTarget.position, 0.35f, 1f);
            for (int i = 0; i < 40; i++) Animate(shooter, Step);
            shooter.AttackMotion.Release();
            for (int i = 0; i < 25; i++) Animate(shooter, Step);
        }

        // ---------------------------------------------------------------- plumbing

        private EnemyBase SpawnBiter(out FakeHero hero, out Transform visuals, float scale = 1f, bool boss = false)
        {
            hero = Track(new GameObject("AttackMotionHero")).AddComponent<FakeHero>();
            hero.transform.position = new Vector3(1f, 0f, 0.4f);

            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.speed = 0f; // stands still: the root must not move for its own reasons
            data.contactRadius = 2f;
            data.damageCooldown = 1f;
            data.attackMotionScale = scale;

            var go = Track(new GameObject("AttackMotionEnemy"));
            go.AddComponent<CapsuleCollider>();
            visuals = new GameObject("Visuals").transform;
            visuals.SetParent(go.transform, false);
            visuals.localPosition = new Vector3(0f, 0.2f, 0f);
            visuals.localScale = new Vector3(1.1f, 0.9f, 1f);
            EnemyBase enemy = boss ? go.AddComponent<HitFeelTestBoss>() : go.AddComponent<EnemyBase>();
            enemy.Initialize(data, hero.transform, null, new GameEventBus());
            enemy.AttackMotion.SetConfig(config);
            ResetBite(enemy);
            return enemy;
        }

        private EnemyBase SpawnPrefabBiter(string prefabPath, out FakeHero hero, out Transform visuals, EnemyData data = null)
        {
            hero = Track(new GameObject("AttackMotionHero")).AddComponent<FakeHero>();
            hero.transform.position = new Vector3(0f, 0f, 0.9f);
            if (data == null)
            {
                data = Track(ScriptableObject.CreateInstance<EnemyData>());
                data.speed = 0f;
                data.contactRadius = 2f;
            }
            var go = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)));
            EnemyBase enemy = go.GetComponent<EnemyBase>();
            enemy.PlaceAt(Vector3.zero);
            enemy.Initialize(data, hero.transform, null, new GameEventBus());
            enemy.AttackMotion.SetConfig(config);
            ResetBite(enemy);
            visuals = go.transform.Find("Visuals");
            return enemy;
        }

        private ShootingEnemy SpawnShooter(float windup, out EnemyProjectilePool projectiles, out Transform hero)
        {
            hero = Track(new GameObject("AttackMotionShooterHero")).transform;
            hero.position = new Vector3(3f, 0f, 8f);
            var data = Track(ScriptableObject.CreateInstance<ShootingEnemyData>());
            data.weaponData = AssetDatabase.LoadAssetAtPath<WeaponData>(GoblinWeaponPath);
            data.stopDistance = 10f;
            data.attackTimingJitter = 0f;
            data.windupSeconds = windup;
            projectiles = new EnemyProjectilePool();
            pools.Add(projectiles);
            var shooter = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ShooterPrefabPath)))
                .GetComponent<ShootingEnemy>();
            shooter.PlaceAt(Vector3.zero);
            shooter.SetProjectilePool(projectiles);
            shooter.Initialize(data, hero, null, new GameEventBus(), 1f);
            shooter.AttackMotion.SetConfig(config);
            return shooter;
        }

        private static void ResetBite(EnemyBase enemy) =>
            typeof(EnemyBase).GetField("lastDamageTime", Private).SetValue(enemy, -100f);

        /// <summary>The shot is ready and the hero in range: the next attack frame begins the windup.</summary>
        private static void BeginShot(ShootingEnemy shooter)
        {
            typeof(ShootingEnemy).GetField("nextFireTime", Private).SetValue(shooter, Time.time - 5f);
            typeof(ShootingEnemy).GetField("wasInRange", Private).SetValue(shooter, true);
            typeof(ShootingEnemy).GetMethod("UpdateAttack", Private).Invoke(shooter, null);
        }

        private static readonly MethodInfo TickMotion = typeof(EnemyBase).GetMethod("TickAttackMotion", Private);

        /// <summary>Runs only the attack motion of <paramref name="enemy"/> for <paramref name="seconds"/> in small steps.</summary>
        private void Animate(EnemyBase enemy, float seconds)
        {
            // A bound delegate, made once per enemy: Invoke would box the step on every call.
            if (!motionTicks.TryGetValue(enemy, out Action<float> tick))
            {
                tick = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), enemy, TickMotion);
                motionTicks.Add(enemy, tick);
            }
            for (float t = 0f; t < seconds - 1e-5f; t += Step) tick(Mathf.Min(Step, seconds - t));
        }

        private float PeakOffset(EnemyBase enemy)
        {
            float peak = 0f;
            enemy.Tick(Step);
            for (int i = 0; i < 40; i++)
            {
                Animate(enemy, Step);
                peak = Mathf.Max(peak, enemy.AttackMotion.Offset);
            }
            return peak;
        }

        private static Vector3 RestOffset(EnemyBase enemy, Vector3 restLocal) =>
            enemy.transform.TransformVector(restLocal);

        private static Vector3 LocalDir(EnemyBase enemy, Vector3 worldDirection)
        {
            Vector3 local = enemy.transform.InverseTransformDirection(worldDirection);
            local.y = 0f;
            return local.normalized;
        }

        private static void AssertFrames(string prefabName, string first, string second)
        {
            string path = $"Assets/_Prefabs/Enemies/{prefabName}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab, path);
            VoxelMeshAnimator animator = prefab.transform.Find("Visuals").GetComponentInChildren<VoxelMeshAnimator>(true);
            Assert.IsNotNull(animator, prefabName);
            Assert.AreEqual(2, animator.ActionFrames?.Length ?? 0, $"{prefabName}: wind-up and strike frames");
            StringAssert.Contains(first, AssetDatabase.GetAssetPath(animator.ActionFrames[0]), prefabName);
            StringAssert.Contains(second, AssetDatabase.GetAssetPath(animator.ActionFrames[1]), prefabName);
        }

        private static void AssertScale(string dataName, float expected)
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>(EnemyDataFolder + dataName + ".asset");
            Assert.IsNotNull(data, dataName);
            Assert.AreEqual(expected, data.attackMotionScale, 0.001f, dataName);
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, string message) =>
            Assert.Less(Vector3.Distance(expected, actual), 0.0001f, $"{message}: expected {expected}, got {actual}");

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
