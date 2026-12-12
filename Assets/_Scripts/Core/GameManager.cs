using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Ads;
using ProjectB.Data;
using ProjectB.Player;
using ProjectB.Enemies;
using ProjectB.UI;
using ProjectB.Meta;
using VContainer;
using ProjectB.Core.Events;
using ProjectB.Visuals;

namespace ProjectB.Core
{
    public enum GameState
    {
        Playing,
        Paused,
        LevelUp,
        GameOver
    }

    public class GameManager : MonoBehaviour
    {
        /// <summary>
        /// End of the run (death, or a victory since 22.1e — see <see cref="Outcome"/>): save, telemetry, run cleanup.
        /// The panel listens to <see cref="OnGameOverPresented"/>.
        /// </summary>
        public event System.Action<int, int> OnGameOver;
        /// <summary>Sprint 20.10e: the Game Over panel may appear (after the death or victory beat, or at once without it).</summary>
        public event System.Action<int, int> OnGameOverPresented;
        public event System.Action OnHeroRevived;
        public event System.Action<int> OnCoinsDoubled;
        public event System.Action<bool> OnPauseStateChanged;

        private HeroHealth heroHealth;
        private WaveManager waveManager;
        private SaveManager saveManager;
        private RunStatistics runStatistics;
        private AchievementManager achievementManager;
        private GameEventBus eventBus;
        private VirtualJoystick virtualJoystick;
        private AdManager adManager;
        private RunComboTracker comboTracker;
        private AudioManager audioManager;
        private HitStopService gameplayTime;
        private RunLaunchContext launchContext;

        public bool IsAttractMode => launchContext != null && launchContext.IsAttract;

        private bool hasRevivedThisRun;
        private bool hasDoubledCoinsThisRun;
        private bool hasCountedRunInTotals;
        private bool hasCountedVictory;
        private bool hasNotifiedAdRunCompleted;
        private int recordedCoinsThisRun;
        private int recordedShardsThisRun;
        private int recordedKillsThisRun;
        private float recordedPlayTimeThisRun;
        private int lastShownRunCoins;
        private HeroDeathSequence deathSequence;
        private RunVictoryBeat victoryBeat;
        private RunOutcome outcome = RunOutcome.Death;
        private System.Action cachedPresentGameOver;
        private int presentedWave;
        private float gameplaySpeed = 1f;
        private RunClock runClock;

        public void Construct(
            HeroHealth heroHealth, 
            WaveManager waveManager, 
            SaveManager saveManager, 
            RunStatistics runStatistics, 
            AchievementManager achievementManager, 
            GameEventBus eventBus,
            VirtualJoystick virtualJoystick = null,
            AdManager adManager = null,
            RunComboTracker comboTracker = null,
            AudioManager audioManager = null,
            RunLaunchContext launchContext = null,
            RunClock runClock = null)
        {
            // Without a game scope (tests) the clock comes with the statistics, or stands alone.
            this.runClock = runClock ?? runStatistics?.Clock ?? new RunClock();
            this.heroHealth = heroHealth;
            this.waveManager = waveManager;
            this.saveManager = saveManager;
            this.runStatistics = runStatistics;
            this.achievementManager = achievementManager;
            this.eventBus = eventBus;
            this.virtualJoystick = virtualJoystick;
            this.adManager = adManager;
            this.comboTracker = comboTracker;
            this.audioManager = audioManager;
            this.launchContext = launchContext;
        }

