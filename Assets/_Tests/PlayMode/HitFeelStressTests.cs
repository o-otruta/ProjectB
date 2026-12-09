using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Visuals;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    public sealed class HitFeelStressTests
    {
        private const int Population = 300;
        private const int Frames = 600;
        private const float Dt = 1f / 60f;

        [UnityTest]
        public IEnumerator HitFeelAllocatesZeroAcrossSixHundredCombatTicks()
        {
            var root = new GameObject("Hit feel stress");
            var config = Object.Instantiate(Resources.Load<HitFeelConfig>(HitFeelConfig.DEFAULT_RESOURCE_PATH));
            var data = ScriptableObject.CreateInstance<EnemyData>();
            data.name = "Stress foe";
            data.hp = 100;
            data.speed = 0f;
            data.deathMark = GroundMarkKind.Bones;
            var options = new HitFeelOptions();
            using var bus = new GameEventBus();
            using var marks = new GroundMarkSystem(config, options);
            using var debris = new DeathDebrisSystem(config, options);
            using var stop = new HitStopService(config, null);
            float previousTimeScale = Time.timeScale;

            try
            {
                Time.timeScale = 1f;
                var camObject = new GameObject("Stress Camera", typeof(Camera));
                camObject.transform.SetParent(root.transform, false);
                var cam = camObject.GetComponent<Camera>();
                cam.enabled = false;
                cam.orthographic = true;
                cam.orthographicSize = 34f;
                cam.transform.SetPositionAndRotation(new Vector3(0f, 30f, 0f), Quaternion.Euler(90f, 0f, 0f));
                var controller = camObject.AddComponent<CameraController>();
                controller.enabled = false;
                controller.Construct(null, null, null, config, options);
                controller.target = root.transform;
                controller.offset = Vector3.up * 30f;
                var cameraTick = (Action)typeof(CameraController).GetMethod("LateUpdate",
                    BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate(typeof(Action), controller);

                var enemies = new EnemyBase[Population];
                var positions = new Vector3[Population];
                for (int i = 0; i < enemies.Length; i++)
                {
                    var body = new GameObject("Stress enemy");
                    body.transform.SetParent(root.transform, false);
                    body.AddComponent<BoxCollider>();
                    new GameObject("Visuals").transform.SetParent(body.transform, false);
                    positions[i] = new Vector3(i % 20 - 9.5f, 0f, i / 20 + 2f);
                    enemies[i] = body.AddComponent<EnemyBase>();
                    Respawn(enemies[i], positions[i], data, root.transform, bus);
                }
                bus.Subscribe<EnemyDiedEvent>(death =>
                {
                    debris.Enqueue(in death, cam);
                    marks.OnDeath(in death, cam);
                });

                // Warm all bindings, pools and the first death before measuring allocation deltas.
                Step(-1, config, data, root.transform, bus, enemies, positions, marks, debris, stop, cam, controller, cameraTick);
                yield return null;
                using var knockbackTime = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.Knockback", 1);
                using var squashTime = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.Squash", 1);
                using var debrisTime = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.Debris", 1);
                using var marksTime = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.GroundMarks", 1);
                var times = new long[Frames];
                Assert.That(GcAllocs.CanCount(), Is.True, "The GC.Alloc recorder must see allocations");
                int allocations = 0;
                for (int frame = 0; frame < Frames; frame++)
                {
                    // One counting window per frame: the GC.Alloc recorder must not span a yield.
                    GcAllocs.Begin();
                    Step(frame, config, data, root.transform, bus, enemies, positions, marks, debris, stop, cam, controller, cameraTick);
                    allocations += GcAllocs.End();
                    yield return null;
                    times[frame] = knockbackTime.LastValue + squashTime.LastValue + debrisTime.LastValue + marksTime.LastValue;
                }

                Assert.That(knockbackTime.Valid && squashTime.Valid && debrisTime.Valid && marksTime.Valid);
                Array.Sort(times);
                double p95 = times[569] / 1_000_000.0;
                Debug.Log(FormattableString.Invariant($"HitFeel 300 enemies / 600 ticks: {allocations} allocations, marker p95 = {p95:F3} ms"));
                Assert.That(allocations, Is.Zero, "Hit feel must not allocate across the combat ticks");
                Assert.That(p95, Is.GreaterThan(0));
            }
            finally
            {
                stop.Cancel();
                Time.timeScale = previousTimeScale;
                Object.Destroy(root);
                Object.Destroy(config);
                Object.Destroy(data);
            }
        }

        [UnityTest]
        public IEnumerator HitStopExpiresUsingUnscaledTimeAndRestoresOriginalScale()
        {
            var config = ScriptableObject.CreateInstance<HitFeelConfig>();
            var camObject = new GameObject("Hit-stop camera", typeof(Camera));
            var cam = camObject.GetComponent<Camera>();
            float previousTimeScale = Time.timeScale;
            using var stop = new HitStopService(config, null);
            try
            {
                Time.timeScale = 1.5f;
                Assert.That(stop.TryTrigger(config.eliteStop, Vector3.forward * 5f, cam));
                Assert.That(Time.timeScale, Is.Zero);
                yield return new WaitForSecondsRealtime(config.eliteStop + 0.02f);
                stop.Tick();
                Assert.That(stop.IsActive, Is.False);
                Assert.That(Time.timeScale, Is.EqualTo(1.5f));
                Assert.That(stop.TotalStoppedSeconds, Is.GreaterThanOrEqualTo(config.eliteStop));
            }
            finally
            {
                stop.Cancel();
                Time.timeScale = previousTimeScale;
                Object.Destroy(camObject);
                Object.Destroy(config);
            }
        }

        private static void Step(int frame, HitFeelConfig config, EnemyData data, Transform hero, GameEventBus bus,
            EnemyBase[] enemies, Vector3[] positions, GroundMarkSystem marks, DeathDebrisSystem debris,
            HitStopService stop, Camera camera, CameraController controller, Action cameraTick)
        {
            stop.Tick();
            if (frame < 0 || frame % 60 == 0)
            {
                stop.TryTrigger(config.eliteStop, Vector3.forward * 4f, camera);
                controller.AddHeroHitTrauma();
            }
            if (frame < 0 || frame % 8 == 0) controller.AddTrauma(0.1f);
            int firstHit = Mathf.Max(frame, 0) % 8;
            for (int i = firstHit; i < enemies.Length; i += 8)
                enemies[i].TakeDamageFrom(1, (i & 1) == 0, Vector3.zero);

            for (int i = 0; i < enemies.Length; i++) enemies[i].Tick(Dt);
            for (int i = 0; i < 5; i++)
            {
                int index = (Mathf.Max(frame, 0) * 5 + i) % enemies.Length;
                enemies[index].TakeDamage(data.hp);
                Respawn(enemies[index], positions[index], data, hero, bus);
            }
            debris.LateTick();
            marks.LateTick();
            cameraTick();
        }

        private static void Respawn(EnemyBase enemy, Vector3 position, EnemyData data, Transform hero, GameEventBus bus)
        {
            enemy.transform.position = position;
            enemy.gameObject.SetActive(true);
            enemy.Initialize(data, hero, null, bus);
        }
    }
}
