#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// 21.20e stress verification: worst count/bounce/ricochet abilities raised to Lv 20 (19 picks + Overdrive II)
    /// against 300 surviving enemies. Reports real frame time, main thread, enemy tick, surfaces and GC numbers
    /// without clamping or hiding regressions.
    /// </summary>
    [Category("AbilityLv20Stress")]
    public class AbilityLv20StressTests
    {
        private const int Seed = 1900;
        private const float StagedSeconds = 606f;
        private const int EnemyCount = 300;
        private const int WarmupFrames = 180;
        private const int MeasureFrames = 120;
        private const string PoolCreateMarker = "AbilityPool.CreateInstance";
        private const string AbilitiesDir = "Assets/_ScriptableObjects/Abilities/";
        private const string CardsDir = "Assets/_ScriptableObjects/Cards/";
        private const string ScreenshotDir = "Screenshots/Sprint21/21_20";

        private readonly struct CardPickSpec
        {
            public readonly string AbilityAsset;
            public readonly string CardAsset;
            public readonly int Picks;
            public readonly string SecondaryCardAsset;
            public readonly int SecondaryPicks;

            public CardPickSpec(string abilityAsset, string cardAsset, int picks,
                string secondaryCardAsset = null, int secondaryPicks = 0)
            {
                AbilityAsset = abilityAsset;
                CardAsset = cardAsset;
                Picks = picks;
                SecondaryCardAsset = secondaryCardAsset;
                SecondaryPicks = secondaryPicks;
            }
        }

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_Fireball_Lv20_300Enemies() =>
            MeasureScenario("Fireball_x19Count", new[] { new CardPickSpec("FireballData", "FireballMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_MiniDragon_Lv20_300Enemies() =>
            MeasureScenario("MiniDragon_x19Count", new[] { new CardPickSpec("MiniDragonData", "MiniDragonMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_RainCloud_Lv20_300Enemies() =>
            MeasureScenario("RainCloud_x19Count_MaxCDR",
                new[] { new CardPickSpec("RainCloudData", "RainCloudMod_Count", 19) }, maxCooldownReduction: true);

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_VoxelTornado_Lv20_300Enemies() =>
            MeasureScenario("VoxelTornado_x19Count", new[] { new CardPickSpec("VoxelTornadoData", "VoxelTornadoMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_ChainLightning_Lv20_300Enemies() =>
            MeasureScenario("ChainLightning_x19Count", new[] { new CardPickSpec("ChainLightningData", "ChainLightningMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_TarFlask_Lv20_300Enemies() =>
            MeasureScenario("TarFlask_x19Count", new[] { new CardPickSpec("TarFlaskData", "TarFlaskMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for ability pools")]
        public IEnumerator Stress_PoisonFlask_Lv20_300Enemies() =>
            MeasureScenario("PoisonFlask_x19Count", new[] { new CardPickSpec("PoisonFlaskData", "PoisonFlaskMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for ability pools")]
        public IEnumerator Stress_LaserTurret_Lv20_300Enemies() =>
            MeasureScenario("LaserTurret_10Duration_9Cooldown_MaxCDR",
                new[] { new CardPickSpec("LaserTurretData", "LaserTurretMod_Duration", 10, "LaserTurretMod_Cooldown", 9) },
                maxCooldownReduction: true);

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_BuzzsawChakram_Lv20_300Enemies() =>
            MeasureScenario("BuzzsawChakram_x19Count", new[] { new CardPickSpec("BuzzsawChakramData", "BuzzsawChakramMod_Count", 19) });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_Shooter_Lv20_300Enemies() =>
            MeasureScenario("Shooter_10Count_9Ricochet", new[]
            {
                new CardPickSpec("ShooterData", "ShooterMod_Count", 10, "ShooterMod_Ricochet", 9)
            });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_OrbitingOrbsAndRepulseWave_Lv20_300Enemies() =>
            MeasureScenario("OrbitingOrbs_x19Count+RepulseWave_x19Radius", new[]
            {
                new CardPickSpec("OrbitalSmallSwordData", "OrbitalSword_Plus1Sphere", 19),
                new CardPickSpec("GuardianShieldData", "RepulseWaveMod_Radius", 19)
            },
            captureOrbitalsWithDragonsFile: "21_20f_stress_orbs_wave_1920x1080.png");

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_DecoySpireBoomerang_Lv20_300Enemies() =>
            MeasureScenario("Decoy+Spire+Boomerang_x19Count", new[]
            {
                new CardPickSpec("ShadowDecoyData", "ShadowDecoyMod_Count", 19),
                new CardPickSpec("SkyfallSpireData", "SkyfallSpireMod_Count", 19),
                new CardPickSpec("BoomerangData", "BoomerangMod_Count", 19)
            });

        [UnityTest, Explicit("Heavy 300-enemy PlayMode stress run for 21.20e Lv 20 count audit")]
        public IEnumerator Stress_CombinedWorst6_Lv20_300Enemies() =>
            MeasureScenario("CombinedWorst6_Lv20", new[]
            {
                new CardPickSpec("FireballData", "FireballMod_Count", 19),
                new CardPickSpec("MiniDragonData", "MiniDragonMod_Count", 19),
                new CardPickSpec("RainCloudData", "RainCloudMod_Count", 19),
                new CardPickSpec("VoxelTornadoData", "VoxelTornadoMod_Count", 19),
                new CardPickSpec("ChainLightningData", "ChainLightningMod_Count", 19),
                new CardPickSpec("OrbitalSmallSwordData", "OrbitalSword_Plus1Sphere", 19)
            },
            captureFileName: "21_20e_stress_worst_1920x1080.png");

        private static IEnumerator MeasureScenario(
            string label,
            CardPickSpec[] specs,
            string captureFileName = null,
            string captureOrbitalsWithDragonsFile = null,
            bool maxCooldownReduction = false)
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
            bool changedGameView = false;

            EnemySpawner waves = null;
            EnemyRulesConfig originalConfig = null;
            EnemyRulesConfig runtimeConfig = null;
            var configField = typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic);

            try
            {
                if (!string.IsNullOrEmpty(captureFileName) || !string.IsNullOrEmpty(captureOrbitalsWithDragonsFile))
                {
                    Assert.That(SelectGameViewSize(1920, 1080), Is.True, "Game view 1920x1080");
                    changedGameView = true;
                    Directory.CreateDirectory(ScreenshotDir);
                }

                var data = profile.BuildSaveData("knight");
                data.bonusActiveSlots = AbilitySlotService.MAX_ACTIVE_SLOTS - AbilitySlotService.BASE_ACTIVE_SLOTS;
                foreach (ReactionId known in ReactionIds.All) data.discoveredReactions.Add(ReactionIds.Id(known));
                save.ReplaceDataInMemory(data, saveToActiveStorage: true);

                UnityEngine.Random.InitState(Seed);
                ArenaGenerator.SetNextRunSeedOverride(Seed);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                Time.captureFramerate = 60;
                Time.timeScale = 1f;

                yield return SceneManager.LoadSceneAsync("Gameplay");
                var game = Object.FindAnyObjectByType<GameManager>();
                for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

                waves = Object.FindAnyObjectByType<EnemySpawner>();
                var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
                var elemental = scope.Container.Resolve<ElementalSystem>();
                var hero = Object.FindAnyObjectByType<HeroHealth>();
                hero.SetGodMode(true);
                Object.FindAnyObjectByType<HeroExperience>().enabled = false;

                originalConfig = waves.Config;
                if (EnemyCount > waves.MaxActiveEnemies)
                {
                    runtimeConfig = Object.Instantiate(originalConfig);
                    runtimeConfig.maxActiveEnemies = EnemyCount;
                    configField.SetValue(waves, runtimeConfig);
                }

                var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
                Assert.That(heroAbilities, Is.Not.Null);
                Time.timeScale = 0f;
                StageAbilities(heroAbilities, specs);
                if (maxCooldownReduction)
                {
                    scope.Container.Resolve<HeroRuntimeStats>().AddCooldownReductionPercent(HeroRuntimeStats.MAX_COOLDOWN_REDUCTION * 100f);
                }

                waves.JumpToTime(StagedSeconds);
                waves.SetSpawnFrozen(true);
                waves.DespawnAllActiveEnemies();

                var mix = new EnemyData[4];
                string[] names = { "SkeletonData", "SlimeData", "OrcChargerData", "ShieldOrcData" };
                for (int i = 0; i < names.Length; i++)
                {
                    mix[i] = LiveEnemies.Find(waves, originalConfig, names[i]);
                    Assert.That(mix[i], Is.Not.Null, names[i]);
                }

                int spawnIndex = 0;
                TopUp(waves, mix, EnemyCount, ref spawnIndex);
                Assert.That(waves.Registry.Count, Is.EqualTo(EnemyCount));

                using var poolCreations = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, PoolCreateMarker, 1);
                Assert.That(poolCreations.Valid, Is.True, PoolCreateMarker);
                Time.timeScale = 1f;

                for (int frame = 0; frame < WarmupFrames; frame++)
                {
                    TopUp(waves, mix, EnemyCount, ref spawnIndex);
                    yield return null;
                }

                var frameTimes = new double[MeasureFrames];
                var mainTimes = new double[MeasureFrames];
                var enemyTimes = new double[MeasureFrames];
                long gcTotal = 0;
                long gcMax = 0;
                int minimumAfterTopUp = EnemyCount;
                int surfacesMax = 0;
                int cloudsMax = 0;

                using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
                using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                using var enemy = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "EnemyTickSystem.Tick", 1);

                for (int frame = 0; frame < MeasureFrames; frame++)
                {
                    TopUp(waves, mix, EnemyCount, ref spawnIndex);
                    minimumAfterTopUp = Math.Min(minimumAfterTopUp, waves.Registry.Count);
                    double started = Time.realtimeSinceStartupAsDouble;
                    yield return null;

                    frameTimes[frame] = (Time.realtimeSinceStartupAsDouble - started) * 1000.0;
                    mainTimes[frame] = main.LastValue / 1_000_000.0;
                    enemyTimes[frame] = enemy.LastValue / 1_000_000.0;
                    gcTotal += gc.LastValue;
                    gcMax = Math.Max(gcMax, gc.LastValue);
                    if (elemental != null)
                    {
                        surfacesMax = Math.Max(surfacesMax, elemental.Surfaces.ActiveCount);
                        cloudsMax = Math.Max(cloudsMax, elemental.Clouds.ActiveCount);
                    }
                }

                Assert.That(poolCreations.LastValue, Is.Zero, $"{label}: ability pool grew after combat resumed");

                if (!string.IsNullOrEmpty(captureFileName))
                {
                    yield return CaptureScreenshot(captureFileName);
                }

                if (!string.IsNullOrEmpty(captureOrbitalsWithDragonsFile))
                {
                    StageAbilities(heroAbilities, new[] { new CardPickSpec("MiniDragonData", "MiniDragonMod_Count", 19) });
                    for (int frame = 0; frame < 30; frame++)
                    {
                        TopUp(waves, mix, EnemyCount, ref spawnIndex);
                        yield return null;
                    }
                    yield return CaptureScreenshot(captureOrbitalsWithDragonsFile);
                }

                Assert.That(minimumAfterTopUp, Is.EqualTo(EnemyCount), $"{label}: expected 300 enemies");

                double enemyMean = Mean(enemyTimes);
                Array.Sort(frameTimes);
                Array.Sort(mainTimes);
                Array.Sort(enemyTimes);

                var readouts = new List<string>(heroAbilities.ActiveAbilities.Count);
                for (int i = 0; i < heroAbilities.ActiveAbilities.Count; i++)
                {
                    ActiveAbility ab = heroAbilities.ActiveAbilities[i];
                    if (ab == null || ab.Data == null) continue;
                    readouts.Add($"{ab.Data.id}(Lv{ab.Level},count={ab.Readout.Count?.ToString() ?? "-"})");
                }

                float surfaceAreaM2 = surfacesMax * 0.25f;
                string report = FormattableString.Invariant(
                    $"[Lv20Stress] {label} | abilities={string.Join(",", readouts)} | frameP50={Percentile(frameTimes, 0.50):F2}ms frameP95={Percentile(frameTimes, 0.95):F2}ms | mainP50={Percentile(mainTimes, 0.50):F2}ms mainP95={Percentile(mainTimes, 0.95):F2}ms | enemyMean={enemyMean:F2}ms | surfacesMax={surfacesMax} ({surfaceAreaM2:F0}m2) | cloudsMax={cloudsMax} | gcMean={(double)gcTotal / MeasureFrames:F0}B gcMax={gcMax}B");
                Debug.Log(report);
            }
            finally
            {
                if (waves != null && runtimeConfig != null) configField.SetValue(waves, originalConfig);
                if (runtimeConfig != null) Object.Destroy(runtimeConfig);
                Object.Destroy(profile);
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                QualitySettings.vSyncCount = oldVSync;
                Application.targetFrameRate = oldTargetRate;
                Time.captureFramerate = oldCaptureRate;
                Time.timeScale = oldTimeScale;
                if (changedGameView) SelectGameViewSize(1080, 1920);
            }
        }

        private static void StageAbilities(HeroAbilities heroAbilities, CardPickSpec[] specs)
        {
            heroAbilities.SetAbilityLevelCapOverride(20);
            foreach (CardPickSpec spec in specs)
            {
                var abData = AssetDatabase.LoadAssetAtPath<AbilityData>(AbilitiesDir + spec.AbilityAsset + ".asset");
                Assert.That(abData, Is.Not.Null, spec.AbilityAsset);
                if (!heroAbilities.HasAbility(abData.id))
                {
                    Assert.That(heroAbilities.AddAbility(abData), Is.True, $"AddAbility({abData.id})");
                }

                var primary = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>(CardsDir + spec.CardAsset + ".asset");
                Assert.That(primary, Is.Not.Null, spec.CardAsset);
                for (int i = 0; i < spec.Picks; i++)
                {
                    Assert.That(heroAbilities.UpgradeAbility(primary.targetAbilityId, primary.modifierType, primary.value),
                        Is.True, $"{spec.CardAsset} pick {i + 1}");
                }

                if (!string.IsNullOrEmpty(spec.SecondaryCardAsset) && spec.SecondaryPicks > 0)
                {
                    var secondary = AssetDatabase.LoadAssetAtPath<AbilityModifierCardData>(CardsDir + spec.SecondaryCardAsset + ".asset");
                    Assert.That(secondary, Is.Not.Null, spec.SecondaryCardAsset);
                    for (int i = 0; i < spec.SecondaryPicks; i++)
                    {
                        Assert.That(heroAbilities.UpgradeAbility(secondary.targetAbilityId, secondary.modifierType, secondary.value),
                            Is.True, $"{spec.SecondaryCardAsset} pick {i + 1}");
                    }
                }
            }
        }

        private static void TopUp(EnemySpawner waves, EnemyData[] mix, int target, ref int spawnIndex)
        {
            int missing = target - waves.Registry.Count;
            for (int i = 0; i < missing; i++, spawnIndex++)
            {
                waves.DebugSpawnEnemyNearHero(mix[spawnIndex % mix.Length], 7f + spawnIndex % 9, hpScale: 1000f);
            }
        }

        private static IEnumerator CaptureScreenshot(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            string path = Path.Combine(ScreenshotDir, fileName);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log($"[Lv20Stress] Saved {path} ({tex.width}x{tex.height})");
            Object.Destroy(tex);
        }

        private static bool SelectGameViewSize(int width, int height)
        {
            Type presets = Type.GetType("ProjectB.EditorScripts.GameViewPresets, ProjectB.Editor");
            MethodInfo select = presets?.GetMethod("SelectSize", BindingFlags.Public | BindingFlags.Static);
            return select != null && (bool)select.Invoke(null, new object[] { width, height });
        }

        private static double Mean(double[] values)
        {
            double sum = 0;
            for (int i = 0; i < values.Length; i++) sum += values[i];
            return sum / values.Length;
        }

        private static double Percentile(double[] sorted, double p) =>
            sorted[(int)Math.Ceiling(sorted.Length * p) - 1];
    }
}
#endif
