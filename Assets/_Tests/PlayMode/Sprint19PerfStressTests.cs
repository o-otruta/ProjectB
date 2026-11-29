#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer.Unity;

namespace ProjectB.Tests.PlayMode
{
    public class Sprint19PerfStressTests
    {
        private const int Seed = 1900;
        private const int Wave = 34;
        private const int AbilityLevel = 20;
        private const int WarmupFrames = 240;

        private static readonly string[] AbilityIds =
        {
            "orbital_small_sword", "Fireball", "ChainLightning", "EarthquakeSlam", "SkyfallSpire", "Boomerang"
        };

        [UnityTest]
        public IEnumerator W34_300_Quick() => Measure(300, 120, checkAllocations: true);

        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator W34_300_Long() => Measure(300, 600);

        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator W34_400_Long() => Measure(400, 600);

        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator W34_500_Long() => Measure(500, 600);

        private static IEnumerator Measure(int enemyCount, int frameCount, bool checkAllocations = false)
        {
            if (!RootServices.TryResolve<SaveManager>(out var save))
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                Assert.That(RootServices.TryResolve(out save), Is.True);
            }

            using var saveIsolation = new BalanceBotSaveIsolationScope(save);
            RootServices.TryResolve<AudioManager>(out var audio);
            audio?.SetRequiresUserGestureForTesting(true);
            var profile = ScriptableObject.CreateInstance<BalanceBotMetaProfile>();
            var randomState = UnityEngine.Random.state;
            int oldVSync = QualitySettings.vSyncCount;
            int oldTargetRate = Application.targetFrameRate;
            int oldCaptureRate = Time.captureFramerate;
            float oldTimeScale = Time.timeScale;
            WaveManager waves = null;
            WaveConfig originalConfig = null;
            WaveConfig runtimeConfig = null;
            var configField = typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic);

            try
            {
                var data = profile.BuildSaveData("knight");
                data.bonusActiveSlots = AbilitySlotService.MAX_ACTIVE_SLOTS - AbilitySlotService.BASE_ACTIVE_SLOTS;
                save.ReplaceDataInMemory(data, saveToActiveStorage: true);
                UnityEngine.Random.InitState(Seed);
                ArenaGenerator.SetNextRunSeedOverride(Seed);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                Time.captureFramerate = 60;
                Time.timeScale = 1f;

                yield return SceneManager.LoadSceneAsync("Gameplay");
                var game = UnityEngine.Object.FindAnyObjectByType<GameManager>();
                for (int frame = 0; frame < 180 && game.CurrentState != GameState.Playing; frame++) yield return null;
                Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

                waves = UnityEngine.Object.FindAnyObjectByType<WaveManager>();
                originalConfig = waves.Config;
                if (enemyCount > waves.MaxActiveEnemies)
                {
                    runtimeConfig = UnityEngine.Object.Instantiate(originalConfig);
                    runtimeConfig.maxActiveEnemies = enemyCount;
                    configField.SetValue(waves, runtimeConfig);
                }

                var hero = UnityEngine.Object.FindAnyObjectByType<HeroHealth>();
                hero.SetGodMode(true);
                // Keep fighting on W34 when XP crosses a level-up threshold.
                UnityEngine.Object.FindAnyObjectByType<HeroExperience>().enabled = false;
                StageBuild(UnityEngine.Object.FindAnyObjectByType<HeroAbilities>(),
                    UnityEngine.Object.FindAnyObjectByType<DebugCheatMenu>());

                waves.JumpToWave(Wave);
                waves.SetWavesFrozen(true);
                waves.DespawnAllActiveEnemies();
                var mix = new EnemyData[4];
                string[] names = { "SkeletonData", "SlimeData", "OrcChargerData", "ShieldBearerData" };
                for (int type = 0; type < names.Length; type++)
                {
                    mix[type] = originalConfig.enemySchedule.Find(entry => entry.enemy != null && entry.enemy.name == names[type]).enemy;
                    Assert.That(mix[type], Is.Not.Null, names[type]);
                }

                int spawnIndex = 0;
                TopUp(waves, mix, enemyCount, ref spawnIndex);
                Assert.That(waves.EnemiesAlive, Is.EqualTo(enemyCount));
                for (int frame = 0; frame < WarmupFrames; frame++)
                {
                    TopUp(waves, mix, enemyCount, ref spawnIndex);
                    yield return null;
                }

                var frameTimes = new double[frameCount];
                var mainTimes = new double[frameCount];
                var enemyTimes = new double[frameCount];
                long gcTotal = 0;
                long gcMax = 0;
                long aliveBeforeTopUp = 0;
                int minimumAfterTopUp = enemyCount;
                using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
                using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                using var enemy = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "EnemyTickSystem.Tick", 1);
                Assert.That(main.Valid && gc.Valid && enemy.Valid, Is.True, "Required performance counters are unavailable");
                using var allocations = checkAllocations ? new EnemyLoopAllocations() : null;
                if (allocations != null)
                {
                    TopUp(waves, mix, enemyCount, ref spawnIndex);
                    yield return null; // The new loop takes effect on the next frame.
                }
                for (int frame = 0; frame < frameCount; frame++)
                {
                    aliveBeforeTopUp += waves.EnemiesAlive;
                    TopUp(waves, mix, enemyCount, ref spawnIndex);
                    minimumAfterTopUp = Math.Min(minimumAfterTopUp, waves.EnemiesAlive);
                    double started = Time.realtimeSinceStartupAsDouble;
                    yield return null;

                    frameTimes[frame] = (Time.realtimeSinceStartupAsDouble - started) * 1000.0;
                    mainTimes[frame] = main.LastValue / 1_000_000.0;
                    enemyTimes[frame] = enemy.LastValue / 1_000_000.0;
                    gcTotal += gc.LastValue;
                    gcMax = Math.Max(gcMax, gc.LastValue);
                }

