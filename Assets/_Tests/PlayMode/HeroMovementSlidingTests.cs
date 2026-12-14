using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// PlayMode physics & interaction verification for 22.12b: frictionless sliding along arena walls and
    /// seamless rounded <c>SwampBridge</c> rails (including 60 deg bridge entry without snagging or falling into the
    /// canal), and preserving bite, Aegis knockback, Charger dash, barrel kick, and canal death after disabling
    /// <c>Hero</c> &lt;-&gt; <c>Enemy</c> in the physics matrix.
    /// </summary>
    public sealed class HeroMovementSlidingTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<System.IDisposable> disposables = new List<System.IDisposable>();

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.Destroy(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private (GameObject go, HeroMovement move, HeroHealth health, MoveInputService input) SpawnHeroRig(
            Vector3 position, HeroCrowdContact crowd = null)
        {
#if UNITY_EDITOR
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Hero.prefab");
#else
            GameObject prefab = null;
#endif
            Assert.IsNotNull(prefab, "Hero.prefab must exist");
            GameObject go = Track(Object.Instantiate(prefab, position, Quaternion.identity));
            var health = go.GetComponent<HeroHealth>();
            var move = go.GetComponent<HeroMovement>();
            var stats = new HeroRuntimeStats();
            var bus = new GameEventBus();
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            health.SetRunRulesConfig(rules);
            health.Construct(stats, bus, null, rules);
            var moveInput = new MoveInputService();
            move.Construct(moveInput, stats, null, null, null, crowd);
            return (go, move, health, moveInput);
        }

        [UnityTest]
        public IEnumerator Hero_SlidesAlongArenaWall_At45Degrees_AtLeast65PercentSpeed()
        {
            var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "TestArenaWall";
            wall.layer = ArenaLayers.SolidLayer;
            wall.transform.position = new Vector3(0f, 5f, 3f);
            wall.transform.localScale = new Vector3(40f, 10f, 2f); // South face at Z = 2.0

            var (heroGo, move, _, input) = SpawnHeroRig(new Vector3(0f, 1f, 0.5f));
            yield return null; // let Start run

            // Drive 45 deg into the wall (+X, +Z).
            input.SetOverride(new Vector2(1f, 1f).normalized);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();

            Vector3 startSlidePos = heroGo.transform.position;
            const int measureSteps = 20;
            for (int i = 0; i < measureSteps; i++) yield return new WaitForFixedUpdate();
            Vector3 endSlidePos = heroGo.transform.position;

            float dt = measureSteps * Time.fixedDeltaTime;
            float alongWallSpeed = (endSlidePos.x - startSlidePos.x) / dt;
            float expectedMin = move.EffectiveMoveSpeed * 0.65f;
            Assert.GreaterOrEqual(alongWallSpeed, expectedMin,
                $"Hero sliding along wall at 45 deg moved at {alongWallSpeed:F2} m/s (expected >= {expectedMin:F2})");
            Assert.LessOrEqual(endSlidePos.z, 1.6f, "Wall must keep the hero from passing through");
        }

        [UnityTest]
        public IEnumerator Hero_EntersBridgeAt60Degrees_AndSlidesAlongRails_WithoutFallingIntoCanal()
        {
            ArenaConfig swamp = Resources.Load<ArenaConfig>("Maps/ArenaConfig_Swamp");
            Assert.IsNotNull(swamp);
            CanalLayout layout = CanalLayout.Generate(swamp.Canals, swamp.ArenaSize, 12345);

            // Pick a clean bridge walked along Z where banks on both sides are dry.
            CanalBridge? chosen = null;
            foreach (CanalBridge b in layout.Bridges)
            {
                if (b.AlongX) continue;
                Vector3 southBank = b.Center - Vector3.forward * (b.Span * 0.5f + 2f);
                Vector3 northBank = b.Center + Vector3.forward * (b.Span * 0.5f + 2f);
                if (!layout.IsLiquid(southBank.x, southBank.z) && !layout.IsLiquid(northBank.x, northBank.z))
                {
                    chosen = b;
                    break;
                }
            }
            Assert.IsTrue(chosen.HasValue, "Expected a clean Z-walked bridge in Swamp layout");
            CanalBridge bridge = chosen.Value;

            GameObject bridgeGo = Track(Object.Instantiate(swamp.Canals.BridgePrefab, bridge.Center, Quaternion.identity));
            foreach (Transform t in bridgeGo.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = ArenaLayers.SolidLayer;
            Physics.SyncTransforms();

            // 1. 60 deg entry aimed at the right rail end from the south bank.
            Vector3 entryStart = bridge.Center + new Vector3(-0.35f, 1f, -(bridge.Span * 0.5f + 0.55f));
            var (heroGo, move, health, input) = SpawnHeroRig(entryStart);
            var fall = new HeroCanalFall(health, null, null);
            disposables.Add(fall);
            yield return null;

            Vector2 dir60 = new Vector2(Mathf.Sin(60f * Mathf.Deg2Rad), Mathf.Cos(60f * Mathf.Deg2Rad));
            input.SetOverride(dir60);
            float minZ = entryStart.z;
            for (int i = 0; i < 90; i++)
            {
                yield return new WaitForFixedUpdate();
                fall.Check(layout, swamp.Canals);
                Assert.IsFalse(health.IsDead, $"60 deg bridge entry fell into canal at {heroGo.transform.position}");
                if (heroGo.transform.position.z > bridge.Center.z + bridge.Span * 0.5f + 0.3f) break;
            }
            Assert.Greater(heroGo.transform.position.z, bridge.Center.z + 0.5f,
                $"Hero must slide onto deck instead of snagging on rail end (startZ={minZ:F2}, end={heroGo.transform.position})");

            // 2. Diagonal 45 deg walk across the deck into the rail: slides along Z >= 0.65 * speed and stays dry.
            Vector3 deckCenter = bridge.Center + Vector3.up;
            var rb = heroGo.GetComponent<Rigidbody>();
            rb.position = deckCenter;
            heroGo.transform.position = deckCenter;
            rb.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();

            input.SetOverride(new Vector2(1f, 1f).normalized);
            for (int i = 0; i < 10; i++)
            {
                yield return new WaitForFixedUpdate();
                fall.Check(layout, swamp.Canals);
                Assert.IsFalse(health.IsDead);
            }

            Vector3 slideStart = heroGo.transform.position;
            const int steps = 15;
            for (int i = 0; i < steps; i++)
            {
                yield return new WaitForFixedUpdate();
                fall.Check(layout, swamp.Canals);
                Assert.IsFalse(health.IsDead, $"Diagonal bridge walk fell into canal at {heroGo.transform.position}");
            }
            Vector3 slideEnd = heroGo.transform.position;
            float railSpeed = (slideEnd.z - slideStart.z) / (steps * Time.fixedDeltaTime);
            Assert.GreaterOrEqual(railSpeed, move.EffectiveMoveSpeed * 0.65f,
                $"Sliding along bridge rail at 45 deg moved at {railSpeed:F2} m/s (expected >= {move.EffectiveMoveSpeed * 0.65f:F2})");
        }

        [UnityTest]
        public IEnumerator ExistingInteractions_BiteKnockbackAegisChargerAndCanalFall_StillWork()
        {
            var bus = new GameEventBus();
            var reg = new EnemyRegistry();
            HeroCrowdConfig cfg = Track(HeroCrowdConfig.CreateRuntimeDefault());
            var crowd = new HeroCrowdContact(reg, null, cfg);

            var (heroGo, move, health, input) = SpawnHeroRig(new Vector3(0f, 1f, 0f), crowd);
            var stats = new HeroRuntimeStats();
            var ult = heroGo.GetComponent<HeroUltimate>();
            ult.Construct(health, null, null, bus, stats);
            yield return null;

            // 1. Enemy bite still damages hero with Hero <-> Enemy ignored in physics matrix.
            var regularData = Track(ScriptableObject.CreateInstance<EnemyData>());
            regularData.hp = 200;
            regularData.speed = 3f;
            regularData.contactDamage = 7;
            regularData.contactRadius = 1.0f;
            regularData.damageCooldown = 0.05f;
            regularData.tier = EnemyTier.Regular;

            var enemyGo = Track(new GameObject("BiteEnemy"));
            enemyGo.layer = LayerMask.NameToLayer("Enemy");
            enemyGo.transform.position = new Vector3(1.05f, 0f, 0f);
            enemyGo.AddComponent<CapsuleCollider>().radius = 0.5f;
            var enemy = enemyGo.AddComponent<EnemyBase>();
            enemy.Initialize(regularData, heroGo.transform, null, bus, 1f);
            reg.Add(enemy);

            int hpBefore = health.CurrentHp;
            for (int i = 0; i < 15; i++)
            {
                yield return null;
                enemy.Tick(Mathf.Max(0.016f, Time.deltaTime));
            }
            Assert.Less(health.CurrentHp, hpBefore, "Enemy bite must still hit the hero");

            // 2. Aegis shockwave still knocks enemy back and grants invulnerability.
            Vector3 enemyPosBeforeUlt = enemy.transform.position;
            int affected = ult.TriggerShieldShockwave();
            Assert.Greater(affected, 0, "Aegis shockwave must affect nearby enemy");
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                enemy.Tick(Mathf.Max(0.016f, Time.deltaTime));
            }
            Assert.Greater(enemy.transform.position.x, enemyPosBeforeUlt.x + 0.3f, "Aegis shockwave must knock enemy back");

            // 3. Charger dash hits hero.
            var chargerData = Track(ScriptableObject.CreateInstance<ChargerEnemyData>());
            chargerData.hp = 200;
            chargerData.speed = 3f;
            chargerData.contactDamage = 5;
            chargerData.chargeSpeed = 16f;
            chargerData.chargeDistance = 6f;
            chargerData.chargeDamage = 12;
            chargerData.chargeHitRadius = 1.1f;
            chargerData.chargeWindupDuration = 0.1f;
            var chargerGo = Track(new GameObject("DashCharger"));
            chargerGo.layer = LayerMask.NameToLayer("Enemy");
            chargerGo.transform.position = new Vector3(-2.5f, 0f, 0f);
            chargerGo.AddComponent<CapsuleCollider>().radius = 0.5f;
            var charger = chargerGo.AddComponent<ChargerEnemy>();
            charger.Initialize(chargerData, heroGo.transform, null, bus, 1f);
            reg.Add(charger);
            int hpBeforeCharge = health.CurrentHp;
            charger.BeginWindup();
            charger.BeginCharge();
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                charger.Tick(Mathf.Max(0.016f, Time.deltaTime));
            }
            Assert.Less(health.CurrentHp, hpBeforeCharge, "Charger dash must still damage hero");

            // 4. ExplosiveBarrel still kicks on hero touch.
#if UNITY_EDITOR
            GameObject barrelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Arena/ExplosiveBarrel.prefab");
#else
            GameObject barrelPrefab = null;
#endif
            Assert.IsNotNull(barrelPrefab);
            var barrelGo = Track(Object.Instantiate(barrelPrefab, new Vector3(0.8f, 0f, 0f), Quaternion.identity));
            var barrel = barrelGo.GetComponent<ExplosiveBarrel>();
            barrel.Initialize(health, bus);
            yield return null;
            Assert.IsTrue(barrel.IsLit, "Barrel must still kick and light on hero proximity");

            // 5. Canal fall still kills hero.
            ArenaConfig swamp = Resources.Load<ArenaConfig>("Maps/ArenaConfig_Swamp");
            CanalLayout layout = CanalLayout.Generate(swamp.Canals, swamp.ArenaSize, 12345);
            Vector3 water = default;
            foreach (RectInt leg in layout.Legs)
            {
                for (int z = leg.yMin; z < leg.yMax; z++)
                for (int x = leg.xMin; x < leg.xMax; x++)
                {
                    if (layout.IsLiquidAround(x + 0.5f, z + 0.5f, 0.45f)) { water = new Vector3(x + 0.5f, 1f, z + 0.5f); break; }
                }
                if (water != default) break;
            }
            Assert.AreNotEqual(default(Vector3), water);
            var fall = new HeroCanalFall(health, null, null);
            disposables.Add(fall);
            heroGo.transform.position = water;
            fall.Check(layout, swamp.Canals);
            Assert.IsTrue(health.IsDead, "Stepping into open canal liquid must still kill hero");
            input.SetOverride(null);
        }
    }
}
