using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using VContainer;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 12.2: First-Time User Experience (FTUE) — LocalizationService minimal EN fallbacks,
    /// lighter first-run waves 1–2 (no elites/events), GameplayFtueUI (move, first LevelUp, first ready ultimate),
    /// MainMenuUI Constellation hint using the cheapest round star (Sprint 21.6), and scene wiring hygiene.
    /// </summary>
    public class FtueOnboardingTests
    {
        private const string MainMenuPath = "Assets/_Scenes/MainMenu.unity";
        private const string GameplayPath = "Assets/_Scenes/Gameplay.unity";

        private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();
        private readonly List<SaveManager> saveManagers = new List<SaveManager>();
        private bool hadOriginalSave;
        private string originalSaveJson;

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = saveManagers.Count - 1; i >= 0; i--)
            {
                saveManagers[i]?.Dispose();
            }
            saveManagers.Clear();

            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(created[i]);
                }
            }
            created.Clear();

            if (hadOriginalSave)
            {
                PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            }
            PlayerPrefs.Save();
            Physics.SyncTransforms();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private SaveManager CreateSaveManager()
        {
            var sm = new SaveManager();
            saveManagers.Add(sm);
            return sm;
        }

        private static void SetPrivate(object target, string fieldName, object value)
        {
            FieldInfo f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{fieldName} missing");
            f.SetValue(target, value);
        }

        private static object GetPrivate(object target, string fieldName)
        {
            FieldInfo f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{fieldName} missing");
            return f.GetValue(target);
        }

        private static void WithScene(string path, Action<Scene> action)
        {
            Scene loaded = SceneManager.GetSceneByPath(path);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : loaded;
            try
            {
                action(scene);
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static List<T> FindInScene<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                result.AddRange(root.GetComponentsInChildren<T>(true));
            }
            return result;
        }

        [Test]
        public void LocalizationService_ReturnsFtueFallbacks_HandlesMissing_AndIsZeroGc()
        {
            var loc = new LocalizationService();

            Assert.IsTrue(loc.HasKey(LocalizationService.KEY_FTUE_CONTROLS_DRAG));
            Assert.IsTrue(loc.HasKey(LocalizationService.KEY_FTUE_LEVELUP_HINT));
            Assert.IsTrue(loc.HasKey(LocalizationService.KEY_FTUE_UPGRADES_HINT));
            foreach (string key in new[]
            {
                LocalizationService.KEY_FTUE_CONTROLS_HOLD, LocalizationService.KEY_FTUE_CONTROLS_KEYS,
                LocalizationService.KEY_FTUE_CONTROLS_STICK, LocalizationService.KEY_FTUE_CONTROLS_OR,
                LocalizationService.KEY_FTUE_UPGRADE_BUY_HINT, LocalizationService.KEY_FTUE_PLAY_TAB_HINT,
                LocalizationService.KEY_FTUE_SKIP_CLICK, LocalizationService.KEY_FTUE_SKIP_TAP
            })
            {
                Assert.IsTrue(loc.HasKey(key), key);
            }
            // The barrel and Boss Shard steps were dropped and the ultimate hint is the ring alone (author, 10.12.2026):
            // their captions are gone too.
            foreach (string key in new[] { "ftue.barrel_hint", "ftue.shard_hint", "ftue.constellations_hint", "ftue.ultimate_hint" })
            {
                Assert.IsFalse(loc.HasKey(key), key);
            }

            Assert.AreEqual("Drag to move", loc.Get(LocalizationService.KEY_FTUE_CONTROLS_DRAG));
            Assert.AreEqual("Choose an upgrade", loc.Get(LocalizationService.KEY_FTUE_LEVELUP_HINT));
            Assert.AreEqual("Upgrade your hero!", loc.Get(LocalizationService.KEY_FTUE_UPGRADES_HINT));
            Assert.AreEqual("missing.key", loc.Get("missing.key"));
            Assert.AreEqual("Fallback", loc.Get("missing.key", "Fallback"));

            // Warm-up
            for (int i = 0; i < 5; i++)
            {
                _ = loc.Get(LocalizationService.KEY_FTUE_CONTROLS_DRAG);
            }

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            bool allFound = true; // asserted after the measured loop: NUnit constraints allocate
            GcAllocs.Begin();
            for (int i = 0; i < 200; i++)
            {
                string val = loc.Get(LocalizationService.KEY_FTUE_CONTROLS_DRAG);
                allFound &= val != null;
            }
            int allocated = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.IsTrue(allFound);
            Assert.AreEqual(0, allocated, $"LocalizationService.Get must not allocate on cached lookup (allocated {allocated} times)");
        }

        [Test]
        public void WaveConfigAsset_HasTwoFtueWavesConfigured_WithExpectedLighterStats()
        {
            WaveConfig waveConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            Assert.IsNotNull(waveConfig);
            Assert.AreEqual(2, waveConfig.FtueWaveCount, "WaveConfig.asset must define 2 FTUE waves");

            Assert.AreEqual(0.75f, waveConfig.ftueWaves[0].hpMultiplier, 1e-4f);
            Assert.AreEqual(0.85f, waveConfig.ftueWaves[0].damageMultiplier, 1e-4f);

            Assert.AreEqual(0.85f, waveConfig.ftueWaves[1].hpMultiplier, 1e-4f);
            Assert.AreEqual(0.90f, waveConfig.ftueWaves[1].damageMultiplier, 1e-4f);
        }

        [Test]
        public void WaveConfig_FtueWaves_ApplyOnlyOnFirstRunWaves1And2_AndRevertFromWave3()
        {
            WaveConfig assetConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            Assert.IsNotNull(assetConfig);

            Assert.IsTrue(assetConfig.IsFtueProtectedWave(1, isFtueRun: true));
            Assert.IsTrue(assetConfig.IsFtueProtectedWave(2, isFtueRun: true));
            Assert.IsFalse(assetConfig.IsFtueProtectedWave(3, isFtueRun: true));
            Assert.IsFalse(assetConfig.IsFtueProtectedWave(1, isFtueRun: false));

            Assert.AreEqual(0.75f, assetConfig.GetHpDifficultyMultiplier(1, isFtueRun: true), 1e-4f);
            Assert.AreEqual(1.00f, assetConfig.GetHpDifficultyMultiplier(1, isFtueRun: false), 1e-4f);
            Assert.Less(assetConfig.GetHpDifficultyMultiplier(2, isFtueRun: true), assetConfig.GetHpDifficultyMultiplier(2, isFtueRun: false));
            Assert.AreEqual(assetConfig.GetHpDifficultyMultiplier(3, isFtueRun: false), assetConfig.GetHpDifficultyMultiplier(3, isFtueRun: true), 1e-4f);
        }

        [Test]
        public void WaveManager_AndWaveEventManager_FtueRun_UsesLighterCounts_DisablesElitesAndEvents()
        {
            WaveConfig assetConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            WaveConfig testConfig = Track(UnityEngine.Object.Instantiate(assetConfig));
            testConfig.waveDelay = 0.01f;
            testConfig.maxWaveDuration = 0f;
            testConfig.minWaveForElites = 1;
            testConfig.eliteChancePerWave = 1f;
            testConfig.maxEliteChance = 1f;
            testConfig.firstWaveEventWave = 1;
            testConfig.waveEventsEnabled = true;

            EnemyData dummyEnemy = Track(ScriptableObject.CreateInstance<EnemyData>());
            dummyEnemy.name = "FtueDummySlime";
            dummyEnemy.hp = 100;
            dummyEnemy.speed = 2f;
            dummyEnemy.contactDamage = 10;

            testConfig.enemySchedule = new List<EnemyWaveEntry>
            {
                new EnemyWaveEntry
                {
                    enemy = dummyEnemy,
                    minWave = 1,
                    maxWave = 0,
                    spawnWeight = 1f,
                    packSize = 1
                }
            };

            Assert.IsFalse(WaveEventManager.CanTriggerEventOnWave(testConfig, 1, isFtueRun: true));
            Assert.IsFalse(WaveEventManager.CanTriggerEventOnWave(testConfig, 2, isFtueRun: true));
            Assert.IsTrue(WaveEventManager.CanTriggerEventOnWave(testConfig, 3, isFtueRun: true));
            Assert.IsTrue(WaveEventManager.CanTriggerEventOnWave(testConfig, 1, isFtueRun: false));

            SaveManager sm = CreateSaveManager();
            Assert.IsTrue(sm.IsFirstRun);

            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("FtueTestHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.ftueWave1TargetAlive = 4;
            density.ftueWave2TargetAlive = 8;
            density.regularHpMultiplier = 1f;
            density.fodderHpMultiplier = 1f;
            density.heavyHpMultiplier = 1f;
            density.patterns = new List<SpawnPatternData>();

            var waveGo = Track(new GameObject("FtueWaveManager", typeof(WaveManager)));
            var waveMgr = waveGo.GetComponent<WaveManager>();
            SetPrivate(waveMgr, "waveConfig", testConfig);
            waveMgr.Construct(heroHealth, null, bus, null, null, null, null, null, null, sm, null, null, density);
            waveMgr.SetRunSchedule(TestRunSchedules.FromWaveConfig(testConfig, density));
            waveMgr.EnsurePoolsInitialized();
            waveMgr.BeginCurrentWavePhase();
            Assert.IsTrue(waveMgr.IsFtueRun);

            // The first run waits for the player's first step (21.16): no spawn while the controls picture is up.
            var moveInput = new MoveInputService();
            moveInput.SetOverride(Vector2.zero);
            var gate = new RunStartGate(true, moveInput);
            var director = new SpawnDirector(waveMgr, density, startGate: gate);
            director.Initialize();

            for (int step = 0; step < 60; step++)
            {
                gate.Tick();
                director.TickWithDeltaTime(0.1f);
            }
            Assert.IsTrue(gate.IsHolding);
            Assert.AreEqual(0, waveMgr.EnemiesAlive, "No enemy may spawn before the first move of the first run");
            Assert.AreEqual(1, waveMgr.CurrentWave, "The wave clock stands before the first move");

            moveInput.SetOverride(new Vector2(0f, 1f));
            gate.Tick();
            Assert.IsFalse(gate.IsHolding, "The first move starts the run");

            for (int step = 0; step < 60 && waveMgr.EnemiesAlive < 4; step++)
            {
                director.TickWithDeltaTime(0.1f);
            }

            Assert.AreEqual(4, waveMgr.EnemiesAlive, "FTUE wave 1 should reach FTUE target 4 enemies");
            foreach (EnemyBase e in waveMgr.ActiveEnemies)
            {
                Assert.IsFalse(e.IsElite, "FTUE wave 1 must not spawn elites even when minWaveForElites=1");
                // 0.75 of 100 HP; the HP curve is smooth by run time (22.1c), so a few seconds in it is up to ~1 % higher.
                Assert.That(e.MaxHp, Is.InRange(75, 77), "FTUE window 1 HP multiplier 0.75 should yield ~75 HP on 100-HP enemy");
            }
        }

        [Test]
        public void GameplayFtueUI_FirstRun_ShowsMoveHint_DismissesOnMove_ShowsLevelUpHint_AndShowsUltimateHintAfterLevelUpOrWave2()
        {
            SaveManager sm = CreateSaveManager();
            Assert.IsTrue(sm.IsFirstRun);
            var loc = new LocalizationService();
            var bus = new GameEventBus();

            var heroGo = Track(new GameObject("FtueHero", typeof(Rigidbody)));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);
            var heroMovement = heroGo.AddComponent<HeroMovement>();
            var heroUltimate = heroGo.AddComponent<HeroUltimate>();
            heroUltimate.Construct(heroHealth, null, null, bus, new HeroRuntimeStats(), null);

            var joyGo = Track(new GameObject("Joystick", typeof(RectTransform), typeof(VirtualJoystick)));
            var joystick = joyGo.GetComponent<VirtualJoystick>();

            var cardSelGo = Track(new GameObject("CardSelection", typeof(RectTransform), typeof(CardSelectionUI)));
            var selPanel = new GameObject("SelectionPanel", typeof(RectTransform));
            selPanel.transform.SetParent(cardSelGo.transform, false);
            var cardSelection = cardSelGo.GetComponent<CardSelectionUI>();
            SetPrivate(cardSelection, "selectionPanel", selPanel);

            var ftueGo = Track(new GameObject("GameplayFtue", typeof(RectTransform), typeof(GameplayFtueUI)));
            var hud = new GameObject("SafeAreaHUD", typeof(RectTransform));
            hud.transform.SetParent(ftueGo.transform, false);
            var ultButton = new GameObject("UltButton", typeof(RectTransform));
            ultButton.transform.SetParent(hud.transform, false);
            var ultRing = new GameObject("UltRing", typeof(RectTransform));
            ultRing.transform.SetParent(ultButton.transform, false);

            var ftue = ftueGo.GetComponent<GameplayFtueUI>();
            SetPrivate(ftue, "hudHost", hud.transform as RectTransform);
            SetPrivate(ftue, "ultimateHighlightRing", ultRing);

            ftue.Construct(sm, loc, null, null, joystick, heroMovement, heroUltimate, cardSelection, bus);
            ftue.InitializeFtue();

            Assert.IsTrue(ftue.IsFtueActive);
            Assert.IsTrue(ftue.IsMoveHintVisible);
            Assert.IsNotNull(ftue.ControlsHint, "The controls picture is built on the first run");
            Assert.AreSame(hud.transform, ftue.ControlsHint.transform.parent, "Built in the HUD host");
            Assert.IsTrue(ftue.ControlsHint.IsVisible);
            Assert.IsFalse(ultRing.activeSelf);
            // The picture alone: the controls step has no dim (author, 10.12.2026).
            Assert.AreEqual(0, ftueGo.GetComponentsInChildren<FtueFocusDim>(true).Length, "No spotlight on the controls step");
            Assert.IsTrue(ftue.ControlsHint.IsGestureShown, "Touch (no input mode service): the hand on the loop");
            Assert.IsFalse(ftue.ControlsHint.AreKeysShown);
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_CONTROLS_DRAG), ftue.ControlsHint.GestureCaption);
            Assert.IsFalse(ftue.IsLevelUpHintVisible);
            Assert.IsFalse(ftue.IsUltimateHintVisible, "Ultimate hint must NOT appear on frame 1 before LevelUp or Wave 2");

            // Simulate hero displacement -> movement hint disappears
            heroGo.transform.position = new Vector3(1.5f, 0f, 0f);
            ftue.TickFtue();
            Assert.IsTrue(ftue.HasDismissedMoveHint);
            Assert.IsFalse(ftue.IsMoveHintVisible);
            Assert.IsFalse(ftue.ControlsHint.IsVisible);
            Assert.IsFalse(ftue.IsUltimateHintVisible, "Ultimate hint still waits for first LevelUp or Wave 2");

            // Simulate first LevelUp -> LevelUp hint appears, then disappears on card selection, then Ultimate hint appears
            var dummyCard = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
            dummyCard.cardName = "Max HP";
            bool selected = false;
            cardSelection.ShowCards(new List<CardData> { dummyCard }, _ => selected = true);
            Assert.IsTrue(ftue.IsLevelUpHintVisible);
            FtueFocusDim levelUpDim = ftue.LevelUpDim;
            Assert.IsNotNull(levelUpDim);
            Assert.AreSame(cardSelection.CardsArea.parent, levelUpDim.transform.parent, "The dim covers the panel holding the cards");
            Assert.IsTrue(levelUpDim.IsVisible);
            Assert.AreSame(cardSelection.CardsArea, levelUpDim.Target, "The cards are in the spotlight");
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_LEVELUP_HINT), levelUpDim.Caption.text);
            Assert.IsTrue(levelUpDim.DimGraphic.raycastTarget, "A click off the cards skips the step");

            MethodInfo onCardClicked = typeof(CardSelectionUI).GetMethod("OnCardClicked", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(onCardClicked);
            onCardClicked.Invoke(cardSelection, new object[] { 0, dummyCard });
            Assert.IsTrue(selected);
            Assert.IsTrue(ftue.HasCompletedFirstLevelUp);
            Assert.IsFalse(ftue.IsLevelUpHintVisible);
            Assert.IsFalse(levelUpDim.IsVisible);

            Assert.IsTrue(ftue.IsUltimateHintVisible, "Ultimate hint appears once first LevelUp completes and ultimate is ready");
            Assert.IsTrue(ultRing.activeSelf);
            // The ring alone: no caption, no dim and no stopped fight (author, 10.12.2026).
            Assert.AreEqual(0, ftueGo.GetComponentsInChildren<FtueCaption>(true).Length, "No caption in the HUD");
            Assert.AreEqual(0, ftueGo.GetComponentsInChildren<FtueFocusDim>(true).Length, "No dim in the HUD");
            Assert.AreEqual(1, cardSelGo.GetComponentsInChildren<FtueFocusDim>(true).Length, "Only the LevelUp step has a dim");
            Assert.IsFalse(levelUpDim.IsVisible);

            // Second LevelUp must NOT show LevelUp hint again
            cardSelection.ShowCards(new List<CardData> { dummyCard }, _ => { });
            Assert.IsFalse(ftue.IsLevelUpHintVisible);

            // Activating ultimate dismisses the ultimate hint permanently for this run
            Assert.IsTrue(heroUltimate.TryActivate());
            Assert.IsTrue(ftue.HasDismissedUltimateHint);
            Assert.IsFalse(ftue.IsUltimateHintVisible);
            Assert.IsFalse(ultRing.activeSelf);
        }

        [Test]
        public void GameplayFtueUI_FirstRun_DoesNotShowUltimateHint_IfUltimateAlreadyUsedEarly()
        {
            SaveManager sm = CreateSaveManager();
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("FtueEarlyUltHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);
            var heroUltimate = heroGo.AddComponent<HeroUltimate>();
            heroUltimate.Construct(heroHealth, null, null, bus, new HeroRuntimeStats(), null);

            var ftueGo = Track(new GameObject("GameplayFtueEarly", typeof(RectTransform), typeof(GameplayFtueUI)));
            var ultButton = new GameObject("UltButton", typeof(RectTransform));
            ultButton.transform.SetParent(ftueGo.transform, false);
            var ultRing = new GameObject("UltRing", typeof(RectTransform));
            ultRing.transform.SetParent(ultButton.transform, false);
            var ftue = ftueGo.GetComponent<GameplayFtueUI>();
            SetPrivate(ftue, "ultimateHighlightRing", ultRing);
            ftue.Construct(sm, new LocalizationService(), null, null, null, null, heroUltimate, null, bus);
            ftue.InitializeFtue();

            Assert.IsTrue(heroUltimate.TryActivate());
            Assert.IsTrue(ftue.HasDismissedUltimateHint);

            bus.Publish(new WaveCompletedEvent(1, 2));
            heroUltimate.ResetCooldown();
            ftue.TickFtue();

            Assert.IsFalse(ftue.IsUltimateHintVisible, "Already-used ultimate must not re-trigger the FTUE hint on wave 2");
            Assert.IsFalse(ultRing.activeSelf);
        }

        [Test]
        public void GameplayFtueUI_SubsequentRun_KeepsAllHintsHidden()
        {
            SaveManager sm = CreateSaveManager();
            sm.RecordRunResult(new RunResult { waveReached = 5, coinsEarned = 20 });
            Assert.IsFalse(sm.IsFirstRun);

            var ftueGo = Track(new GameObject("GameplayFtueSecondRun", typeof(RectTransform), typeof(GameplayFtueUI)));
            var ultRing = new GameObject("UltRing", typeof(RectTransform));
            ultRing.transform.SetParent(ftueGo.transform, false);
            var ftue = ftueGo.GetComponent<GameplayFtueUI>();
            SetPrivate(ftue, "ultimateHighlightRing", ultRing);
            ftue.Construct(sm, new LocalizationService());
            ftue.InitializeFtue();

            Assert.IsFalse(ftue.IsFtueActive);
            Assert.IsFalse(ftue.IsMoveHintVisible);
            Assert.IsNull(ftue.ControlsHint, "No controls picture after the first run");
            Assert.IsFalse(ultRing.activeSelf);
        }

        [Test]
        public void MainMenuUI_FtueMenuFlow_GrantsStarterCoins_ThenPointsConstellation_BuyStar_Play_AndStart()
        {
            SaveManager sm = CreateSaveManager();
            var objs = new List<UnityEngine.Object>();
            var cheap = ConstellationTestUtil.Leveled(objs, "cheap", TalentEffectType.MaxHpPercent, 8f, maxLevel: 10, coinBase: 80);
            var pricey = ConstellationTestUtil.Leveled(objs, "pricey", TalentEffectType.GlobalDamagePercent, 5f, maxLevel: 10, coinBase: 100);
            var tree = ConstellationTestUtil.Tree(objs, cheap, pricey);
            foreach (var o in objs) Track(o);
            var talents = new TalentTreeManager(sm, tree);
            var bonusManager = new DailyBonusManager(sm);
            var loc = new LocalizationService();

            talents.GetCheapestLeveled(out int cheapestCost);
            Assert.AreEqual(80, cheapestCost);

            var menuGo = Track(new GameObject("Menu", typeof(RectTransform), typeof(MainMenuUI)));
            var safeArea = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeArea.transform.SetParent(menuGo.transform, false);

            var constBtnGo = Track(new GameObject("ConstellationBtn", typeof(RectTransform), typeof(Image), typeof(Button)));
            constBtnGo.transform.SetParent(menuGo.transform, false);
            var constBadgeGo = new GameObject("Badge", typeof(RectTransform), typeof(Image), typeof(BadgeUI));
            constBadgeGo.transform.SetParent(constBtnGo.transform, false);
            var constCountGo = new GameObject("Count", typeof(RectTransform), typeof(TextMeshProUGUI));
            constCountGo.transform.SetParent(constBadgeGo.transform, false);
            var constBadge = constBadgeGo.GetComponent<BadgeUI>();
            constBadge.EditorSetup(constBadgeGo.GetComponent<Image>(), constCountGo.GetComponent<TMP_Text>());
            constBadgeGo.SetActive(false);
            var constBtn = constBtnGo.GetComponent<Button>();

            var playBtnGo = Track(new GameObject("PlayBtn", typeof(RectTransform), typeof(Image), typeof(Button)));
            playBtnGo.transform.SetParent(menuGo.transform, false);
            var playBtn = playBtnGo.GetComponent<Button>();

            var constBackGo = Track(new GameObject("ConstellationBackBtn", typeof(RectTransform), typeof(Image), typeof(Button)));
            constBackGo.transform.SetParent(menuGo.transform, false);
            var constBack = constBackGo.GetComponent<Button>();

            // Settings popup: only its panel matters for the hub (IsPopupOpen).
            var settingsGo = Track(new GameObject("Settings", typeof(RectTransform), typeof(SettingsPopupUI)));
            var settingsPanel = new GameObject("PopupPanel", typeof(RectTransform));
            settingsPanel.transform.SetParent(settingsGo.transform, false);
            settingsPanel.SetActive(false);
            SetPrivate(settingsGo.GetComponent<SettingsPopupUI>(), "popupPanel", settingsPanel);

            var menu = menuGo.GetComponent<MainMenuUI>();
            SetPrivate(menu, "settingsPopupUI", settingsGo.GetComponent<SettingsPopupUI>());
            SetPrivate(menu, "constellationButton", constBtn);
            SetPrivate(menu, "constellationShardBadge", constBadge);
            SetPrivate(menu, "playButton", playBtn);
            SetPrivate(menu, "constellationBackButton", constBack);
            SetPrivate(menu, "ftueHost", safeArea.transform as RectTransform);
            menu.Construct(sm, bonusManager, null, null, loc, talentTreeManager: talents);

            // Before the first run: no onboarding, no free coins.
            Assert.IsFalse(menu.BeginFtueMenuFlow());
            menu.OnPlayClicked();
            Assert.AreEqual(MenuFtueStep.None, menu.FtueStep);
            Assert.AreEqual(0, sm.Data.coins);
            Assert.IsNull(menu.FtueSpotlight, "No onboarding dim before the first run");

            // First death with too few coins -> topped up exactly to the cheapest round star, only once.
            sm.RecordRunResult(new RunResult { waveReached = 3, coinsEarned = 10 });
            Assert.IsTrue(menu.BeginFtueMenuFlow());
            Assert.AreEqual(cheapestCost, sm.Data.coins);
            Assert.IsTrue(sm.Data.ftueStarterCoinsGranted);
            Assert.IsTrue(menu.BeginFtueMenuFlow());
            Assert.AreEqual(cheapestCost, sm.Data.coins, "Starter coins are granted only once");

            // Step 1: the menu opens on the hub, not inside the map (author, 10.12.2026), and points at the single
            // Constellation hub button; its badge counts affordable stars.
            typeof(MainMenuUI).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, null);
            Assert.AreEqual(MainMenuUI.TAB_PLAY, menu.SelectedTab);
            Assert.AreEqual(MenuFtueStep.OpenConstellation, menu.FtueStep);
            Assert.AreSame(constBtn.transform, menu.FtueSpotlight.Target);
            FtueFocusDim dim = menu.FtueSpotlight.Dim;
            Assert.IsNotNull(dim, "Menu steps use the onboarding spotlight");
            Assert.IsTrue(dim.IsVisible);
            Assert.AreSame(safeArea.transform, dim.transform.parent, "The dim is built in the menu safe area");
            Assert.AreSame(constBtn.transform, dim.Target);
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_UPGRADES_HINT), menu.FtueSpotlight.Text);
            Assert.AreEqual(1, talents.GetAffordableCount());

            // The spotlight never sits on top of an open popup (21.4 note at 907×510) and comes back when it closes.
            settingsPanel.SetActive(true);
            menu.RefreshFtueGuide();
            Assert.IsFalse(dim.IsVisible, "The spotlight hides under the open Settings popup");
            settingsPanel.SetActive(false);
            menu.RefreshFtueGuide();
            Assert.IsTrue(dim.IsVisible, "The spotlight returns when Settings closes");

            // Step 2: inside the map the step is "buy the cheapest star".
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ConstellationTreeUI reference is missing"));
            menu.OnConstellationClicked();
            Assert.AreEqual(MenuFtueStep.BuyStar, menu.FtueStep);

            // Purchase while on the map -> points to Back (never a hidden hub button).
            Assert.AreEqual(TalentUnlockResult.Success, talents.TryBuy("cheap"));
            Assert.AreEqual(MenuFtueStep.OpenPlayTab, menu.FtueStep);
            Assert.AreSame(constBack.transform, menu.FtueSpotlight.Target);

            // Back on Hub -> pointer on PLAY; starting the run completes the chain. Shards add no extra step.
            menu.OnPlayClicked();
            sm.AddBossShards(1, saveImmediately: false);
            Assert.AreEqual(MenuFtueStep.PressStart, menu.FtueStep);
            Assert.AreSame(playBtn.transform, menu.FtueSpotlight.Target);
            Assert.IsNull(menu.FtueSpotlight.Text, "PLAY explains itself: no caption");

            // A click off the highlighted button skips the rest of the menu onboarding for good.
            dim.OnPointerClick(new PointerEventData(null));
            Assert.IsTrue(sm.Data.ftueMenuFlowCompleted);
            Assert.AreEqual(MenuFtueStep.None, menu.FtueStep);
            Assert.IsFalse(menu.FtueSpotlight.IsVisible);
            menu.RefreshFtueGuide();
            Assert.AreEqual(MenuFtueStep.None, menu.FtueStep);
            Assert.IsFalse(dim.IsVisible);
            talents.Dispose();
        }

        [Test]
        public void MenuFtueFlow_ShardsAloneAddNoStep_AndBuyStepIsSkippedWhenAStarIsOwned()
        {
            SaveManager sm = CreateSaveManager();
            sm.RecordRunResult(new RunResult { waveReached = 3 });
            sm.Data.ftueMenuFlowCompleted = true;

            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(sm, MainMenuUI.TAB_PLAY, canAffordStar: true));
            sm.AddBossShards(1, saveImmediately: false);
            Assert.AreEqual(MenuFtueStep.None, MenuFtueFlow.Evaluate(sm, MainMenuUI.TAB_PLAY, true));

            // A pending chain with a star already bought skips the buy step.
            SaveManager sm2 = CreateSaveManager();
            sm2.ReplaceDataInMemory(new SaveData { totalRuns = 1 }, saveToActiveStorage: false);
            sm2.SetTalentLevel("def_hp", 1, saveImmediately: false);
            Assert.AreEqual(MenuFtueStep.OpenPlayTab, MenuFtueFlow.Evaluate(sm2, MainMenuUI.TAB_CONSTELLATIONS, true));
            Assert.AreEqual(MenuFtueStep.PressStart, MenuFtueFlow.Evaluate(sm2, MainMenuUI.TAB_PLAY, true));
            Assert.AreEqual(0, sm2.GrantFtueStarterCoins(0, saveImmediately: false));

            // Without a bought star: hub -> Constellation, map -> Buy.
            SaveManager sm3 = CreateSaveManager();
            sm3.ReplaceDataInMemory(new SaveData { totalRuns = 1 }, saveToActiveStorage: false);
            Assert.AreEqual(MenuFtueStep.OpenConstellation, MenuFtueFlow.Evaluate(sm3, MainMenuUI.TAB_PLAY, true));
            Assert.AreEqual(MenuFtueStep.BuyStar, MenuFtueFlow.Evaluate(sm3, MainMenuUI.TAB_CONSTELLATIONS, true));
            Assert.AreEqual(MenuFtueStep.PressStart, MenuFtueFlow.Evaluate(sm3, MainMenuUI.TAB_PLAY, false), "Cannot afford -> straight to START");
        }

        [Test]
        public void BootRouter_FirstLaunchGoesToGameplay_ThenMainMenu_AndBootIsFirstBuildScene()
        {
            SaveManager sm = CreateSaveManager();
            Assert.AreEqual(BootRouter.GAMEPLAY_SCENE, BootRouter.ResolveStartScene(sm));
            sm.RecordRunResult(new RunResult { waveReached = 2 });
            Assert.AreEqual(BootRouter.MAIN_MENU_SCENE, BootRouter.ResolveStartScene(sm));
            Assert.AreEqual(BootRouter.MAIN_MENU_SCENE, BootRouter.ResolveStartScene(null));

            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            Assert.GreaterOrEqual(scenes.Length, 3);
            Assert.AreEqual("Assets/_Scenes/Boot.unity", scenes[0].path);
            Assert.IsTrue(scenes[0].enabled);

            WithScene("Assets/_Scenes/Boot.unity", scene =>
            {
                Assert.AreEqual(1, FindInScene<BootRouter>(scene).Count, "Boot.unity must contain one BootRouter");
            });
        }

        [Test]
        public void ControlsHint_TouchTabletWithPenSupport_IsTouch_BrowserAsksForHoverNotFinePointer()
        {
            // The first-run controls hint starts in the mode InputModeService detects before any input. Chrome on
            // Android reports a pen digitizer as a fine pointer that cannot hover: the Lenovo Xiaoxin Pad (stylus
            // support, no mouse) answers pointer: coarse, any-pointer: fine, any-hover: none. Asking for "no fine
            // pointer" showed it the mouse-and-keys hint. Only a hovering pointer (mouse, touchpad) means a desktop.
            string jslib = System.IO.File.ReadAllText("Assets/Plugins/WebGL/ProjectBWebBridge.jslib");
            int start = jslib.IndexOf("ProjectB_IsTouchPrimary:", StringComparison.Ordinal);
            Assert.GreaterOrEqual(start, 0, "ProjectB_IsTouchPrimary missing");
            int end = jslib.IndexOf("},", start, StringComparison.Ordinal);
            string body = jslib.Substring(start, end - start);
            StringAssert.Contains("(pointer: coarse)", body);
            StringAssert.Contains("(any-hover: hover)", body);
            StringAssert.DoesNotContain("any-pointer: fine", body, "A stylus is a fine pointer: pen tablets would get keyboard hints");

            // Desktop UA, keyboard and mouse devices always present, the browser says touch-primary: the hand on the loop.
            Assert.AreEqual(InputMode.Touch, InputModeService.DetectInitialMode(false, true, true, true, true));
        }

        [Test]
        public void ControlsHint_FollowsInputMode_ShowsLayoutLetters_AndNeverCatchesThePointer()
        {
            SaveManager sm = CreateSaveManager();
            var loc = new LocalizationService();
            var inputMode = new InputModeService(InputMode.KeyboardMouse, listenToInputSystem: false);

            var ftueGo = Track(new GameObject("GameplayFtueKeyboard", typeof(RectTransform), typeof(GameplayFtueUI)));
            var canvasRect = (RectTransform)ftueGo.transform;
            canvasRect.sizeDelta = new Vector2(1080f, 1920f); // a desktop browser window in portrait

            var ftue = ftueGo.GetComponent<GameplayFtueUI>();
            ftue.Construct(sm, loc, inputModeService: inputMode);
            ftue.InitializeFtue();

            FtueControlsHint hint = ftue.ControlsHint;
            Assert.IsNotNull(hint);
            UiTheme theme = UiTheme.Current;

            // Mouse and keyboard: the cursor on the loop, OR, and the key tiles.
            Assert.IsTrue(hint.IsVisible);
            Assert.IsTrue(hint.IsGestureShown);
            Assert.IsTrue(hint.AreKeysShown);
            Assert.IsFalse(hint.IsStickShown);
            Assert.AreSame(theme.controlsCursor, hint.PointerSprite);
            Assert.Less(hint.transform.localScale.x, 1f, "Cursor, OR and both key clusters are wider than a portrait window");
            Assert.LessOrEqual(hint.WidthShare, 0.941f, "The hint is scaled down to fit the window");
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_CONTROLS_HOLD), hint.GestureCaption);
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_CONTROLS_KEYS), hint.KeysCaption);
            for (int i = 0; i < 4; i++)
            {
                string letter = hint.GetWasdLabel(i);
                Assert.IsTrue(letter != null && letter.Length == 1 && letter[0] >= 'A' && letter[0] <= 'Z',
                    $"Key tile {i} shows a Latin capital letter (layout letter or W A S D), got '{letter}'");
            }

            // Touch: only the hand on the loop.
            Assert.IsTrue(inputMode.RegisterActivity(InputMode.Touch, 100.0));
            Assert.IsTrue(hint.IsGestureShown);
            Assert.IsFalse(hint.AreKeysShown);
            Assert.AreSame(theme.controlsHand, hint.PointerSprite);
            Assert.AreEqual(1f, hint.transform.localScale.x, 1e-4f, "The touch gesture alone fits at full size");
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_CONTROLS_DRAG), hint.GestureCaption);

            // Gamepad: the stick only.
            Assert.IsTrue(inputMode.RegisterActivity(InputMode.Gamepad, 200.0));
            Assert.IsFalse(hint.IsGestureShown);
            Assert.IsTrue(hint.IsStickShown);

            // No Skip button: nothing on the picture catches a press, which starts the joystick or the mouse run.
            Assert.IsFalse(hint.BlocksPointer);
            Assert.AreEqual(0, hint.GetComponentsInChildren<Selectable>(true).Length, "The controls picture has no buttons");
            foreach (Graphic graphic in hint.GetComponentsInChildren<Graphic>(true))
            {
                Assert.IsFalse(graphic.raycastTarget, $"{graphic.name} must not catch the pointer");
            }

            ftue.DismissMoveHint();
            Assert.IsTrue(ftue.HasDismissedMoveHint);
            Assert.IsFalse(ftue.IsMoveHintVisible);
            Assert.IsFalse(hint.IsVisible);
        }

        [Test]
        public void ControlsHint_LightsWhatIsPressed_AndLeavesInAShortBeat()
        {
            SaveManager sm = CreateSaveManager();
            var loc = new LocalizationService();
            var inputMode = new InputModeService(InputMode.KeyboardMouse, listenToInputSystem: false);

            var ftueGo = Track(new GameObject("GameplayFtuePress", typeof(RectTransform), typeof(GameplayFtueUI)));
            ((RectTransform)ftueGo.transform).sizeDelta = new Vector2(1920f, 1080f);
            var ftue = ftueGo.GetComponent<GameplayFtueUI>();
            ftue.Construct(sm, loc, inputModeService: inputMode);
            ftue.InitializeFtue();

            FtueControlsHint hint = ftue.ControlsHint;
            UiTheme theme = UiTheme.Current;
            var group = hint.GetComponent<CanvasGroup>();
            Assert.IsTrue(hint.IsVisible && hint.AreKeysShown);

            // The keys the player holds sink and turn gold; the others stay white.
            hint.ApplyPress(FtueControlsHint.Press.W | FtueControlsHint.Press.Right);
            Assert.AreEqual(theme.gold, hint.GetKeyFaceColor(0), "W is lit");
            Assert.AreEqual(theme.gold, hint.GetKeyFaceColor(7), "The right arrow is lit");
            for (int i = 1; i < 7; i++) Assert.AreEqual(theme.textPrimary, hint.GetKeyFaceColor(i), $"Tile {i} is not pressed");
            Assert.AreEqual(theme.textPrimary, hint.PointerColor);

            // Holding the mouse button presses the cursor; released keys go back.
            hint.ApplyPress(FtueControlsHint.Press.Pointer);
            Assert.AreEqual(theme.gold, hint.PointerColor);
            Assert.AreEqual(theme.textPrimary, hint.GetKeyFaceColor(0));

            // Lighting and the exit run every frame: no allocations.
            // Warm-up: the first change of each graphic registers it for a canvas rebuild once.
            for (int i = 0; i < 8; i++) hint.ApplyPress((FtueControlsHint.Press)(1 << i));
            hint.ApplyPress(FtueControlsHint.Press.None);
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 8; i++) hint.ApplyPress((FtueControlsHint.Press)(1 << i));
            hint.ApplyPress(FtueControlsHint.Press.None);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Lighting a key must not allocate");

            // First move with D: the exit keeps the keys in focus, fades the cursor and OR first.
            hint.ApplyPress(FtueControlsHint.Press.D);
            ftue.DismissMoveHint();
            Assert.IsFalse(hint.IsVisible);
            Assert.IsTrue(hint.IsLeaving);
            Assert.IsTrue(hint.gameObject.activeSelf, "The exit plays before the object hides");
            Assert.AreEqual((int)FtueControlsHint.Block.Keys, hint.LeaveFocus);

            hint.TickLeave(0.05f); // warm-up, as above
            GcAllocs.Begin();
            hint.TickLeave(0.4f);
            allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "The exit beat must not allocate");
            Assert.AreEqual(0f, hint.GetBlockAlpha(FtueControlsHint.Block.Gesture), 0.01f, "The cursor block the player did not use is gone");
            Assert.AreEqual(0f, hint.GetBlockAlpha(FtueControlsHint.Block.Or), 0.01f);
            Assert.AreEqual(1f, hint.GetBlockAlpha(FtueControlsHint.Block.Keys), 1e-4f, "The keys stay");
            Assert.AreEqual(1f, group.alpha, 1e-4f, "The used block holds for a moment before the hint fades");
            Assert.AreEqual(theme.gold, hint.GetKeyFaceColor(3), "D stays lit");

            hint.TickLeave(0.6f);
            Assert.Less(group.alpha, 0.9f, "Then the whole hint fades");
            Assert.Less(hint.transform.localScale.x, 1f, "and shrinks a little as it sinks");

            hint.TickLeave(FtueControlsHint.LEAVE_SECONDS);
            Assert.IsFalse(hint.IsLeaving);
            Assert.IsFalse(hint.gameObject.activeSelf);
            Assert.AreEqual(FtueControlsHint.Press.None, hint.ShownPress);
            Assert.AreEqual(1f, hint.GetBlockAlpha(FtueControlsHint.Block.Gesture), 1e-4f, "Blocks are restored for a later Show");
            Assert.AreEqual(1f, hint.transform.localScale.x, 1e-4f);
        }

        [Test]
        public void ControlsHintArt_IsSmoothArtBoundInTheme_WithHotspotPivots()
        {
            UiTheme theme = AssetDatabase.LoadAssetAtPath<UiTheme>("Assets/Resources/UiTheme.asset");
            Assert.IsNotNull(theme);
            Sprite[] art = { theme.controlsLoop, theme.controlsHand, theme.controlsCursor, theme.controlsStick, theme.controlsKeycap, theme.controlsKeyArrow };
            foreach (Sprite sprite in art)
            {
                Assert.IsNotNull(sprite, "Every controls sprite is bound (ControlsHintArtGenerator + UiThemeApplier.EnsureThemeAsset)");
                StringAssert.StartsWith("Assets/_UI/Kit/Controls/", AssetDatabase.GetAssetPath(sprite));
                Assert.Greater(sprite.texture.mipmapCount, 1, $"{sprite.name}: mipmaps keep the edges smooth in a small iframe");
            }

            Vector2 Pivot01(Sprite s) => new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height);
            Assert.GreaterOrEqual(theme.controlsLoop.rect.width / FtueControlsHint.ART_PX_PER_UNIT, FtueControlsHint.LOOP_RADIUS_X * 2f,
                "The loop art covers the path the pointer travels");
            Assert.That(Pivot01(theme.controlsLoop).x, Is.EqualTo(0.5f).Within(0.01f), "Loop pivot is the centre of the path");
            Vector2 cursor = Pivot01(theme.controlsCursor);
            Assert.IsTrue(cursor.x < 0.3f && cursor.y > 0.8f, $"Cursor pivot is its tip (top left), got {cursor}");
            Vector2 hand = Pivot01(theme.controlsHand);
            Assert.IsTrue(hand.y > 0.8f, $"Hand pivot is the fingertip (top), got {hand}");
            Assert.Greater(Pivot01(theme.controlsKeycap).y, 0.5f, "Keycap pivot is the centre of the face, above the bottom lip");
        }

        [Test]
        public void RunStartGate_HoldsOnlyTheFirstRealRun_AndOpensOnceOnTheFirstMove()
        {
            var moveInput = new MoveInputService();
            moveInput.SetOverride(Vector2.zero);

            SaveManager firstRun = CreateSaveManager();
            Assert.IsTrue(firstRun.IsFirstRun);
            SaveManager laterRun = CreateSaveManager();
            laterRun.Data.totalRuns = 1;
            var attract = new RunLaunchContext();
            attract.SetAttract();

            Assert.IsTrue(ResolveGate(firstRun, null, moveInput).IsHolding, "First real run waits for the first move");
            Assert.IsTrue(ResolveGate(firstRun, new RunLaunchContext(), moveInput).IsHolding);
            Assert.IsFalse(ResolveGate(laterRun, null, moveInput).IsHolding, "Later runs start at once");
            Assert.IsFalse(ResolveGate(firstRun, attract, moveInput).IsHolding, "The attract fight never waits");
            Assert.IsFalse(ResolveGate(null, null, moveInput).IsHolding, "No save: nothing to hold for");

            RunStartGate gate = ResolveGate(firstRun, null, moveInput);
            int released = 0;
            gate.Released += () => released++;

            // A tiny stick drift below the threshold does not start the run.
            moveInput.SetOverride(new Vector2(0.05f, 0f));
            gate.Tick();
            Assert.IsTrue(gate.IsHolding);

            moveInput.SetOverride(new Vector2(-1f, 0f));
            gate.Tick();
            gate.Tick();
            Assert.IsFalse(gate.IsHolding);
            Assert.AreEqual(1, released, "Released fires once");

            moveInput.SetOverride(Vector2.zero);
            gate.Tick();
            Assert.IsFalse(gate.IsHolding, "Standing still again does not hold the run");
        }

        private static RunStartGate ResolveGate(SaveManager save, RunLaunchContext launch, MoveInputService moveInput)
        {
            var builder = new ContainerBuilder();
            if (save != null) builder.RegisterInstance(save);
            if (launch != null) builder.RegisterInstance(launch);
            builder.RegisterInstance(moveInput);
            builder.Register<RunStartGate>(Lifetime.Singleton);
            return builder.Build().Resolve<RunStartGate>();
        }

        [Test]
        public void GameOverUI_FirstRun_KeepsRestart_AndPulsesMenu_WithoutATimer()
        {
            // Details of the dimmed focus step: GameOverFirstRunTests (plan 21.16).
            MethodInfo apply = typeof(GameOverUI).GetMethod("ApplyFirstRunNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(apply);

            GameOverUI Build(SaveManager save, out Button restart, out Button menuBtn)
            {
                var go = Track(new GameObject("GameOverFtue", typeof(RectTransform), typeof(GameOverUI)));
                restart = new GameObject("Restart", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
                restart.transform.SetParent(go.transform, false);
                menuBtn = new GameObject("Menu", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
                menuBtn.transform.SetParent(go.transform, false);
                var ui = go.GetComponent<GameOverUI>();
                SetPrivate(ui, "restartButton", restart);
                SetPrivate(ui, "menuButton", menuBtn);
                ui.Construct(null, null, saveManager: save);
                return ui;
            }

            SaveManager first = CreateSaveManager();
            GameOverUI firstUi = Build(first, out Button firstRestart, out Button firstMenu);
            Assert.IsTrue(firstUi.IsFirstRunGameOver);
            apply.Invoke(firstUi, null);
            Assert.IsTrue(firstRestart.gameObject.activeSelf, "Both buttons on the first run's Game Over");
            Assert.IsTrue(firstMenu.TryGetComponent(out PulseUI pulse) && pulse.enabled);
            Assert.IsTrue(firstUi.IsFirstRunStepActive);
            Assert.IsNull(typeof(GameOverUI).GetMethod("TickAutoMenu"), "No timed exit to the menu");

            SaveManager later = CreateSaveManager();
            later.ReplaceDataInMemory(new SaveData { totalRuns = 2 }, saveToActiveStorage: false);
            GameOverUI laterUi = Build(later, out Button laterRestart, out _);
            Assert.IsFalse(laterUi.IsFirstRunGameOver);
            apply.Invoke(laterUi, null);
            Assert.IsTrue(laterRestart.gameObject.activeSelf);
            Assert.IsFalse(laterUi.IsFirstRunStepActive, "Later runs keep the normal Game Over");
        }

        [Test]
        public void Scenes_GameplayAndMainMenu_HaveFtueHostsWired_AndNoLegacyPills()
        {
            // The pre-21.16 pills and the menu glow were deleted after the author approved the new look (10.12.2026).
            string[] legacy = { "FtueMoveHint", "FtueLevelUpHint", "FtueUltimateHint", "FtueUpgradesGlow", "FtueUpgradesHint" };
            void AssertNoLegacy(UnityEngine.SceneManagement.Scene scene)
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    {
                        Assert.IsFalse(System.Array.IndexOf(legacy, t.name) >= 0, $"{scene.name}: legacy onboarding pill {t.name}");
                    }
                }
            }

            WithScene(GameplayPath, scene =>
            {
                List<GameplayFtueUI> ftues = FindInScene<GameplayFtueUI>(scene);
                Assert.AreEqual(1, ftues.Count, "Gameplay.unity must have exactly one GameplayFtueUI");
                GameplayFtueUI ftue = ftues[0];

                var hudHost = (RectTransform)GetPrivate(ftue, "hudHost");
                Assert.IsNotNull(hudHost, "GameplayFtueUI.hudHost must be wired");
                Assert.AreEqual("SafeAreaHUD", hudHost.name, "The controls picture lives in the HUD safe area");

                var ultRing = (GameObject)GetPrivate(ftue, "ultimateHighlightRing");
                Assert.IsNotNull(ultRing, "GameplayFtueUI.ultimateHighlightRing must be wired");
                Assert.IsFalse(ultRing.activeSelf);
                foreach (Graphic g in ultRing.GetComponentsInChildren<Graphic>(true))
                {
                    Assert.IsFalse(g.raycastTarget, $"{ultRing.name}/{g.name} must not block raycasts");
                }
                AssertNoLegacy(scene);
            });

            WithScene(MainMenuPath, scene =>
            {
                MainMenuUI menu = FindInScene<MainMenuUI>(scene)[0];
                var host = (RectTransform)GetPrivate(menu, "ftueHost");
                Assert.IsNotNull(host, "MainMenuUI.ftueHost must be wired");
                Assert.AreEqual("SafeAreaRoot", host.name, "The onboarding dim covers every menu page");
                AssertNoLegacy(scene);
            });
        }
    }
}
