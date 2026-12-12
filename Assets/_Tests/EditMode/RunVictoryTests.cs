using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Visuals;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.1e: killing the map's boss wins the run. <see cref="MapBossDirector"/> publishes the victory,
    /// <see cref="RunVictoryService"/> empties the arena without rewards and pays the victory reward once,
    /// <see cref="GameManager.EndRun"/> ends the run like a death but as <see cref="RunOutcome.Victory"/>,
    /// <see cref="RunVictoryBeat"/> holds the screen in slow motion, and the Game Over screen turns into the victory screen.
    /// </summary>
    public sealed class RunVictoryTests
    {
        private const BindingFlags NonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float BossSeconds = 120f;
        private readonly List<Object> tracked = new List<Object>();
        private readonly List<SaveManager> saves = new List<SaveManager>();
        private readonly List<System.IDisposable> disposables = new List<System.IDisposable>();
        private float originalScale;

        [SetUp]
        public void SetUp()
        {
            originalScale = Time.timeScale;
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            foreach (SaveManager save in saves) save.Dispose();
            saves.Clear();
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();
            DestroyRoots("EnemyContainer");
            DestroyRoots("FrostZoneContainer");
            Physics.SyncTransforms();
            Time.timeScale = originalScale;
        }

        private static void DestroyRoots(string name)
        {
            for (GameObject root = GameObject.Find(name); root != null; root = GameObject.Find(name))
            {
                Object.DestroyImmediate(root);
            }
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        private T Dispose<T>(T disposable) where T : System.IDisposable
        {
            disposables.Add(disposable);
            return disposable;
        }

        private sealed class Rig
        {
            public GameEventBus Bus;
            public HeroHealth Hero;
            public WaveManager Waves;
            public RunScheduleConfig Schedule;
            public RunScheduleProvider Provider;
            public RunClock Clock;
            public RunStatistics Statistics;
            public SaveManager Save;
            public GameManager Game;
            public MapBossDirector Boss;
            public MiniBossSpawner MiniBosses;
            public RunTimeline Timeline;
            public RunVictoryService Victory;
            public EnemyData Mob;

            public void Step(float dt)
            {
                Clock.Tick(dt, Game != null ? Game.CurrentState : GameState.Playing);
                Timeline.Advance();
                Boss.Advance();
                MiniBosses.Tick();
            }

            public int CountAlive()
            {
                int count = 0;
                foreach (EnemyBase e in Waves.ActiveEnemies)
                {
                    if (e != null && !e.IsDead && e.gameObject.activeInHierarchy) count++;
                }
                return count;
            }
        }

        private Rig CreateRig(bool withGame = true, float[] miniBossSeconds = null)
        {
            var rig = new Rig { Bus = new GameEventBus() };
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = 100000;
            var heroGo = Track(new GameObject("VictoryHero"));
            rig.Hero = heroGo.AddComponent<HeroHealth>();
            typeof(HeroHealth).GetField("heroData", NonPublic).SetValue(rig.Hero, heroData);
            rig.Hero.Construct(new HeroRuntimeStats(), rig.Bus, null);
            typeof(HeroHealth).GetMethod("Start", NonPublic)?.Invoke(rig.Hero, null);

            rig.Mob = Track(ScriptableObject.CreateInstance<EnemyData>());
            rig.Mob.name = "VictoryMob";
            rig.Mob.tier = EnemyTier.Regular;
            rig.Mob.hp = 50;
            rig.Mob.speed = 2f;
            rig.Mob.contactDamage = 1;

            WaveConfig asset = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            WaveConfig cfg = Track(Object.Instantiate(asset));
            cfg.maxActiveEnemies = 300;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry> { new EnemyWaveEntry { enemy = rig.Mob, minWave = 1, spawnWeight = 1f } };

            RunScheduleConfig forest = RunScheduleProvider.LoadDefault();
            rig.Schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            rig.Schedule.enemies = new[] { new RunEnemyEntry { enemy = rig.Mob, debutSeconds = 0f, spawnWeight = 1f } };
            rig.Schedule.boss = forest.boss;
            rig.Schedule.bossTimeSeconds = BossSeconds;
            rig.Schedule.bossFodderShare = 0.5f;
            rig.Schedule.bossHpMultiplier = 1f;
            rig.Schedule.bossDamageMultiplier = 1f;
            rig.Schedule.victoryCoinMultiplier = 1.5f;
            rig.Schedule.miniBossSeconds = miniBossSeconds ?? new float[0];

            var wavesGo = Track(new GameObject("VictoryWaves", typeof(WaveManager)));
            rig.Waves = wavesGo.GetComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", NonPublic).SetValue(rig.Waves, cfg);
            rig.Waves.Construct(rig.Hero, null, rig.Bus, null);
            rig.Waves.SetRunSchedule(rig.Schedule);
            rig.Waves.EnsurePoolsInitialized();

            rig.Clock = rig.Waves.Director.Clock;
            rig.Statistics = new RunStatistics(rig.Clock);
            rig.Provider = new RunScheduleProvider(rig.Schedule);

            if (withGame)
            {
                rig.Save = CreateSave(totalRuns: 3);
                rig.Game = Track(new GameObject("VictoryGame")).AddComponent<GameManager>();
                rig.Game.Construct(rig.Hero, rig.Waves, rig.Save, rig.Statistics, null, rig.Bus, runClock: rig.Clock);
                typeof(GameManager).GetMethod("Start", NonPublic).Invoke(rig.Game, null);
            }

            rig.Boss = new MapBossDirector(rig.Waves, rig.Provider, rig.Clock, rig.Bus, rig.Game);
            rig.Timeline = new RunTimeline(rig.Provider, rig.Clock, rig.Bus);
            rig.Timeline.Reseed(1);
            rig.MiniBosses = new MiniBossSpawner(rig.Waves, rig.Bus, bossDirector: rig.Boss);
            rig.MiniBosses.Initialize();

            if (withGame)
            {
                rig.Victory = Dispose(new RunVictoryService(rig.Bus, rig.Game, rig.Waves, rig.Hero, rig.Statistics,
                    rig.Provider, null, null, null, null, null));
                rig.Victory.Initialize();
            }
            return rig;
        }

        private SaveManager CreateSave(int totalRuns)
        {
            var save = new SaveManager(new InMemorySaveStorage());
            save.ReplaceDataInMemory(new SaveData { totalRuns = totalRuns }, saveToActiveStorage: false);
            saves.Add(save);
            return save;
        }

        private static void KillByDamage(EnemyBase enemy)
        {
            Assert.IsNotNull(enemy);
            enemy.TakeDamage(enemy.CurrentHp * 10 + 1000, isCrit: false);
            Assert.IsTrue(enemy.IsDead, "the hit kills the boss");
        }

        private static void SpawnMobs(Rig rig, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                var position = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 8f;
                Assert.IsNotNull(rig.Waves.SpawnEnemyForWave(rig.Mob, position, 1));
            }
        }

        [Test]
        public void ForestSchedule_PaysOneAndAHalfTimesTheRunsCoins()
        {
            RunScheduleConfig forest = RunScheduleProvider.LoadDefault();
            Assert.AreEqual(1.5f, forest.victoryCoinMultiplier, 1e-4f);
            Assert.AreEqual(50, RunStatistics.VictoryBonusFor(100, 1.5f));
            Assert.AreEqual(0, RunStatistics.VictoryBonusFor(100, 1f));
            Assert.AreEqual(0, RunStatistics.VictoryBonusFor(0, 1.5f));
            Assert.AreEqual(2, RunStatistics.VictoryBonusFor(3, 1.5f), "rounded to the nearest coin");
        }

        [Test]
        public void BossKilledByDamage_WinsTheRun_AndHoldsTheMiniBossBack()
        {
            Rig rig = CreateRig(withGame: false, miniBossSeconds: new[] { BossSeconds + 5f });
            var victories = new List<RunVictoryEvent>();
            var phases = new List<RunPhaseChangedEvent>();
            rig.Bus.Subscribe<RunVictoryEvent>(e => victories.Add(e));
            rig.Bus.Subscribe<RunPhaseChangedEvent>(e => phases.Add(e));

            while (rig.Clock.Seconds < BossSeconds) rig.Step(0.25f);
            Assert.IsTrue(rig.Boss.IsBossPhase);
            for (int i = 0; i < 40; i++) rig.Step(0.25f); // 10 s of fight; the mini-boss moment passes in it

            KillByDamage(rig.Boss.ActiveBoss);
            rig.Step(0.25f);

            Assert.AreEqual(RunPhase.Victory, rig.Boss.Phase);
            Assert.IsTrue(rig.Boss.IsVictory);
            Assert.AreEqual(1, victories.Count, "one victory");
            Assert.AreSame(rig.Schedule.boss, victories[0].Boss);
            Assert.AreEqual(10f, victories[0].FightSeconds, 0.6f, "fight seconds from the boss's arrival");
            Assert.AreEqual(rig.Clock.Seconds, victories[0].RunSeconds, 0.3f);
            Assert.AreEqual(RunPhase.Victory, phases[phases.Count - 1].Current);
            Assert.AreEqual(0f, rig.Boss.HordeTargetShare, "no horde after the victory");

            for (int i = 0; i < 80; i++) rig.Step(0.25f);
            Assert.AreEqual(0, rig.MiniBosses.SpawnedCount, "no mini-boss after the victory");
            Assert.AreEqual(1, victories.Count, "the victory is published once");
        }

        [Test]
        public void BossGoneWithoutDying_IsNoVictory()
        {
            Rig rig = CreateRig(withGame: false);
            var victories = new List<RunVictoryEvent>();
            rig.Bus.Subscribe<RunVictoryEvent>(e => victories.Add(e));

            rig.Clock.JumpTo(BossSeconds + 1f);
            rig.Step(0.1f);
            Assert.IsTrue(rig.Boss.IsBossPhase);

            // A DEV clock jump or the scene unload takes the boss away without a death.
            rig.Waves.DespawnTrackedEnemy(rig.Boss.ActiveBoss);
            rig.Step(0.1f);
            Assert.AreEqual(RunPhase.Horde, rig.Boss.Phase);
            Assert.AreEqual(0, victories.Count);
        }

        [Test]
        public void Victory_EndsTheRunLikeADeath_ButAsAVictory_AndPaysTheRewardOnce()
        {
            Rig rig = CreateRig();
            var gameOvers = new List<GameOverEvent>();
            rig.Bus.Subscribe<GameOverEvent>(e => gameOvers.Add(e));
            int presented = 0;
            rig.Game.OnGameOverPresented += (_, _) => presented++;

            rig.Statistics.AddCoin(100);
            rig.Game.CheckpointRunProgress();
            Assert.IsTrue(rig.Save.Data.runInProgress, "the checkpoint marks the run as running");
            int coinsBefore = rig.Save.Data.coins;

            Assert.IsTrue(rig.Victory.Win(rig.Schedule.boss, 42f));

            Assert.IsTrue(rig.Game.IsGameOver);
            Assert.AreEqual(GameState.GameOver, rig.Game.CurrentState);
            Assert.AreEqual(RunOutcome.Victory, rig.Game.Outcome);
            Assert.IsTrue(rig.Game.IsVictory);
            Assert.AreEqual(1, gameOvers.Count, "achievements and telemetry hear the end of the run once");
            Assert.AreEqual(RunOutcome.Victory, gameOvers[0].Outcome);
            Assert.AreEqual(150, gameOvers[0].CoinsEarned);
            Assert.AreEqual(1, presented, "without a beat the screen shows at once");

            Assert.AreEqual(150, rig.Statistics.CoinsEarned, "×1.5 of the run's coins");
            Assert.AreEqual(50, rig.Statistics.VictoryBonusCoins);
            Assert.AreSame(rig.Schedule.boss, rig.Statistics.DefeatedBoss);
            Assert.AreEqual(42f, rig.Statistics.BossFightSeconds, 1e-4f);
            Assert.AreEqual(coinsBefore + 50, rig.Save.Data.coins, "the save gets the rest of the run with the reward");
            Assert.AreEqual(150, rig.Save.Data.coins);
            Assert.AreEqual(4, rig.Save.Data.totalRuns);
            Assert.AreEqual(1, rig.Save.Data.victories);
            Assert.AreEqual(rig.Clock.Seconds, rig.Save.Data.bestRunSeconds, 0.01f, "22.1f: the run time is the record");
            Assert.IsFalse(rig.Save.Data.runInProgress, "the checkpoint is cleared");
            Assert.IsFalse(rig.Game.CanRevive, "no revive after a victory");
            Assert.IsTrue(rig.Hero.IsInvulnerable, "the hero is untouchable after the victory");

            // A second victory (or a death) after the end changes nothing.
            Assert.IsFalse(rig.Victory.Win(rig.Schedule.boss, 50f));
            rig.Statistics.RecordVictory(rig.Schedule.boss, 50f, 1.5f);
            Assert.AreEqual(150, rig.Statistics.CoinsEarned, "the reward is paid once");
            Assert.AreEqual(1, gameOvers.Count);
            Assert.AreEqual(150, rig.Save.Data.coins);
            Assert.AreEqual(4, rig.Save.Data.totalRuns);
            Assert.AreEqual(1, rig.Save.Data.victories, "the victory is counted once");
        }

        [Test]
        public void Death_StaysADeath()
        {
            Rig rig = CreateRig();
            var gameOvers = new List<GameOverEvent>();
            rig.Bus.Subscribe<GameOverEvent>(e => gameOvers.Add(e));
            rig.Statistics.AddCoin(100);

            Assert.IsTrue(rig.Game.EndRun(RunOutcome.Death));
            Assert.AreEqual(RunOutcome.Death, rig.Game.Outcome);
            Assert.AreEqual(RunOutcome.Death, gameOvers[0].Outcome);
            Assert.AreEqual(100, rig.Statistics.CoinsEarned, "no reward for a death");
            Assert.AreEqual(0, rig.Save.Data.victories);
            Assert.AreEqual(RunOutcome.Death, new GameOverEvent(3, 10).Outcome, "the old constructor is a death");

            Assert.IsFalse(rig.Game.EndRun(RunOutcome.TimeLimit), "the game ends runs only as Death or Victory");
            Assert.IsFalse(rig.Victory.Win(rig.Schedule.boss, 1f), "no victory after the death");
            Assert.AreEqual(1, gameOvers.Count);
        }

        [Test]
        public void VictoryAfterADeathAndARevive_CountsTheVictory_AndWritesTheTimeRecord()
        {
            Rig rig = CreateRig();
            rig.Save.Data.bestRunSeconds = 50f;

            rig.Clock.JumpTo(60f);
            rig.Game.CheckpointRunProgress();
            Assert.AreEqual(60f, rig.Save.Data.bestRunSeconds, 0.01f, "the checkpoint keeps the time record too");

            rig.Clock.JumpTo(95f);
            Assert.IsTrue(rig.Game.EndRun(RunOutcome.Death));
            Assert.AreEqual(4, rig.Save.Data.totalRuns);
            Assert.AreEqual(0, rig.Save.Data.victories);
            Assert.AreEqual(95f, rig.Save.Data.bestRunSeconds, 0.01f, "the death writes the run time");

            Assert.IsTrue(rig.Game.CanRevive);
            rig.Game.ReviveHero();
            Assert.AreEqual(GameState.Playing, rig.Game.CurrentState);

            rig.Clock.JumpTo(BossSeconds + 40f);
            Assert.IsTrue(rig.Victory.Win(rig.Schedule.boss, 38f));
            Assert.AreEqual(RunOutcome.Victory, rig.Game.Outcome);
            Assert.AreEqual(1, rig.Save.Data.victories, "the victory after a revive counts");
            Assert.AreEqual(4, rig.Save.Data.totalRuns, "still one run");
            Assert.AreEqual(BossSeconds + 40f, rig.Save.Data.bestRunSeconds, 0.01f);
            Assert.IsFalse(rig.Save.Data.runInProgress);

            rig.Game.SaveAbandonedRunProgress();
            Assert.AreEqual(1, rig.Save.Data.victories, "the victory counts once");
        }

        [Test]
        public void ShorterRun_KeepsTheTimeRecord()
        {
            Rig rig = CreateRig();
            rig.Save.Data.bestRunSeconds = 300f;
            rig.Clock.JumpTo(100f);
            Assert.IsTrue(rig.Game.EndRun(RunOutcome.Death));
            Assert.AreEqual(300f, rig.Save.Data.bestRunSeconds, 0.01f);
        }

        [Test]
        public void Victory_SweepsTheArenaWithoutRewards_AndStopsTheClock()
        {
            Rig rig = CreateRig();
            SpawnMobs(rig, 12);
            rig.Clock.JumpTo(BossSeconds + 1f);
            rig.Step(0.1f);
            Assert.IsTrue(rig.Boss.IsBossPhase);
            Assert.AreEqual(13, rig.CountAlive());

            int deaths = 0;
            rig.Bus.Subscribe<EnemyDiedEvent>(_ => deaths++);
            KillByDamage(rig.Boss.ActiveBoss);
            Assert.AreEqual(1, deaths, "the boss dies its usual death");
            int kills = rig.Statistics.EnemiesKilled;
            int coins = rig.Statistics.CoinsEarned;

            rig.Step(0.1f); // the director sees the dead boss and publishes the victory
            Assert.IsTrue(rig.Game.IsVictory);
            Assert.AreEqual(12, rig.Victory.LastSweptCount);
            Assert.AreEqual(0, rig.CountAlive(), "the arena is empty");
            Assert.AreEqual(1, deaths, "the swept enemies do not die: no XP, coins, kills or combo");
            Assert.AreEqual(kills, rig.Statistics.EnemiesKilled);
            Assert.AreEqual(coins + RunStatistics.VictoryBonusFor(coins, 1.5f), rig.Statistics.CoinsEarned);

            float seconds = rig.Clock.Seconds;
            MethodInfo update = typeof(GameManager).GetMethod("Update", NonPublic);
            for (int i = 0; i < 10; i++) update.Invoke(rig.Game, null);
            Assert.IsFalse(rig.Clock.Tick(1f, rig.Game.CurrentState), "the run clock stands after the victory");
            Assert.AreEqual(seconds, rig.Clock.Seconds, 1e-4f);

            rig.Waves.SpawnEnemyForWave(rig.Mob, new Vector3(5f, 0f, 5f), 1);
            for (int i = 0; i < 20; i++) rig.Step(0.25f);
            Assert.AreEqual(0, rig.MiniBosses.SpawnedCount);
        }

        [Test]
        public void Beat_HoldsTheScreenInSlowMotion_ThenPresentsIt()
        {
            Rig rig = CreateRig();
            var config = Track(ScriptableObject.CreateInstance<RunVictoryConfig>());
            var hitFeel = Resources.Load<HitFeelConfig>("HitFeelConfig");
            var time = Dispose(new HitStopService(hitFeel, rig.Game));
            var beat = Dispose(new RunVictoryBeat(config, rig.Game, rig.Hero, time));
            int presented = 0;
            rig.Game.OnGameOverPresented += (_, _) => presented++;

            Assert.IsTrue(rig.Victory.Win(rig.Schedule.boss, 30f));
            Assert.IsTrue(beat.IsPlaying);
            Assert.AreEqual(0, presented, "the screen waits for the beat");
            Assert.IsFalse(rig.Game.IsGameOverPresented);
            Assert.AreEqual(config.slowMotionScale, Time.timeScale, 1e-4f, "slow motion");

            rig.Hero.SetInvulnerable(false); // Aegis running out in the beat
            beat.Tick(config.panelDelaySeconds * 0.5f);
            Assert.IsTrue(rig.Hero.IsInvulnerable, "the hero stays untouchable through the beat");
            Assert.AreEqual(0, presented);

            beat.Tick(5f); // a hitch does not skip the beat
            Assert.AreEqual(0, presented);
            for (int i = 0; i < 40 && presented == 0; i++) beat.Tick(0.1f);
            Assert.AreEqual(1, presented);
            Assert.IsTrue(rig.Game.IsGameOverPresented);
            Assert.AreEqual(0f, Time.timeScale, 1e-4f, "the world stands under the victory screen");
        }

        [Test]
        public void Tick_AfterTheVictory_IsZeroGc()
        {
            Rig rig = CreateRig();
            var config = Track(ScriptableObject.CreateInstance<RunVictoryConfig>());
            config.panelDelaySeconds = 1000f;
            var hitFeel = Resources.Load<HitFeelConfig>("HitFeelConfig");
            var time = Dispose(new HitStopService(hitFeel, rig.Game));
            var beat = Dispose(new RunVictoryBeat(config, rig.Game, rig.Hero, time));
            rig.Clock.JumpTo(BossSeconds + 1f);
            rig.Step(0.1f);
            KillByDamage(rig.Boss.ActiveBoss);
            rig.Step(0.1f);
            Assert.IsTrue(rig.Game.IsVictory);
            beat.Tick(0.05f);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 1000; i++)
            {
                rig.Clock.Tick(0.016f, rig.Game.CurrentState);
                rig.Boss.Advance();
                beat.Tick(0.016f);
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, $"the frame after the victory allocated {allocations} times");
        }

        private GameOverUI BuildScreen(SaveManager save, RunStatistics statistics, out Button restart, out Button menu,
            out Button revive, out TMP_Text title)
        {
            var root = Track(new GameObject("VictoryCanvas", typeof(RectTransform), typeof(Canvas)));
            var panel = new GameObject("GameOverPanel", typeof(RectTransform), typeof(VerticalLayoutGroup));
            panel.transform.SetParent(root.transform, false);
            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(panel.transform, false);
            title = titleGo.GetComponent<TMP_Text>();
            var breakdown = new GameObject("Breakdown", typeof(RectTransform));
            breakdown.transform.SetParent(panel.transform, false);
            var adRow = new GameObject("AdRow", typeof(RectTransform));
            adRow.transform.SetParent(panel.transform, false);
            revive = Button("Revive", adRow.transform);
            restart = Button("Restart", panel.transform);
            menu = Button("Menu", panel.transform);

            var ui = root.AddComponent<GameOverUI>();
            Set(ui, "panel", panel);
            Set(ui, "titleText", title);
            Set(ui, "debriefBefore", (RectTransform)breakdown.transform);
            Set(ui, "adButtonsRow", adRow);
            Set(ui, "reviveButton", revive);
            Set(ui, "restartButton", restart);
            Set(ui, "menuButton", menu);
            ui.Construct(null, null, runStatistics: statistics, saveManager: save);
            return ui;
        }

        private static Button Button(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            return go.GetComponent<Button>();
        }

        private static void Set(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, NonPublic);
            Assert.IsNotNull(f, field);
            f.SetValue(target, value);
        }

        private static RunStatistics WonRun(BossData boss, int coins, float fightSeconds)
        {
            var statistics = new RunStatistics();
            statistics.AddCoin(coins);
            statistics.RecordVictory(boss, fightSeconds, 1.5f);
            return statistics;
        }

        [Test]
        public void VictoryScreen_SaysVictory_NamesTheBoss_AndHasNoRevive()
        {
            BossData boss = RunScheduleProvider.LoadDefault().boss;
            RunStatistics statistics = WonRun(boss, 200, 83f);
            GameOverUI ui = BuildScreen(CreateSave(totalRuns: 5), statistics, out Button restart, out Button menu,
                out Button revive, out TMP_Text title);

            ui.Show(30, statistics.CoinsEarned, RunOutcome.Victory);

            Assert.IsTrue(ui.IsVictoryScreen);
            Assert.AreEqual(Loc.Get("ui.gameover.victory"), title.text);
            Assert.AreEqual(UiTheme.Current.gold, title.color, "the title is the theme's gold");
            Assert.IsNotNull(ui.Victory);
            Assert.IsTrue(ui.Victory.IsVisible);
            Assert.AreEqual(Loc.Format("ui.gameover.victory_boss", Loc.Name(boss)), ui.Victory.BossLine);
            Assert.AreEqual(Loc.Format("ui.gameover.boss_fight_time", "1:23"), ui.Victory.FightLine);
            Assert.AreEqual(Loc.Format("ui.gameover.victory_reward", 100), ui.Victory.RewardLine);
            Assert.IsTrue(restart.gameObject.activeSelf, "Restart");
            Assert.IsTrue(menu.gameObject.activeSelf, "Menu");
            Assert.IsFalse(revive.gameObject.activeSelf, "no Revive after a victory");
            foreach (TMP_Text text in ui.Victory.Block.GetComponentsInChildren<TMP_Text>(true))
            {
                Assert.GreaterOrEqual(text.fontSize, UiTheme.Current.minTextSize - 0.01f, text.name);
            }

            // The same screen after a death is the defeat screen again.
            ui.Show(30, 100, RunOutcome.Death);
            Assert.IsFalse(ui.IsVictoryScreen);
            Assert.AreEqual(Loc.Get("ui.gameover.defeated"), title.text);
            Assert.AreEqual(UiTheme.Current.danger, title.color);
            Assert.IsFalse(ui.Victory.IsVisible);
        }

        [Test]
        public void FirstRunVictory_KeepsBothButtons_AndPointsAtTheMenu()
        {
            BossData boss = RunScheduleProvider.LoadDefault().boss;
            RunStatistics statistics = WonRun(boss, 60, 40f);
            GameOverUI ui = BuildScreen(CreateSave(totalRuns: 0), statistics, out Button restart, out Button menu,
                out _, out _);
            Assert.IsTrue(ui.IsFirstRunGameOver);

            Assert.DoesNotThrow(() => ui.Show(20, statistics.CoinsEarned, RunOutcome.Victory));
            Assert.IsTrue(ui.IsVictoryScreen);
            Assert.IsTrue(restart.gameObject.activeSelf);
            Assert.IsTrue(menu.gameObject.activeSelf);
            Assert.IsTrue(ui.IsFirstRunStepActive, "the first run's screen points at the menu, as after a death");
            Assert.AreSame(menu.transform, ui.FirstRunDim.Target);
        }
    }
}
