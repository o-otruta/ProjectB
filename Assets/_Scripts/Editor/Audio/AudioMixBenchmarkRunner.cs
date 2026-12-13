using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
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
using VContainer;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Captures mixed audio WAVs for the 21.2 reference passes and the 21.19 run and menu audit.
    /// </summary>
    [InitializeOnLoad]
    public static class AudioMixBenchmarkRunner
    {
        private const string PENDING_TAG_KEY = "ProjectB_AudioMixBenchmark_PendingTag";
        private const string PENDING_SET_KEY = "ProjectB_AudioMixBenchmark_PendingSet";
        private const string ORIG_MUTE_KEY = "ProjectB_AudioMixBenchmark_OrigMute";
        private const string REFERENCE_DIR = "Recordings/Sprint21_2";
        private const string AUDIT_DIR = "Recordings/Sprint21_19";
        private const float REFERENCE_SECONDS = 168f;
        private const float PLATEAU_WARMUP_SECONDS = 30f;

        private enum CaptureSet { Reference, Audit, All, Menu }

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

        public static void RunCapture(string tag) => QueueCapture(tag, CaptureSet.Reference);

        public static void RunExtendedCapture() => QueueCapture("capture", CaptureSet.Audit);

        public static void RunAudit(string referenceTag) => QueueCapture(referenceTag, CaptureSet.All);

        public static void RunMenuCapture() => QueueCapture("capture", CaptureSet.Menu);

        private static void QueueCapture(string tag, CaptureSet set)
        {
            if (GameObject.Find("AudioMixBenchmarkHost") != null)
            {
                Debug.LogError("[AudioMixBenchmark] A capture is already running.");
                return;
            }

            string resolvedTag = string.IsNullOrWhiteSpace(tag) ? "capture" : tag.Trim();
            if (!SessionState.GetBool(ORIG_MUTE_KEY + "_Set", false))
            {
                SessionState.SetBool(ORIG_MUTE_KEY, EditorUtility.audioMasterMute);
                SessionState.SetBool(ORIG_MUTE_KEY + "_Set", true);
            }
            EditorUtility.audioMasterMute = false;

            if (EditorApplication.isPlaying)
            {
                StartInPlayMode(resolvedTag, set);
                return;
            }

            SessionState.SetString(PENDING_TAG_KEY, resolvedTag);
            SessionState.SetInt(PENDING_SET_KEY, (int)set);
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
                var set = (CaptureSet)SessionState.GetInt(PENDING_SET_KEY, (int)CaptureSet.Reference);
                SessionState.EraseString(PENDING_TAG_KEY);
                SessionState.EraseInt(PENDING_SET_KEY);
                StartInPlayMode(tag, set);
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                SessionState.EraseString(PENDING_TAG_KEY);
                SessionState.EraseInt(PENDING_SET_KEY);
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

        private static void StartInPlayMode(string tag, CaptureSet set)
        {
            var go = new GameObject("AudioMixBenchmarkHost");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var runner = go.AddComponent<BenchmarkCoroutineHost>();
            runner.Run(tag, set);
        }

        private sealed class BenchmarkCoroutineHost : MonoBehaviour
        {
            private bool originalMute;
            private bool originalRunInBackground;
            private bool hasCapturedMute;
            private BalanceBotSaveIsolationScope saveIsolation;

            public void Run(string tag, CaptureSet set)
            {
                StartCoroutine(RunAllPasses(tag, set));
            }

            private IEnumerator RunAllPasses(string tag, CaptureSet set)
            {
                originalMute = EditorUtility.audioMasterMute;
                originalRunInBackground = Application.runInBackground;
                hasCapturedMute = true;
                EditorUtility.audioMasterMute = false;
                Application.runInBackground = true;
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

                // Wait for Boot to finish its own scene load before dispatching the benchmark's loads.
                while (BootRouter.IsRouting) yield return null;

                try
                {
                    if (set == CaptureSet.Reference || set == CaptureSet.All)
                        yield return RunReferencePasses(saveManager, audioManager, tag);
                    if (set == CaptureSet.Audit || set == CaptureSet.All)
                        yield return RunAuditPasses(saveManager, audioManager);
                    if (set == CaptureSet.Menu)
                        yield return CaptureMenu(audioManager, Path.Combine(ResolveOutput(AUDIT_DIR), "menu_music.wav"));
                }
                finally
                {
                    CleanupAndExit();
                }
            }

            private IEnumerator RunReferencePasses(SaveManager save, AudioManager audio, string tag)
            {
                string output = ResolveOutput(REFERENCE_DIR);
                yield return RunSingleCapturePass(save, audio, false, null, 0, true, 24f, Path.Combine(output, $"music_only_{tag}.wav"));
                yield return RunSingleCapturePass(save, audio, false, BasicAbilityCards, 1, false, 60f, Path.Combine(output, $"w10_basic_{tag}.wav"));
                yield return RunSingleCapturePass(save, audio, true, Lv20AbilityCards, 3, false, 60f, Path.Combine(output, $"w10_lv20_{tag}.wav"));
            }

            private IEnumerator RunAuditPasses(SaveManager save, AudioManager audio)
            {
                string output = ResolveOutput(AUDIT_DIR);
                yield return RunSingleCapturePass(save, audio, true, Lv20AbilityCards, 3, false, 60f, Path.Combine(output, "m10_lv20.wav"), 600f);
                yield return RunSingleCapturePass(save, audio, true, Lv20AbilityCards, 3, false, 60f, Path.Combine(output, "m14_lv20.wav"), 840f);
                yield return RunSingleCapturePass(save, audio, true, Lv20AbilityCards, 3, false, 60f, Path.Combine(output, "boss_lv20.wav"), 895f, captureBoss: true);
                yield return CaptureMenu(audio, Path.Combine(output, "menu_music.wav"));
            }

            private static string ResolveOutput(string relativePath) =>
                Path.GetFullPath(Path.Combine(Application.dataPath, "..", relativePath));

            private IEnumerator RunSingleCapturePass(
                SaveManager saveManager,
                AudioManager audioManager,
                bool useFullProfile,
                string[] abilityCards,
                int upgradesPerCard,
                bool muteSfx,
                float captureSeconds,
                string outputPath,
                float stagedSeconds = REFERENCE_SECONDS,
                bool captureBoss = false)
            {
                var defaults = new SaveData();
                SaveData profileData;
                if (useFullProfile)
                {
                    var fullProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(BalanceBotEditorStartup.FULL_PROFILE_PATH);
                    var talentTree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
                    var heroCatalog = Resources.Load<HeroCatalog>(SelectedHeroService.CATALOG_RESOURCE_PATH);
                    profileData = fullProfile != null
                        ? fullProfile.BuildSaveData("knight", talentTree, null, heroCatalog)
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

                FindAnyObjectByType<MenuAttractHost>()?.PrepareForRunTransition();
                if (RootServices.TryResolve(out RunLaunchContext launch)) launch.SetNormal();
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
                var enemySpawner = c.Resolve(typeof(EnemySpawner)) as EnemySpawner;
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
                var clock = c.Resolve<RunClock>();
                var bossDirector = c.Resolve<MapBossDirector>();

                enemySpawner?.SetFtueRun(false);
                Time.timeScale = 1f;
                Time.captureDeltaTime = 0f;
                gameManager?.SetGameplaySpeed(1f);

                if (muteSfx)
                {
                    enemySpawner?.SetSpawnFrozen(true);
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
                        enemySpawner,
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

                    if (stagedSeconds == REFERENCE_SECONDS)
                    {
                        // The old wave 10 reference keeps its original jump and settle time.
                        enemySpawner.JumpToTime(stagedSeconds);
                        float settleEnd = Time.realtimeSinceStartup + 2.5f;
                        while (Time.realtimeSinceStartup < settleEnd)
                        {
                            HealHero(heroHealth);
                            yield return null;
                        }
                    }
                    else
                    {
                        enemySpawner.JumpToTime(stagedSeconds - PLATEAU_WARMUP_SECONDS);
                        float deadline = Time.realtimeSinceStartup + 100f;
                        while (clock.Seconds < stagedSeconds && !heroHealth.IsDead && Time.realtimeSinceStartup < deadline)
                        {
                            HealHero(heroHealth);
                            yield return null;
                        }
                        if (clock.Seconds < stagedSeconds || heroHealth.IsDead)
                        {
                            Debug.LogError($"[AudioMixBenchmark] {Path.GetFileName(outputPath)} did not reach {stagedSeconds:F0}s alive.");
                            yield break;
                        }
                    }
                }

                var capture = FindCapture();
                if (capture == null) yield break;

                audioManager?.SetMusicDucked(false);
                using (var timeline = new AudioMixBenchmarkTimeline(audioManager, clock))
                {
                    capture.BeginCapture(captureSeconds + 5f);
                    float endTime = Time.realtimeSinceStartup + captureSeconds;
                    while (Time.realtimeSinceStartup < endTime)
                    {
                        if (!muteSfx) HealHero(heroHealth);
                        EnemyBase boss = bossDirector.ActiveBoss;
                        if (captureBoss) KeepBossAlive(boss);
                        timeline.Sample(enemySpawner, heroHealth, boss);
                        yield return null;
                    }
                    capture.StopCapture();
                    yield return null;
                    WriteCapture(capture, timeline, outputPath);
                }

                if (!captureBoss) yield break;
                EnemyBase finalBoss = bossDirector.ActiveBoss;
                if (finalBoss == null || finalBoss.IsDead || audioManager.CurrentMusic != MusicType.Boss || heroHealth.IsDead)
                {
                    Debug.LogError("[AudioMixBenchmark] Boss pass did not end with a living hero, living boss and boss music.");
                    yield break;
                }
                yield return CaptureVictory(capture, audioManager, clock, gameManager, heroHealth, enemySpawner, finalBoss,
                    Path.Combine(Path.GetDirectoryName(outputPath), "victory.wav"));
            }

            private static void HealHero(HeroHealth hero)
            {
                if (hero != null && hero.CurrentHp < hero.MaxHp * 0.6f) hero.Heal(hero.MaxHp);
            }

            private static void KeepBossAlive(EnemyBase boss)
            {
                // Keep a full fight window; damage feedback still runs and the victory uses a real lethal hit.
                if (boss != null && !boss.IsDead && boss.CurrentHp < boss.MaxHp * 0.8f) boss.Heal(boss.MaxHp);
            }

            private static AudioMixCapture FindCapture()
            {
                foreach (var listener in FindObjectsByType<AudioListener>())
                {
                    if (!listener.isActiveAndEnabled) continue;
                    return listener.GetComponent<AudioMixCapture>() ?? listener.gameObject.AddComponent<AudioMixCapture>();
                }
                Debug.LogError("[AudioMixBenchmark] No active AudioListener.");
                return null;
            }

            private static IEnumerator CaptureVictory(AudioMixCapture capture, AudioManager audio, RunClock clock,
                GameManager game, HeroHealth hero, EnemySpawner spawner, EnemyBase boss, string outputPath)
            {
                const float duration = 18f;
                using var timeline = new AudioMixBenchmarkTimeline(audio, clock);
                capture.BeginCapture(duration + 5f);
                float start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - start < 0.5f)
                {
                    HealHero(hero);
                    KeepBossAlive(boss);
                    timeline.Sample(spawner, hero, boss);
                    yield return null;
                }

                timeline.Mark("lethal_hit");
                boss.TakeDamage(boss.CurrentHp + 100000, isCrit: false);
                bool presented = false;
                while (Time.realtimeSinceStartup - start < duration)
                {
                    HealHero(hero);
                    if (!presented && game.IsVictory && game.IsGameOverPresented)
                    {
                        presented = true;
                        timeline.Mark("victory_panel");
                    }
                    timeline.Sample(spawner, hero, null);
                    yield return null;
                }
                capture.StopCapture();
                yield return null;
                if (presented) WriteCapture(capture, timeline, outputPath);
                else Debug.LogError("[AudioMixBenchmark] The lethal hit did not present the victory panel.");
            }

            private static IEnumerator CaptureMenu(AudioManager audio, string outputPath)
            {
                const float duration = 24f;
                audio.SetSfxVolume(0f);
                // The game's GoToMenu clears the ducking left by the victory and death screens.
                audio.SetMusicDucked(false);
                if (!SceneManager.GetSceneByName(BootRouter.MAIN_MENU_SCENE).isLoaded)
                    yield return SceneManager.LoadSceneAsync(BootRouter.MAIN_MENU_SCENE);

                float deadline = Time.realtimeSinceStartup + 15f;
                MenuAttractHost attract = FindAnyObjectByType<MenuAttractHost>();
                while (Time.realtimeSinceStartup < deadline &&
                    (audio.CurrentMusic != MusicType.Menu || audio.IsCrossfading ||
                        (attract != null && (attract.IsBusyForQuietWork ||
                            (!attract.IsAttractLoaded && !attract.IsUsingStaticBackdrop)))))
                    yield return null;
                var capture = FindCapture();
                if (capture == null || audio.CurrentMusic != MusicType.Menu || audio.IsCrossfading)
                {
                    Debug.LogError("[AudioMixBenchmark] Stable menu music is unavailable.");
                    yield break;
                }

                using var timeline = new AudioMixBenchmarkTimeline(audio, null);
                timeline.Mark(FormattableString.Invariant($"attract_sfx_multiplier_{audio.GameplaySfxMultiplier}"));
                capture.BeginCapture(duration + 5f);
                float end = Time.realtimeSinceStartup + duration;
                while (Time.realtimeSinceStartup < end)
                {
                    timeline.Sample(null, null, null);
                    yield return null;
                }
                capture.StopCapture();
                yield return null;
                WriteCapture(capture, timeline, outputPath);
            }

            private static void WriteCapture(AudioMixCapture capture, AudioMixBenchmarkTimeline timeline, string outputPath)
            {
                if (capture.StopAndWriteWav(outputPath, out float peakDb, out float rmsDb))
                {
                    timeline.WriteAlongside(outputPath);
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
                    Application.runInBackground = originalRunInBackground;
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
                    Application.runInBackground = originalRunInBackground;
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
