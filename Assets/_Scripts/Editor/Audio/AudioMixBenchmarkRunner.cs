using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Captures real-time 1x mixed audio WAVs at W10 (music only, basic Knight, Lv 20 build)
    /// for ffmpeg ebur128 LUFS / true-peak verification ("before" and "after" Sprint 21.2).
    /// </summary>
    [InitializeOnLoad]
    public static class AudioMixBenchmarkRunner
    {
        private const string PENDING_TAG_KEY = "ProjectB_AudioMixBenchmark_PendingTag";
        private const string ORIG_MUTE_KEY = "ProjectB_AudioMixBenchmark_OrigMute";
        private const string OUTPUT_DIR = "Recordings/Sprint21_2";

        private static readonly string[] Lv20AbilityCards =
        {
            "Assets/_ScriptableObjects/Cards/OrbitalSmallSwordCard.asset",
            "Assets/_ScriptableObjects/Cards/FireballCard.asset",
            "Assets/_ScriptableObjects/Cards/ChainLightningCard.asset",
            "Assets/_ScriptableObjects/Cards/GlacialShatterCard.asset",
            "Assets/_ScriptableObjects/Cards/PoisonFlaskCard.asset",
            "Assets/_ScriptableObjects/Cards/BuzzsawChakramCard.asset"
        };

        private static readonly string[] BasicAbilityCards =
        {
            "Assets/_ScriptableObjects/Cards/OrbitalSmallSwordCard.asset"
        };

        static AudioMixBenchmarkRunner()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        public static void RunCapture(string tag)
        {
            string resolvedTag = string.IsNullOrWhiteSpace(tag) ? "capture" : tag.Trim();
            if (!SessionState.GetBool(ORIG_MUTE_KEY + "_Set", false))
            {
                SessionState.SetBool(ORIG_MUTE_KEY, EditorUtility.audioMasterMute);
                SessionState.SetBool(ORIG_MUTE_KEY + "_Set", true);
            }
            EditorUtility.audioMasterMute = false;

            if (EditorApplication.isPlaying)
            {
                StartInPlayMode(resolvedTag);
                return;
            }

            SessionState.SetString(PENDING_TAG_KEY, resolvedTag);
            EditorApplication.isPlaying = true;
        }

        public static void CaptureBefore() => RunCapture("before");
        public static void CaptureAfter() => RunCapture("after");

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string tag = SessionState.GetString(PENDING_TAG_KEY, string.Empty);
                if (string.IsNullOrEmpty(tag)) return;
                SessionState.EraseString(PENDING_TAG_KEY);
                StartInPlayMode(tag);
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                SessionState.EraseString(PENDING_TAG_KEY);
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                if (SessionState.GetBool(ORIG_MUTE_KEY + "_Set", false))
                {
                    EditorUtility.audioMasterMute = SessionState.GetBool(ORIG_MUTE_KEY, false);
                    SessionState.EraseBool(ORIG_MUTE_KEY);
                    SessionState.EraseBool(ORIG_MUTE_KEY + "_Set");
                }
                if (BalanceBotSaveIsolationScope.RestorePendingBackupIfAny())
                {
                    Debug.Log("[AudioMixBenchmark] Restored SaveData backup on EditMode return.");
                }
            }
        }

        private static void StartInPlayMode(string tag)
        {
            var go = new GameObject("AudioMixBenchmarkHost");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var runner = go.AddComponent<BenchmarkCoroutineHost>();
            runner.Run(tag);
        }

        private sealed class BenchmarkCoroutineHost : MonoBehaviour
        {
            private bool originalMute;
            private bool hasCapturedMute;
            private BalanceBotSaveIsolationScope saveIsolation;

            public void Run(string tag)
            {
                StartCoroutine(RunAllPasses(tag));
            }

            private IEnumerator RunAllPasses(string tag)
            {
                originalMute = EditorUtility.audioMasterMute;
                hasCapturedMute = true;
                EditorUtility.audioMasterMute = false;
                AudioListener.pause = false;
                AudioListener.volume = 1f;
                Time.timeScale = 1f;
                Time.captureDeltaTime = 0f;

                // Wait for RootLifetimeScope / BootRouter initialization
                yield return null;
                yield return null;

                SaveManager saveManager = null;
                float deadline = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    if (RootServices.TryResolve(out saveManager) && saveManager != null) break;
                    yield return null;
                }

                if (saveManager == null)
                {
                    Debug.LogError("[AudioMixBenchmark] Could not resolve SaveManager.");
                    CleanupAndExit();
                    yield break;
                }

                saveIsolation = new BalanceBotSaveIsolationScope(saveManager);
                if (RootServices.TryResolve(out AudioManager audioManager) && audioManager != null)
                {
                    audioManager.SetRequiresUserGestureForTesting(false);
                    audioManager.NotifyUserGestureUnlocked();
                }

                string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OUTPUT_DIR));
                Directory.CreateDirectory(outDir);

                try
                {
                    // Pass 1: Music only (24 s)
                    yield return RunSingleCapturePass(
                        saveManager,
                        audioManager,
                        useFullProfile: false,
                        abilityCards: null,
                        upgradesPerCard: 0,
                        muteSfx: true,
                        captureSeconds: 24f,
                        outputPath: Path.Combine(outDir, $"music_only_{tag}.wav"));

                    // Pass 2: W10 Knight basic (no special SFX abilities, 60 s)
                    yield return RunSingleCapturePass(
                        saveManager,
                        audioManager,
                        useFullProfile: false,
                        abilityCards: BasicAbilityCards,
                        upgradesPerCard: 1,
                        muteSfx: false,
                        captureSeconds: 60f,
                        outputPath: Path.Combine(outDir, $"w10_basic_{tag}.wav"));

                    // Pass 3: W10 Knight Lv 20 build (60 s)
                    yield return RunSingleCapturePass(
                        saveManager,
                        audioManager,
                        useFullProfile: true,
                        abilityCards: Lv20AbilityCards,
                        upgradesPerCard: 3,
                        muteSfx: false,
                        captureSeconds: 60f,
                        outputPath: Path.Combine(outDir, $"w10_lv20_{tag}.wav"));
                }
                finally
                {
                    CleanupAndExit();
                }
            }

            private IEnumerator RunSingleCapturePass(
                SaveManager saveManager,
                AudioManager audioManager,
                bool useFullProfile,
                string[] abilityCards,
                int upgradesPerCard,
                bool muteSfx,
                float captureSeconds,
                string outputPath)
            {
                var defaults = new SaveData();
                SaveData profileData;
                if (useFullProfile)
                {
                    var fullProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(BalanceBotEditorStartup.FULL_PROFILE_PATH);
                    var metaUpgrades = Resources.LoadAll<MetaUpgradeData>("MetaUpgrades");
                    var talentTree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
                    var heroCatalog = Resources.Load<HeroCatalog>(SelectedHeroService.CATALOG_RESOURCE_PATH);
                    profileData = fullProfile != null
                        ? fullProfile.BuildSaveData("knight", metaUpgrades, talentTree, null, heroCatalog)
                        : new SaveData();
                    profileData.bonusActiveSlots = Mathf.Max(profileData.bonusActiveSlots, 1);
                    profileData.bonusPassiveSlots = Mathf.Max(profileData.bonusPassiveSlots, 1);
                }
                else
                {
                    profileData = new SaveData
                    {
                        selectedHeroId = "knight",
                        totalRuns = 5
                    };
                }

                profileData.autoPickCards = true;
                profileData.musicVolume = defaults.musicVolume;
                profileData.sfxVolume = muteSfx ? 0f : defaults.sfxVolume;
                saveManager.ReplaceDataInMemory(profileData, saveToActiveStorage: true);

                if (RootServices.TryResolve(out SelectedHeroService heroSvc) && heroSvc != null)
                {
                    heroSvc.TrySelectHero("knight", saveImmediately: false);
                }

                audioManager?.SetMusicDucked(false);
                audioManager?.SetMusicVolume(defaults.musicVolume, saveImmediately: false);
                audioManager?.SetSfxVolume(muteSfx ? 0f : defaults.sfxVolume, saveImmediately: false);

                UnityEngine.Random.InitState(2120);
                ArenaGenerator.SetNextRunSeedOverride(2120);

                AsyncOperation loadOp = SceneManager.LoadSceneAsync("Gameplay");
                while (loadOp != null && !loadOp.isDone)
                {
                    yield return null;
                }
                yield return null;
                yield return null;

                var gameScope = FindAnyObjectByType<GameLifetimeScope>();
                if (gameScope == null || gameScope.Container == null)
                {
                    Debug.LogError("[AudioMixBenchmark] GameLifetimeScope missing.");
                    yield break;
                }

                var c = gameScope.Container;
                var gameManager = c.Resolve(typeof(GameManager)) as GameManager;
                var waveManager = c.Resolve(typeof(WaveManager)) as WaveManager;
                var heroHealth = c.Resolve(typeof(HeroHealth)) as HeroHealth;
                var heroCombat = c.Resolve(typeof(HeroCombat)) as HeroCombat;
                var heroAbilities = c.Resolve(typeof(HeroAbilities)) as HeroAbilities;
                var heroUltimate = c.Resolve(typeof(HeroUltimate)) as HeroUltimate;
                var runStatistics = c.Resolve(typeof(RunStatistics)) as RunStatistics;
                var arena = c.Resolve(typeof(ArenaGenerator)) as ArenaGenerator;
                var projectilePool = c.Resolve(typeof(EnemyProjectilePool)) as EnemyProjectilePool;
                var cardSelectionUI = c.Resolve(typeof(CardSelectionUI)) as CardSelectionUI;
                var moveInput = c.Resolve(typeof(MoveInputService)) as MoveInputService;
                var eventBus = c.Resolve(typeof(GameEventBus)) as GameEventBus;
                var cheatMenu = c.Resolve(typeof(DebugCheatMenu)) as DebugCheatMenu;

                waveManager?.SetFtueRun(false);
                Time.timeScale = 1f;
                Time.captureDeltaTime = 0f;
                gameManager?.SetGameplaySpeed(1f);

                if (muteSfx)
                {
                    waveManager?.SetWavesFrozen(true);
                    audioManager?.PlayMusic(MusicType.Gameplay);
                }
                else
                {
                    // Setup BalanceBotBrain for realistic live movement & kiting
                    var botCfg = BalanceBotConfig.CreateRuntimeDefault();
                    botCfg.hideFlags = HideFlags.DontSave;
                    var brainGo = new GameObject("AudioBenchmarkBotBrain");
                    var brain = brainGo.AddComponent<BalanceBotBrain>();
                    brain.Initialize(
                        botCfg,
                        new GreedyDamageCardPickStrategy(),
                        moveInput,
                        gameManager,
                        heroHealth,
                        heroCombat,
                        heroAbilities,
                        heroUltimate,
                        runStatistics,
                        waveManager,
                        arena,
                        projectilePool,
                        cardSelectionUI,
                        eventBus,
                        2120);

                    if (abilityCards != null && cheatMenu != null)
                    {
                        for (int i = 0; i < abilityCards.Length; i++)
                        {
                            var card = AssetDatabase.LoadAssetAtPath<AbilityCardData>(abilityCards[i]);
                            if (card == null) continue;
                            for (int u = 0; u < upgradesPerCard; u++)
                            {
                                cheatMenu.GrantOrUpgradeAbility(card);
                            }
                        }
                    }

                    waveManager?.JumpToWave(10);
                    // Brief settle so enemies close in before 60s window starts
                    float settleEnd = Time.realtimeSinceStartup + 2.5f;
                    while (Time.realtimeSinceStartup < settleEnd)
                    {
                        if (heroHealth != null && heroHealth.CurrentHp < heroHealth.MaxHp * 0.6f)
                        {
                            heroHealth.Heal(heroHealth.MaxHp);
                        }
                        yield return null;
                    }
                }

                var listener = FindAnyObjectByType<AudioListener>();
                if (listener == null)
                {
                    Debug.LogError("[AudioMixBenchmark] AudioListener not found in Gameplay scene.");
                    yield break;
                }

                var capture = listener.GetComponent<AudioMixCapture>();
                if (capture == null) capture = listener.gameObject.AddComponent<AudioMixCapture>();

                audioManager?.SetMusicDucked(false);
                capture.BeginCapture(captureSeconds + 5f);

                float endTime = Time.realtimeSinceStartup + captureSeconds;
                while (Time.realtimeSinceStartup < endTime)
                {
                    if (!muteSfx && heroHealth != null && heroHealth.CurrentHp < heroHealth.MaxHp * 0.6f)
                    {
                        heroHealth.Heal(heroHealth.MaxHp);
                    }
                    yield return null;
                }

                capture.StopCapture();
                yield return null; // ensure audio callback finishes current frame

                if (capture.StopAndWriteWav(outputPath, out float peakDb, out float rmsDb))
                {
                    Debug.Log($"[AudioMixBenchmark] Saved {Path.GetFileName(outputPath)} ({capture.CapturedDurationSeconds:F2}s, peak={peakDb:F2} dBFS, rms={rmsDb:F2} dBFS)");
                }
                else
                {
                    Debug.LogError($"[AudioMixBenchmark] Failed to write {outputPath} (samples={capture.CapturedSamples})");
                }
            }

            private void CleanupAndExit()
            {
                if (hasCapturedMute)
                {
                    EditorUtility.audioMasterMute = originalMute;
                    hasCapturedMute = false;
                }
                Time.timeScale = 1f;
                Time.captureDeltaTime = 0f;
                saveIsolation?.Restore();
                saveIsolation = null;

                EditorApplication.delayCall += () =>
                {
                    EditorApplication.isPlaying = false;
                };
                Destroy(gameObject);
            }

            private void OnDestroy()
            {
                if (hasCapturedMute)
                {
                    EditorUtility.audioMasterMute = originalMute;
                    hasCapturedMute = false;
                }
                Time.timeScale = 1f;
                Time.captureDeltaTime = 0f;
                saveIsolation?.Restore();
                saveIsolation = null;
            }
        }
    }
}