        [Inject]
        private void InjectFromContainer(IObjectResolver resolver)
        {
            if (resolver == null) return;
            resolver.TryResolve(out HeroHealth resolvedHero);
            resolver.TryResolve(out WaveManager resolvedWave);
            resolver.TryResolve(out SaveManager resolvedSave);
            resolver.TryResolve(out RunStatistics resolvedStats);
            resolver.TryResolve(out AchievementManager resolvedAch);
            resolver.TryResolve(out GameEventBus resolvedBus);
            resolver.TryResolve(out VirtualJoystick resolvedJoystick);
            resolver.TryResolve(out AdManager resolvedAds);
            resolver.TryResolve(out RunComboTracker resolvedCombo);
            resolver.TryResolve(out AudioManager resolvedAudio);
            resolver.TryResolve(out RunLaunchContext resolvedLaunch);
            resolver.TryResolve(out RunClock resolvedClock);
            Construct(resolvedHero, resolvedWave, resolvedSave, resolvedStats, resolvedAch, resolvedBus,
                resolvedJoystick, resolvedAds, resolvedCombo, resolvedAudio, resolvedLaunch, resolvedClock);
        }

        private GameState currentState;

        public GameState CurrentState => currentState;
        public bool IsGameOver => currentState == GameState.GameOver;
        /// <summary>How the run ended (22.1e); meaningful once <see cref="IsGameOver"/>.</summary>
        public RunOutcome Outcome => outcome;
        /// <summary>The run is over and was won: the map's boss was killed.</summary>
        public bool IsVictory => currentState == GameState.GameOver && outcome == RunOutcome.Victory;
        public bool IsGameOverPresented { get; private set; }
        public bool IsPaused => currentState == GameState.Paused;
        public bool CanPause => currentState == GameState.Playing;
        public bool HasRevivedThisRun => hasRevivedThisRun;
        public bool HasDoubledCoinsThisRun => hasDoubledCoinsThisRun;
        public bool IsAdsAvailable => adManager == null || adManager.IsAdsAvailable;
        public bool CanRevive => currentState == GameState.GameOver
            && outcome == RunOutcome.Death
            && !hasRevivedThisRun
            && (adManager == null || adManager.CanShowRewarded());
        public bool CanDoubleCoins => currentState == GameState.GameOver
            && !hasDoubledCoinsThisRun
            && lastShownRunCoins > 0
            && (adManager == null || adManager.CanShowRewarded());

        private void Awake()
        {
            FrameRatePolicy.Apply();
            GameplayShaderWarmup.WarmUpIfNeeded();
            // WebGL: compile combat/VFX shader programs on the first frames (under the loading overlay), not mid-fight.
            FirstDrawPrewarmer.RunIfNeeded();
        }

        internal void BindGameplayTime(HitStopService service) => gameplayTime = service;
        internal void BindDeathSequence(HeroDeathSequence sequence) => deathSequence = sequence;
        internal void BindVictoryBeat(RunVictoryBeat beat) => victoryBeat = beat;

        public void SetGameplaySpeed(float scale)
        {
            // Kept for state changes when there is no HitStopService (attract mode), as HitStopService keeps its own.
            gameplaySpeed = Mathf.Max(0.01f, scale);
            if (gameplayTime != null) gameplayTime.SetGameplayScale(scale);
            else if (currentState == GameState.Playing) Time.timeScale = gameplaySpeed;
        }

        private void ApplyGameStateTime()
        {
            if (gameplayTime != null) gameplayTime.GameStateChanged();
            else Time.timeScale = currentState == GameState.Playing ? gameplaySpeed : 0f;
        }

        private void ResetTimeForSceneExit()
        {
            gameplaySpeed = 1f;
            if (gameplayTime != null) gameplayTime.ResetForSceneExit();
            else Time.timeScale = 1f;
        }

        private void Start()
        {
            currentState = GameState.Playing;
            ApplyGameStateTime();

            if (!IsAttractMode)
            {
                audioManager?.SetMusicDucked(false);
                achievementManager?.ClearRunUnlocks();
            }
            UiFocusHelper.ClearSelection();

            if (heroHealth != null && !IsAttractMode)
            {
                heroHealth.OnDied += HandleHeroDeath;
            }
        }

        private void Update()
        {
            // The run clock (22.1a) runs in Playing after the first step of the first run (RunStartGate, 21.16);
            // the combo window runs with it.
            if (runClock != null && runClock.Tick(Time.deltaTime, currentState))
            {
                comboTracker?.Tick(Time.deltaTime);
            }
        }

