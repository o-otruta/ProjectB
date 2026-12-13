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
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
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
    /// <summary>
    /// Sprint 21.7e acceptance frames at the CrazyGames iframe sizes and both reference sizes: HUD element dots, world
    /// labels and the "new reaction" toast, LevelUp cards with reaction lines, pause with the Reactions button and the
    /// codex, the ability popup, Game Over rows, and the abilities page with its codex in the main menu.
    /// Explicit: it switches the Game view size and writes PNGs to <c>Screenshots/Sprint21/21_7e/</c>. The run plays
    /// on an isolated in-memory save (<see cref="BalanceBotSaveIsolationScope"/>).
    /// </summary>
    public class ReactionUiFramesTests
    {
        private const string OutputDirectory = "Screenshots/Sprint21/21_7e";
        private const string Abilities = "Assets/_ScriptableObjects/Abilities/";
        private const string Cards = "Assets/_ScriptableObjects/Cards/";
        private const int Seed = 1900;

        private static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(800, 450), new Vector2Int(907, 510), new Vector2Int(1920, 1080), new Vector2Int(1080, 1920)
        };

        /// <summary>Seen on the save before the run: bright rows in the codex. Steam and Wildfire are discovered live.</summary>
        private static readonly ReactionId[] KnownBefore =
        {
            ReactionId.Explosion, ReactionId.Freeze, ReactionId.Shatter, ReactionId.Stun
        };

        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand")]
        public IEnumerator CaptureReactionUi()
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
            profile.tier = BalanceBotMetaTier.Full;
            profile.profileId = "Full";
            var randomState = UnityEngine.Random.state;
            Directory.CreateDirectory(OutputDirectory);
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";

                    PrepareSave(save, profile);
                    UnityEngine.Random.InitState(Seed);
                    ArenaGenerator.SetNextRunSeedOverride(Seed);
                    // The main menu leaves the launch mode on its background fight: a run needs Normal.
                    if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
                    yield return SceneManager.LoadSceneAsync("Gameplay");
                    var game = Object.FindAnyObjectByType<GameManager>();
                    for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                    Assert.That(Screen.width, Is.EqualTo(size.x), "Screen follows the Game view size");

                    yield return CaptureRun(game, suffix);
                    yield return CaptureMenu(suffix);
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                Object.Destroy(profile);
                SelectGameViewSize(1080, 1920);
            }
        }

        private static void PrepareSave(SaveManager save, BalanceBotMetaProfile profile)
        {
            save.ReplaceDataInMemory(profile.BuildSaveData("knight"), saveToActiveStorage: true);
            save.Data.discoveredReactions.Clear();
            foreach (ReactionId reaction in KnownBefore) save.Data.discoveredReactions.Add(ReactionIds.Id(reaction));
            // No LevelUp of the "Starting Level" star over the HUD frame: the frames choose their own cards.
            save.SetTalentLevel("loot_start_level", 0, saveImmediately: false);
            // Keeps achievement popups out of the frames: the toast and the Game Over rows are what they show.
            foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                if (!string.IsNullOrEmpty(achievement.id) && !save.Data.completedAchievements.Contains(achievement.id))
                    save.Data.completedAchievements.Add(achievement.id);
        }

        private static IEnumerator CaptureRun(GameManager game, string suffix)
        {
            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var bus = scope.Container.Resolve<GameEventBus>();
            var stats = scope.Container.Resolve<RunStatistics>();

            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var waves = Object.FindAnyObjectByType<EnemySpawner>();
            waves.SetSpawnFrozen(true);
            waves.DespawnAllActiveEnemies();

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            Assert.That(heroAbilities, Is.Not.Null);
            var fireball = Load<AbilityData>(Abilities + "FireballData.asset");
            foreach (string asset in new[] { "FireballData", "ChainLightningData", "RainCloudData", "IceAuraData", "IronSkinData" })
            {
                AbilityData data = Load<AbilityData>(Abilities + asset + ".asset");
                if (heroAbilities.GetActiveAbilityById(data.id) == null) heroAbilities.AddAbility(data);
            }
            yield return WaitRealtime(1.2f);

            // World labels (two of them new on the save: the toast queues Steam, then Wildfire).
            Vector3 h = hero.transform.position;
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Steam, h + new Vector3(3.2f, 0f, 2.6f), false, 1.4f));
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Explosion, h + new Vector3(-3.4f, 0f, 1.6f), false, 1.6f));
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Freeze, h + new Vector3(0.8f, 0f, 4.4f), false));
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Wildfire, h + new Vector3(-1.4f, 0f, -3.2f), false, 1.2f));
            yield return WaitRealtime(0.3f);
            yield return Capture($"hud_labels_toast_{suffix}.png");

            // LevelUp with chosen cards: two new abilities and an upgrade of the owned Fireball.
            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            var offer = new List<CardData>
            {
                Load<CardData>(Cards + "TarFlaskCard.asset"),
                Load<CardData>(Cards + "GlacialShatterCard.asset"),
                Load<CardData>(Cards + "FireballMod_Damage.asset"),
            };
            cardUI.ShowCards(offer, _ => { });
            yield return WaitRealtime(1.0f);
            yield return Capture($"levelup_{suffix}.png");
            yield return SweepAbilityCards(cardUI, suffix);
            cardUI.Hide();
            game.ResumeFromLevelUp();
            yield return WaitRealtime(0.3f);

            // Pause with the Reactions button, then the codex.
            var pause = Object.FindAnyObjectByType<PauseMenuUI>(FindObjectsInactive.Include);
            pause.OnPauseClicked();
            yield return WaitRealtime(0.6f);
            Assert.That(pause.IsPanelOpen, Is.True);
            yield return Capture($"pause_{suffix}.png");
            pause.OnReactionsClicked();
            yield return WaitRealtime(0.4f);
            Assert.That(pause.IsReactionCodexOpen, Is.True);
            yield return Capture($"codex_pause_{suffix}.png");
            pause.HandlePauseOrBackInput();
            yield return WaitRealtime(0.2f);
            Assert.That(pause.IsReactionCodexOpen, Is.False, "Esc closes the codex first");

            // Ability popup of the Fireball (element badge + reactions line), opened the way a click on a build slot does.
            MethodInfo showCard = typeof(PauseMenuUI).GetMethod("ShowAbilityCard", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(AbilityData), typeof(UnityEngine.UI.Selectable) }, null);
            Assert.That(showCard, Is.Not.Null, "PauseMenuUI.ShowAbilityCard");
            showCard.Invoke(pause, new object[] { fireball, null });
            yield return WaitRealtime(0.5f);
            var popup = Object.FindAnyObjectByType<AbilityCardPopup>();
            Assert.That(popup != null && popup.IsOpen, Is.True, "Ability popup");
            yield return Capture($"popup_{suffix}.png");
            popup.Hide();
            yield return WaitRealtime(0.2f);
            pause.OnResumeClicked();
            yield return WaitRealtime(0.4f);

            // Game Over: reaction and status rows on top of the breakdown, "Reactions: N · New reactions: N".
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Explosion), 48200);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Wildfire), 31400);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.ThermalShock), 22800);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Shatter), 19600);
            stats.RecordDamage(ReactionIds.DamageSourceId(ReactionId.Electrify), 9400);
            stats.RecordDamage(StatusDamageIds.Burning, 15200);
            stats.RecordDamage(StatusDamageIds.Poisoned, 7300);
            for (int i = 0; i < 37; i++) stats.AddReaction(KnownBefore[i % KnownBefore.Length]);

            // DebugKill: the Full profile owns Second Wind, which would survive a lethal hit.
            hero.SetGodMode(false);
            hero.DebugKill("frames");
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!game.IsGameOverPresented && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(game.IsGameOverPresented, Is.True, "Game Over panel");
            yield return WaitRealtime(3.5f);
            yield return Capture($"gameover_{suffix}.png");
        }

        private static IEnumerator CaptureMenu(string suffix)
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            MainMenuUI menu = null;
            for (int frame = 0; frame < 240 && menu == null; frame++)
            {
                menu = Object.FindAnyObjectByType<MainMenuUI>();
                yield return null;
            }
            Assert.That(menu, Is.Not.Null);
            yield return WaitRealtime(2.0f);
            menu.OnAbilitiesClicked();
            yield return WaitRealtime(1.0f);
            yield return Capture($"abilities_{suffix}.png");

            var screen = Object.FindAnyObjectByType<AbilitiesScreenUI>(FindObjectsInactive.Include);
            screen.OpenReactionCodex();
            yield return WaitRealtime(0.5f);
            Assert.That(screen.IsReactionCodexOpen, Is.True);
            yield return Capture($"codex_menu_{suffix}.png");
            screen.TryCloseReactionCodex();
            yield return null;
        }

        /// <summary>
        /// Every new-ability card of the catalog in the three languages: the description with its reactions line should
        /// keep the autosize maximum. Writes <c>Logs/ReactionUiFrames/levelup_sweep_&lt;size&gt;.txt</c>, smallest first.
        /// </summary>
        private static IEnumerator SweepAbilityCards(CardSelectionUI cardUI, string suffix)
        {
            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.That(catalog, Is.Not.Null, "CardCatalog");
            var cards = new List<CardData>();
            foreach (CardData card in catalog.cards)
                if (card is AbilityCardData) cards.Add(card);
            CardUI[] slots = cardUI.GetComponentsInChildren<CardUI>(true);
            LocalizationService loc = LocalizationService.Current;
            SystemLanguage original = loc.CurrentLanguage;
            var rows = new List<(float px, string line)>();
            var offer = new List<CardData>(3);
            int shrunk = 0;
            foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
            {
                loc.SetLanguage(language, persist: false);
                for (int start = 0; start < cards.Count; start += 3)
                {
                    offer.Clear();
                    for (int i = start; i < cards.Count && i < start + 3; i++) offer.Add(cards[i]);
                    cardUI.ShowCards(offer, _ => { });
                    yield return null;
                    foreach (CardUI slot in slots)
                    {
                        if (!slot.gameObject.activeInHierarchy) continue;
                        var text = slot.transform.Find("Description").GetComponent<TMP_Text>();
                        var title = slot.transform.Find("Title").GetComponent<TMP_Text>();
                        text.ForceMeshUpdate();
                        float px = text.fontSize * text.canvas.rootCanvas.scaleFactor;
                        string flag = text.fontSize < text.fontSizeMax - 0.05f ? " SHRUNK" : string.Empty;
                        if (text.isTextOverflowing) flag += " OVERFLOW";
                        if (flag.Length > 0) shrunk++;
                        rows.Add((px, $"{px:0.0}px size {text.fontSize:0.#}/{text.fontSizeMax:0.#}{flag} " +
                                      $"{LocalizationService.GetLanguageCode(language)} {title.text}"));
                    }
                }
            }
            loc.SetLanguage(original, persist: false);

            rows.Sort((a, b) => a.px.CompareTo(b.px));
            var all = new System.Text.StringBuilder();
            foreach (var row in rows) all.AppendLine(row.line);
            string directory = System.IO.Path.Combine("Logs", "ReactionUiFrames");
            Directory.CreateDirectory(directory);
            File.WriteAllText(System.IO.Path.Combine(directory, $"levelup_sweep_{suffix}.txt"), all.ToString());
            Debug.Log($"[ReactionUiFrames] LevelUp sweep {suffix}: {rows.Count} cards, {shrunk} shrunk; smallest " +
                      (rows.Count > 0 ? rows[0].line : "-"));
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
            string path = Path.Combine(OutputDirectory, fileName);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log($"[ReactionUiFrames] {path} {texture.width}x{texture.height}");
            Object.Destroy(texture);
            LogSmallestTexts(fileName);
        }

        /// <summary>
        /// Readability check for the report: every visible screen-space text of the frame in physical pixels (font size
        /// × canvas scale; a text with a &lt;size=N%&gt; part gets a second value for that part), smallest first, in
        /// <c>Logs/ReactionUiFrames/&lt;frame&gt;.txt</c>. The ten smallest also go to the test log.
        /// </summary>
        private static void LogSmallestTexts(string frame)
        {
            var sizes = new List<(float px, string line)>();
            foreach (TMP_Text text in Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text) || text.canvas == null) continue;
                Canvas root = text.canvas.rootCanvas;
                if (root.renderMode == RenderMode.WorldSpace || text.canvasRenderer.cull) continue;
                if (text.color.a * text.canvasRenderer.GetInheritedAlpha() < 0.05f) continue;
                float factor = 1f;
                foreach (System.Text.RegularExpressions.Match m in
                         System.Text.RegularExpressions.Regex.Matches(text.text, @"<size=(\d+)%>"))
                    factor = Mathf.Min(factor, int.Parse(m.Groups[1].Value) / 100f);
                float px = text.fontSize * root.scaleFactor;
                string sample = System.Text.RegularExpressions.Regex.Replace(text.text, "<[^>]+>", "").Replace('\n', ' ');
                if (sample.Length > 40) sample = sample.Substring(0, 40);
                string sized = factor < 1f ? $" (part {px * factor:0.0}px)" : string.Empty;
                sizes.Add((px * factor, $"{px:0.0}px{sized} size {text.fontSize:0.#} ×{root.scaleFactor:0.###} " +
                                        $"{HierarchyPath(text.transform)} '{sample}'"));
            }
            sizes.Sort((a, b) => a.px.CompareTo(b.px));

            string directory = System.IO.Path.Combine("Logs", "ReactionUiFrames");
            Directory.CreateDirectory(directory);
            var all = new System.Text.StringBuilder();
            foreach (var entry in sizes) all.AppendLine(entry.line);
            File.WriteAllText(System.IO.Path.Combine(directory, System.IO.Path.ChangeExtension(frame, ".txt")), all.ToString());

            var report = new System.Text.StringBuilder($"[ReactionUiFrames] smallest texts {frame}:");
            for (int i = 0; i < sizes.Count && i < 10; i++) report.Append("\n  ").Append(sizes[i].line);
            Debug.Log(report.ToString());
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
