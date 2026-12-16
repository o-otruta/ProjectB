using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.UI
{
    public class GameOverUI : MonoBehaviour
    {
        /// <summary>Two text lines at the readability floor (name + share, damage + DPS) above the share bar (plan 21.12).</summary>
        private const float BREAKDOWN_ROW_HEIGHT = 104f;
        private const float BREAKDOWN_SHARE_WIDTH = 76f;
        private const float BREAKDOWN_ROW_SPACING = 6f;
        private const float REACTION_SUMMARY_HEIGHT = 50f;

        internal enum StatFormat : byte
        {
            Grouped = 0,
            Clock = 1,
            Combo = 2,
            Template = 3,
            /// <summary>"TIME 07:42": the prefix and suffix of a template around a clock.</summary>
            ClockTemplate = 4
        }

        private struct StatCounter
        {
            public bool active;
            public TMP_Text text;
            public StatFormat format;
            public int targetValue;
            public int lastWritten;
            public float elapsed;
            public float duration;
            public float delay;
            public float pulseAmplitude;
            public float pulseCycles;
            public string prefix;
            public string suffix;
        }

        [Header("Core Panel")]
        [SerializeField] private GameObject panel;
        [Tooltip("22.1f: the line under the title shows the run time (\"TIME 07:42\"); it was the wave before.")]
        [FormerlySerializedAs("waveText")]
        [SerializeField] private TextMeshProUGUI runTimeText;
        [SerializeField] private TextMeshProUGUI coinsText;
        [SerializeField] private TextMeshProUGUI statsText;

        [Header("Damage Breakdown Section")]
        [SerializeField] private GameObject damageBreakdownSection;
        [SerializeField] private Transform damageBreakdownContainer;
        [SerializeField, Min(1)] private int maxBreakdownRows = 12;
        [SerializeField] private AbilityCatalog abilityCatalog;
        [SerializeField] private HeroCatalog heroCatalog;

        [Header("Run Achievements Section")]
        [SerializeField] private GameObject achievementsSection;
        [SerializeField] private Transform achievementsContainer;

        [Header("Ad Buttons")]
        [SerializeField] private GameObject adButtonsRow;
        [SerializeField] private Button reviveButton;
        [SerializeField] private Button doubleCoinsButton;
        [SerializeField] private TextMeshProUGUI doubleCoinsButtonText;

        [Header("Navigation Buttons")]
        [SerializeField] private Button restartButton;
        [SerializeField] private Button menuButton;

        [Header("Sprint 13: redesigned layout")]
        [SerializeField] private TMP_Text titleText;
        [Tooltip("The gold NEW BEST pill next to the run time pill.")]
        [SerializeField] private GameObject newBestBadge;
        [SerializeField] private GameObject newBestRow;
        [Tooltip("Run time badge under the title (mockup 16.12.2026): the pill with \"TIME 07:33\" and the NEW BEST pill; hidden with the time line.")]
        [SerializeField] private GameObject runTimeBadge;
        [SerializeField] private TMP_Text killsValueText;
        [Tooltip("22.1f: the middle stat tile shows the hero's level (it showed the run time, now on the line under the title).")]
        [FormerlySerializedAs("timeValueText")]
        [SerializeField] private TMP_Text levelValueText;
        [SerializeField] private Image levelChipIcon;
        [SerializeField] private LocalizedText levelChipCaption;
        [Tooltip("Variant B of 22.1f: the run time stays in the middle tile and the line under the title is hidden.")]
        [SerializeField] private bool runTimeInTile;
        [SerializeField] private TMP_Text comboValueText;
        [SerializeField] private GameObject comboChip;
        [SerializeField] private CurrencyLabel coinsLabel;
        [SerializeField] private CurrencyLabel shardsLabel;
        [SerializeField] private GameObject shardsChip;
        [Tooltip("LayoutElement of the breakdown section: height follows the row count up to the max, then scrolls.")]
        [SerializeField] private LayoutElement breakdownLayout;
        [SerializeField] private float breakdownHeaderHeight = 86f;
        [SerializeField] private float breakdownMaxHeight = 420f;
        [SerializeField] private CanvasGroup panelGroup;
        [SerializeField] private RectTransform debriefBefore;
        [Tooltip("\"Boss in 2:10\" on a death at most this many seconds before the boss's arrival.")]
        [SerializeField, Min(0f)] private float nearBossSeconds = 180f;
        [Tooltip("\"To your record: 0:45\" when the run ended less than this many seconds short of the record.")]
        [SerializeField, Min(0f)] private float nearRecordSeconds = 60f;

        [Header("Count-Up Animation")]
        [SerializeField, Min(0f)] private float countUpDuration = 0.90f;
        [SerializeField, Min(0f)] private float countStaggerDelay = 0.07f;
        [SerializeField, Range(0f, 0.45f)] private float countPulseAmplitude = 0.24f;
        [SerializeField, Min(0.5f)] private float countPulseCycles = 4f;
        [SerializeField, Range(0f, 0.35f)] private float countFinishPunch = 0.18f;

        private GameManager gameManager;
        private AchievementManager achievementManager;
        private RunStatistics runStatistics;
        private RunComboTracker comboTracker;
        private SelectedHeroService selectedHeroService;
        private SaveManager saveManager;
        private InputModeService inputModeService;
        private HeroHealth heroHealth;
        private EnemySpawner enemySpawner;
        private HeroExperience heroExperience;
        private MapBossDirector bossDirector;
        private TalentTreeManager talentTree;
        private DeathTipCatalog deathTipCatalog;
        private ReactionDiscovery reactionDiscovery;
        private TextMeshProUGUI reactionSummary;
        private GameOverDebrief debrief;
        private VictoryPresenter victory;
        private bool isVictoryScreen;
        private Action<InputMode> cachedInputModeHandler;
        private float bestRunSecondsBeforeRun = -1f;
        private bool isFirstRunGameOver;
        private FtueFocusDim firstRunDim;
        private PulseUI menuPulse;
        private Action cachedFirstRunSkippedHandler;
        private readonly char[] numberBuffer = new char[64];
        private readonly StatCounter[] statCounters = new StatCounter[4];
        private int activeCounterCount;
        private readonly List<GameObject> spawnedAchievementRows = new List<GameObject>();
        private readonly List<GameObject> spawnedBreakdownRows = new List<GameObject>();
        private readonly List<DamageSourceEntry> breakdownBuffer = new List<DamageSourceEntry>(16);

        public bool IsCounting => activeCounterCount > 0;
        /// <summary>"Reactions: 37 · New reactions: 2" on top of the damage breakdown (empty without reactions).</summary>
        public string ReactionSummaryText =>
            reactionSummary != null && reactionSummary.gameObject.activeSelf ? reactionSummary.text : string.Empty;
        public bool IsFirstRunGameOver => isFirstRunGameOver;
        /// <summary>22.1e: the screen shows a won run (the map's boss killed).</summary>
        public bool IsVictoryScreen => isVictoryScreen;
        public VictoryPresenter Victory => victory;
        /// <summary>First run's Game Over: the screen is dimmed except the pulsing Menu button until a click elsewhere.</summary>
        public bool IsFirstRunStepActive => firstRunDim != null && firstRunDim.IsVisible;
        public FtueFocusDim FirstRunDim => firstRunDim;

        /// <summary>
        /// The "almost" line of a death (22.1f), first match wins: the living boss's health left ("Stone Golem — 23% HP
        /// left"); the time to the boss's arrival when it was at most <paramref name="nearBoss"/> seconds away ("Boss in
        /// 2:10"); the time to the record when it was less than <paramref name="nearRecord"/> seconds short ("To your
        /// record: 0:45"). Null otherwise. <paramref name="bossSeconds"/> &lt;= 0: the run has no boss;
        /// <paramref name="recordSeconds"/> &lt;= 0: there is no record yet.
        /// </summary>
        public static string GetNearMissText(string bossName, float remaining, float runSeconds, float bossSeconds,
            float recordSeconds, float nearBoss = 180f, float nearRecord = 60f)
        {
            if (!string.IsNullOrEmpty(bossName) && remaining > 0f)
                return Loc.Format("ui.gameover.boss_remaining", bossName, Mathf.CeilToInt(Mathf.Clamp01(remaining) * 100f));

            int run = Mathf.FloorToInt(Mathf.Max(0f, runSeconds));
            if (bossSeconds > 0f)
            {
                int toBoss = Mathf.CeilToInt(bossSeconds) - run;
                if (toBoss > 0 && toBoss <= nearBoss)
                    return Loc.Format("ui.gameover.to_boss", VictoryPresenter.FormatClock(toBoss));
            }

            if (recordSeconds > 0f)
            {
                int toRecord = Mathf.FloorToInt(recordSeconds) - run;
                if (toRecord > 0 && toRecord < nearRecord)
                    return Loc.Format("ui.gameover.to_record", VictoryPresenter.FormatClock(toRecord));
            }
            return null;
        }

        /// <summary>A new time record (22.1f): the run lasted longer, in whole seconds, than the record before it.</summary>
        public static bool IsNewTimeRecord(float runSeconds, float recordBefore)
        {
            return recordBefore >= 0f && Mathf.FloorToInt(runSeconds) > Mathf.FloorToInt(recordBefore);
        }

        [Inject]
        public void Construct(
            GameManager gameManager,
            AchievementManager achievementManager,
            RunStatistics runStatistics = null,
            SelectedHeroService selectedHeroService = null,
            RunComboTracker comboTracker = null,
            SaveManager saveManager = null,
            InputModeService inputModeService = null,
            HeroHealth heroHealth = null,
            EnemySpawner enemySpawner = null,
            TalentTreeManager talentTree = null,
            DeathTipCatalog deathTipCatalog = null,
            ReactionDiscovery reactionDiscovery = null,
            HeroExperience heroExperience = null,
            MapBossDirector bossDirector = null)
        {
            this.reactionDiscovery = reactionDiscovery;
            UnsubscribeInputMode();
            this.saveManager = saveManager;
            // Snapshot the time record before this run so Game Over can show NEW BEST!
            // (GameManager writes bestRunSeconds before raising OnGameOver).
            bestRunSecondsBeforeRun = saveManager != null && saveManager.Data != null ? saveManager.Data.bestRunSeconds : -1f;
            // FTUE: the first run's Game Over points at the main menu, where the meta-progression is introduced.
            isFirstRunGameOver = saveManager != null && saveManager.IsFirstRun;
            this.gameManager = gameManager;
            this.achievementManager = achievementManager;
            this.runStatistics = runStatistics;
            this.selectedHeroService = selectedHeroService;
            this.comboTracker = comboTracker;
            this.inputModeService = inputModeService;
            this.heroHealth = heroHealth;
            this.enemySpawner = enemySpawner;
            this.heroExperience = heroExperience;
            this.bossDirector = bossDirector;
            this.talentTree = talentTree;
            this.deathTipCatalog = deathTipCatalog;

            if (this.gameManager != null)
            {
                this.gameManager.OnGameOverPresented += Show;
                this.gameManager.OnHeroRevived += Hide;
                this.gameManager.OnCoinsDoubled += HandleCoinsDoubled;
            }
            SubscribeInputMode();
        }

        private void Awake()
        {
            if (panel != null)
            {
                panel.SetActive(false);
            }
        }

        private void OnDisable()
        {
            StopCounters(snapToTarget: true);
        }

        private void OnDestroy()
        {
            UnsubscribeInputMode();
            if (gameManager != null)
            {
                gameManager.OnGameOverPresented -= Show;
                gameManager.OnHeroRevived -= Hide;
                gameManager.OnCoinsDoubled -= HandleCoinsDoubled;
            }
        }

        private void Update()
        {
            if (IsFirstRunStepActive)
            {
                EventSystem events = EventSystem.current;
                TickFirstRunStep(events != null ? events.currentSelectedGameObject : null);
            }
            if (activeCounterCount <= 0) return;
            TickCounters(Time.unscaledDeltaTime);
        }

        private void SubscribeInputMode()
        {
            if (inputModeService == null) return;
            cachedInputModeHandler ??= HandleInputModeChanged;
            inputModeService.InputModeChanged -= cachedInputModeHandler;
            inputModeService.InputModeChanged += cachedInputModeHandler;
        }

        private void UnsubscribeInputMode()
        {
            if (inputModeService != null && cachedInputModeHandler != null)
            {
                inputModeService.InputModeChanged -= cachedInputModeHandler;
            }
        }

        private void HandleInputModeChanged(InputMode mode)
        {
            if (mode == InputMode.Touch)
            {
                UiFocusHelper.ClearSelection();
            }
            else if (panel != null && panel.activeSelf && EventSystem.current != null &&
                     EventSystem.current.currentSelectedGameObject == null)
            {
                FocusPrimaryAction();
            }
        }

        private void FocusPrimaryAction()
        {
            Selectable first = IsFirstRunStepActive ? menuButton
                : restartButton != null && restartButton.gameObject.activeSelf ? (Selectable)restartButton : menuButton;
            if (first == null)
            {
                first = UiFocusHelper.FindFirstInteractable(panel != null ? panel.transform : transform);
            }
            UiFocusHelper.SetFirstSelected(first, inputModeService);
        }

        public void Show(int coinsEarned)
        {
            Show(coinsEarned, gameManager != null ? gameManager.Outcome : RunOutcome.Death);
        }

        /// <summary>The end-of-run screen; after a victory (22.1e) it is the victory screen (<see cref="VictoryPresenter"/>).</summary>
        public void Show(int coinsEarned, RunOutcome outcome)
        {
            StopCounters(snapToTarget: false);
            isVictoryScreen = outcome == RunOutcome.Victory;

            if (panel != null)
            {
                panel.SetActive(true);
            }

            UiTheme theme = UiTheme.Current;
            if (titleText != null)
            {
                VictoryPresenter.ApplyTitle(titleText, theme, isVictoryScreen);
                UiTween.Scale(titleText.transform, Vector3.one * 1.6f, Vector3.one, theme.durationSlow, 0f, UiEase.OutBack);
            }
            if (panelGroup != null) UiTween.Fade(panelGroup, 0f, 1f, theme.durationSlow);

            float playSeconds = runStatistics != null ? runStatistics.PlayTime : 0f;
            int runSeconds = Mathf.FloorToInt(playSeconds);
            bool timeLine = runTimeText != null && !runTimeInTile;
            if (runTimeText != null) runTimeText.gameObject.SetActive(timeLine);
            if (runTimeBadge != null) runTimeBadge.SetActive(timeLine);
            if (timeLine)
            {
                string template = Loc.Get("ui.gameover.time_upper", "TIME {0}");
                SplitFormatTemplate(template, out string timePrefix, out string timeSuffix);
                if (runTimeBadge != null) FixWidthToFinalValue(runTimeText, timePrefix, runSeconds, timeSuffix);
                StartCounter(0, runTimeText, StatFormat.ClockTemplate, runSeconds, 0.05f, countUpDuration * 0.88f,
                    countPulseAmplitude * 0.85f, timePrefix, timeSuffix);
            }
            else
            {
                ClearCounter(0);
            }

            bool isNewBest = IsNewTimeRecord(playSeconds, bestRunSecondsBeforeRun);
            if (newBestRow != null) newBestRow.SetActive(isNewBest);
            if (newBestBadge != null)
            {
                newBestBadge.SetActive(isNewBest);
                if (isNewBest)
                {
                    float badgeDelay = countUpDuration > 0f ? Mathf.Max(0.25f, 0.05f + countUpDuration * 0.88f - 0.04f) : 0.25f;
                    UiTween.Scale(newBestBadge.transform, Vector3.zero, Vector3.one, theme.durationSlow, badgeDelay, UiEase.OutBack);
                }
            }

            int shardsEarned = runStatistics != null ? runStatistics.BossShardsEarned : 0;
            if (coinsLabel != null)
            {
                coinsLabel.SetValue(0, animate: false);
                coinsLabel.SetValue(coinsEarned, animate: true, delay: 0.05f + countStaggerDelay * 4f);
            }
            if (shardsChip != null) shardsChip.SetActive(shardsEarned > 0);
            if (shardsLabel != null)
            {
                shardsLabel.SetValue(0, animate: false);
                if (shardsEarned > 0)
                {
                    shardsLabel.SetValue(shardsEarned, animate: true, delay: 0.05f + countStaggerDelay * 4.5f);
                }
            }

            int killCount = runStatistics != null ? runStatistics.EnemiesKilled : 0;
            int comboBest = Mathf.Max(
                runStatistics != null ? runStatistics.BestCombo : 0,
                comboTracker != null ? comboTracker.BestCombo : 0);
            StartCounter(1, killsValueText, StatFormat.Grouped, killCount, 0.05f + countStaggerDelay, countUpDuration, countPulseAmplitude);
            ApplyMiddleTile(runSeconds);
            if (comboChip != null) comboChip.SetActive(comboBest >= 2);
            if (comboBest >= 2)
            {
                StartCounter(3, comboValueText, StatFormat.Combo, comboBest, 0.05f + countStaggerDelay * 3f, countUpDuration * 0.9f, countPulseAmplitude);
            }
            else
            {
                ClearCounter(3);
                if (comboValueText != null)
                {
                    UiTween.Kill(comboValueText.transform, complete: false);
                    comboValueText.transform.localScale = Vector3.one;
                    numberBuffer[0] = 'x';
                    int len = UiFormat.WriteInt(numberBuffer, 1, comboBest);
                    comboValueText.SetCharArray(numberBuffer, 0, len);
                }
            }

            if (coinsText != null)
            {
                int shards = runStatistics != null ? runStatistics.BossShardsEarned : 0;
                string coinsEarnedStr = Loc.Format("ui.gameover.coins_earned", coinsEarned);
                coinsText.text = shards > 0
                    ? $"{coinsEarnedStr}   <color=#B98CFF>{Loc.Format("ui.gameover.boss_shards_plus", shards)}</color>"
                    : coinsEarnedStr;
            }

            if (statsText != null)
            {
                int kills = runStatistics != null ? runStatistics.EnemiesKilled : 0;
                float seconds = runStatistics != null ? runStatistics.PlayTime : 0f;
                int mins = Mathf.FloorToInt(seconds / 60f);
                int secs = Mathf.FloorToInt(seconds % 60f);
                int bestCombo = Mathf.Max(
                    runStatistics != null ? runStatistics.BestCombo : 0,
                    comboTracker != null ? comboTracker.BestCombo : 0);

                string timeClock = $"{mins:00}:{secs:00}";
                statsText.text = bestCombo >= 2
                    ? Loc.Format("ui.gameover.stats_with_combo", kills, timeClock, bestCombo)
                    : Loc.Format("ui.gameover.stats_no_combo", kills, timeClock);
            }

            PopulateDamageBreakdown();
            PopulateRunAchievements();
            if (debriefBefore != null && deathTipCatalog != null)
            {
                debrief ??= new GameOverDebrief(debriefBefore);
                if (isVictoryScreen)
                {
                    debrief.ClearDeath();
                }
                else
                {
                    debrief.SetDeath(deathTipCatalog, heroHealth?.LastDamageSourceId, isFirstRunGameOver,
                        enemySpawner, playSeconds, bossDirector != null ? bossDirector.BossSeconds : -1f,
                        bestRunSecondsBeforeRun, nearBossSeconds, nearRecordSeconds);
                }
                RefreshUpgradeGoal();
            }
            RefreshVictory();
            RefreshAdButtons();
            ApplyFirstRunNavigation();
            FocusPrimaryAction();
        }

        /// <summary>
        /// The middle stat tile (22.1f): the hero's level, or the run time in variant B (<see cref="runTimeInTile"/>),
        /// where the line under the title is hidden. The tile's icon and caption follow what it shows.
        /// </summary>
        private void ApplyMiddleTile(int runSeconds)
        {
            UiTheme theme = UiTheme.Current;
            if (levelChipIcon != null)
            {
                Sprite icon = runTimeInTile ? theme.iconClock : theme.iconStar;
                if (icon != null) levelChipIcon.sprite = icon;
            }
            if (levelChipCaption != null)
            {
                levelChipCaption.SetKey(runTimeInTile ? "ui.pause.time_caption" : "ui.gameover.level_caption");
            }

            float delay = 0.05f + countStaggerDelay * 2f;
            if (runTimeInTile)
            {
                StartCounter(2, levelValueText, StatFormat.Clock, runSeconds, delay, countUpDuration, countPulseAmplitude);
                return;
            }
            int level = heroExperience != null ? heroExperience.CurrentLevel : 1;
            StartCounter(2, levelValueText, StatFormat.Grouped, level, delay, countUpDuration, countPulseAmplitude);
        }

        /// <summary>
        /// FTUE: the first run's Game Over offers both buttons with no timer. The onboarding spotlight dims the screen
        /// except the pulsing "Menu" button, "Upgrade your hero!" above it (the menu introduces the meta-progression);
        /// a click anywhere else, or moving the keyboard / gamepad focus to another button, skips the step and leaves a
        /// normal Game Over.
        /// </summary>
        private void ApplyFirstRunNavigation()
        {
            if (restartButton != null && !restartButton.gameObject.activeSelf) restartButton.gameObject.SetActive(true);
            if (!isFirstRunGameOver || menuButton == null)
            {
                EndFirstRunStep();
                return;
            }

            if (menuPulse == null && !menuButton.TryGetComponent(out menuPulse))
            {
                menuPulse = menuButton.gameObject.AddComponent<PulseUI>();
            }
            menuPulse.enabled = true;

            if (firstRunDim == null)
            {
                var host = (panel != null ? panel.transform : transform) as RectTransform;
                firstRunDim = FtueFocusDim.Create(host, LocalizationService.Current, inputModeService);
            }
            cachedFirstRunSkippedHandler ??= EndFirstRunStep;
            firstRunDim?.Show(menuButton.transform as RectTransform, cachedFirstRunSkippedHandler,
                Loc.Get(LocalizationService.KEY_FTUE_UPGRADES_HINT, "Upgrade your hero!"));
        }

        /// <summary>
        /// Keyboard / gamepad focus moved to another button: the player chose, the hint steps aside.
        /// Returns true on the call that ends the step. No allocations.
        /// </summary>
        public bool TickFirstRunStep(GameObject selected)
        {
            if (!IsFirstRunStepActive || selected == null || menuButton == null || selected == menuButton.gameObject) return false;
            EndFirstRunStep();
            return true;
        }

        /// <summary>Ends the first run's focus step: no dim, no pulse; both buttons stay as on any Game Over.</summary>
        public void EndFirstRunStep()
        {
            if (firstRunDim != null) firstRunDim.Hide();
            if (menuPulse != null) menuPulse.enabled = false;
        }

        /// <summary>Snaps any active stat &amp; reward count-up animations to their final values.</summary>
        public void CompleteCountAnimations()
        {
            StopCounters(snapToTarget: true);
            if (coinsLabel != null) coinsLabel.CompleteAnimation();
            if (shardsLabel != null) shardsLabel.CompleteAnimation();
        }

        internal void StartCounter(
            int slot,
            TMP_Text text,
            StatFormat format,
            int targetValue,
            float delay,
            float baseDuration,
            float pulseAmp,
            string prefix = null,
            string suffix = null,
            bool allowInEditMode = false)
        {
            ClearCounter(slot);
            if (text == null) return;

            UiTween.Kill(text.transform, complete: false);
            text.transform.localScale = Vector3.one;

            var entry = new StatCounter
            {
                active = false,
                text = text,
                format = format,
                targetValue = Mathf.Max(0, targetValue),
                lastWritten = int.MinValue,
                prefix = prefix,
                suffix = suffix
            };

            if (entry.targetValue <= 0 || baseDuration <= 0f || (!allowInEditMode && (!Application.isPlaying || !isActiveAndEnabled)))
            {
                WriteCounterValue(ref entry, entry.targetValue);
                return;
            }

            entry.active = true;
            entry.delay = Mathf.Max(0f, delay);
            entry.elapsed = 0f;
            entry.duration = entry.targetValue <= 2 ? Mathf.Min(baseDuration, 0.40f) : baseDuration;
            entry.pulseAmplitude = pulseAmp;
            entry.pulseCycles = entry.targetValue <= 1 ? 1f : (entry.targetValue == 2 ? 2f : countPulseCycles);
            WriteCounterValue(ref entry, 0);
            statCounters[slot] = entry;
            activeCounterCount++;
        }

        internal void TickCounters(float dt)
        {
            for (int i = 0; i < statCounters.Length; i++)
            {
                if (!statCounters[i].active) continue;
                StepCounter(ref statCounters[i], dt);
            }
        }

        private void StepCounter(ref StatCounter c, float dt)
        {
            if (c.text == null)
            {
                c.active = false;
                activeCounterCount = Mathf.Max(0, activeCounterCount - 1);
                return;
            }

            float stepDt = dt;
            if (c.delay > 0f)
            {
                c.delay -= stepDt;
                if (c.delay > 0f) return;
                stepDt = -c.delay;
                c.delay = 0f;
            }

            c.elapsed += stepDt;
            float t = c.duration > 0f ? Mathf.Clamp01(c.elapsed / c.duration) : 1f;
            int val = t >= 1f
                ? c.targetValue
                : Mathf.RoundToInt(Mathf.Lerp(0f, c.targetValue, UiTween.Evaluate(UiEase.OutCubic, t)));

            if (val != c.lastWritten)
            {
                WriteCounterValue(ref c, val);
            }

            if (t < 1f)
            {
                c.text.transform.localScale = Vector3.one * UiTween.EvaluateCountPulseScale(t, c.pulseAmplitude, c.pulseCycles);
            }
            else
            {
                c.text.transform.localScale = Vector3.one;
                c.active = false;
                activeCounterCount = Mathf.Max(0, activeCounterCount - 1);
                if (countFinishPunch > 0f)
                {
                    UiTween.Punch(c.text.transform, countFinishPunch, 0.22f);
                }
            }
        }

        private void ClearCounter(int slot)
        {
            if (slot < 0 || slot >= statCounters.Length) return;
            if (statCounters[slot].active)
            {
                activeCounterCount = Mathf.Max(0, activeCounterCount - 1);
            }
            statCounters[slot] = default;
        }

        private void StopCounters(bool snapToTarget)
        {
            for (int i = 0; i < statCounters.Length; i++)
            {
                if (statCounters[i].text != null)
                {
                    UiTween.Kill(statCounters[i].text.transform, complete: false);
                    statCounters[i].text.transform.localScale = Vector3.one;
                    if (snapToTarget && statCounters[i].active)
                    {
                        WriteCounterValue(ref statCounters[i], statCounters[i].targetValue);
                    }
                }
                statCounters[i] = default;
            }
            activeCounterCount = 0;
        }

        private void WriteCounterValue(ref StatCounter c, int value)
        {
            if (c.text == null || value == c.lastWritten) return;
            c.lastWritten = value;
            int len;
            switch (c.format)
            {
                case StatFormat.Clock:
                    len = UiFormat.WriteClock(numberBuffer, 0, value);
                    break;
                case StatFormat.Combo:
                    numberBuffer[0] = 'x';
                    len = UiFormat.WriteInt(numberBuffer, 1, value);
                    break;
                case StatFormat.Template:
                    len = UiFormat.WriteString(numberBuffer, 0, c.prefix);
                    len = UiFormat.WriteInt(numberBuffer, len, value);
                    len = UiFormat.WriteString(numberBuffer, len, c.suffix);
                    break;
                case StatFormat.ClockTemplate:
                    len = UiFormat.WriteString(numberBuffer, 0, c.prefix);
                    len = UiFormat.WriteClock(numberBuffer, len, value);
                    len = UiFormat.WriteString(numberBuffer, len, c.suffix);
                    break;
                default:
                    len = UiFormat.WriteGrouped(numberBuffer, 0, value);
                    break;
            }
            c.text.SetCharArray(numberBuffer, 0, len);
        }

        /// <summary>
        /// The time pill follows its text's width: the width of the final value is held for the whole count-up, so the
        /// pill and the NEW BEST pill next to it do not twitch while the digits roll.
        /// </summary>
        private void FixWidthToFinalValue(TMP_Text text, string prefix, int seconds, string suffix)
        {
            if (text == null || !text.TryGetComponent(out LayoutElement element)) return;
            int len = UiFormat.WriteString(numberBuffer, 0, prefix);
            len = UiFormat.WriteClock(numberBuffer, len, seconds);
            len = UiFormat.WriteString(numberBuffer, len, suffix);
            text.SetCharArray(numberBuffer, 0, len);
            element.preferredWidth = -1f;
            element.preferredWidth = Mathf.Ceil(text.GetPreferredValues(text.text, 10000f, 1000f).x) + 2f;
        }

        private static bool SplitFormatTemplate(string template, out string prefix, out string suffix)
        {
            if (string.IsNullOrEmpty(template))
            {
                prefix = string.Empty;
                suffix = string.Empty;
                return false;
            }
            int idx = template.IndexOf("{0}", StringComparison.Ordinal);
            if (idx < 0)
            {
                prefix = template;
                suffix = string.Empty;
                return false;
            }
            prefix = idx > 0 ? template.Substring(0, idx) : string.Empty;
            int after = idx + 3;
            suffix = after < template.Length ? template.Substring(after) : string.Empty;
            return true;
        }

        /// <summary>Breakdown section height for <paramref name="rows"/> rows, clamped to the scroll maximum.</summary>
        public static float CalculateBreakdownHeight(int rows, float headerHeight, float maxHeight)
        {
            if (rows <= 0) return 0f;
            float content = headerHeight + rows * BREAKDOWN_ROW_HEIGHT + Mathf.Max(0, rows - 1) * BREAKDOWN_ROW_SPACING + 16f;
            return Mathf.Min(content, maxHeight);
        }

        public void PopulateDamageBreakdown()
        {
            for (int i = 0; i < spawnedBreakdownRows.Count; i++)
            {
                if (spawnedBreakdownRows[i] != null) Destroy(spawnedBreakdownRows[i]);
            }
            spawnedBreakdownRows.Clear();

            breakdownBuffer.Clear();
            if (runStatistics != null && runStatistics.TotalDamageDealt > 0)
            {
                runStatistics.GetTopDamageSources(breakdownBuffer, maxBreakdownRows);
            }

            bool hasData = breakdownBuffer.Count > 0;
            if (damageBreakdownSection != null)
            {
                damageBreakdownSection.SetActive(hasData);
            }

            string summary = hasData ? FormatReactionSummary(runStatistics != null ? runStatistics.TotalReactions : 0,
                reactionDiscovery != null ? reactionDiscovery.NewThisRun : 0) : null;
            bool showSummary = !string.IsNullOrEmpty(summary);
            if (breakdownLayout != null)
            {
                float h = CalculateBreakdownHeight(breakdownBuffer.Count, breakdownHeaderHeight, breakdownMaxHeight);
                if (showSummary) h = Mathf.Min(h + REACTION_SUMMARY_HEIGHT + BREAKDOWN_ROW_SPACING, breakdownMaxHeight);
                breakdownLayout.preferredHeight = h;
                breakdownLayout.minHeight = Mathf.Min(h, breakdownHeaderHeight + BREAKDOWN_ROW_HEIGHT);
            }

            if (reactionSummary != null) reactionSummary.gameObject.SetActive(false);
            if (!hasData || damageBreakdownContainer == null) return;

            TMP_FontAsset sharedFont = UiTheme.Current.bodyFont != null
                ? UiTheme.Current.bodyFont
                : (statsText != null ? statsText.font : null);
            HeroData hero = selectedHeroService != null ? selectedHeroService.GetSelectedHero() : null;

            for (int i = 0; i < breakdownBuffer.Count; i++)
            {
                DamageSourceEntry entry = breakdownBuffer[i];
                ResolveSourceMetadata(
                    entry.SourceId,
                    hero,
                    abilityCatalog,
                    out string displayName,
                    out Sprite icon,
                    out Color barColor,
                    out Color iconTint);

                GameObject row = CreateBreakdownRow(entry, displayName, icon, barColor, sharedFont, iconTint);
                row.transform.SetParent(damageBreakdownContainer, false);
                spawnedBreakdownRows.Add(row);
            }

            if (showSummary)
            {
                EnsureReactionSummary();
                reactionSummary.text = summary;
                reactionSummary.gameObject.SetActive(true);
                // First row: the list scrolls, and the summary must be seen without scrolling.
                reactionSummary.transform.SetAsFirstSibling();
            }

            ResetScrollToTop(damageBreakdownContainer);
        }

        private static void ResetScrollToTop(Transform content)
        {
            var scrollRect = content != null ? content.GetComponentInParent<ScrollRect>(true) : null;
            if (scrollRect == null) return;

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content);
            scrollRect.StopMovement();
            scrollRect.verticalNormalizedPosition = 1f;
        }

        /// <summary>
        /// Sprint 21.7e: "Reactions: 37", plus "New reactions: 2" when the run discovered some. Null without reactions.
        /// </summary>
        public static string FormatReactionSummary(int totalReactions, int newReactions)
        {
            if (totalReactions <= 0) return null;
            string total = Loc.Format("ui.gameover.reactions", totalReactions);
            return newReactions > 0
                ? total + "   ·   " + Loc.Format("ui.gameover.new_reactions", newReactions)
                : total;
        }

        private void EnsureReactionSummary()
        {
            if (reactionSummary != null) return;
            var go = new GameObject("ReactionSummary", typeof(RectTransform), typeof(LayoutElement));
            go.layer = damageBreakdownContainer.gameObject.layer;
            go.transform.SetParent(damageBreakdownContainer, false);
            var layout = go.GetComponent<LayoutElement>();
            layout.minHeight = REACTION_SUMMARY_HEIGHT;
            layout.preferredHeight = REACTION_SUMMARY_HEIGHT;
            reactionSummary = go.AddComponent<TextMeshProUGUI>();
            go.AddComponent<ThemedText>().Configure(UiTextStyle.Body, setSize: false);
            reactionSummary.fontSize = 30f;
            reactionSummary.color = UiTheme.Current.textSecondary;
            reactionSummary.alignment = TextAlignmentOptions.Center;
            reactionSummary.textWrappingMode = TextWrappingModes.NoWrap;
            reactionSummary.overflowMode = TextOverflowModes.Ellipsis;
            reactionSummary.raycastTarget = false;
        }

        public static void ResolveSourceMetadata(
            string sourceId,
            HeroData hero,
            AbilityCatalog abCatalog,
            out string displayName,
            out Sprite icon,
            out Color barColor,
            out Color iconTint)
        {
            icon = null;
            iconTint = Color.white;

            // Sprint 21.7e: reactions and statuses get their own rows, coloured like their element.
            ReactionId reaction = ReactionIds.FromDamageSourceId(sourceId);
            if (reaction != ReactionId.None)
            {
                ReactionLook look = ReactionConfig.Default.GetLook(reaction);
                displayName = ReactionHints.Name(reaction);
                icon = ElementConfig.Default.GetGlyphIcon(look.first);
                barColor = look.color;
                iconTint = look.color;
                return;
            }

            string statusKey = StatusDamageIds.NameKey(sourceId);
            if (statusKey != null)
            {
                Element element = StatusDamageIds.ElementOf(sourceId);
                displayName = Loc.Get(statusKey, sourceId);
                icon = ElementConfig.Default.GetElementIcon(element);
                barColor = ElementConfig.Default.GetElementColor(element);
                iconTint = barColor;
                return;
            }

            if (sourceId == DamageSourceIds.Weapon)
            {
                displayName = hero != null && !string.IsNullOrEmpty(hero.heroName)
                    ? Loc.Format("ui.gameover.hero_weapon", Loc.Name(hero))
                    : Loc.Get("ui.gameover.base_weapon", "Base Weapon");
                icon = hero != null ? hero.icon : null;
                barColor = UiTheme.Current.gold;
                return;
            }

            if (sourceId == DamageSourceIds.Ultimate)
            {
                displayName = hero != null && !string.IsNullOrEmpty(hero.ultimateName)
                    ? Loc.Format("ui.gameover.ult_prefix", Loc.UltimateName(hero))
                    : Loc.Get("ui.gameover.ultimate", "Ultimate");
                icon = hero != null ? (hero.ultimateIcon != null ? hero.ultimateIcon : hero.icon) : null;
                barColor = UiTheme.Current.rarityEpic;
                return;
            }

            if (sourceId == DamageSourceIds.Barrel)
            {
                displayName = Loc.Get("ui.gameover.barrel", "Explosive Barrel");
                barColor = UiTheme.Current.warning;
                return;
            }

            if (abCatalog != null && abCatalog.abilities != null)
            {
                for (int i = 0; i < abCatalog.abilities.Count; i++)
                {
                    AbilityData ab = abCatalog.abilities[i];
                    if (ab != null && ab.id == sourceId)
                    {
                        displayName = Loc.Name(ab);
                        icon = ab.icon;
                        barColor = AbilityHudSlotUI.GetRarityColor(ab.rarity);
                        return;
                    }
                }
            }

            displayName = RewardDisplayFormatter.ResolveAbilityName(sourceId, abCatalog);
            barColor = UiTheme.Current.xpFill;
        }

        private static GameObject CreateBreakdownRow(
            DamageSourceEntry entry,
            string displayName,
            Sprite icon,
            Color barColor,
            TMP_FontAsset sharedFont,
            Color iconTint)
        {
            var row = new GameObject($"DmgRow_{entry.SourceId}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            UiTheme theme = UiTheme.Current;
            var le = row.GetComponent<LayoutElement>();
            le.minHeight = BREAKDOWN_ROW_HEIGHT;
            le.preferredHeight = BREAKDOWN_ROW_HEIGHT;
            ((RectTransform)row.transform).sizeDelta = new Vector2(0f, BREAKDOWN_ROW_HEIGHT);

            var bg = row.GetComponent<Image>();
            bg.sprite = theme.rowSprite;
            bg.type = theme.rowSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            bg.color = theme.surfaceRaised;
            bg.raycastTarget = false;

            // Left Icon Box
            var iconBoxGo = new GameObject("IconBox", typeof(RectTransform), typeof(Image));
            iconBoxGo.transform.SetParent(row.transform, false);
            var iconBoxRt = (RectTransform)iconBoxGo.transform;
            iconBoxRt.anchorMin = new Vector2(0f, 0.5f);
            iconBoxRt.anchorMax = new Vector2(0f, 0.5f);
            iconBoxRt.pivot = new Vector2(0f, 0.5f);
            iconBoxRt.anchoredPosition = new Vector2(14f, 10f);
            iconBoxRt.sizeDelta = new Vector2(40f, 40f);
            var iconBoxImg = iconBoxGo.GetComponent<Image>();
            Sprite boxSprite = theme.squircleSprite != null ? theme.squircleSprite : theme.cardSprite;
            iconBoxImg.sprite = boxSprite;
            iconBoxImg.type = boxSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            iconBoxImg.color = theme.surfaceSunken;
            iconBoxImg.raycastTarget = false;

            if (icon != null)
            {
                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(iconBoxGo.transform, false);
                var iconRt = (RectTransform)iconGo.transform;
                iconRt.anchorMin = Vector2.zero;
                iconRt.anchorMax = Vector2.one;
                iconRt.offsetMin = new Vector2(3f, 3f);
                iconRt.offsetMax = new Vector2(-3f, -3f);
                var iconImg = iconGo.GetComponent<Image>();
                iconImg.sprite = icon;
                iconImg.color = iconTint;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }
            else
            {
                var initGo = new GameObject("Initials", typeof(RectTransform), typeof(TextMeshProUGUI));
                initGo.transform.SetParent(iconBoxGo.transform, false);
                var initRt = (RectTransform)initGo.transform;
                initRt.anchorMin = Vector2.zero;
                initRt.anchorMax = Vector2.one;
                initRt.offsetMin = Vector2.zero;
                initRt.offsetMax = Vector2.zero;
                var initTmp = initGo.GetComponent<TextMeshProUGUI>();
                if (sharedFont != null) initTmp.font = sharedFont;
                initTmp.text = AbilityHudSlotUI.GetInitials(displayName);
                initTmp.fontSize = theme.minTextSize;
                initTmp.fontStyle = FontStyles.Bold;
                initTmp.alignment = TextAlignmentOptions.Center;
                initTmp.color = barColor;
                initTmp.raycastTarget = false;
            }

            // Right content area (clears kit_row 27.5px bottom ledge & 7.5px top border)
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(row.transform, false);
            var contentRt = (RectTransform)contentGo.transform;
            contentRt.anchorMin = Vector2.zero;
            contentRt.anchorMax = Vector2.one;
            contentRt.offsetMin = new Vector2(66f, 29f);
            contentRt.offsetMax = new Vector2(-16f, -9f);

            float textSize = theme.minTextSize;

            // Line 1: name (left) and share of the run's damage (right).
            var nameGo = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI));
            nameGo.transform.SetParent(contentGo.transform, false);
            var nameRt = (RectTransform)nameGo.transform;
            // Text boxes are a full line tall and may overlap: TMP drops a line that does not fit its box (Ellipsis).
            nameRt.anchorMin = new Vector2(0f, 0.52f);
            nameRt.anchorMax = new Vector2(1f, 1f);
            nameRt.offsetMin = Vector2.zero;
            nameRt.offsetMax = new Vector2(-BREAKDOWN_SHARE_WIDTH, 0f);
            var nameTmp = nameGo.GetComponent<TextMeshProUGUI>();
            if (sharedFont != null) nameTmp.font = sharedFont;
            nameTmp.text = displayName;
            nameTmp.fontSize = textSize;
            nameTmp.fontStyle = FontStyles.Bold;
            nameTmp.alignment = TextAlignmentOptions.MidlineLeft;
            nameTmp.color = theme.textPrimary;
            nameTmp.textWrappingMode = TextWrappingModes.NoWrap;
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.raycastTarget = false;

            int pct = Mathf.RoundToInt(entry.Share * 100f);
            var shareGo = new GameObject("Share", typeof(RectTransform), typeof(TextMeshProUGUI));
            shareGo.transform.SetParent(contentGo.transform, false);
            var shareRt = (RectTransform)shareGo.transform;
            shareRt.anchorMin = new Vector2(1f, 0.52f);
            shareRt.anchorMax = new Vector2(1f, 1f);
            shareRt.pivot = new Vector2(1f, 0.5f);
            shareRt.offsetMin = new Vector2(-BREAKDOWN_SHARE_WIDTH, 0f);
            shareRt.offsetMax = Vector2.zero;
            var shareTmp = shareGo.GetComponent<TextMeshProUGUI>();
            if (sharedFont != null) shareTmp.font = sharedFont;
            shareTmp.text = $"{pct}%";
            shareTmp.fontSize = textSize;
            shareTmp.fontStyle = FontStyles.Bold;
            shareTmp.alignment = TextAlignmentOptions.MidlineRight;
            shareTmp.color = theme.textPrimary;
            shareTmp.textWrappingMode = TextWrappingModes.NoWrap;
            shareTmp.raycastTarget = false;

            // Line 2: total damage and DPS.
            var statsGo = new GameObject("Stats", typeof(RectTransform), typeof(TextMeshProUGUI));
            statsGo.transform.SetParent(contentGo.transform, false);
            var statsRt = (RectTransform)statsGo.transform;
            statsRt.anchorMin = new Vector2(0f, 0.14f);
            statsRt.anchorMax = new Vector2(1f, 0.6f);
            statsRt.offsetMin = Vector2.zero;
            statsRt.offsetMax = Vector2.zero;
            var statsTmp = statsGo.GetComponent<TextMeshProUGUI>();
            if (sharedFont != null) statsTmp.font = sharedFont;
            string dmgStr = RewardDisplayFormatter.FormatCompactNumber(entry.TotalDamage);
            string dpsStr = RewardDisplayFormatter.FormatCompactNumber(Mathf.RoundToInt(entry.Dps));
            string dpsUnit = Loc.Get("ui.unit.per_second", "/s");
            statsTmp.text = $"{dmgStr}  •  {dpsStr}{dpsUnit}";
            statsTmp.fontSize = textSize;
            statsTmp.alignment = TextAlignmentOptions.MidlineLeft;
            statsTmp.color = theme.textSecondary;
            statsTmp.textWrappingMode = TextWrappingModes.NoWrap;
            statsTmp.overflowMode = TextOverflowModes.Ellipsis;
            statsTmp.raycastTarget = false;

            // Bottom Share Bar
            var barBgGo = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBgGo.transform.SetParent(contentGo.transform, false);
            var barBgRt = (RectTransform)barBgGo.transform;
            barBgRt.anchorMin = new Vector2(0f, 0f);
            barBgRt.anchorMax = new Vector2(1f, 0.12f);
            barBgRt.offsetMin = Vector2.zero;
            barBgRt.offsetMax = Vector2.zero;
            var barBgImg = barBgGo.GetComponent<Image>();
            barBgImg.color = theme.surfaceSunken;
            barBgImg.raycastTarget = false;

            var barFillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBgGo.transform, false);
            var barFillRt = (RectTransform)barFillGo.transform;
            barFillRt.anchorMin = Vector2.zero;
            barFillRt.anchorMax = new Vector2(Mathf.Clamp01(entry.Share), 1f);
            barFillRt.offsetMin = Vector2.zero;
            barFillRt.offsetMax = Vector2.zero;
            var barFillImg = barFillGo.GetComponent<Image>();
            barFillImg.color = barColor;
            barFillImg.raycastTarget = false;

            return row;
        }

        /// <summary>22.1e: the victory block (boss, fight time, reward) right before the debrief, shown only after a victory.</summary>
        private void RefreshVictory()
        {
            if (!isVictoryScreen)
            {
                victory?.Hide();
                return;
            }
            RectTransform anchor = debrief != null ? debrief.Block : debriefBefore;
            if (victory == null && anchor != null) victory = new VictoryPresenter(anchor);
            victory?.Show(runStatistics);
        }

        private void RefreshAdButtons()
        {
            bool adsSupported = !isFirstRunGameOver && (gameManager == null || gameManager.IsAdsAvailable);
            if (adButtonsRow != null) adButtonsRow.SetActive(adsSupported);
            bool canRevive = gameManager != null && gameManager.CanRevive;
            bool canDouble = gameManager != null && gameManager.CanDoubleCoins;

            if (reviveButton != null)
            {
                // A won run has nothing to revive from (22.1e).
                reviveButton.gameObject.SetActive(adsSupported && !isVictoryScreen);
                if (adsSupported)
                {
                    reviveButton.interactable = canRevive;
                }
            }

            if (doubleCoinsButton != null)
            {
                doubleCoinsButton.gameObject.SetActive(adsSupported);
                if (adsSupported)
                {
                    doubleCoinsButton.interactable = canDouble;
                }
            }

            if (doubleCoinsButtonText != null && adsSupported)
            {
                doubleCoinsButtonText.text = (gameManager != null && gameManager.HasDoubledCoinsThisRun)
                    ? Loc.Get("ui.gameover.doubled", "DOUBLED!")
                    : Loc.Get("ui.gameover.double_coins", "<sprite name=\"ad\"> x2 Coins");
            }
        }

        private void HandleCoinsDoubled(int newTotal)
        {
            if (coinsText != null)
            {
                coinsText.text = Loc.Format("ui.gameover.coins_doubled", newTotal);
            }
            if (coinsLabel != null) coinsLabel.SetValue(newTotal, animate: true);
            UiAudio.Play(SfxType.CoinPickup);
            RefreshUpgradeGoal();
            RefreshAdButtons();
        }

        private void RefreshUpgradeGoal()
        {
            debrief?.SetGoal(isFirstRunGameOver ? null : talentTree, saveManager?.Data?.coins ?? 0);
        }

        private void PopulateRunAchievements()
        {
            for (int i = 0; i < spawnedAchievementRows.Count; i++)
            {
                if (spawnedAchievementRows[i] != null) Destroy(spawnedAchievementRows[i]);
            }
            spawnedAchievementRows.Clear();

            bool hasUnlocks = achievementManager != null
                && achievementManager.unlockedThisRun != null
                && achievementManager.unlockedThisRun.Count > 0;

            if (achievementsSection != null)
            {
                achievementsSection.SetActive(hasUnlocks);
            }

            if (!hasUnlocks || achievementsContainer == null) return;

            var unlocks = achievementManager.unlockedThisRun;
            for (int i = 0; i < unlocks.Count; i++)
            {
                var ach = unlocks[i];
                if (ach == null) continue;

                GameObject row = CreateAchievementRow(ach, abilityCatalog, heroCatalog);
                row.transform.SetParent(achievementsContainer, false);
                spawnedAchievementRows.Add(row);
            }
        }

        private static GameObject CreateAchievementRow(
            AchievementData ach,
            AbilityCatalog abilityCatalog = null,
            HeroCatalog heroCatalog = null)
        {
            var row = new GameObject($"Unlocked_{ach.id}", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            var le = row.GetComponent<LayoutElement>();
            le.minHeight = 72f;
            le.preferredHeight = 72f;

            UiTheme theme = UiTheme.Current;
            var bg = row.GetComponent<Image>();
            bg.sprite = theme.rowSprite;
            bg.type = theme.rowSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            bg.color = UiTheme.Shade(theme.gold, 0.32f);
            bg.raycastTarget = false;

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(row.transform, false);
            var rt = txtGo.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(18f, 28f);
            rt.offsetMax = new Vector2(-18f, -8f);

            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            string rewardStr = FormatReward(ach, abilityCatalog, heroCatalog);
            string achTitle = Loc.Title(ach);
            tmp.text = string.IsNullOrEmpty(rewardStr)
                ? $"<b>{achTitle}</b>"
                : $"<b>{achTitle}</b>  <color=#{ColorUtility.ToHtmlStringRGB(theme.gold)}>({rewardStr})</color>";
            tmp.fontSize = theme.minTextSize;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.color = theme.textPrimary;
            if (theme.bodyFont != null) tmp.font = theme.bodyFont;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;

            return row;
        }

        public static string FormatReward(
            AchievementData ach,
            AbilityCatalog abilityCatalog = null,
            HeroCatalog heroCatalog = null)
        {
            return RewardDisplayFormatter.FormatReward(ach, abilityCatalog, heroCatalog);
        }

        public void Hide()
        {
            EndFirstRunStep();
            CompleteCountAnimations();
            if (panel != null)
            {
                panel.SetActive(false);
            }
            UiFocusHelper.ClearSelection();
        }

        public void OnRestartClicked()
        {
            EndFirstRunStep();
            if (gameManager != null)
            {
                gameManager.RestartGame();
            }
        }

        public void OnMenuClicked()
        {
            EndFirstRunStep();
            if (gameManager != null)
            {
                gameManager.GoToMenu();
            }
        }

        public void OnReviveClicked()
        {
            EndFirstRunStep();
            if (gameManager != null)
            {
                gameManager.ReviveHero();
            }
        }

        public void OnDoubleCoinsClicked()
        {
            EndFirstRunStep();
            if (gameManager != null)
            {
                gameManager.TryDoubleCoins();
            }
        }
    }
}