        private void OnDestroy()
        {
            if (heroHealth != null)
            {
                // Prevent warnings if hero is already destroyed during scene teardown
                heroHealth.OnDied -= HandleHeroDeath;
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                HandleApplicationBackgrounded();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                HandleApplicationBackgrounded();
            }
        }

        public void HandleApplicationBackgrounded()
        {
            if (IsAttractMode) return;

            if (currentState == GameState.GameOver)
            {
                saveManager?.SaveIfDirty();
                return;
            }

            if (currentState == GameState.Playing && !KeepRunningInBackground)
            {
                PauseGame();
            }

            CheckpointRunProgress();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// DEV device probe ("autopause 0") and BalanceBot batches: the run keeps going when the page or the editor
        /// window loses focus or is hidden. On a Galaxy S10 every debugger (CDP) that detaches blurs the page, so each
        /// probe command would pause a measured run; a bot's paused run is never resumed. The checkpoint is still written.
        /// </summary>
        public static bool DebugKeepRunningInBackground;
        private static bool KeepRunningInBackground => DebugKeepRunningInBackground;
#else
        private static bool KeepRunningInBackground => false;
#endif

        public void CheckpointRunProgress()
        {
            if (IsAttractMode) return;

            if (currentState == GameState.GameOver)
            {
                saveManager?.SaveIfDirty();
                return;
            }

            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int coins = runStatistics != null ? runStatistics.CoinsEarned : 0;
            RecordRunProgressToSave(wave, coins, notifyAdRunCompleted: false, isCheckpoint: true);
        }

        private void HandleHeroDeath()
        {
            EndRun(RunOutcome.Death);
        }

        /// <summary>
        /// Ends the run as <see cref="RunOutcome.Death"/> (the hero died) or <see cref="RunOutcome.Victory"/> (22.1e: the
        /// map's boss was killed, from <c>RunVictoryService</c>). Same path for both: GameOver state, save with the
        /// checkpoint cleared, <see cref="OnGameOver"/> and <see cref="GameOverEvent"/> with the outcome, then the
        /// death or victory beat before the panel. False when the run is already over, in the attract fight, or for
        /// an outcome the game does not end runs with.
        /// </summary>
        public bool EndRun(RunOutcome runOutcome)
        {
            if (IsAttractMode || currentState == GameState.GameOver) return false;
            if (runOutcome != RunOutcome.Death && runOutcome != RunOutcome.Victory) return false;

            outcome = runOutcome;
            currentState = GameState.GameOver;
            ApplyGameStateTime();
            audioManager?.SetMusicDucked(true);
            virtualJoystick?.ResetJoystick();

            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int coins = runStatistics != null ? runStatistics.CoinsEarned : 0;
            lastShownRunCoins = coins;

            RecordRunProgressToSave(wave, coins, notifyAdRunCompleted: true);

            OnGameOver?.Invoke(wave, coins);
            eventBus?.Publish(new GameOverEvent(wave, coins, outcome));

            // Sprint 20.10e: the panel waits for the death (or victory) beat; everything above runs at the end moment.
            presentedWave = wave;
            IsGameOverPresented = false;
            cachedPresentGameOver ??= PresentGameOver;
            bool beatPlays = outcome == RunOutcome.Victory
                ? victoryBeat != null && victoryBeat.Play(cachedPresentGameOver)
                : deathSequence != null && deathSequence.Play(cachedPresentGameOver);
            if (!beatPlays) PresentGameOver();
            return true;
        }

        private void PresentGameOver()
        {
            if (currentState != GameState.GameOver || IsGameOverPresented) return;
            IsGameOverPresented = true;
            OnGameOverPresented?.Invoke(presentedWave, lastShownRunCoins);
        }

        private void RecordRunProgressToSave(int wave, int coins, bool notifyAdRunCompleted, bool isCheckpoint = false)
        {
            int deltaCoins = 0;
            int deltaShards = 0;
            int deltaKills = 0;
            float deltaTime = 0f;

            if (runStatistics != null)
            {
                deltaCoins = Mathf.Max(0, coins - recordedCoinsThisRun);
                deltaShards = Mathf.Max(0, runStatistics.BossShardsEarned - recordedShardsThisRun);
                deltaKills = Mathf.Max(0, runStatistics.EnemiesKilled - recordedKillsThisRun);
                deltaTime = Mathf.Max(0f, runStatistics.PlayTime - recordedPlayTimeThisRun);
            }

            if (isCheckpoint)
            {
                if (saveManager == null) return;
                if (runStatistics == null)
                {
                    saveManager.SaveIfDirty();
                    return;
                }

                bool? markInProgress = hasCountedRunInTotals ? (bool?)null : true;
                saveManager.ApplyRunProgressDelta(
                    wave,
                    deltaCoins,
                    deltaShards,
                    deltaKills,
                    deltaTime,
                    setRunInProgress: markInProgress,
                    saveImmediately: true,
                    runSeconds: RunSecondsForSave());

                UpdateRecordedProgress(coins);
                return;
            }

            if (notifyAdRunCompleted && !hasNotifiedAdRunCompleted)
            {
                hasNotifiedAdRunCompleted = true;
                adManager?.NotifyRunCompleted();
            }

            // 22.1f: a victory counts once per run, also when the run already ended once (death, revive, then victory).
            bool countVictory = !hasCountedVictory && outcome == RunOutcome.Victory && currentState == GameState.GameOver;
            if (countVictory && runStatistics != null && saveManager != null) hasCountedVictory = true;

            if (!hasCountedRunInTotals)
            {
                hasCountedRunInTotals = true;

                if (runStatistics != null && saveManager != null)
                {
                    RunResult result = new RunResult
                    {
                        waveReached = wave,
                        enemiesKilled = deltaKills,
                        coinsEarned = deltaCoins,
                        playTime = deltaTime,
                        bossShardsEarned = deltaShards,
                        victory = countVictory,
                        runSeconds = RunSecondsForSave()
                    };

                    saveManager.RecordRunResult(result);
                    UpdateRecordedProgress(coins);
                }
                else if (saveManager != null)
                {
                    if (saveManager.Data != null && saveManager.Data.runInProgress)
                    {
                        saveManager.Data.runInProgress = false;
                        saveManager.Save();
                    }
                    else
                    {
                        saveManager.SaveIfDirty();
                    }
                }
            }
            else if (runStatistics != null && saveManager != null)
            {
                saveManager.ApplyRunProgressDelta(
                    wave,
                    deltaCoins,
                    deltaShards,
                    deltaKills,
                    deltaTime,
                    setRunInProgress: false,
                    saveImmediately: true,
                    runSeconds: RunSecondsForSave(),
                    victory: countVictory);

                UpdateRecordedProgress(coins);
            }
            else
            {
                saveManager?.SaveIfDirty();
            }
        }

        /// <summary>The run's combat seconds for the time record (22.1f).</summary>
        private float RunSecondsForSave()
        {
            if (runStatistics != null) return runStatistics.PlayTime;
            return runClock != null ? runClock.Seconds : 0f;
        }

        private void UpdateRecordedProgress(int coins)
        {
            if (runStatistics == null) return;
            recordedShardsThisRun = runStatistics.BossShardsEarned;
            recordedCoinsThisRun = coins;
            recordedKillsThisRun = runStatistics.EnemiesKilled;
            recordedPlayTimeThisRun = runStatistics.PlayTime;
        }

        public void SaveAbandonedRunProgress()
        {
            if (currentState == GameState.GameOver)
            {
                saveManager?.SaveIfDirty();
                return;
            }

            int wave = waveManager != null ? waveManager.CurrentWave : 1;
            int coins = runStatistics != null ? runStatistics.CoinsEarned : 0;
            RecordRunProgressToSave(wave, coins, notifyAdRunCompleted: false);
        }

        public void AbandonRunAndGoToMenu()
        {
            audioManager?.SetMusicDucked(false);
            SaveAbandonedRunProgress();
            if (Application.isPlaying)
            {
                GoToMenu();
            }
            else
            {
                ResetTimeForSceneExit();
                saveManager?.SaveIfDirty();
            }
        }

        public bool PauseGame()
        {
            if (currentState != GameState.Playing) return false;

            currentState = GameState.Paused;
            ApplyGameStateTime();
            audioManager?.SetMusicDucked(true);
            virtualJoystick?.ResetJoystick();
            OnPauseStateChanged?.Invoke(true);
            return true;
        }

        public bool ResumeGame()
        {
            if (currentState != GameState.Paused) return false;

            currentState = GameState.Playing;
            ApplyGameStateTime();
            audioManager?.SetMusicDucked(false);
            UiFocusHelper.ClearSelection();
            OnPauseStateChanged?.Invoke(false);
            return true;
        }

        public bool PauseForLevelUp()
        {
            if (currentState == GameState.GameOver || currentState == GameState.Paused) return false; // Prevent level up over death/pause
            
            currentState = GameState.LevelUp;
            ApplyGameStateTime();
            audioManager?.SetMusicDucked(true);
            virtualJoystick?.ResetJoystick();
            return true;
        }

        public void ResumeFromLevelUp()
        {
            if (currentState == GameState.GameOver) return;

            currentState = GameState.Playing;
            ApplyGameStateTime();
            audioManager?.SetMusicDucked(false);
        }

        public void RestartGame()
        {
            audioManager?.SetMusicDucked(false);
            saveManager?.SaveIfDirty();
            LoadSceneAfterInterstitial(SceneManager.GetActiveScene().name);
        }

        public void GoToMenu()
        {
            audioManager?.SetMusicDucked(false);
            saveManager?.SaveIfDirty();
            LoadSceneAfterInterstitial("MainMenu");
        }

        private void LoadSceneAfterInterstitial(string sceneName)
        {
            audioManager?.SetMusicDucked(false);
            if (adManager != null)
            {
                adManager.TryShowInterstitialBetweenRuns(() =>
                {
                    ResetTimeForSceneExit();
                    SceneManager.LoadScene(sceneName);
                });
            }
            else
            {
                ResetTimeForSceneExit();
                SceneManager.LoadScene(sceneName);
            }
        }

        public void ReviveHero()
        {
            if (!CanRevive) return;

            void ExecuteRevive()
            {
                hasRevivedThisRun = true;
                IsGameOverPresented = false;
                currentState = GameState.Playing;
                ApplyGameStateTime();
                audioManager?.SetMusicDucked(false);
                heroHealth?.Revive(adManager != null ? adManager.ReviveInvulnerabilitySeconds : 3f);
                waveManager?.ResumeAfterRevive();
                UiFocusHelper.ClearSelection();
                OnHeroRevived?.Invoke();
            }

            if (adManager != null)
            {
                adManager.ShowRewarded(AdPlacement.GameOverRevive, ExecuteRevive);
            }
            else
            {
                ExecuteRevive();
            }
        }

        public void TryDoubleCoins()
        {
            if (!CanDoubleCoins) return;

            void ExecuteDoubleCoins()
            {
                hasDoubledCoinsThisRun = true;
                int bonus = lastShownRunCoins;
                saveManager?.AddCoins(bonus, saveImmediately: true);
                OnCoinsDoubled?.Invoke(lastShownRunCoins + bonus);
            }

            if (adManager != null)
            {
                adManager.ShowRewarded(AdPlacement.GameOverDoubleCoins, ExecuteDoubleCoins);
            }
            else
            {
                ExecuteDoubleCoins();
            }
        }
    }
}
