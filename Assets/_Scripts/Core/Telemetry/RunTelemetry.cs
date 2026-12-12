#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Core.Telemetry
{
    /// <summary>
    /// Zero-GC run telemetry logger writing minutes.csv, runs.csv and cards.csv (plan 22.1b: by run time, not waves).
    /// A minutes.csv row covers one minute of the run clock (<see cref="RunClock"/>), and a big boss fight gets a row of
    /// its own (phase "boss"): the minute it starts in is cut at the boss's arrival and the horde rows resume after its
    /// death. Counters accumulate in preallocated buffers during events; rows are formatted only when a segment ends
    /// and when the run ends.
    /// </summary>
    public sealed class RunTelemetry : IStartable, ITickable, IDisposable
    {
        private struct CardPickRecord
        {
            public int HeroLevel;
            public float RunTimeSeconds;
            public string Offered0;
            public string Offered1;
            public string Offered2;
            public int OfferedCount;
            public string SelectedCard;
            public bool WasRerolled;
            public bool WasAutoPicked;
            public string SelectedElement;
        }

        private sealed class DamageSourceDescendingComparer : IComparer<DamageSourceEntry>
        {
            public static readonly DamageSourceDescendingComparer Instance = new DamageSourceDescendingComparer();

            public int Compare(DamageSourceEntry a, DamageSourceEntry b)
            {
                return b.TotalDamage.CompareTo(a.TotalDamage);
            }
        }

        public const string MINUTES_HEADER =
            "run_id,hero,strategy,meta_profile,seed,minute,phase,segment_start_s,segment_duration_s,run_time_s,wave,enemies_alive_at_end,kills,damage_taken,hero_hp_end,hero_max_hp,hero_level,levelups,coins,shards,event_mutator,top5_damage_sources,abilities,alive_p50,alive_p90,alive_max,surround_pct,kills_per_s,spawns_per_s,xp,combo_expirations,combo_tier_seconds,reactions,reactions_by_type,reaction_status_damage_pct,control_pct,surfaces_p50,surfaces_p90,clouds_p50,clouds_p90";

        public const string RUNS_HEADER =
            "run_id,hero,strategy,meta_profile,seed,end_time_s,outcome,death_cause,boss_reached,boss_reached_s,boss_defeated,boss_fight_s,final_level,total_kills,total_coins,total_shards,best_combo,top_damage_sources,avg_levelup_interval_0_3m_s,avg_levelup_interval_3_9m_s,avg_levelup_interval_9m_plus_s,picked_cards,alive_p50_min1,alive_p50_min3,alive_p50_min6plus,alive_p90_min6plus,surround_pct_after_min3,total_xp,combo_expirations,combo_tier_pct,reactions_total,unique_reactions,reactions_by_type,reaction_status_damage_pct,control_pct,surfaces_p90,clouds_p90,damage_taken,hero_element_damage,hero_element_damage_self,hero_slowed_pct,map";

        public const string CARDS_HEADER =
            "run_id,hero_level,run_time_s,offered_cards,selected_card,was_rerolled,was_auto_picked,selected_element";

        /// <summary>Level-up interval buckets by run time (the old W1–10 / W10–30 / W30+): 0–3, 3–9 and 9+ minutes.</summary>
        public const float LEVEL_UP_BUCKET_EARLY_END_SECONDS = 180f;
        public const float LEVEL_UP_BUCKET_MID_END_SECONDS = 540f;

        public const string PHASE_HORDE = "horde";
        public const string PHASE_BOSS = "boss";

        private readonly GameEventBus eventBus;
        private readonly RunStatistics runStatistics;
        private readonly RunClock runClock;
        private readonly RunScheduleProvider schedule;
        private readonly HeroHealth heroHealth;
        private readonly HeroExperience heroExperience;
        private readonly HeroAbilities heroAbilities;
        private readonly WaveManager waveManager;
        private readonly WaveEventManager waveEventManager;
        private readonly ArenaGenerator arenaGenerator;
        private readonly SelectedHeroService selectedHeroService;
        private readonly RunComboTracker comboTracker;
        private readonly ElementalSystem elementalSystem;
        private readonly float[] segmentComboTierSeconds;
        private readonly float[] runComboTierSeconds;
        private float comboSampleTime;
        private int sampledComboTier;
        private int segmentStartComboExpirations;
        private int segmentStartXp;
        private int totalXp;

        // Preallocated zero-GC buffers
        private readonly string[] prevSegmentDamageIds = new string[RunDamageTracker.MAX_SOURCES];
        private readonly long[] prevSegmentDamageTotals = new long[RunDamageTracker.MAX_SOURCES];
        private int prevSegmentDamageCount;

        private readonly string[] curDamageIds = new string[RunDamageTracker.MAX_SOURCES];
        private readonly long[] curDamageTotals = new long[RunDamageTracker.MAX_SOURCES];
        private readonly DamageSourceEntry[] sortedDamageBuffer = new DamageSourceEntry[RunDamageTracker.MAX_SOURCES];

        private readonly CardPickRecord[] pendingCardRecords = new CardPickRecord[64];
        private int pendingCardRecordCount;

        private readonly string[] pickedCardHistory = new string[512];
        private int pickedCardHistoryCount;

        // Sprint 19.0: once-per-second horde density + surround samples (AUDIT 8.4)
        /// <summary>Radius around the hero (m) for the surround metric — roughly the visible portrait play area.</summary>
        public const float SURROUND_RADIUS = 12f;
        /// <summary>A sector counts as occupied with at least this many enemies inside the radius.</summary>
        public const int SURROUND_MIN_PER_SECTOR = 2;
        /// <summary>The hero counts as surrounded with at least this many of 4 sectors occupied.</summary>
        public const int SURROUND_SECTORS_REQUIRED = 3;
        private readonly HordeDensitySampler densitySampler = new HordeDensitySampler();
        // Sprint 21.7f: reactions by type, control share and surfaces / clouds (once per second)
        private readonly ReactionTelemetrySampler reactionSampler = new ReactionTelemetrySampler();
        private long lastSegmentTotalDamage;
        private long lastSegmentReactionStatusDamage;
        private long lastRunReactionStatusDamage;

        private readonly StringBuilder lineSb = new StringBuilder(1024);
        private readonly StringBuilder subFieldSb = new StringBuilder(256);

        // Cached event delegates
        private readonly Action<HeroDamagedEvent> onHeroDamaged;
        private readonly Action<XpCollectedEvent> onXpCollected;
        private readonly Action<HeroLeveledUpEvent> onHeroLeveledUp;
        private readonly Action<WaveEventStartedEvent> onWaveEventStarted;
        private readonly Action<WaveMutatorStartedEvent> onWaveMutatorStarted;
        private readonly Action<CardOfferShownEvent> onCardOfferShown;
        private readonly Action<CardSelectedEvent> onCardSelected;
        private readonly Action<GameOverEvent> onGameOver;
        private readonly Action<ReactionTriggeredEvent> onReactionTriggered;
        private readonly Action<BossSpawnedEvent> onBossSpawned;
        private readonly Action<BossDefeatedEvent> onBossDefeated;

        // Run metadata & counters
        private string runId;
        private string heroId;
        private string strategyLabel;
        private string metaProfileLabel;
        private int arenaSeed;
        private bool isStarted;
        private bool isSubscribed;
        private bool isRunFinalized;
        private bool isBatchJobRun;
        private readonly RunLaunchContext launchContext;
        private string lastDeathCause;

        // Current minutes.csv segment: one minute of the run clock, or a big boss fight.
        private int segmentMinute;
        private bool segmentIsBoss;
        private string segmentBossId;
        private float segmentStartSeconds;
        private float nextMinuteBoundarySeconds = 60f;
        private int segmentStartKills;
        private int segmentStartSpawns;
        private int segmentStartCoins;
        private int segmentStartShards;
        private int damageTakenInSegment;
        // 22.4h: all damage the hero took this run, to read the element share against.
        private long damageTakenInRun;
        private int levelUpsInSegment;
        private int segmentEventBitmask;
        private int segmentMutatorBitmask;

        // The map's boss: the first big boss of the run (Stone Golem while waves still exist, plan 22.1b).
        private bool bossReached;
        private string mapBossId;
        private float bossReachedSeconds = -1f;
        private bool bossDefeated;
        private float bossFightSeconds = -1f;

        private float lastLevelUpTime;
        private double sumLuIntervalEarly;
        private int countLuIntervalEarly;
        private double sumLuIntervalMid;
        private int countLuIntervalMid;
        private double sumLuIntervalLate;
        private int countLuIntervalLate;

        [Inject]
        public RunTelemetry(
            GameEventBus eventBus,
            RunStatistics runStatistics,
            HeroHealth heroHealth = null,
            HeroExperience heroExperience = null,
            HeroAbilities heroAbilities = null,
            WaveManager waveManager = null,
            WaveEventManager waveEventManager = null,
            ArenaGenerator arenaGenerator = null,
            SelectedHeroService selectedHeroService = null,
            RunComboTracker comboTracker = null,
            ElementalSystem elementalSystem = null,
            RunLaunchContext launchContext = null,
            RunClock runClock = null,
            RunScheduleProvider schedule = null)
        {
            this.eventBus = eventBus;
            this.runStatistics = runStatistics;
            this.runClock = runClock ?? runStatistics?.Clock;
            this.schedule = schedule;
            this.heroHealth = heroHealth;
            this.heroExperience = heroExperience;
            this.heroAbilities = heroAbilities;
            this.waveManager = waveManager;
            this.waveEventManager = waveEventManager;
            this.arenaGenerator = arenaGenerator;
            this.selectedHeroService = selectedHeroService;
            this.comboTracker = comboTracker;
            this.elementalSystem = elementalSystem;
            this.launchContext = launchContext;
            int tierCount = 1 + (comboTracker?.MilestoneTierCount ?? 0);
            segmentComboTierSeconds = new float[tierCount];
            runComboTierSeconds = new float[tierCount];

            onHeroDamaged = HandleHeroDamaged;
            onXpCollected = HandleXpCollected;
            onHeroLeveledUp = HandleHeroLeveledUp;
            onWaveEventStarted = HandleWaveEventStarted;
            onWaveMutatorStarted = HandleWaveMutatorStarted;
            onCardOfferShown = HandleCardOfferShown;
            onCardSelected = HandleCardSelected;
            onGameOver = HandleGameOver;
            onReactionTriggered = HandleReactionTriggered;
            onBossSpawned = HandleBossSpawned;
            onBossDefeated = HandleBossDefeated;
        }

        public void Start()
        {
            if (isStarted) return;
            // The main menu's live background (attract mode, 21.4) is a bot fight, not a run.
            if (launchContext != null && launchContext.IsAttract) return;
            isStarted = true;

            heroId = ResolveHeroId();
            strategyLabel = !string.IsNullOrEmpty(RunTelemetrySession.ActiveStrategyLabel)
                ? RunTelemetrySession.ActiveStrategyLabel
                : "Manual";
            metaProfileLabel = !string.IsNullOrEmpty(RunTelemetrySession.ActiveMetaProfileLabel)
                ? RunTelemetrySession.ActiveMetaProfileLabel
                : "PlayerSave";
            arenaSeed = RunTelemetrySession.ActiveSeedOverride ?? (arenaGenerator != null ? arenaGenerator.CurrentSeed : 0);
            runId = RunTelemetrySession.AllocateRunId(heroId);
            densitySampler.ResetRun();
            reactionSampler.ResetRun();
            BeginSegment(RunSeconds, boss: false, bossId: null);

            SubscribeEvents();
        }

        /// <summary>Living enemies / surround samples recorded in the current segment window (tests and benchmark).</summary>
        public HordeDensitySampler DensitySampler => densitySampler;

        /// <summary>Reactions, control and surface / cloud samples of the run (21.7f, tests and benchmark).</summary>
        public ReactionTelemetrySampler ReactionSampler => reactionSampler;

        /// <summary>True once the map's boss has appeared this run.</summary>
        public bool BossReached => bossReached;

        /// <summary>True once the map's boss has died this run.</summary>
        public bool BossDefeated => bossDefeated;

        /// <summary>Run seconds from the map boss's arrival to its death; −1 until it dies.</summary>
        public float BossFightSeconds => bossFightSeconds;

        private float RunSeconds => runClock != null ? runClock.Seconds : 0f;

        public void Tick()
        {
            if (!isStarted || isRunFinalized || !RunTelemetrySession.IsEnabled) return;
            SampleComboTime();

            float now = RunSeconds;
            if (!segmentIsBoss && now >= nextMinuteBoundarySeconds)
            {
                EndSegmentAndBegin(now, boss: false, bossId: null);
            }

            if (waveManager == null) return;

            int second = Mathf.FloorToInt(now);
            if (!densitySampler.IsDue(second)) return;
            SampleDensity(second);
        }

        private void SampleComboTime()
        {
            float now = RunSeconds;
            float elapsed = Mathf.Max(0f, now - comboSampleTime);
            segmentComboTierSeconds[sampledComboTier] += elapsed;
            runComboTierSeconds[sampledComboTier] += elapsed;
            comboSampleTime = now;
            sampledComboTier = Mathf.Min(comboTracker?.CurrentMilestoneTier ?? 0, segmentComboTierSeconds.Length - 1);
        }

        private void SampleDensity(int second)
        {
            int alive = waveManager.EnemiesAlive;
            bool surrounded = false;
            if (heroHealth != null && alive > 0)
            {
                int occupied = waveManager.CountOccupiedSurroundSectors(
                    heroHealth.transform.position, SURROUND_RADIUS, SURROUND_MIN_PER_SECTOR, out _);
                surrounded = occupied >= SURROUND_SECTORS_REQUIRED;
            }
            densitySampler.AddSample(second, alive, surrounded);
            SampleReactions();
        }

        private void SampleReactions()
        {
            int locked = waveManager.CountActionLockedEnemies(out int controllable);
            // 21.18: puddles are cells of any shape, so the sample is the covered ground in square metres.
            int surfaces = elementalSystem != null ? Mathf.RoundToInt(elementalSystem.Surfaces.ActiveArea) : 0;
            int clouds = elementalSystem != null ? elementalSystem.Clouds.ActiveCount : 0;
            reactionSampler.AddSample(controllable, locked, surfaces, clouds);
        }

        private void HandleReactionTriggered(ReactionTriggeredEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled || isRunFinalized) return;
            reactionSampler.RecordReaction(evt.Reaction);
        }

        /// <summary>
        /// Marks the run a bot batch drives (<see cref="BalanceBot.BalanceBotRunner"/>). In a batch session only that
        /// run writes rows. The scene open when Play Mode started and the main menu's live background are replaced by
        /// the first job; the menu can even finish loading after the job set its run id, and each would add an empty
        /// "SceneExited" row under the first job's id.
        /// </summary>
        public void MarkBatchJobRun() => isBatchJobRun = true;

        private bool IsStrayBatchRun => RunTelemetrySession.IsBatchSession && !isBatchJobRun;

        public void Dispose()
        {
            if (!isRunFinalized && isStarted && !IsStrayBatchRun && RunTelemetrySession.IsEnabled)
            {
                FinalizeRun("SceneExited");
            }
            UnsubscribeEvents();
        }

        /// <summary>
        /// Ends a run that the game did not end: the bot's time limit ("TimeLimitReached" → <see cref="RunOutcome.TimeLimit"/>),
        /// its watchdog, a benchmark pass or leaving the scene (<see cref="RunOutcome.Stopped"/>).
        /// <paramref name="stopReason"/> goes to the death_cause column.
        /// </summary>
        public void FinalizeRun(string stopReason)
        {
            FinalizeRun(RunTelemetrySession.OutcomeForStopReason(stopReason), stopReason);
        }

        /// <summary>
        /// Ends the run with <paramref name="outcome"/>. A death resolves its cause from the hero's last hit when
        /// <paramref name="cause"/> is empty; a victory (22.1e) writes "Victory" as its end cause.
        /// </summary>
        public void FinalizeRun(RunOutcome outcome, string cause = null)
        {
            if (isRunFinalized || !RunTelemetrySession.IsEnabled || IsStrayBatchRun) return;
            isRunFinalized = true;

            if (arenaSeed == 0 && arenaGenerator != null)
            {
                arenaSeed = arenaGenerator.CurrentSeed;
            }

            FlushPendingCardRecords();
            // The interrupted segment: the last minute or the boss fight the run ended in.
            WriteSegmentRow();

            string endCause = outcome == RunOutcome.Death ? ResolveDeathCause(cause)
                : !string.IsNullOrEmpty(cause) ? cause
                : outcome.ToString();
            WriteRunRow(outcome, endCause);
        }

        private void SubscribeEvents()
        {
            if (isSubscribed || eventBus == null) return;
            eventBus.Subscribe(onHeroDamaged);
            eventBus.Subscribe(onXpCollected);
            eventBus.Subscribe(onHeroLeveledUp);
            eventBus.Subscribe(onWaveEventStarted);
            eventBus.Subscribe(onWaveMutatorStarted);
            eventBus.Subscribe(onCardOfferShown);
            eventBus.Subscribe(onCardSelected);
            eventBus.Subscribe(onGameOver);
            eventBus.Subscribe(onReactionTriggered);
            eventBus.Subscribe(onBossSpawned);
            eventBus.Subscribe(onBossDefeated);
            isSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!isSubscribed || eventBus == null) return;
            eventBus.Unsubscribe(onHeroDamaged);
            eventBus.Unsubscribe(onXpCollected);
            eventBus.Unsubscribe(onHeroLeveledUp);
            eventBus.Unsubscribe(onWaveEventStarted);
            eventBus.Unsubscribe(onWaveMutatorStarted);
            eventBus.Unsubscribe(onCardOfferShown);
            eventBus.Unsubscribe(onCardSelected);
            eventBus.Unsubscribe(onGameOver);
            eventBus.Unsubscribe(onReactionTriggered);
            eventBus.Unsubscribe(onBossSpawned);
            eventBus.Unsubscribe(onBossDefeated);
            isSubscribed = false;
        }

        private string ResolveHeroId()
        {
            var data = heroHealth != null && heroHealth.ActiveHeroData != null
                ? heroHealth.ActiveHeroData
                : selectedHeroService?.GetSelectedHero();
            if (data != null && !string.IsNullOrEmpty(data.id)) return data.id;
            return "knight";
        }

        private string ResolveDeathCause(string overrideCause)
        {
            if (!string.IsNullOrEmpty(overrideCause)) return overrideCause;
            // HeroHealth is the authority: it sees both the killing blow and DebugKill(cause).
            if (heroHealth != null && !string.IsNullOrEmpty(heroHealth.LastDamageSourceId))
            {
                return heroHealth.LastDamageSourceId;
            }
            if (!string.IsNullOrEmpty(lastDeathCause)) return lastDeathCause;
            return "Unknown";
        }

        private void HandleHeroDamaged(HeroDamagedEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;
            damageTakenInSegment += evt.Damage;
            damageTakenInRun += evt.Damage;
            if (!string.IsNullOrEmpty(evt.SourceId))
            {
                lastDeathCause = evt.SourceId;
            }
        }

        private void HandleXpCollected(XpCollectedEvent evt)
        {
            if (RunTelemetrySession.IsEnabled && !isRunFinalized) totalXp += evt.Amount;
        }

        private void HandleHeroLeveledUp(HeroLeveledUpEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;
            levelUpsInSegment++;

            float now = RunSeconds;
            if (now <= 0.001f)
            {
                // Ignore meta StartingBonusLevels awarded at t=0
                lastLevelUpTime = 0f;
                return;
            }

            float interval = now - lastLevelUpTime;
            lastLevelUpTime = now;
            if (interval < 0f) interval = 0f;

            if (now < LEVEL_UP_BUCKET_EARLY_END_SECONDS)
            {
                sumLuIntervalEarly += interval;
                countLuIntervalEarly++;
            }
            else if (now < LEVEL_UP_BUCKET_MID_END_SECONDS)
            {
                sumLuIntervalMid += interval;
                countLuIntervalMid++;
            }
            else
            {
                sumLuIntervalLate += interval;
                countLuIntervalLate++;
            }
        }

        private void HandleWaveEventStarted(WaveEventStartedEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;
            int bit = (int)evt.EventType;
            if (bit > 0 && bit < 31)
            {
                segmentEventBitmask |= (1 << bit);
            }
        }

        private void HandleWaveMutatorStarted(WaveMutatorStartedEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;
            int bit = (int)evt.MutatorType;
            if (bit > 0 && bit < 31)
            {
                segmentMutatorBitmask |= (1 << bit);
            }
        }

        private void HandleCardOfferShown(CardOfferShownEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;

            int freeCount = Mathf.Min(evt.FreeSlotsCount, evt.OfferedCount);
            if (freeCount >= 1 && evt.Card0 != null) RunTelemetrySession.RecordFreeCardOffered(CsvUtility.GetCardId(evt.Card0));
            if (freeCount >= 2 && evt.Card1 != null) RunTelemetrySession.RecordFreeCardOffered(CsvUtility.GetCardId(evt.Card1));
            if (freeCount >= 3 && evt.Card2 != null) RunTelemetrySession.RecordFreeCardOffered(CsvUtility.GetCardId(evt.Card2));
        }

        private void HandleCardSelected(CardSelectedEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;

            string selectedId = CsvUtility.GetCardId(evt.SelectedCard);
            RunTelemetrySession.RecordCardPicked(selectedId);

            if (pickedCardHistoryCount < pickedCardHistory.Length)
            {
                pickedCardHistory[pickedCardHistoryCount++] = selectedId;
            }

            if (pendingCardRecordCount < pendingCardRecords.Length)
            {
                pendingCardRecords[pendingCardRecordCount++] = new CardPickRecord
                {
                    HeroLevel = evt.HeroLevel,
                    RunTimeSeconds = RunSeconds,
                    Offered0 = CsvUtility.GetCardId(evt.Offered0),
                    Offered1 = CsvUtility.GetCardId(evt.Offered1),
                    Offered2 = CsvUtility.GetCardId(evt.Offered2),
                    OfferedCount = evt.OfferedCount,
                    SelectedCard = selectedId,
                    WasRerolled = evt.WasRerolled,
                    WasAutoPicked = evt.WasAutoPicked,
                    SelectedElement = ResolveCardElement(evt.SelectedCard)
                };
            }
        }

        /// <summary>A big boss cuts the current minute and opens a boss segment; the first one is the map's boss.</summary>
        private void HandleBossSpawned(BossSpawnedEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled || isRunFinalized || !isStarted || evt.IsMiniBoss) return;

            float now = RunSeconds;
            if (!bossReached)
            {
                bossReached = true;
                mapBossId = evt.BossId;
                bossReachedSeconds = now;
            }

            if (!segmentIsBoss)
            {
                EndSegmentAndBegin(now, boss: true, bossId: evt.BossId);
            }
        }

        /// <summary>The boss segment's boss died: the fight row is written and the horde minutes resume.</summary>
        private void HandleBossDefeated(BossDefeatedEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled || isRunFinalized || !isStarted || evt.IsMiniBoss) return;

            float now = RunSeconds;
            if (bossReached && !bossDefeated && string.Equals(evt.BossId, mapBossId, StringComparison.Ordinal))
            {
                bossDefeated = true;
                bossFightSeconds = Mathf.Max(0f, now - bossReachedSeconds);
            }

            if (segmentIsBoss && string.Equals(evt.BossId, segmentBossId, StringComparison.Ordinal))
            {
                EndSegmentAndBegin(now, boss: false, bossId: null);
            }
        }

        private void HandleGameOver(GameOverEvent evt)
        {
            if (!RunTelemetrySession.IsEnabled) return;
            // 22.1e: the game ends a run as a death or a victory (the map's boss killed).
            FinalizeRun(evt.Outcome);
        }

        private void EndSegmentAndBegin(float now, bool boss, string bossId)
        {
            if (arenaSeed == 0 && arenaGenerator != null)
            {
                arenaSeed = arenaGenerator.CurrentSeed;
            }

            FlushPendingCardRecords();
            WriteSegmentRow();
            BeginSegment(now, boss, bossId);
        }

        private void BeginSegment(float now, bool boss, string bossId)
        {
            segmentStartSeconds = now;
            segmentMinute = Mathf.Max(0, Mathf.FloorToInt(now / 60f));
            segmentIsBoss = boss;
            segmentBossId = boss ? bossId : null;
            nextMinuteBoundarySeconds = (segmentMinute + 1) * 60f;

            segmentStartKills = runStatistics != null ? runStatistics.EnemiesKilled : 0;
            segmentStartSpawns = waveManager != null ? waveManager.TotalEnemiesSpawned : 0;
            segmentStartCoins = runStatistics != null ? runStatistics.CoinsEarned : 0;
            segmentStartShards = runStatistics != null ? runStatistics.BossShardsEarned : 0;
            segmentStartXp = totalXp;
            segmentStartComboExpirations = comboTracker?.ExpiredSeriesCount ?? 0;
            Array.Clear(segmentComboTierSeconds, 0, segmentComboTierSeconds.Length);
            damageTakenInSegment = 0;
            levelUpsInSegment = 0;
            densitySampler.ResetSegment();
            reactionSampler.ResetSegment();
            segmentEventBitmask = 0;
            segmentMutatorBitmask = 0;
        }

        private void FlushPendingCardRecords()
        {
            string path = RunTelemetrySession.CardsCsvPath;
            if (string.IsNullOrEmpty(path) || pendingCardRecordCount == 0)
            {
                pendingCardRecordCount = 0;
                return;
            }

            for (int i = 0; i < pendingCardRecordCount; i++)
            {
                CardPickRecord rec = pendingCardRecords[i];
                subFieldSb.Clear();
                if (rec.OfferedCount >= 1 && !string.IsNullOrEmpty(rec.Offered0)) subFieldSb.Append(rec.Offered0);
                if (rec.OfferedCount >= 2 && !string.IsNullOrEmpty(rec.Offered1))
                {
                    if (subFieldSb.Length > 0) subFieldSb.Append('|');
                    subFieldSb.Append(rec.Offered1);
                }
                if (rec.OfferedCount >= 3 && !string.IsNullOrEmpty(rec.Offered2))
                {
                    if (subFieldSb.Length > 0) subFieldSb.Append('|');
                    subFieldSb.Append(rec.Offered2);
                }

                lineSb.Clear();
                CsvUtility.AppendCell(lineSb, runId);
                CsvUtility.AppendInt(lineSb, rec.HeroLevel);
                CsvUtility.AppendFloat(lineSb, rec.RunTimeSeconds);
                CsvUtility.AppendCell(lineSb, subFieldSb.ToString());
                CsvUtility.AppendCell(lineSb, rec.SelectedCard);
                CsvUtility.AppendBool(lineSb, rec.WasRerolled);
                CsvUtility.AppendBool(lineSb, rec.WasAutoPicked);
                CsvUtility.AppendCell(lineSb, rec.SelectedElement, isLast: true);

                CsvUtility.EnsureHeaderAndAppendLine(path, CARDS_HEADER, lineSb.ToString());
            }

            pendingCardRecordCount = 0;
        }

        private void WriteSegmentRow()
        {
            string path = RunTelemetrySession.MinutesCsvPath;
            if (string.IsNullOrEmpty(path)) return;

            SampleComboTime();
            float runTime = RunSeconds;
            float segmentDuration = Mathf.Max(0.01f, runTime - segmentStartSeconds);
            int kills = runStatistics != null ? Mathf.Max(0, runStatistics.EnemiesKilled - segmentStartKills) : 0;
            int spawns = waveManager != null ? Mathf.Max(0, waveManager.TotalEnemiesSpawned - segmentStartSpawns) : 0;
            int coins = runStatistics != null ? Mathf.Max(0, runStatistics.CoinsEarned - segmentStartCoins) : 0;
            int shards = runStatistics != null ? Mathf.Max(0, runStatistics.BossShardsEarned - segmentStartShards) : 0;
            int enemiesAlive = waveManager != null ? waveManager.EnemiesAlive : 0;
            int hpEnd = heroHealth != null ? heroHealth.CurrentHp : 0;
            int maxHp = heroHealth != null ? heroHealth.MaxHp : 0;
            int heroLevel = heroExperience != null ? heroExperience.CurrentLevel : 1;
            // Until 22.1h removes waves, the wave at the segment's end ties minutes to the old wave reports.
            int wave = waveManager != null ? waveManager.CurrentWave : 0;

            string eventMutatorStr = FormatSegmentEventAndMutator();
            string top5Str = FormatSegmentTop5DamageSources(segmentDuration);
            string abilitiesStr = FormatCurrentAbilities();

            lineSb.Clear();
            CsvUtility.AppendCell(lineSb, runId);
            CsvUtility.AppendCell(lineSb, heroId);
            CsvUtility.AppendCell(lineSb, strategyLabel);
            CsvUtility.AppendCell(lineSb, metaProfileLabel);
            CsvUtility.AppendInt(lineSb, arenaSeed);
            CsvUtility.AppendInt(lineSb, segmentMinute);
            CsvUtility.AppendCell(lineSb, segmentIsBoss ? PHASE_BOSS : PHASE_HORDE);
            CsvUtility.AppendFloat(lineSb, segmentStartSeconds);
            CsvUtility.AppendFloat(lineSb, segmentDuration);
            CsvUtility.AppendFloat(lineSb, runTime);
            CsvUtility.AppendInt(lineSb, wave);
            CsvUtility.AppendInt(lineSb, enemiesAlive);
            CsvUtility.AppendInt(lineSb, kills);
            CsvUtility.AppendInt(lineSb, damageTakenInSegment);
            CsvUtility.AppendInt(lineSb, hpEnd);
            CsvUtility.AppendInt(lineSb, maxHp);
            CsvUtility.AppendInt(lineSb, heroLevel);
            CsvUtility.AppendInt(lineSb, levelUpsInSegment);
            CsvUtility.AppendInt(lineSb, coins);
            CsvUtility.AppendInt(lineSb, shards);
            CsvUtility.AppendCell(lineSb, eventMutatorStr);
            CsvUtility.AppendCell(lineSb, top5Str);
            CsvUtility.AppendCell(lineSb, abilitiesStr);
            densitySampler.GetSegmentStats(out int aliveP50, out int aliveP90, out int aliveMax, out float surroundPct);
            AppendOptionalInt(lineSb, aliveP50);
            AppendOptionalInt(lineSb, aliveP90);
            AppendOptionalInt(lineSb, aliveMax);
            AppendOptionalPct(lineSb, surroundPct, isLast: false);
            CsvUtility.AppendFloat(lineSb, kills / segmentDuration);
            CsvUtility.AppendFloat(lineSb, spawns / segmentDuration);
            CsvUtility.AppendInt(lineSb, totalXp - segmentStartXp);
            CsvUtility.AppendInt(lineSb, (comboTracker?.ExpiredSeriesCount ?? 0) - segmentStartComboExpirations);
            AppendComboTiers(segmentComboTierSeconds, isLast: false);
            CsvUtility.AppendInt(lineSb, reactionSampler.SegmentReactionTotal);
            subFieldSb.Clear();
            reactionSampler.AppendSegmentCounts(subFieldSb);
            CsvUtility.AppendCell(lineSb, subFieldSb.ToString());
            AppendOptionalPct(lineSb, SharePct(lastSegmentReactionStatusDamage, lastSegmentTotalDamage));
            AppendOptionalPct(lineSb, reactionSampler.SegmentControlPct);
            AppendOptionalInt(lineSb, reactionSampler.SegmentSurfacesPercentile(0.5f));
            AppendOptionalInt(lineSb, reactionSampler.SegmentSurfacesPercentile(0.9f));
            AppendOptionalInt(lineSb, reactionSampler.SegmentCloudsPercentile(0.5f));
            AppendOptionalInt(lineSb, reactionSampler.SegmentCloudsPercentile(0.9f), isLast: true);

            CsvUtility.EnsureHeaderAndAppendLine(path, MINUTES_HEADER, lineSb.ToString());
        }

        private void WriteRunRow(RunOutcome outcome, string deathCause)
        {
            string path = RunTelemetrySession.RunsCsvPath;
            if (string.IsNullOrEmpty(path)) return;

            float runTime = RunSeconds;
            int finalLevel = heroExperience != null ? heroExperience.CurrentLevel : 1;
            int totalKills = runStatistics != null ? runStatistics.EnemiesKilled : 0;
            int totalCoins = runStatistics != null ? runStatistics.CoinsEarned : 0;
            int totalShards = runStatistics != null ? runStatistics.BossShardsEarned : 0;
            int bestCombo = runStatistics != null ? runStatistics.BestCombo : 0;
            // A fight the run ended in counts up to the end (a lost or unfinished fight).
            float bossFight = bossDefeated ? bossFightSeconds
                : bossReached ? Mathf.Max(0f, runTime - bossReachedSeconds)
                : -1f;

            string topSourcesStr = FormatRunTopDamageSources(runTime, out KeyValuePair<string, float>[] topShares);

            double avgEarly = countLuIntervalEarly > 0 ? sumLuIntervalEarly / countLuIntervalEarly : 0.0;
            double avgMid = countLuIntervalMid > 0 ? sumLuIntervalMid / countLuIntervalMid : 0.0;
            double avgLate = countLuIntervalLate > 0 ? sumLuIntervalLate / countLuIntervalLate : 0.0;

            subFieldSb.Clear();
            for (int i = 0; i < pickedCardHistoryCount; i++)
            {
                if (i > 0) subFieldSb.Append('|');
                subFieldSb.Append(pickedCardHistory[i]);
            }
            string pickedCardsStr = subFieldSb.ToString();

            lineSb.Clear();
            CsvUtility.AppendCell(lineSb, runId);
            CsvUtility.AppendCell(lineSb, heroId);
            CsvUtility.AppendCell(lineSb, strategyLabel);
            CsvUtility.AppendCell(lineSb, metaProfileLabel);
            CsvUtility.AppendInt(lineSb, arenaSeed);
            CsvUtility.AppendFloat(lineSb, runTime);
            CsvUtility.AppendCell(lineSb, RunTelemetrySession.OutcomeId(outcome));
            CsvUtility.AppendCell(lineSb, deathCause);
            CsvUtility.AppendBool(lineSb, bossReached);
            AppendOptionalSeconds(lineSb, bossReached ? bossReachedSeconds : -1f);
            CsvUtility.AppendBool(lineSb, bossDefeated);
            AppendOptionalSeconds(lineSb, bossFight);
            CsvUtility.AppendInt(lineSb, finalLevel);
            CsvUtility.AppendInt(lineSb, totalKills);
            CsvUtility.AppendInt(lineSb, totalCoins);
            CsvUtility.AppendInt(lineSb, totalShards);
            CsvUtility.AppendInt(lineSb, bestCombo);
            CsvUtility.AppendCell(lineSb, topSourcesStr);
            CsvUtility.AppendCell(lineSb, countLuIntervalEarly > 0 ? avgEarly.ToString("F2", CultureInfo.InvariantCulture) : string.Empty);
            CsvUtility.AppendCell(lineSb, countLuIntervalMid > 0 ? avgMid.ToString("F2", CultureInfo.InvariantCulture) : string.Empty);
            CsvUtility.AppendCell(lineSb, countLuIntervalLate > 0 ? avgLate.ToString("F2", CultureInfo.InvariantCulture) : string.Empty);
            CsvUtility.AppendCell(lineSb, pickedCardsStr);
            int aliveMin1 = densitySampler.GetRunAlivePercentile(0, 60, 0.5f);
            int aliveMin3 = densitySampler.GetRunAlivePercentile(120, 180, 0.5f);
            int aliveMin6Plus = densitySampler.GetRunAlivePercentile(300, HordeDensitySampler.MAX_RUN_SECONDS, 0.5f);
            int aliveMin6PlusP90 = densitySampler.GetRunAlivePercentile(300, HordeDensitySampler.MAX_RUN_SECONDS, 0.9f);
            float surroundAfterMin3 = densitySampler.GetRunSurroundedPct(120);
            AppendOptionalInt(lineSb, aliveMin1);
            AppendOptionalInt(lineSb, aliveMin3);
            AppendOptionalInt(lineSb, aliveMin6Plus);
            AppendOptionalInt(lineSb, aliveMin6PlusP90);
            AppendOptionalPct(lineSb, surroundAfterMin3);
            float[] tierPercentages = new float[runComboTierSeconds.Length];
            for (int i = 0; i < tierPercentages.Length; i++)
            {
                tierPercentages[i] = runTime > 0f ? runComboTierSeconds[i] * 100f / runTime : 0f;
            }
            int comboExpirations = comboTracker?.ExpiredSeriesCount ?? 0;
            CsvUtility.AppendInt(lineSb, totalXp);
            CsvUtility.AppendInt(lineSb, comboExpirations);
            AppendComboTiers(tierPercentages, isLast: false);
            long totalDamage = runStatistics != null ? runStatistics.TotalDamageDealt : 0L;
            float reactionStatusPct = SharePct(lastRunReactionStatusDamage, totalDamage);
            float controlPct = reactionSampler.RunControlPct;
            int surfacesP90 = reactionSampler.RunSurfacesPercentile(0.9f);
            int cloudsP90 = reactionSampler.RunCloudsPercentile(0.9f);
            CsvUtility.AppendInt(lineSb, reactionSampler.RunReactionTotal);
            CsvUtility.AppendInt(lineSb, reactionSampler.RunUniqueReactions);
            subFieldSb.Clear();
            reactionSampler.AppendRunCounts(subFieldSb);
            CsvUtility.AppendCell(lineSb, subFieldSb.ToString());
            AppendOptionalPct(lineSb, reactionStatusPct);
            AppendOptionalPct(lineSb, controlPct);
            AppendOptionalInt(lineSb, surfacesP90);
            AppendOptionalInt(lineSb, cloudsP90);
            // 22.4h: element damage on the hero (statuses, current, Explosions), the part from his own puddles, and the
            // share of the run the statuses slowed him. Empty without the hero's status service.
            HeroElementStatus heroStatus = elementalSystem != null ? elementalSystem.HeroStatus : null;
            bool statuses = heroStatus != null && heroStatus.Enabled;
            CsvUtility.AppendCell(lineSb, damageTakenInRun.ToString(CultureInfo.InvariantCulture));
            AppendOptionalInt(lineSb, statuses ? heroStatus.DamageTaken : -1);
            AppendOptionalInt(lineSb, statuses ? heroStatus.OwnDamageTaken : -1);
            AppendOptionalPct(lineSb, statuses && runTime > 0f ? heroStatus.SlowedSeconds * 100f / runTime : -1f);
            CsvUtility.AppendCell(lineSb, schedule?.Map?.id, isLast: true);

            CsvUtility.EnsureHeaderAndAppendLine(path, RUNS_HEADER, lineSb.ToString());

            RunTelemetrySession.RecordCompletedRun(new CompletedRunSummary
            {
                RunId = runId,
                HeroId = heroId,
                Strategy = strategyLabel,
                MetaProfile = metaProfileLabel,
                Seed = arenaSeed,
                Outcome = outcome,
                DeathCause = deathCause,
                RunTimeSeconds = runTime,
                BossReached = bossReached,
                BossReachedSeconds = bossReached ? bossReachedSeconds : -1f,
                BossDefeated = bossDefeated,
                BossFightSeconds = bossFight,
                FinalLevel = finalLevel,
                TotalKills = totalKills,
                TotalCoins = totalCoins,
                TotalShards = totalShards,
                BestCombo = bestCombo,
                TotalXp = totalXp,
                ComboExpirations = comboExpirations,
                ComboTierPercentages = tierPercentages,
                AvgLevelUpIntervalMin0_3 = avgEarly,
                AvgLevelUpIntervalMin3_9 = avgMid,
                AvgLevelUpIntervalMin9Plus = avgLate,
                LevelUpCountMin0_3 = countLuIntervalEarly,
                LevelUpCountMin3_9 = countLuIntervalMid,
                LevelUpCountMin9Plus = countLuIntervalLate,
                AliveP50Min1 = aliveMin1,
                AliveP50Min3 = aliveMin3,
                AliveP50Min6Plus = aliveMin6Plus,
                SurroundPctAfterMin3 = surroundAfterMin3,
                TopDamageShares = topShares,
                ReactionsTotal = reactionSampler.RunReactionTotal,
                UniqueReactions = reactionSampler.RunUniqueReactions,
                ReactionCounts = reactionSampler.CopyRunCounts(),
                ReactionStatusDamagePct = reactionStatusPct,
                ControlPct = controlPct,
                SurfacesP90 = surfacesP90,
                CloudsP90 = cloudsP90
            });
        }

        private void AppendComboTiers(float[] values, bool isLast)
        {
            subFieldSb.Clear();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) subFieldSb.Append('|');
                subFieldSb.Append(values[i].ToString("F3", CultureInfo.InvariantCulture));
            }
            CsvUtility.AppendCell(lineSb, subFieldSb.ToString(), isLast);
        }

        /// <summary>Share (0..100) of <paramref name="part"/> in <paramref name="whole"/>; −1 when nothing was dealt.</summary>
        private static float SharePct(long part, long whole) => whole > 0 ? part * 100f / whole : -1f;

        /// <summary>Reaction (<c>reaction_*</c>) and status (Burning, Poisoned) rows of the Damage Breakdown.</summary>
        public static bool IsReactionOrStatusSource(string sourceId) =>
            ReactionIds.FromDamageSourceId(sourceId) != ReactionId.None || StatusDamageIds.NameKey(sourceId) != null;

        /// <summary>
        /// Element of a picked card for cards.csv: an active ability card or an upgrade of an active ability gives the
        /// ability's element ("physical" without one); every other card stays empty.
        /// </summary>
        private string ResolveCardElement(CardData card)
        {
            Element element;
            switch (card)
            {
                case AbilityCardData ability when ability.abilityData != null && ability.abilityData.type == AbilityType.Active:
                    element = ability.abilityData.element;
                    break;
                case AbilityModifierCardData modifier when heroAbilities != null:
                    ActiveAbility target = heroAbilities.GetActiveAbilityById(modifier.targetAbilityId);
                    if (target == null) return string.Empty;
                    element = target.Element;
                    break;
                default:
                    return string.Empty;
            }
            return element == Element.None ? "physical" : ElementName(element);
        }

        private static string ElementName(Element element) => element switch
        {
            Element.Fire => "fire",
            Element.Water => "water",
            Element.Frost => "frost",
            Element.Lightning => "lightning",
            Element.Poison => "poison",
            Element.Tar => "tar",
            _ => element.ToString().ToLowerInvariant()
        };

        private static void AppendOptionalInt(StringBuilder sb, int value, bool isLast = false)
        {
            if (value >= 0) CsvUtility.AppendInt(sb, value, isLast);
            else CsvUtility.AppendCell(sb, string.Empty, isLast);
        }

        private static void AppendOptionalPct(StringBuilder sb, float value, bool isLast = false)
        {
            if (value >= 0f) CsvUtility.AppendFloat(sb, value, "F1", isLast);
            else CsvUtility.AppendCell(sb, string.Empty, isLast);
        }

        private static void AppendOptionalSeconds(StringBuilder sb, float value, bool isLast = false)
        {
            if (value >= 0f) CsvUtility.AppendFloat(sb, value, isLast: isLast);
            else CsvUtility.AppendCell(sb, string.Empty, isLast);
        }

        private string FormatSegmentEventAndMutator()
        {
            if (waveEventManager != null)
            {
                if (waveEventManager.IsEventActive)
                {
                    int b = (int)waveEventManager.ActiveEventType;
                    if (b > 0 && b < 31) segmentEventBitmask |= (1 << b);
                }
                if (waveEventManager.IsMutatorActive)
                {
                    int b = (int)waveEventManager.ActiveMutatorType;
                    if (b > 0 && b < 31) segmentMutatorBitmask |= (1 << b);
                }
            }

            subFieldSb.Clear();
            for (int bit = 1; bit < 31; bit++)
            {
                if ((segmentEventBitmask & (1 << bit)) != 0)
                {
                    if (subFieldSb.Length > 0) subFieldSb.Append('|');
                    subFieldSb.Append("Event:").Append(((WaveEventType)bit).ToString());
                }
            }
            for (int bit = 1; bit < 31; bit++)
            {
                if ((segmentMutatorBitmask & (1 << bit)) != 0)
                {
                    if (subFieldSb.Length > 0) subFieldSb.Append('|');
                    subFieldSb.Append("Mutator:").Append(((WaveMutatorType)bit).ToString());
                }
            }

            return subFieldSb.Length > 0 ? subFieldSb.ToString() : "None";
        }

        private string FormatSegmentTop5DamageSources(float segmentDuration)
        {
            if (runStatistics == null) return string.Empty;

            int curCount = runStatistics.DamageTracker.CopySnapshot(curDamageIds, curDamageTotals);
            long segmentTotalDamage = 0;
            long segmentReactionStatusDamage = 0;
            int entryCount = 0;
            float safeDur = Mathf.Max(0.1f, segmentDuration);

            for (int i = 0; i < curCount; i++)
            {
                string id = curDamageIds[i];
                long curVal = curDamageTotals[i];
                long prevVal = FindPreviousDamage(id);
                long delta = curVal - prevVal;
                if (delta <= 0) continue;

                segmentTotalDamage += delta;
                if (IsReactionOrStatusSource(id)) segmentReactionStatusDamage += delta;
                sortedDamageBuffer[entryCount++] = new DamageSourceEntry
                {
                    SourceId = id,
                    TotalDamage = delta,
                    Dps = delta / safeDur
                };
            }

            // Update baseline for the next segment
            for (int i = 0; i < curCount; i++)
            {
                prevSegmentDamageIds[i] = curDamageIds[i];
                prevSegmentDamageTotals[i] = curDamageTotals[i];
            }
            prevSegmentDamageCount = curCount;
            lastSegmentTotalDamage = segmentTotalDamage;
            lastSegmentReactionStatusDamage = segmentReactionStatusDamage;

            if (entryCount == 0) return string.Empty;
            Array.Sort(sortedDamageBuffer, 0, entryCount, DamageSourceDescendingComparer.Instance);

            subFieldSb.Clear();
            int topN = Mathf.Min(5, entryCount);
            for (int i = 0; i < topN; i++)
            {
                DamageSourceEntry e = sortedDamageBuffer[i];
                float pct = segmentTotalDamage > 0 ? (e.TotalDamage * 100f) / segmentTotalDamage : 0f;
                if (i > 0) subFieldSb.Append('|');
                subFieldSb.Append(e.SourceId)
                    .Append(':')
                    .Append(pct.ToString("F1", CultureInfo.InvariantCulture))
                    .Append("%@")
                    .Append(e.Dps.ToString("F1", CultureInfo.InvariantCulture));
            }
            return subFieldSb.ToString();
        }

        private long FindPreviousDamage(string id)
        {
            for (int i = 0; i < prevSegmentDamageCount; i++)
            {
                if (ReferenceEquals(prevSegmentDamageIds[i], id) ||
                    string.Equals(prevSegmentDamageIds[i], id, StringComparison.Ordinal))
                {
                    return prevSegmentDamageTotals[i];
                }
            }
            return 0L;
        }

        private string FormatRunTopDamageSources(float runTime, out KeyValuePair<string, float>[] topShares)
        {
            topShares = Array.Empty<KeyValuePair<string, float>>();
            if (runStatistics == null) return string.Empty;

            int curCount = runStatistics.DamageTracker.CopySnapshot(curDamageIds, curDamageTotals);
            long total = runStatistics.TotalDamageDealt;
            int entryCount = 0;
            float safeTime = Mathf.Max(1f, runTime);
            lastRunReactionStatusDamage = 0;

            for (int i = 0; i < curCount; i++)
            {
                long dmg = curDamageTotals[i];
                if (dmg <= 0 || string.IsNullOrEmpty(curDamageIds[i])) continue;
                if (IsReactionOrStatusSource(curDamageIds[i])) lastRunReactionStatusDamage += dmg;

                float share = total > 0 ? (float)dmg / total : 0f;
                sortedDamageBuffer[entryCount++] = new DamageSourceEntry
                {
                    SourceId = curDamageIds[i],
                    TotalDamage = dmg,
                    Share = share,
                    Dps = dmg / safeTime
                };
            }

            if (entryCount == 0) return string.Empty;
            Array.Sort(sortedDamageBuffer, 0, entryCount, DamageSourceDescendingComparer.Instance);

            topShares = new KeyValuePair<string, float>[entryCount];
            subFieldSb.Clear();
            for (int i = 0; i < entryCount; i++)
            {
                DamageSourceEntry e = sortedDamageBuffer[i];
                topShares[i] = new KeyValuePair<string, float>(e.SourceId, e.Share);
                if (i > 0) subFieldSb.Append('|');
                subFieldSb.Append(e.SourceId)
                    .Append(':')
                    .Append((e.Share * 100f).ToString("F1", CultureInfo.InvariantCulture))
                    .Append('%');
            }
            return subFieldSb.ToString();
        }

        private string FormatCurrentAbilities()
        {
            if (heroAbilities == null) return string.Empty;

            subFieldSb.Clear();
            var actives = heroAbilities.ActiveAbilities;
            for (int i = 0; i < actives.Count; i++)
            {
                ActiveAbility a = actives[i];
                if (a == null || a.Data == null) continue;
                if (subFieldSb.Length > 0) subFieldSb.Append('|');
                subFieldSb.Append(a.Data.id).Append(':').Append(a.Level);
            }

            var passives = heroAbilities.PassiveAbilities;
            for (int i = 0; i < passives.Count; i++)
            {
                PassiveAbility p = passives[i];
                if (p == null || p.Data == null) continue;
                if (subFieldSb.Length > 0) subFieldSb.Append('|');
                subFieldSb.Append(p.Data.id).Append(':').Append(p.Level);
            }

            return subFieldSb.ToString();
        }
    }
}
#endif