                double enemyMean = Mean(enemyTimes);
                Array.Sort(frameTimes);
                Array.Sort(mainTimes);
                Array.Sort(enemyTimes);
                UnityEngine.Debug.Log(FormattableString.Invariant(
                    $"[Sprint19Perf] n={enemyCount} frames={frameCount} aliveMean={(double)aliveBeforeTopUp / frameCount:F1} minAfterTopUp={minimumAfterTopUp} frameP50={Percentile(frameTimes, 0.50):F3} frameP95={Percentile(frameTimes, 0.95):F3} mainP50={Percentile(mainTimes, 0.50):F3} mainP95={Percentile(mainTimes, 0.95):F3} enemyMean={enemyMean:F3} enemyP95={Percentile(enemyTimes, 0.95):F3} gcMean={(double)gcTotal / frameCount:F1} gcMax={gcMax}"));
                Assert.That(minimumAfterTopUp, Is.EqualTo(enemyCount), "The stress workload did not reach the requested population");
                Assert.That(enemyMean, Is.GreaterThan(0.0), "The enemy tick marker was never sampled");
                if (enemyCount == 300) Assert.That(enemyMean, Is.LessThanOrEqualTo(2.5), "Mean enemy tick exceeded 2.5 ms");
                if (allocations != null)
                {
                    UnityEngine.Debug.Log($"[Sprint19Perf] scoped GC max update={allocations.MaxUpdateBytes} B, late update={allocations.MaxLateUpdateBytes} B");
                    Assert.That(allocations.UpdateSamples, Is.GreaterThanOrEqualTo(frameCount));
                    Assert.That(allocations.LateUpdateSamples, Is.GreaterThanOrEqualTo(frameCount));
                    Assert.That(allocations.MaxUpdateBytes, Is.Zero, "GC in the scoped update phase (enemy tick and separation)");
                    Assert.That(allocations.MaxLateUpdateBytes, Is.Zero, "GC in the scoped late update phase (blob shadows)");
                }
            }
            finally
            {
                if (waves != null && runtimeConfig != null) configField.SetValue(waves, originalConfig);
                UnityEngine.Object.Destroy(runtimeConfig);
                UnityEngine.Object.Destroy(profile);
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                QualitySettings.vSyncCount = oldVSync;
                Application.targetFrameRate = oldTargetRate;
                Time.captureFramerate = oldCaptureRate;
                Time.timeScale = oldTimeScale;
            }
        }

        private static void StageBuild(HeroAbilities abilities, DebugCheatMenu cheats)
        {
            abilities.SetAbilityLevelCapOverride(AbilityLevel);
            abilities.SetSynergyUnlockProvider(null);
            var cards = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH).cards;
            foreach (string id in AbilityIds)
            {
                var card = cards.Find(item => item is AbilityCardData ability && ability.abilityData.id == id) as AbilityCardData;
                Assert.That(card, Is.Not.Null, id);
                while (abilities.GetAbilityLevel(id) < AbilityLevel)
                {
                    Assert.That(cheats.GrantOrUpgradeAbility(card), Is.True, id);
                }
            }
            Assert.That(abilities.ActiveAbilities.Count, Is.EqualTo(AbilityIds.Length));
        }

        private static void TopUp(WaveManager waves, EnemyData[] mix, int target, ref int spawnIndex)
        {
            int missing = target - waves.EnemiesAlive;
            for (int i = 0; i < missing; i++, spawnIndex++)
            {
                waves.DebugSpawnEnemyNearHero(mix[spawnIndex % mix.Length], 7f + spawnIndex % 9);
            }
        }

        private static double Mean(double[] values)
        {
            double sum = 0;
            for (int i = 0; i < values.Length; i++) sum += values[i];
            return sum / values.Length;
        }

        private static double Percentile(double[] sorted, double percentile) =>
            sorted[(int)Math.Ceiling(sorted.Length * percentile) - 1];

        // The whole-frame counter also sees the Unity Editor and the Test Runner.
        // Wrap the real VContainer callbacks to assert managed allocations in both enemy phases.
        private sealed class EnemyLoopAllocations : IDisposable
        {
            private readonly PlayerLoopSystem previousLoop = PlayerLoop.GetCurrentPlayerLoop();
            public int UpdateSamples { get; private set; }
            public int LateUpdateSamples { get; private set; }
            public long MaxUpdateBytes { get; private set; }
            public long MaxLateUpdateBytes { get; private set; }

            public EnemyLoopAllocations()
            {
                var loop = previousLoop;
                loop.subSystemList = (PlayerLoopSystem[])loop.subSystemList.Clone();
                Wrap(loop.subSystemList, typeof(UnityEngine.PlayerLoop.Update), typeof(VContainerUpdate), update => () =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    update();
                    MaxUpdateBytes = Math.Max(MaxUpdateBytes, GC.GetAllocatedBytesForCurrentThread() - before);
                    UpdateSamples++;
                });
                Wrap(loop.subSystemList, typeof(UnityEngine.PlayerLoop.PreLateUpdate), typeof(VContainerLateUpdate), update => () =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    update();
                    MaxLateUpdateBytes = Math.Max(MaxLateUpdateBytes, GC.GetAllocatedBytesForCurrentThread() - before);
                    LateUpdateSamples++;
                });
                PlayerLoop.SetPlayerLoop(loop);
            }

            private static void Wrap(PlayerLoopSystem[] root, Type phase, Type callback,
                Func<PlayerLoopSystem.UpdateFunction, PlayerLoopSystem.UpdateFunction> wrap)
            {
                int phaseIndex = Array.FindIndex(root, system => system.type == phase);
                Assert.That(phaseIndex, Is.GreaterThanOrEqualTo(0), phase.Name);
                var systems = (PlayerLoopSystem[])root[phaseIndex].subSystemList.Clone();
                int callbackIndex = Array.FindIndex(systems, system => system.type == callback);
                Assert.That(callbackIndex, Is.GreaterThanOrEqualTo(0), callback.Name);
                systems[callbackIndex].updateDelegate = wrap(systems[callbackIndex].updateDelegate);
                root[phaseIndex].subSystemList = systems;
            }

            public void Dispose() => PlayerLoop.SetPlayerLoop(previousLoop);
        }
    }
}
#endif
