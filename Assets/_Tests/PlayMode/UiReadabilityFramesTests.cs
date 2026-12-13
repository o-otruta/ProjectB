#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using TMPro;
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
    /// Plan 21.12 acceptance frames: every menu and run screen at the CrazyGames iframe sizes (DPR 1) and in portrait,
    /// with a log of every screen-space text and its size in physical pixels. The QA bar is 10 px at 800×450.
    /// Explicit: switches the Game view size and writes PNGs to <c>Screenshots/Sprint21/21_12/&lt;label&gt;/</c> and logs to
    /// <c>Logs/UiReadability/&lt;label&gt;/</c>; the label comes from the EditorPrefs key <see cref="LabelPref"/> ("before" /
    /// "after"). Plays on an isolated in-memory save (<see cref="BalanceBotSaveIsolationScope"/>).
    /// </summary>
    public class UiReadabilityFramesTests
    {
        public const string LabelPref = "ProjectB.UiReadabilityLabel";
        /// <summary>Optional language code for the pass ("ru", "uk"); empty = keep the current one.</summary>
        public const string LanguagePref = "ProjectB.UiReadabilityLanguage";
        /// <summary>Optional comma list of sizes ("800x450,907x510"); empty = every size.</summary>
        public const string SizesPref = "ProjectB.UiReadabilitySizes";
        /// <summary>Optional output root ("Screenshots/Sprint22/22_1f"); empty = <c>Screenshots/Sprint21/21_12</c>.</summary>
        public const string OutputPref = "ProjectB.UiReadabilityOutput";
        /// <summary>
        /// Optional screen set: "runtime" (22.1f) takes only the screens that show the run's time — the hub, the HUD at
        /// the start, mid-run and in the boss fight, the pause (mid-run and in the fight), Game Over (both tile variants)
        /// and the victory; "codex" (22.4b) takes only the reaction codex — the abilities screen and the codex in the menu,
        /// the codex in the pause at hero level 1 and at level 10 (pinned) at 7:30 with 30 % elemental protection, each
        /// at the top of the list and scrolled to its end; empty = every screen.
        /// </summary>
        public const string ScreensPref = "ProjectB.UiReadabilityScreens";
        private static bool runTimeOnly;
        private static bool codexOnly;
        private static bool achievementsOnly;
        private static bool hud229Only;
        private static bool retentionOnly;
        private static StringBuilder drawCallLog;
        private const float MinReadablePx = 10f;
        private const string Abilities = "Assets/_ScriptableObjects/Abilities/";
        private const string Cards = "Assets/_ScriptableObjects/Cards/";
        private const int Seed = 1900;

        private static readonly string[] SubmittedDrawCallCounters =
        {
            "SRP Batcher Draw Calls Count", "Standard Draw Calls Count", "Standard Instanced Draw Calls Count",
            "Standard Indirect Draw Calls Count", "BRG Draw Calls Count", "BRG Indirect Draw Calls Count",
            "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count"
        };

        private static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(800, 450), new Vector2Int(907, 510), new Vector2Int(1216, 684), new Vector2Int(1280, 720),
            new Vector2Int(1920, 1080), new Vector2Int(1080, 1920), new Vector2Int(1080, 2340), new Vector2Int(1080, 2520)
        };

        private static string outputDirectory;
        private static string logDirectory;
        /// <summary>Texts below <see cref="MinReadablePx"/> per size: hierarchy path (clone numbers dropped) → line.</summary>
        private static SortedDictionary<string, string> smallTexts;

        // Six sizes × two scenes take about four minutes; the default 180 s timeout stops it in portrait.
        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand"), Timeout(600000)]
        public IEnumerator CaptureAllScreens()
        {
            string label = EditorPrefs.GetString(LabelPref, "current");
            string outputRoot = EditorPrefs.GetString(OutputPref, "");
            outputDirectory = Path.Combine(outputRoot.Length > 0 ? outputRoot : Path.Combine("Screenshots", "Sprint21", "21_12"), label);
            string screens = EditorPrefs.GetString(ScreensPref, "");
            runTimeOnly = screens == "runtime";
            codexOnly = screens == "codex";
            achievementsOnly = screens == "achievements";
            hud229Only = screens == "hud229";
            retentionOnly = screens == "retention";
            drawCallLog = hud229Only ? new StringBuilder() : null;
            logDirectory = Path.Combine("Logs", "UiReadability", label);
            Directory.CreateDirectory(outputDirectory);
            Directory.CreateDirectory(logDirectory);

            if (!RootServices.TryResolve<SaveManager>(out var save))
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                Assert.That(RootServices.TryResolve(out save), Is.True);
            }

            using var saveIsolation = new BalanceBotSaveIsolationScope(save);
            RootServices.TryResolve<LocalizationService>(out var localization);
            SystemLanguage previousLanguage = localization != null ? localization.CurrentLanguage : SystemLanguage.English;
            string languageCode = EditorPrefs.GetString(LanguagePref, "");
            if (localization != null && LocalizationService.TryParseLanguageCode(languageCode, out SystemLanguage language))
                localization.SetLanguage(language, persist: false);
            RootServices.TryResolve<AudioManager>(out var audio);
            audio?.SetRequiresUserGestureForTesting(true);
            var randomState = UnityEngine.Random.state;
            var summary = new StringBuilder();
            try
            {
                string sizeFilter = EditorPrefs.GetString(SizesPref, "");
                foreach (Vector2Int size in Sizes)
                {
                    if (sizeFilter.Length > 0 && !sizeFilter.Contains($"{size.x}x{size.y}")) continue;
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";
                    smallTexts = new SortedDictionary<string, string>(StringComparer.Ordinal);

                    if (codexOnly)
                    {
                        yield return CaptureCodex(save, suffix);
                    }
                    else if (achievementsOnly)
                    {
                        yield return CaptureAchievements(save, suffix);
                    }
                    else if (hud229Only)
                    {
                        yield return CaptureHud229(save, suffix);
                    }
                    else if (retentionOnly)
                    {
                        yield return CaptureRetention(save, suffix);
                    }
                    else
                    {
                        if (!runTimeOnly) yield return CaptureMenuFtue(save, suffix);
                        yield return CaptureMenu(save, suffix);
                        yield return CaptureRun(save, suffix);
                        yield return CaptureVictory(save, suffix);
                    }

                    summary.AppendLine($"## {suffix}: {smallTexts.Count} texts below {MinReadablePx:0} px");
                    foreach (string line in smallTexts.Values) summary.AppendLine("  " + line);
                    summary.AppendLine();
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                localization?.SetLanguage(previousLanguage, persist: false);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                SelectGameViewSize(1080, 1920);
            }

            File.WriteAllText(Path.Combine(logDirectory, "summary.txt"), summary.ToString());
            if (drawCallLog != null && drawCallLog.Length > 0)
                File.WriteAllText(Path.Combine(logDirectory, "hud_draw_calls.txt"), drawCallLog.ToString());
            Debug.Log("[UiReadability] " + Path.Combine(logDirectory, "summary.txt") + "\n" + summary);
        }

        // ------------------------------------------------------------------ saves

        private static BalanceBotMetaProfile Profile(BalanceBotMetaTier tier)
        {
            var profile = ScriptableObject.CreateInstance<BalanceBotMetaProfile>();
            profile.tier = tier;
            profile.profileId = tier.ToString();
            return profile;
        }

        private static void PrepareSave(SaveManager save, BalanceBotMetaTier tier, bool menuFtuePending)
        {
            BalanceBotMetaProfile profile = Profile(tier);
            SaveData data = profile.BuildSaveData("knight");
            Object.Destroy(profile);
            if (menuFtuePending)
            {
                // Right after the first death: the hub points at the Constellation with "Upgrade your hero!".
                data.totalRuns = 1;
                data.ftueMenuFlowCompleted = false;
                data.ftueStarterCoinsGranted = false;
            }
            else
            {
                data.coins = 4321;
                data.bossShards = 37;
                // 22.1f: a time record of 8:00, so the goal card shows it and a death at ~7:30 is "almost" a record.
                data.bestRunSeconds = 480f;
                // 22.7: the best run that retention rewards scale with.
                data.bestRunCoins = 400;
            }
            save.ReplaceDataInMemory(data, saveToActiveStorage: true);
            save.SetTalentLevel("loot_start_level", 0, saveImmediately: false);
            // Keeps achievement popups out of the frames.
            foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                if (!string.IsNullOrEmpty(achievement.id) && !save.Data.completedAchievements.Contains(achievement.id))
                    save.Data.completedAchievements.Add(achievement.id);
        }

        // ------------------------------------------------------------------ menu

        private static IEnumerator LoadMenu(Action<MainMenuUI> found)
        {
            if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
            yield return SceneManager.LoadSceneAsync("MainMenu");
            MainMenuUI menu = null;
            for (int frame = 0; frame < 240 && menu == null; frame++)
            {
                menu = Object.FindAnyObjectByType<MainMenuUI>();
                yield return null;
            }
            Assert.That(menu, Is.Not.Null, "MainMenuUI");
            yield return WaitRealtime(2.0f);
            found(menu);
        }

        /// <summary>22.7: the hub and the retention windows only (<see cref="ScreensPref"/> = "retention").</summary>
        private static IEnumerator CaptureRetention(SaveManager save, string suffix)
        {
            PrepareSave(save, BalanceBotMetaTier.Mid, menuFtuePending: false);
            MainMenuUI menu = null;
            yield return LoadMenu(m => menu = m);
            yield return Capture($"menu_hub_{suffix}.png");
            yield return CaptureRetentionWindows(menu, suffix);

            var tree = Object.FindAnyObjectByType<ConstellationTreeUI>(FindObjectsInactive.Include);
            save.SetTalentLevel("loot_coins", Mathf.Max(1, save.GetTalentLevel("loot_coins")), saveImmediately: false);
            save.SetTalentLevel("loot_offline", 2, saveImmediately: false);
            save.SetTalentLevel("loot_quests", 1, saveImmediately: false);
            menu.OnConstellationClicked();
            yield return WaitRealtime(1.2f);
            tree.FocusNode("loot_offline");
            yield return WaitRealtime(1.0f);
            yield return Capture($"constellation_offline_{suffix}.png");
            tree.CloseDetail();
            tree.FocusNode("loot_quests");
            yield return WaitRealtime(1.0f);
            yield return Capture($"constellation_quests_{suffix}.png");
            tree.CloseDetail();
            menu.OnPlayClicked();
            yield return WaitRealtime(0.6f);
        }

        private static IEnumerator CaptureRetentionWindows(MainMenuUI menu, string suffix)
        {
            // Offline income: an absence of 1 h 25 min opens the window on the hub by itself.
            Assert.That(RootServices.TryResolve<OfflineIncomeService>(out var income), Is.True, "OfflineIncomeService");
            var offline = Object.FindAnyObjectByType<OfflineIncomePopupUI>(FindObjectsInactive.Include);
            income.DevSimulateAbsence(1.42f);
            yield return WaitRealtime(1.0f);
            Assert.That(offline.IsOpen, Is.True, "Offline income window");
            yield return Capture($"menu_offline_{suffix}.png");
            offline.Hide();
            yield return null;

            // Playtime gifts (22.7b): 12 minutes today, the first gift claimed, two open, the rest ahead.
            Assert.That(RootServices.TryResolve<PlaytimeGiftService>(out var gifts), Is.True, "PlaytimeGiftService");
            gifts.DevStartNextDay();
            gifts.DevAddMinutes(12f);
            gifts.Claim(0);
            menu.OnGiftsClicked();
            yield return WaitRealtime(0.6f);
            var giftsPopup = menu.FindMenuPopup<PlaytimeGiftsPopupUI>();
            Assert.That(giftsPopup != null && giftsPopup.IsOpen, Is.True, "Playtime gifts window");
            yield return Capture($"menu_gifts_{suffix}.png");
            giftsPopup.Hide();
            yield return null;

            // Lucky wheel (22.7c): the window with two tickets, then the result of a skipped spin with one left,
            // then without tickets (Spin disabled, the hint about tickets).
            Assert.That(RootServices.TryResolve<SaveManager>(out var save), Is.True, "SaveManager");
            save.Data.wheelTickets = 0;
            save.AddWheelTickets(2, saveImmediately: false);
            menu.OnWheelClicked();
            yield return WaitRealtime(0.6f);
            var wheel = menu.FindMenuPopup<LuckyWheelPopupUI>();
            Assert.That(wheel != null && wheel.IsOpen, Is.True, "Lucky wheel window");
            yield return Capture($"menu_wheel_{suffix}.png");
            wheel.OnSpinClicked();
            yield return WaitRealtime(0.4f);
            yield return Capture($"menu_wheel_spinning_{suffix}.png");
            wheel.OnSpinClicked(); // skip to the result
            yield return WaitRealtime(0.4f);
            yield return Capture($"menu_wheel_result_{suffix}.png");
            save.Data.wheelTickets = 0;
            wheel.Hide();
            yield return null;
            wheel.Show();
            yield return WaitRealtime(0.6f);
            yield return Capture($"menu_wheel_empty_{suffix}.png");
            wheel.Hide();
            yield return null;

            // Endless quests (22.7d): two claimed, enemies on the way, minutes done and waiting for the claim, and a
            // one-run quest with its "In one run" caption.
            save.Data.quests.Clear();
            save.Data.quests.Add(new QuestSlotData { id = "kill_enemies", target = 330, progress = 214 });
            save.Data.quests.Add(new QuestSlotData { id = "survive_minutes", target = 660, progress = 660 });
            save.Data.quests.Add(new QuestSlotData { id = "hero_level", target = 11, progress = 9 });
            save.Data.questsCompleted = 2;
            menu.OnQuestsClicked();
            yield return WaitRealtime(0.6f);
            var questsPopup = menu.FindMenuPopup<QuestsPopupUI>();
            Assert.That(questsPopup != null && questsPopup.IsOpen, Is.True, "Quests window");
            yield return Capture($"menu_quests_{suffix}.png");
            questsPopup.Hide();
            yield return null;
        }

        private static IEnumerator CaptureMenuFtue(SaveManager save, string suffix)
        {
            PrepareSave(save, BalanceBotMetaTier.Fresh, menuFtuePending: true);
            MainMenuUI menu = null;
            yield return LoadMenu(m => menu = m);
            yield return Capture($"menu_ftue_hub_{suffix}.png");

            var settings = MenuSettings(menu);
            menu.OnSettingsClicked();
            yield return WaitRealtime(0.6f);
            Assert.That(settings.IsOpen, Is.True, "Settings");
            yield return Capture($"menu_ftue_settings_{suffix}.png");
            settings.Hide();
            yield return null;
        }

        private static IEnumerator CaptureMenu(SaveManager save, string suffix)
        {
            PrepareSave(save, BalanceBotMetaTier.Mid, menuFtuePending: false);
            MainMenuUI menu = null;
            yield return LoadMenu(m => menu = m);
            yield return Capture($"menu_hub_{suffix}.png");
            if (runTimeOnly) yield break;

            var settings = MenuSettings(menu);
            menu.OnSettingsClicked();
            yield return WaitRealtime(0.6f);
            Assert.That(settings.IsOpen, Is.True, "Settings");
            yield return Capture($"menu_settings_{suffix}.png");
            settings.Hide();
            yield return null;

            yield return CaptureRetentionWindows(menu, suffix);

            var tree = Object.FindAnyObjectByType<ConstellationTreeUI>(FindObjectsInactive.Include);
            menu.OnConstellationClicked();
            yield return WaitRealtime(1.2f);
            Assert.That(tree.IsOpen, Is.True, "Constellation");
            yield return Capture($"constellation_{suffix}.png");
            tree.FocusNode("def_armor");
            yield return WaitRealtime(1.0f);
            yield return Capture($"constellation_detail_{suffix}.png");
            tree.CloseDetail();
            tree.ShowBonuses();
            yield return WaitRealtime(0.6f);
            yield return Capture($"constellation_bonuses_{suffix}.png");
            tree.HideBonuses();
            yield return null;

            var abilities = Object.FindAnyObjectByType<AbilitiesScreenUI>(FindObjectsInactive.Include);
            menu.OnAbilitiesClicked();
            yield return WaitRealtime(1.0f);
            yield return Capture($"menu_abilities_{suffix}.png");
            abilities.OpenReactionCodex();
            yield return WaitRealtime(0.5f);
            yield return Capture($"menu_codex_{suffix}.png");
            abilities.TryCloseReactionCodex();
            yield return null;

            menu.OnAchievementsClicked();
            yield return WaitRealtime(1.0f);
            yield return Capture($"menu_achievements_{suffix}.png");
            menu.OnPlayClicked();
            yield return WaitRealtime(0.5f);
        }

        private static IEnumerator CaptureAchievements(SaveManager save, string suffix)
        {
            BalanceBotMetaProfile profile = Profile(BalanceBotMetaTier.Mid);
            SaveData data = profile.BuildSaveData("knight");
            Object.Destroy(profile);
            data.coins = 4321;
            data.bossShards = 37;
            data.totalRuns = 5;
            data.ftueMenuFlowCompleted = true;
            data.bestRunSeconds = 492f; // 08:12 -> goal card points to 10:00 (Vampiric Fang)
            data.completedAchievements.Clear();
            data.completedAchievements.Add("reach_wave_5");
            data.completedAchievements.Add("reach_wave_10");
            data.completedAchievements.Add("reach_wave_20");
            data.achievementProgress["no_damage_5_waves"] = 45;
            data.achievementProgress["no_damage_15_waves"] = 45;
            data.achievementProgress["all_heroes_w15"] = 1;
            data.achievementProgress["all_wave_events"] = 1;
            data.achievementProgress["minimalist_w15"] = 180;
            data.achievementProgress["knight_w30"] = 492;
            save.ReplaceDataInMemory(data, saveToActiveStorage: true);

            MainMenuUI menu = null;
            yield return LoadMenu(m => menu = m);
            yield return Capture($"menu_hub_goal_{suffix}.png");

            menu.OnAchievementsClicked();
            yield return WaitRealtime(1.0f);
            var achScreen = Object.FindAnyObjectByType<AchievementScreenUI>(FindObjectsInactive.Include);
            Assert.That(achScreen, Is.Not.Null, "AchievementScreenUI");
            yield return Capture($"menu_achievements_all_{suffix}.png");

            achScreen.SetCategoryFilter(AchievementCategory.Progress);
            yield return WaitRealtime(0.5f);
            yield return Capture($"menu_achievements_progress_{suffix}.png");

            achScreen.SetCategoryFilter(AchievementCategory.Challenge);
            yield return WaitRealtime(0.5f);
            yield return Capture($"menu_achievements_challenge_{suffix}.png");

            achScreen.SetCategoryFilter(AchievementCategory.Bosses);
            yield return WaitRealtime(0.5f);
            yield return Capture($"menu_achievements_bosses_{suffix}.png");

            menu.OnPlayClicked();
            yield return WaitRealtime(0.4f);

            // Show locked Mage (6:00 unlock requirement, 3:36 / 6:00 progress) if HeroSelectionUI is present.
            SaveData lockedData = save.Data;
            lockedData.bestRunSeconds = 216f;
            lockedData.completedAchievements.Remove("reach_wave_20");
            lockedData.unlockedHeroIds.Remove("mage");
            save.ReplaceDataInMemory(lockedData, saveToActiveStorage: true);
            var heroUi = Object.FindAnyObjectByType<HeroSelectionUI>(FindObjectsInactive.Include);
            if (heroUi != null)
            {
                heroUi.SelectNext();
                yield return WaitRealtime(0.4f);
                yield return Capture($"menu_hub_mage_locked_{suffix}.png");
            }
        }

        // ------------------------------------------------------------------ run

        private static IEnumerator CaptureRun(SaveManager save, string suffix)
        {
            PrepareSave(save, BalanceBotMetaTier.Full, menuFtuePending: false);
            UnityEngine.Random.InitState(Seed);
            ArenaGenerator.SetNextRunSeedOverride(Seed);
            if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
            yield return SceneManager.LoadSceneAsync("Gameplay");
            var game = Object.FindAnyObjectByType<GameManager>();
            for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var stats = scope.Container.Resolve<RunStatistics>();
            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            var fireball = Load<AbilityData>(Abilities + "FireballData.asset");
            foreach (string asset in new[] { "FireballData", "ChainLightningData", "RainCloudData", "IceAuraData", "IronSkinData" })
            {
                AbilityData data = Load<AbilityData>(Abilities + asset + ".asset");
                if (heroAbilities.GetActiveAbilityById(data.id) == null) heroAbilities.AddAbility(data);
            }
            // A few seconds of a live fight: run timer, bar to the boss, combo, coins and kills on the HUD.
            yield return WaitRealtime(6f);
            yield return Capture($"run_hud_{suffix}.png");

            // Mid-run (22.1f): past the first mini-boss mark, half-way to the boss.
            var clock = scope.Container.Resolve<RunClock>();
            clock.JumpTo(450f);
            yield return WaitRealtime(3f);
            yield return Capture($"run_hud_mid_{suffix}.png");

            var pause = Object.FindAnyObjectByType<PauseMenuUI>(FindObjectsInactive.Include);
            if (runTimeOnly)
            {
                pause.OnPauseClicked();
                yield return WaitRealtime(0.6f);
                Assert.That(pause.IsPanelOpen, Is.True);
                yield return Capture($"run_pause_{suffix}.png");
                pause.OnResumeClicked();
                yield return WaitRealtime(0.4f);
                yield return CaptureGameOver(game, stats, hero, suffix);
                yield break;
            }

            // Achievement strip (compact in landscape): shown through the popup's own queue.
            var achievementPopup = Object.FindAnyObjectByType<AchievementPopupUI>();
            AchievementData shown = null;
            foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                if (achievement.id == "reach_wave_10") shown = achievement;
            if (achievementPopup != null && shown != null)
            {
                typeof(AchievementPopupUI).GetMethod("EnqueuePopup", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(achievementPopup, new object[] { shown });
                yield return WaitRealtime(0.8f);
                yield return Capture($"run_achievement_{suffix}.png");
                yield return WaitRealtime(3.2f);
            }

            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            cardUI.ShowCards(new List<CardData>
            {
                Load<CardData>(Cards + "TarFlaskCard.asset"),
                Load<CardData>(Cards + "GlacialShatterCard.asset"),
                Load<CardData>(Cards + "FireballMod_Damage.asset"),
            }, _ => { });
            yield return WaitRealtime(1.0f);
            yield return Capture($"run_levelup_{suffix}.png");
            cardUI.Hide();
            game.ResumeFromLevelUp();
            yield return WaitRealtime(0.3f);

            pause.OnPauseClicked();
            yield return WaitRealtime(0.6f);
            Assert.That(pause.IsPanelOpen, Is.True);
            yield return Capture($"run_pause_{suffix}.png");

            pause.OnSettingsClicked();
            yield return WaitRealtime(0.5f);
            yield return Capture($"run_pause_settings_{suffix}.png");
            var settings = Object.FindAnyObjectByType<SettingsPopupUI>(FindObjectsInactive.Include);
            if (settings != null && settings.IsOpen) settings.Hide();
            yield return WaitRealtime(0.2f);

            pause.OnReactionsClicked();
            yield return WaitRealtime(0.4f);
            yield return Capture($"run_codex_{suffix}.png");
            pause.HandlePauseOrBackInput();
            yield return WaitRealtime(0.2f);

            MethodInfo showCard = typeof(PauseMenuUI).GetMethod("ShowAbilityCard", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(AbilityData), typeof(UnityEngine.UI.Selectable) }, null);
            Assert.That(showCard, Is.Not.Null, "PauseMenuUI.ShowAbilityCard");
            showCard.Invoke(pause, new object[] { fireball, null });
            yield return WaitRealtime(0.5f);
            yield return Capture($"run_popup_{suffix}.png");
            var popup = Object.FindAnyObjectByType<AbilityCardPopup>();
            if (popup != null) popup.Hide();
            yield return WaitRealtime(0.2f);

            pause.OnQuitToMenuClicked();
            yield return WaitRealtime(0.4f);
            yield return Capture($"run_quit_confirm_{suffix}.png");
            pause.OnCancelQuitClicked();
            yield return WaitRealtime(0.2f);
            pause.OnResumeClicked();
            yield return WaitRealtime(0.4f);
            yield return CaptureGameOver(game, stats, hero, suffix);
        }

        private static IEnumerator CaptureGameOver(GameManager game, RunStatistics stats, HeroHealth hero, string suffix)
        {
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Explosion), 48200);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Wildfire), 31400);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.ThermalShock), 22800);
            stats.RecordDamage(StatusDamageIds.Burning, 15200);
            for (int i = 0; i < 12; i++) stats.AddReaction(ReactionId.Explosion);
            hero.SetGodMode(false);
            hero.DebugKill("frames");
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!game.IsGameOverPresented && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(game.IsGameOverPresented, Is.True, "Game Over panel");
            yield return WaitRealtime(3.5f);
            yield return Capture($"run_gameover_{suffix}.png");

            // 22.1f variant B: the run time stays in the middle tile and the line under the title hides.
            var gameOver = Object.FindAnyObjectByType<GameOverUI>();
            FieldInfo inTile = typeof(GameOverUI).GetField("runTimeInTile", BindingFlags.Instance | BindingFlags.NonPublic);
            if (gameOver != null && inTile != null)
            {
                inTile.SetValue(gameOver, true);
                gameOver.Show(stats.CoinsEarned, RunOutcome.Death);
                yield return WaitRealtime(3.5f);
                yield return Capture($"run_gameover_tile_{suffix}.png");
                inTile.SetValue(gameOver, false);
            }
        }

        // ------------------------------------------------------------------ reaction codex (22.4b)

        /// <summary>
        /// 22.4b: the reaction codex in the menu (numbers of hero level 1 at 0:00) and in the pause at hero level 1 and at
        /// level 10 (pinned) at 7:30 with 30 % elemental protection, each at the top of the list and scrolled to its end.
        /// </summary>
        private static IEnumerator CaptureCodex(SaveManager save, string suffix)
        {
            PrepareSave(save, BalanceBotMetaTier.Fresh, menuFtuePending: false);
            MainMenuUI menu = null;
            yield return LoadMenu(m => menu = m);
            var abilities = Object.FindAnyObjectByType<AbilitiesScreenUI>(FindObjectsInactive.Include);
            menu.OnAbilitiesClicked();
            yield return WaitRealtime(1.0f);
            yield return Capture($"menu_abilities_{suffix}.png");
            abilities.OpenReactionCodex();
            yield return WaitRealtime(0.5f);
            yield return CaptureCodexPages(abilities.ReactionCodex, $"menu_codex_{suffix}");
            abilities.TryCloseReactionCodex();
            yield return null;

            UnityEngine.Random.InitState(Seed);
            ArenaGenerator.SetNextRunSeedOverride(Seed);
            if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
            yield return SceneManager.LoadSceneAsync("Gameplay");
            var game = Object.FindAnyObjectByType<GameManager>();
            for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
            Object.FindAnyObjectByType<HeroHealth>().SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var pause = Object.FindAnyObjectByType<PauseMenuUI>(FindObjectsInactive.Include);
            yield return WaitRealtime(2f);

            yield return CaptureRunCodex(pause, $"run_codex_lv1_{suffix}");

            var power = scope.Container.Resolve<ElementPower>();
            var stats = scope.Container.Resolve<HeroRuntimeStats>();
            power.PinHeroLevel(10);
            stats.SetElementalProtection(0.3f);
            scope.Container.Resolve<RunClock>().JumpTo(450f);
            yield return WaitRealtime(1f);
            yield return CaptureRunCodex(pause, $"run_codex_lv10_{suffix}");
            power.PinHeroLevel(0);
            stats.SetElementalProtection(0f);
        }

        private static IEnumerator CaptureRunCodex(PauseMenuUI pause, string name)
        {
            pause.OnPauseClicked();
            yield return WaitRealtime(0.6f);
            Assert.That(pause.IsPanelOpen, Is.True);
            pause.OnReactionsClicked();
            yield return WaitRealtime(0.4f);
            yield return CaptureCodexPages(pause.ReactionCodex, name);
            pause.HandlePauseOrBackInput();
            yield return WaitRealtime(0.2f);
            pause.OnResumeClicked();
            yield return WaitRealtime(0.4f);
        }

        private static IEnumerator CaptureCodexPages(ReactionCodexUI codex, string name)
        {
            Assert.That(codex != null && codex.IsOpen, Is.True, name);
            yield return Capture(name + "_top.png");
            if (!codex.IsScrollable) yield break;
            codex.Card.GetComponent<UnityEngine.UI.ScrollRect>().verticalNormalizedPosition = 0f;
            yield return WaitRealtime(0.3f);
            yield return Capture(name + "_end.png");
        }

        /// <summary>
        /// 22.1e: the map's boss killed at 15:00 — the victory beat (the arena empties, slow motion) and the victory screen.
        /// </summary>
        private static IEnumerator CaptureVictory(SaveManager save, string suffix)
        {
            PrepareSave(save, BalanceBotMetaTier.Full, menuFtuePending: false);
            UnityEngine.Random.InitState(Seed);
            ArenaGenerator.SetNextRunSeedOverride(Seed);
            if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
            yield return SceneManager.LoadSceneAsync("Gameplay");
            var game = Object.FindAnyObjectByType<GameManager>();
            for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var stats = scope.Container.Resolve<RunStatistics>();
            var clock = scope.Container.Resolve<RunClock>();
            var director = scope.Container.Resolve<MapBossDirector>();
            var waves = scope.Container.Resolve<EnemySpawner>();
            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            foreach (string asset in new[] { "FireballData", "ChainLightningData", "IceAuraData" })
            {
                AbilityData data = Load<AbilityData>(Abilities + asset + ".asset");
                if (heroAbilities.GetActiveAbilityById(data.id) == null) heroAbilities.AddAbility(data);
            }
            yield return WaitRealtime(3f);

            clock.JumpTo(director.BossSeconds);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (director.ActiveBoss == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(director.ActiveBoss, Is.Not.Null, "the map's boss at its moment");
            yield return WaitRealtime(6f); // the intro, and a bit of a fight with the horde around
            yield return Capture($"run_boss_hud_{suffix}.png");

            var pause = Object.FindAnyObjectByType<PauseMenuUI>(FindObjectsInactive.Include);
            pause.OnPauseClicked();
            yield return WaitRealtime(0.6f);
            yield return Capture($"run_boss_pause_{suffix}.png");
            pause.OnResumeClicked();
            yield return WaitRealtime(0.4f);

            stats.AddCoin(1800);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Explosion), 48200);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.ThermalShock), 22800);
            EnemyBase boss = director.ActiveBoss;
            boss.TakeDamage(boss.CurrentHp + 100000, isCrit: false);
            Assert.That(boss.IsDead, Is.True, "the boss dies from the hit");
            deadline = Time.realtimeSinceStartup + 2f;
            while (!game.IsVictory && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(game.IsVictory, Is.True, "killing the map's boss wins the run");
            Assert.That(waves.Registry.Count, Is.Zero, "the arena empties at the victory");
            Assert.That(stats.VictoryBonusCoins, Is.GreaterThan(0), "the victory reward");
            yield return WaitRealtime(0.9f);
            yield return Capture($"run_victory_beat_{suffix}.png");

            deadline = Time.realtimeSinceStartup + 10f;
            while (!game.IsGameOverPresented && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(game.IsGameOverPresented, Is.True, "victory screen");
            yield return WaitRealtime(3.5f);
            yield return Capture($"run_victory_{suffix}.png");
        }

        // ------------------------------------------------------------------ 22.9 run HUD frames & draw calls

        private static IEnumerator CaptureHud229(SaveManager save, string suffix)
        {
            // Mid-run (7:30): LV 12, XP fill ~65%, combo x35 (+15% XP & COINS), Reaction toast + North shrine compass (bugs 17 & 18).
            PrepareSave(save, BalanceBotMetaTier.Full, menuFtuePending: false);
            UnityEngine.Random.InitState(Seed);
            ArenaGenerator.SetNextRunSeedOverride(Seed);
            if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
            yield return SceneManager.LoadSceneAsync("Gameplay");
            var game = Object.FindAnyObjectByType<GameManager>();
            for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var clock = scope.Container.Resolve<RunClock>();
            var director = scope.Container.Resolve<MapBossDirector>();
            var comboTracker = scope.Container.Resolve<RunComboTracker>();
            var eventBus = scope.Container.Resolve<GameEventBus>();
            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            foreach (string asset in new[] { "FireballData", "ChainLightningData", "RainCloudData", "IceAuraData", "IronSkinData" })
            {
                AbilityData data = Load<AbilityData>(Abilities + asset + ".asset");
                if (heroAbilities.GetActiveAbilityById(data.id) == null) heroAbilities.AddAbility(data);
            }

            clock.JumpTo(450f);
            yield return WaitRealtime(0.5f);

            var xpBar = Object.FindAnyObjectByType<XpBarUI>();
            if (xpBar != null)
            {
                typeof(XpBarUI).GetMethod("UpdateLevelText", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(xpBar, new object[] { 12 });
                typeof(XpBarUI).GetMethod("UpdateXpBar", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(xpBar, new object[] { 65, 100 });
            }

            yield return WaitRealtime(2f);
            while (comboTracker.CurrentCombo < 35) comboTracker.RegisterKill();
            yield return null;

            yield return MeasureHudDrawCalls(suffix);

            if (comboTracker.CurrentCombo < 35) while (comboTracker.CurrentCombo < 35) comboTracker.RegisterKill();
            else comboTracker.RegisterKill();

            eventBus.Publish(new ReactionDiscoveredEvent(ReactionId.ThermalShock, 1));
            var northPoi = new GameObject("CompassNorthPoi");
            northPoi.transform.position = hero.transform.position + new Vector3(0f, 0f, 30f);
            SecretCompassIndicatorUI.RegisterDynamicPoi(northPoi.transform, CompassPoiType.ChallengeShrine, 80f);
            yield return WaitRealtime(0.45f);
            yield return Capture($"run_hud_mid_{suffix}.png");
            SecretCompassIndicatorUI.UnregisterDynamicPoi(northPoi.transform);

            // Boss fight frame: BossHealthBar + DamageSummary + Combo + North shrine compass.
            clock.JumpTo(director.BossSeconds);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (director.ActiveBoss == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(director.ActiveBoss, Is.Not.Null, "the map's boss at its moment");
            yield return WaitRealtime(4.5f);

            int hit = Mathf.Max(500, director.ActiveBoss.MaxHp / 4);
            director.ActiveBoss.TakeDamage(hit, isCrit: false);
            while (comboTracker.CurrentCombo < 20) comboTracker.RegisterKill();
            comboTracker.RegisterKill();
            northPoi.transform.position = hero.transform.position + new Vector3(0f, 0f, 30f);
            SecretCompassIndicatorUI.RegisterDynamicPoi(northPoi.transform, CompassPoiType.ChallengeShrine, 80f);
            yield return WaitRealtime(0.35f);
            yield return Capture($"run_boss_hud_{suffix}.png");
            SecretCompassIndicatorUI.UnregisterDynamicPoi(northPoi.transform);
            Object.Destroy(northPoi);

            // First run (FTUE): controls hint at bottom + HUD at top.
            SaveData ftueData = save.Data;
            ftueData.totalRuns = 0;
            ftueData.ftueMenuFlowCompleted = false;
            save.ReplaceDataInMemory(ftueData, saveToActiveStorage: false);
            UnityEngine.Random.InitState(Seed);
            ArenaGenerator.SetNextRunSeedOverride(Seed);
            if (RootServices.TryResolve<RunLaunchContext>(out var ftueLaunch)) ftueLaunch.SetNormal();
            yield return SceneManager.LoadSceneAsync("Gameplay");
            game = Object.FindAnyObjectByType<GameManager>();
            for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
            Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
            Object.FindAnyObjectByType<HeroHealth>().SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            yield return WaitRealtime(1.2f);
            yield return Capture($"run_ftue_{suffix}.png");
        }

        private static IEnumerator MeasureHudDrawCalls(string suffix)
        {
            GameObject hudObj = GameObject.Find("SafeAreaHUD");
            if (hudObj == null) yield break;

            Canvas[] hudCanvases = hudObj.GetComponentsInChildren<Canvas>(true);
            bool[] prevEnabled = new bool[hudCanvases.Length];
            for (int i = 0; i < hudCanvases.Length; i++) prevEnabled[i] = hudCanvases[i].enabled;

            float prevScale = Time.timeScale;
            Time.timeScale = 0f;
            yield return WaitFrames(3);

            var drawRecorders = new ProfilerRecorder[SubmittedDrawCallCounters.Length];
            for (int i = 0; i < SubmittedDrawCallCounters.Length; i++)
                drawRecorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, SubmittedDrawCallCounters[i], 16);
            var setPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 16);

            try
            {
                const int sampleFrames = 10;
                double drawsOn = 0, setPassOn = 0;
                yield return WaitFrames(2);
                for (int f = 0; f < sampleFrames; f++)
                {
                    yield return new WaitForEndOfFrame();
                    drawsOn += SumRecorders(drawRecorders);
                    setPassOn += setPassRecorder.Valid ? setPassRecorder.LastValue : 0;
                }

                for (int i = 0; i < hudCanvases.Length; i++) hudCanvases[i].enabled = false;
                yield return WaitFrames(2);
                double drawsOff = 0, setPassOff = 0;
                for (int f = 0; f < sampleFrames; f++)
                {
                    yield return new WaitForEndOfFrame();
                    drawsOff += SumRecorders(drawRecorders);
                    setPassOff += setPassRecorder.Valid ? setPassRecorder.LastValue : 0;
                }

                for (int i = 0; i < hudCanvases.Length; i++) hudCanvases[i].enabled = prevEnabled[i];
                yield return WaitFrames(1);

                double hudDraws = (drawsOn - drawsOff) / sampleFrames;
                double hudSetPass = (setPassOn - setPassOff) / sampleFrames;
                int activeNested = 0;
                for (int i = 0; i < hudCanvases.Length; i++)
                    if (prevEnabled[i] && hudCanvases[i].gameObject.activeInHierarchy) activeNested++;

                string line = $"{suffix}: submittedDrawCalls={hudDraws:0.##} (on={drawsOn / sampleFrames:0.##}, off={drawsOff / sampleFrames:0.##}), "
                    + $"setPass={hudSetPass:0.##}, activeHudCanvases={activeNested}";
                drawCallLog?.AppendLine(line);
                Debug.Log("[UiReadability][HUD DrawCalls] " + line);
            }
            finally
            {
                Time.timeScale = prevScale;
                for (int i = 0; i < hudCanvases.Length; i++)
                    if (hudCanvases[i] != null) hudCanvases[i].enabled = prevEnabled[i];
                for (int i = 0; i < drawRecorders.Length; i++)
                    if (drawRecorders[i].Valid) drawRecorders[i].Dispose();
                if (setPassRecorder.Valid) setPassRecorder.Dispose();
            }
        }

        private static long SumRecorders(ProfilerRecorder[] recorders)
        {
            long sum = 0;
            for (int i = 0; i < recorders.Length; i++)
                if (recorders[i].Valid) sum += recorders[i].LastValue;
            return sum;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The attract-mode fight behind the menu brings its own pause settings, so the menu's one goes by field.</summary>
        private static SettingsPopupUI MenuSettings(MainMenuUI menu)
        {
            FieldInfo field = typeof(MainMenuUI).GetField("settingsPopupUI", BindingFlags.Instance | BindingFlags.NonPublic);
            var settings = field?.GetValue(menu) as SettingsPopupUI;
            Assert.That(settings, Is.Not.Null, "MainMenuUI.settingsPopupUI");
            return settings;
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        /// <summary>The Editor assembly is not referenced by play mode tests, so the Game view helper goes by name.</summary>
        private static bool SelectGameViewSize(int width, int height)
        {
            Type presets = Type.GetType("ProjectB.EditorScripts.GameViewPresets, ProjectB.Editor");
            MethodInfo select = presets?.GetMethod("SelectSize", BindingFlags.Public | BindingFlags.Static);
            return select != null && (bool)select.Invoke(null, new object[] { width, height });
        }

        private static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        private static IEnumerator WaitRealtime(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static IEnumerator Capture(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(outputDirectory, fileName), texture.EncodeToPNG());
            Object.Destroy(texture);
            LogTexts(fileName);
        }

        private static readonly Regex SizeTag = new Regex(@"<size=(\d+)%>", RegexOptions.CultureInvariant);
        private static readonly Regex Tags = new Regex("<[^>]+>", RegexOptions.CultureInvariant);
        private static readonly Regex CloneIndex = new Regex(@"\(Clone\)|_\d+\b|\(\d+\)", RegexOptions.CultureInvariant);

        /// <summary>
        /// Every visible screen-space text of the frame in physical pixels (font size × canvas scale; a &lt;size=N%&gt;
        /// part counts at its own size), smallest first, in <c>&lt;frame&gt;.txt</c>. Texts below the bar also go to the
        /// size summary, one line per element (clones folded).
        /// </summary>
        private static void LogTexts(string frame)
        {
            var sizes = new List<(float px, string line, string key)>();
            foreach (TMP_Text text in Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text) || text.canvas == null) continue;
                Canvas root = text.canvas.rootCanvas;
                if (root.renderMode == RenderMode.WorldSpace || text.canvasRenderer.cull) continue;
                if (text.color.a * text.canvasRenderer.GetInheritedAlpha() < 0.05f) continue;
                if (!IsOnScreen(text.rectTransform)) continue;
                float factor = 1f;
                foreach (Match m in SizeTag.Matches(text.text)) factor = Mathf.Min(factor, int.Parse(m.Groups[1].Value) / 100f);
                // Parent scale counts too: the Constellation map zoom and pop-in animations shrink the glyphs.
                float rootScale = Mathf.Abs(root.transform.lossyScale.y);
                float localScale = rootScale > 1e-5f ? Mathf.Abs(text.transform.lossyScale.y) / rootScale : 1f;
                float px = text.fontSize * root.scaleFactor * localScale * factor;
                string sample = Tags.Replace(text.text, "").Replace('\n', ' ');
                if (sample.Length > 40) sample = sample.Substring(0, 40);
                string path = HierarchyPath(text.transform);
                sizes.Add((px, $"{px:0.0}px size {text.fontSize * factor:0.#} ×{root.scaleFactor * localScale:0.###} {path} '{sample}'",
                    CloneIndex.Replace(path, "")));
            }
            sizes.Sort((a, b) => a.px.CompareTo(b.px));

            var all = new StringBuilder();
            foreach (var entry in sizes)
            {
                all.AppendLine(entry.line);
                if (entry.px < MinReadablePx - 0.05f && !smallTexts.ContainsKey(entry.key))
                    smallTexts[entry.key] = $"{entry.line}  [{frame}]";
            }
            File.WriteAllText(Path.Combine(logDirectory, Path.ChangeExtension(frame, ".txt")), all.ToString());
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        /// <summary>Texts scrolled out of a viewport or parked off screen are not part of the frame.</summary>
        private static bool IsOnScreen(RectTransform rect)
        {
            rect.GetWorldCorners(Corners);
            Canvas canvas = rect.GetComponentInParent<Canvas>()?.rootCanvas;
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, Corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(cam, Corners[2]);
            if (max.x < 0f || max.y < 0f || min.x > Screen.width || min.y > Screen.height) return false;
            var mask = rect.GetComponentInParent<UnityEngine.UI.RectMask2D>();
            if (mask == null) return true;
            mask.rectTransform.GetWorldCorners(Corners);
            Vector2 maskMin = RectTransformUtility.WorldToScreenPoint(cam, Corners[0]);
            Vector2 maskMax = RectTransformUtility.WorldToScreenPoint(cam, Corners[2]);
            return max.x > maskMin.x && max.y > maskMin.y && min.x < maskMax.x && min.y < maskMax.y;
        }

        private static string HierarchyPath(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null && p.parent != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }
    }
}
#endif
