#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Telemetry;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.Tests.PlayMode
{
    public class BalanceBotPlayModeTests
    {
        [UnityTest]
        [Explicit]
        [Category("BalanceBot")]
        // Runs go to the boss at 15:00 and past it (22.1d2): a batch of a dozen Mid runs needs more than 20 minutes.
        [Timeout(5400000)]
        public IEnumerator RunBalanceBotBatch()
        {
            bool hadSaveBefore = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            string saveBefore = hadSaveBefore ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;

            BalanceBotConfig config = LoadConfigWithEnvOverrides(out string customOutputDir);
            BalanceBotRunner runner = BalanceBotRunner.StartBatch(config, customOutputDir);
            Assert.IsNotNull(runner);

            while (runner != null && runner.IsRunning)
            {
                yield return null;
            }

            Assert.IsTrue(string.IsNullOrEmpty(runner.LastError), $"BalanceBotRunner error: {runner.LastError}");
            Assert.IsFalse(string.IsNullOrEmpty(runner.LastOutputDirectory), "Output directory must be populated");
            Assert.IsTrue(File.Exists(Path.Combine(runner.LastOutputDirectory, "runs.csv")), "runs.csv must exist");
            Assert.IsTrue(File.Exists(Path.Combine(runner.LastOutputDirectory, "minutes.csv")), "minutes.csv must exist");
            Assert.IsTrue(File.Exists(Path.Combine(runner.LastOutputDirectory, "cards.csv")), "cards.csv must exist");
            Assert.IsTrue(File.Exists(runner.LastSummaryPath), "summary.md must exist");

            bool hadSaveAfter = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            string saveAfter = hadSaveAfter ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            Assert.AreEqual(hadSaveBefore, hadSaveAfter, "SaveData presence in PlayerPrefs must remain unchanged");
            Assert.AreEqual(saveBefore, saveAfter, "SaveData JSON in PlayerPrefs must remain unchanged");

            if (runner != null)
            {
                UnityEngine.Object.Destroy(runner.gameObject);
            }
        }

        [TearDown]
        public void TearDown()
        {
            BalanceBotRunner.StopActiveBatch();
            BalanceBotSaveIsolationScope.RestorePendingBackupIfAny();
            Time.timeScale = 1f;
        }

        private static BalanceBotConfig LoadConfigWithEnvOverrides(out string customOutputDir)
        {
            customOutputDir = Environment.GetEnvironmentVariable("BALANCE_BOT_OUT_DIR");

            BalanceBotConfig source = null;
#if UNITY_EDITOR
            source = UnityEditor.AssetDatabase.LoadAssetAtPath<BalanceBotConfig>(
                "Assets/_ScriptableObjects/BalanceBot/DefaultBalanceBotConfig.asset");
#endif
            BalanceBotConfig cfg = source != null
                ? UnityEngine.Object.Instantiate(source)
                : BalanceBotConfig.CreateRuntimeDefault();
            cfg.hideFlags = HideFlags.DontSave;

            string mapId = Environment.GetEnvironmentVariable("BALANCE_BOT_MAP")?.Trim();
            if (!string.IsNullOrEmpty(mapId))
            {
                var catalog = Resources.Load<MapCatalog>(MapCatalog.ResourcePath);
                cfg.map = catalog != null && catalog.maps != null
                    ? Array.Find(catalog.maps, map => map != null && map.id == mapId && map.runSchedule != null)
                    : null;
                Assert.IsNotNull(cfg.map, $"BALANCE_BOT_MAP '{mapId}' has no run schedule in the map catalog.");
            }

            string heroesEnv = Environment.GetEnvironmentVariable("BALANCE_BOT_HEROES");
            if (!string.IsNullOrEmpty(heroesEnv))
            {
                cfg.heroIds.Clear();
                string[] parts = heroesEnv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string h = parts[i].Trim();
                    if (!string.IsNullOrEmpty(h)) cfg.heroIds.Add(h);
                }
            }

            string stratEnv = Environment.GetEnvironmentVariable("BALANCE_BOT_STRATEGIES");
            if (!string.IsNullOrEmpty(stratEnv))
            {
                cfg.strategies.Clear();
                string[] parts = stratEnv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (Enum.TryParse(parts[i].Trim(), ignoreCase: true, out BalanceBotStrategyKind kind))
                    {
                        cfg.strategies.Add(kind);
                    }
                }
            }

            string profileEnv = Environment.GetEnvironmentVariable("BALANCE_BOT_PROFILE");
            if (!string.IsNullOrEmpty(profileEnv))
            {
                cfg.metaProfiles.Clear();
                string[] parts = profileEnv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string name = parts[i].Trim();
                    BalanceBotMetaProfile loaded = null;
#if UNITY_EDITOR
                    loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(
                        $"Assets/_ScriptableObjects/BalanceBot/Profile_{name}.asset");
#endif
                    if (loaded == null && Enum.TryParse(name, ignoreCase: true, out BalanceBotMetaTier tier))
                    {
                        loaded = ScriptableObject.CreateInstance<BalanceBotMetaProfile>();
                        loaded.hideFlags = HideFlags.DontSave;
                        loaded.profileId = tier.ToString();
                        loaded.tier = tier;
                    }
                    if (loaded != null) cfg.metaProfiles.Add(loaded);
                }
            }

            if (int.TryParse(Environment.GetEnvironmentVariable("BALANCE_BOT_RUNS"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int runs))
            {
                cfg.runsPerCombination = Mathf.Max(1, runs);
            }
            if (int.TryParse(Environment.GetEnvironmentVariable("BALANCE_BOT_SEED"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
            {
                cfg.baseSeed = seed;
            }
            if (float.TryParse(Environment.GetEnvironmentVariable("BALANCE_BOT_TIMESCALE"), NumberStyles.Float, CultureInfo.InvariantCulture, out float ts))
            {
                cfg.timeScale = Mathf.Clamp(ts, 1f, 12f);
                cfg.useFixedStepSimulation = false; // явный timeScale = legacy-режим
            }
            if (int.TryParse(Environment.GetEnvironmentVariable("BALANCE_BOT_SIM_FPS"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int simFps))
            {
                cfg.simulationFps = Mathf.Clamp(simFps, 30, 120);
                cfg.useFixedStepSimulation = true;
            }
            if (float.TryParse(Environment.GetEnvironmentVariable("BALANCE_BOT_MAX_MINUTES"), NumberStyles.Float, CultureInfo.InvariantCulture, out float maxMin))
            {
                cfg.maxRunMinutes = Mathf.Max(0.5f, maxMin);
            }
            // 22.4h: 0 — the bot ignores its own harmful puddles, as before (the comparison run).
            string avoidOwnEnv = Environment.GetEnvironmentVariable("BALANCE_BOT_AVOID_OWN");
            if (!string.IsNullOrEmpty(avoidOwnEnv))
            {
                cfg.avoidOwnSurfaces = avoidOwnEnv.Trim() != "0";
            }
            // 22.4h: 1 — own puddles do not hurt the hero (the run without the 22.4e rule).
            cfg.ownSurfacesHarmless = Environment.GetEnvironmentVariable("BALANCE_BOT_OWN_HARMLESS")?.Trim() == "1";

            return cfg;
        }
    }
}
#endif
