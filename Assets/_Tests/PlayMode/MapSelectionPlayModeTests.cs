#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    public class MapSelectionPlayModeTests
    {
        private const string FramesDirectoryPref = "ProjectB.MapSelectionFramesDirectory";

        [UnityTest]
        public IEnumerator MapCardFitsInAllLanguagesSizesAndStates()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(RootServices.TryResolve<SaveManager>(out var save), Is.True);
            Assert.That(RootServices.TryResolve<MapCatalog>(out var catalog), Is.True);
            Assert.That(RootServices.TryResolve<MapSelectionService>(out var selection), Is.True);
            Assert.That(RootServices.TryResolve<LocalizationService>(out var localization), Is.True);
            using var isolation = new BalanceBotSaveIsolationScope(save);
            var authored = catalog.maps.ToArray();
            Assert.That(authored.Length, Is.EqualTo(4));
            var stagedMaps = authored.Select(map => Object.Instantiate(map)).ToArray();
            var originalLanguage = localization.CurrentLanguage;
            string frames = EditorPrefs.GetString(FramesDirectoryPref, "");
            if (frames.Length > 0) Directory.CreateDirectory(frames);

            try
            {
                save.ReplaceDataInMemory(CreateSave(), saveToActiveStorage: false);
                yield return new WaitForSecondsRealtime(1f);
                var menu = Object.FindAnyObjectByType<MainMenuUI>();
                var card = Object.FindAnyObjectByType<MapSelectionUI>();
                var hero = Object.FindAnyObjectByType<HeroSelectionUI>();
                Assert.That(menu.IsHubVisible && card != null && hero != null, Is.True);

                foreach (var (width, height) in new[] { (800, 450), (907, 510), (1080, 1920) })
                {
                    Assert.That(SelectGameViewSize(width, height), Is.True);
                    for (int frame = 0; frame < 8; frame++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)));

                    foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
                    {
                        localization.SetLanguage(language, persist: false);
                        if (frames.Length > 0 && language != SystemLanguage.Ukrainian)
                        {
                            Array.Copy(authored, catalog.maps, authored.Length);
                            SaveData screenshotSave = CreateSave();
                            screenshotSave.mapBestRunSeconds[authored[0].id] = 492f;
                            save.ReplaceDataInMemory(screenshotSave, saveToActiveStorage: false);
                            string suffix = $"{LocalizationService.GetLanguageCode(language)}_{width}x{height}";
                            Assert.That(menu.PlayButton.interactable, Is.True);
                            yield return Capture(frames, "forest_playable_" + suffix);

                            card.NextButton.onClick.Invoke();
                            Assert.That(selection.SelectedMap, Is.SameAs(authored[1]));
                            Assert.That(menu.PlayButton.interactable, Is.False);
                            yield return Capture(frames, "swamp_locked_" + suffix);

                            selection.RecordRun(authored[0], 920f, RunOutcome.Victory);
                            Assert.That(menu.PlayButton.interactable, Is.True);
                            yield return Capture(frames, "swamp_playable_" + suffix);
                        }

                        Array.Copy(stagedMaps, catalog.maps, authored.Length);
                        for (int i = 0; i < stagedMaps.Length; i++)
                        {
                            var map = stagedMaps[i];
                            foreach (MapAvailability state in Enum.GetValues(typeof(MapAvailability)))
                            {
                                map.prerequisite = state == MapAvailability.Locked ? stagedMaps[(i + 1) % stagedMaps.Length] : null;
                                map.unlockRequirementKey = string.IsNullOrEmpty(authored[i].unlockRequirementKey)
                                    ? authored[1].unlockRequirementKey : authored[i].unlockRequirementKey;
                                map.runSchedule = state == MapAvailability.Playable ? authored[0].runSchedule : null;
                                map.inGame = state == MapAvailability.Playable;
                                save.ReplaceDataInMemory(CreateSave(), saveToActiveStorage: false);
                                selection.Select(map);
                                Canvas.ForceUpdateCanvases();

                                string context = $"{map.id} {state} {language} {width}x{height}";
                                Assert.That(selection.GetAvailability(map), Is.EqualTo(state), context);
                                Assert.That(selection.SelectedMap, Is.SameAs(map), context);
                                Assert.That(menu.PlayButton.interactable, Is.EqualTo(state == MapAvailability.Playable), context);
                                Assert.That(card.GetComponentsInChildren<TMP_Text>()[0].text, Is.EqualTo(localization.Get(map.nameKey)), context);
                                string expectedStatus = state switch
                                {
                                    MapAvailability.Locked => localization.Get(map.unlockRequirementKey),
                                    MapAvailability.ComingSoon => localization.Get("ui.map.coming_soon"),
                                    _ => localization.Format("ui.map.record", "00:00")
                                };
                                Assert.That(card.GetComponentsInChildren<TMP_Text>()[1].text, Is.EqualTo(expectedStatus), context);
                                CheckLayout(card, (RectTransform)hero.transform, context);
                            }
                        }
                    }
                }
            }
            finally
            {
                Array.Copy(authored, catalog.maps, authored.Length);
                foreach (var map in stagedMaps) Object.Destroy(map);
                localization.SetLanguage(originalLanguage, persist: false);
                SelectGameViewSize(1080, 1920);
            }
        }

        [UnityTest]
        public IEnumerator TheHubStartsForestAndItsGolemVictoryUpdatesOnlyThatMapsRecord()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(RootServices.TryResolve<SaveManager>(out var save), Is.True);
            Assert.That(RootServices.TryResolve<MapSelectionService>(out var selection), Is.True);
            using var isolation = new BalanceBotSaveIsolationScope(save);
            save.ReplaceDataInMemory(CreateSave(), saveToActiveStorage: false);
            yield return new WaitForSecondsRealtime(1f);
            var menu = Object.FindAnyObjectByType<MainMenuUI>();
            var card = Object.FindAnyObjectByType<MapSelectionUI>();
            MapData forest = selection.Maps[0];
            MapData swamp = selection.Maps[1];
            card.NextButton.onClick.Invoke();
            menu.StartGame();
            yield return null;
            Assert.That(menu != null && menu.IsHubVisible, Is.True, "A locked map cannot launch via shortcut");
            card.PreviousButton.onClick.Invoke();
            menu.PlayButton.onClick.Invoke();

            GameManager game = null;
            for (int frame = 0; frame < 240 && (game == null || game.CurrentState != GameState.Playing); frame++)
            {
                game = Object.FindObjectsByType<GameManager>(FindObjectsSortMode.None).FirstOrDefault(candidate => !candidate.IsAttractMode);
                yield return null;
            }
            Assert.That(game != null && game.CurrentState == GameState.Playing, Is.True);
            var resolver = Object.FindAnyObjectByType<GameLifetimeScope>().Container;
            var schedule = resolver.Resolve<RunScheduleProvider>();
            var director = resolver.Resolve<MapBossDirector>();
            var clock = resolver.Resolve<RunClock>();
            Assert.That(schedule.Map, Is.SameAs(forest));
            Assert.That(schedule.Schedule, Is.SameAs(RunScheduleProvider.LoadDefault()));
            Assert.That(director.BossSeconds, Is.EqualTo(900f));

            Object.FindAnyObjectByType<HeroHealth>().SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            clock.JumpTo(899f);
            yield return null;
            Assert.That(director.ActiveBoss, Is.Null);
            clock.JumpTo(900f);
            for (int frame = 0; frame < 120 && director.ActiveBoss == null; frame++) yield return null;
            Assert.That(director.ActiveBoss, Is.Not.Null);
            Assert.That(director.ActiveBoss.EnemyData, Is.SameAs(forest.boss));
            director.ActiveBoss.TakeDamage(director.ActiveBoss.CurrentHp + 100000, isCrit: false);
            for (int frame = 0; frame < 120 && !game.IsVictory; frame++) yield return null;
            Assert.That(game.IsVictory, Is.True);
            Assert.That(selection.GetWins(forest), Is.EqualTo(1));
            Assert.That(selection.GetBestTime(forest), Is.GreaterThanOrEqualTo(900f));
            Assert.That(selection.GetWins(swamp), Is.Zero);
            Assert.That(selection.GetAvailability(swamp), Is.EqualTo(MapAvailability.Playable));
            Assert.That(selection.GetAvailability(selection.Maps[2]), Is.EqualTo(MapAvailability.Locked));
            Assert.That(save.Data.victories, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator NecromancerVictoryUnlocksIceWaste_AndPlayStartsItsFullArena()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.IsTrue(RootServices.TryResolve<SaveManager>(out var save));
            Assert.IsTrue(RootServices.TryResolve<MapSelectionService>(out var selection));
            using var isolation = new BalanceBotSaveIsolationScope(save);
            save.ReplaceDataInMemory(CreateSave(), saveToActiveStorage: false);
            var menu = Object.FindAnyObjectByType<MainMenuUI>();
            var card = Object.FindAnyObjectByType<MapSelectionUI>();
            MapData forest = selection.Maps[0];
            MapData swamp = selection.Maps[1];
            MapData ice = selection.Maps[2];
            selection.RecordRun(forest, 920f, RunOutcome.Victory);
            card.NextButton.onClick.Invoke();
            card.NextButton.onClick.Invoke();
            Assert.AreSame(ice, selection.SelectedMap);
            Assert.IsFalse(menu.PlayButton.interactable);

            card.PreviousButton.onClick.Invoke();
            Assert.AreSame(swamp, selection.SelectedMap);
            Assert.IsTrue(menu.PlayButton.interactable);
            menu.PlayButton.onClick.Invoke();
            yield return WaitForNormalRun();

            var resolver = Object.FindAnyObjectByType<GameLifetimeScope>().Container;
            Assert.AreSame(swamp, resolver.Resolve<RunScheduleProvider>().Map);
            var director = resolver.Resolve<MapBossDirector>();
            Object.FindAnyObjectByType<HeroHealth>().SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            resolver.Resolve<RunClock>().JumpTo(director.BossSeconds);
            float deadline = Time.realtimeSinceStartup + 10f;
            while (director.ActiveBoss == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(director.ActiveBoss);
            Assert.AreSame(swamp.boss, director.ActiveBoss.EnemyData);
            director.ActiveBoss.TakeDamage(director.ActiveBoss.CurrentHp + 100000, isCrit: false);
            deadline = Time.realtimeSinceStartup + 10f;
            while (selection.GetWins(swamp) == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.AreEqual(1, selection.GetWins(swamp));
            Assert.AreEqual(MapAvailability.Playable, selection.GetAvailability(ice));

            yield return SceneManager.LoadSceneAsync("MainMenu");
            menu = Object.FindAnyObjectByType<MainMenuUI>();
            card = Object.FindAnyObjectByType<MapSelectionUI>();
            card.NextButton.onClick.Invoke();
            Assert.AreSame(ice, selection.SelectedMap);
            Assert.IsTrue(menu.PlayButton.interactable);
            menu.PlayButton.onClick.Invoke();
            yield return WaitForNormalRun();

            resolver = Object.FindAnyObjectByType<GameLifetimeScope>().Container;
            var arena = resolver.Resolve<ArenaGenerator>();
            Assert.AreSame(ice, resolver.Resolve<RunScheduleProvider>().Map);
            Assert.AreSame(ice.arena, arena.Config);
            Assert.AreEqual(500f, arena.ArenaSize);
            Assert.That(arena.GeyserPositions.Count, Is.InRange(280, 430));
        }

        private static IEnumerator WaitForNormalRun()
        {
            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                var game = Object.FindAnyObjectByType<GameManager>();
                if (game != null && !game.IsAttractMode && game.CurrentState == GameState.Playing &&
                    !SceneManager.GetSceneByName("MainMenu").isLoaded)
                    yield break;
                yield return null;
            }
            Assert.Fail("The hub did not start a normal run.");
        }

        private static SaveData CreateSave() => new SaveData
        {
            totalRuns = 1, ftueStarterCoinsGranted = true, ftueMenuFlowCompleted = true,
            sfxVolume = 0f, musicVolume = 0f
        };

        private static void CheckLayout(MapSelectionUI card, RectTransform hero, string context)
        {
            var root = (RectTransform)card.transform;
            var text = card.GetComponentsInChildren<TMP_Text>();
            Assert.That(text.Length, Is.EqualTo(2));
            foreach (TMP_Text label in text)
            {
                label.ForceMeshUpdate();
                Rect bounds = label.rectTransform.rect;
                Vector2 needed = label.GetPreferredValues(label.text, bounds.width, float.PositiveInfinity);
                Assert.That(label.text, Is.Not.Empty, context);
                Assert.That(label.isTextTruncated || label.fontSize < UiTheme.Current.minTextSize, Is.False, context);
                Assert.That(needed.x, Is.LessThanOrEqualTo(bounds.width + 0.2f), $"{context} {label.text}");
                Assert.That(needed.y, Is.LessThanOrEqualTo(bounds.height + 0.2f), $"{context} {label.text}");
            }

            Rect first = BoundsIn(root, text[0].rectTransform);
            Rect second = BoundsIn(root, text[1].rectTransform);
            Assert.That(first.yMin, Is.GreaterThanOrEqualTo(second.yMax - 0.2f), context);
            Rect badge = BoundsIn(root, (RectTransform)root.Find("Row/BossBadge"));
            Rect previous = BoundsIn(root, (RectTransform)card.PreviousButton.transform);
            Rect next = BoundsIn(root, (RectTransform)card.NextButton.transform);
            Assert.That(previous.xMax, Is.LessThanOrEqualTo(badge.xMin + 0.2f), context);
            foreach (Rect label in new[] { first, second })
            {
                Assert.That(badge.xMax, Is.LessThanOrEqualTo(label.xMin + 0.2f), context);
                Assert.That(label.xMax, Is.LessThanOrEqualTo(next.xMin + 0.2f), context);
                Assert.That(label.yMax, Is.LessThanOrEqualTo(root.rect.yMax + 0.2f), context);
                Assert.That(label.yMin, Is.GreaterThanOrEqualTo(root.rect.yMin - 0.2f), context);
            }
            Assert.That(root.rect.width, Is.EqualTo(hero.rect.width).Within(0.2f), context);
            Assert.That(BoundsIn(root, hero).yMax, Is.LessThan(root.rect.yMin), context);
        }

        private static Rect BoundsIn(RectTransform root, RectTransform target)
        {
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, target);
            return Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y);
        }

        private static bool SelectGameViewSize(int width, int height)
        {
            Type presets = Type.GetType("ProjectB.EditorScripts.GameViewPresets, ProjectB.Editor");
            MethodInfo select = presets?.GetMethod("SelectSize", BindingFlags.Public | BindingFlags.Static);
            return select != null && (bool)select.Invoke(null, new object[] { width, height });
        }

        private static IEnumerator Capture(string directory, string name)
        {
            yield return new WaitForEndOfFrame();
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(directory, name + ".png"), frame.EncodeToPNG());
            Object.Destroy(frame);
        }
    }
}
#endif
