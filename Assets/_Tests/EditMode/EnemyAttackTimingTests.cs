using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Shooters and chargers spread their attack timing by <see cref="EnemyData.attackTimingJitter"/>,
    /// so a pack entering range together does not fire or dash in one volley.
    /// </summary>
    public class EnemyAttackTimingTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            spawned.Add(obj);
            return obj;
        }

        private ChargerEnemyData CreateChargerData(float jitter)
        {
            var data = Track(ScriptableObject.CreateInstance<ChargerEnemyData>());
            data.hp = 85;
            data.chargeTriggerRange = 7f;
            data.chargeCooldown = 4f;
            data.attackTimingJitter = jitter;
            return data;
        }

        /// <summary>Hero far away until the dash cooldown is ready, then all chargers are in range at once.</summary>
        private float[] MeasureChargerTriggerTimes(float jitter, int count)
        {
            var bus = new GameEventBus();
            var hero = Track(new GameObject("Hero")).transform;
            hero.position = new Vector3(0f, 0f, 100f);
            var data = CreateChargerData(jitter);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/OrcCharger.prefab");

            var chargers = new ChargerEnemy[count];
            for (int i = 0; i < count; i++)
            {
                var go = Track(Object.Instantiate(prefab));
                go.transform.position = new Vector3(i * 0.01f, 0f, 0f);
                chargers[i] = go.GetComponent<ChargerEnemy>();
                chargers[i].Initialize(data, hero, null, bus, 1f);
                chargers[i].TickCharge(3f); // initial cooldown (4 × 0.35 + ≤ jitter) has elapsed
                Assert.AreEqual(ChargerEnemy.ChargeState.Chasing, chargers[i].CurrentState);
            }

            hero.position = new Vector3(0f, 0f, 5f);
            const float step = 0.02f;
            var times = new float[count];
            for (int i = 0; i < count; i++) times[i] = -1f;

            for (float t = 0f; t <= 1.5f; t += step)
            {
                for (int i = 0; i < count; i++)
                {
                    if (times[i] >= 0f) continue;
                    chargers[i].TickCharge(t == 0f ? 0f : step);
                    if (chargers[i].CurrentState != ChargerEnemy.ChargeState.Chasing) times[i] = t;
                }
            }
            return times;
        }

        [Test]
        public void Chargers_EnteringRangeTogether_SpreadDashStartsWithinJitter()
        {
            Random.InitState(1907);
            float[] times = MeasureChargerTriggerTimes(1f, 16);

            float min = float.MaxValue, max = float.MinValue;
            var distinct = new HashSet<int>();
            foreach (float t in times)
            {
                Assert.GreaterOrEqual(t, 0f, "Every charger must dash within the jitter window");
                min = Mathf.Min(min, t);
                max = Mathf.Max(max, t);
                distinct.Add(Mathf.RoundToInt(t / 0.02f));
            }

            Assert.LessOrEqual(max, 1.04f, "Delay must stay within one second (+ one step)");
            Assert.Greater(max - min, 0.4f, "Dash starts must be spread, not a single volley");
            Assert.GreaterOrEqual(distinct.Count, 8);
        }

        [Test]
        public void Chargers_WithZeroJitter_DashImmediatelyOnEnteringRange()
        {
            Random.InitState(1907);
            float[] times = MeasureChargerTriggerTimes(0f, 4);
            foreach (float t in times) Assert.AreEqual(0f, t);
        }

        [Test]
        public void Shooter_EnteringRangeWithReadyShot_WaitsRandomDelay_ThenJittersCooldown()
        {
            Random.InitState(1907);
            var bus = new GameEventBus();
            var hero = Track(new GameObject("Hero")).transform;
            hero.position = new Vector3(0f, 0f, 5f);

            var weapon = Track(ScriptableObject.CreateInstance<WeaponData>());
            weapon.range = 11f;
            weapon.attackCooldown = 3f;
            var data = Track(ScriptableObject.CreateInstance<ShootingEnemyData>());
            data.hp = 10;
            data.weaponData = weapon;
            data.stopDistance = 8.5f;
            data.attackTimingJitter = 1f;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/GoblinShooter.prefab");
            var shooter = Track(Object.Instantiate(prefab)).GetComponent<ShootingEnemy>();
            shooter.transform.position = Vector3.zero;
            shooter.Initialize(data, hero, null, bus, 1f);

            FieldInfo nextFire = typeof(ShootingEnemy).GetField("nextFireTime", Private);
            MethodInfo updateAttack = typeof(ShootingEnemy).GetMethod("UpdateAttack", Private);

            // Shot is ready before entering range: the first shot waits a random reaction delay.
            var delays = new List<float>();
            for (int i = 0; i < 20; i++)
            {
                nextFire.SetValue(shooter, Time.time - 5f);
                typeof(ShootingEnemy).GetField("wasInRange", Private).SetValue(shooter, false);
                updateAttack.Invoke(shooter, null);
                float delay = (float)nextFire.GetValue(shooter) - Time.time;
                if (delay < 1.5f) delays.Add(delay); // delay == 0 would fire at once and roll a full cooldown
            }
            Assert.GreaterOrEqual(delays.Count, 18);
            float minDelay = float.MaxValue, maxDelay = float.MinValue;
            foreach (float d in delays)
            {
                Assert.That(d, Is.InRange(0f, 1f));
                minDelay = Mathf.Min(minDelay, d);
                maxDelay = Mathf.Max(maxDelay, d);
            }
            Assert.Greater(maxDelay - minDelay, 0.4f);

            // Already in range: each shot rolls cooldown ± half the jitter (the average rate is unchanged).
            for (int i = 0; i < 20; i++)
            {
                nextFire.SetValue(shooter, Time.time - 0.01f);
                updateAttack.Invoke(shooter, null);
                float cooldown = (float)nextFire.GetValue(shooter) - Time.time;
                Assert.That(cooldown, Is.InRange(2.5f, 3.5f));
            }
        }
    }
}
