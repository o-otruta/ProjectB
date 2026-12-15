using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Attract;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Visuals;

namespace ProjectB.Tests.PlayMode
{
    public class AttractModePlayModeTests
    {
        private bool hadOriginalSave;
        private string originalSaveJson;
        private float originalTimeScale;

        [SetUp]
        public void SetUp()
        {
            originalTimeScale = Time.timeScale;
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;

            // Prepare a non-first-run save with 2+ unlocked heroes.
            var data = new SaveData();
            data.totalRuns = 3;
            data.ftueMenuFlowCompleted = true;
            data.coins = 250;
            data.bossShards = 2;
            if (!data.unlockedHeroIds.Contains("mage")) data.unlockedHeroIds.Add("mage");
            if (!data.unlockedHeroIds.Contains("ranger")) data.unlockedHeroIds.Add("ranger");
            PlayerPrefs.SetString(SaveManager.SAVE_KEY, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            if (RootServices.TryResolve<SaveManager>(out var existingSave))
            {
                existingSave.Load();
            }
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = originalTimeScale;

            if (hadOriginalSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
            if (RootServices.TryResolve<SaveManager>(out var existingSave))
            {
                existingSave.Load();
            }

            if (RootServices.TryResolve<RunLaunchContext>(out var ctx))
            {
                ctx.SetNormal();
            }
            if (RootServices.TryResolve<AudioManager>(out var am))
            {
                am.SetGameplaySfxMultiplier(1f);
            }
        }

        private static IEnumerator LoadBootAndWaitMenuAttract(float timeoutSec = 12f)
        {
            AsyncOperation loadBoot = SceneManager.LoadSceneAsync("Boot", LoadSceneMode.Single);
            while (loadBoot != null && !loadBoot.isDone) yield return null;

            float deadline = Time.realtimeSinceStartup + timeoutSec;
            MenuAttractHost host = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                host = Object.FindAnyObjectByType<MenuAttractHost>();
                if (host != null && host.IsAttractLoaded) break;
                yield return null;
            }
            Assert.IsNotNull(host, "MenuAttractHost must exist in MainMenu");
            Assert.IsTrue(host.IsAttractLoaded, "Attract Gameplay scene must finish loading additively");
            yield return null;
        }

        [UnityTest]
        public IEnumerator AttractMode_60sSimulatedFight_ZeroSaveOrMetaLeak_AndSingleAudioAndEventSystem()
        {
            yield return LoadBootAndWaitMenuAttract();

            Assert.IsTrue(RootServices.TryResolve<SaveManager>(out var saveManager));
            Assert.IsTrue(RootServices.TryResolve<AudioManager>(out var audioManager));
            Assert.IsTrue(RootServices.TryResolve<RunLaunchContext>(out var launchCtx));
            Assert.IsTrue(launchCtx.IsAttract);

            string snapshotJson = SaveWithoutPlaytimeClock(saveManager.Data);
            Assert.IsFalse(saveManager.Data.runInProgress, "Attract must never mark runInProgress");
            Assert.AreEqual(MusicType.Menu, audioManager.CurrentMusic, "Menu music must stay playing in Attract mode");
            Assert.AreEqual(0f, audioManager.GameplaySfxMultiplier, 0.001f, "Attract mode must mute Gameplay SFX");

            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length, "Exactly 1 active AudioListener");
            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude).Length, "Exactly 1 active EventSystem");

            var gm = Object.FindAnyObjectByType<GameManager>();
            var wm = Object.FindAnyObjectByType<EnemySpawner>();
            Assert.IsNotNull(gm);
            Assert.IsTrue(gm.IsAttractMode);
            Assert.IsNotNull(wm);

            // Simulate 60 seconds of Attract combat (accelerated cleanly via timeScale = 6).
            Time.timeScale = 6f;
            float targetRealEnd = Time.realtimeSinceStartup + 10.2f;
            while (Time.realtimeSinceStartup < targetRealEnd)
            {
                yield return null;
            }
            Time.timeScale = 1f;
            yield return null;

            Assert.Greater(wm.Registry.Count, 15, "Attract wave should keep enemies alive");
            string afterJson = SaveWithoutPlaytimeClock(saveManager.Data);
            Assert.AreEqual(snapshotJson, afterJson, "SaveData apart from the playtime clock must remain byte-for-byte identical during Attract fight");
            Assert.IsFalse(saveManager.Data.runInProgress);
            Assert.AreEqual(MusicType.Menu, audioManager.CurrentMusic);
            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length);
            Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude).Length);
        }

        private static string SaveWithoutPlaytimeClock(SaveData data)
        {
            // The gift clock counts time in the menu, including during an Attract fight.
            var snapshot = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
            snapshot.giftDay = string.Empty;
            snapshot.giftSecondsToday = 0f;
            return JsonUtility.ToJson(snapshot);
        }

        [UnityTest]
        public IEnumerator AttractMode_LiveHeroSwitch_And_SlowDeviceFallback_WorkCleanly()
        {
            yield return LoadBootAndWaitMenuAttract();

            var host = Object.FindAnyObjectByType<MenuAttractHost>();
            var heroSel = Object.FindAnyObjectByType<HeroSelectionUI>();
            Assert.IsNotNull(heroSel);

            var hh = Object.FindAnyObjectByType<HeroHealth>();
            string firstHeroId = hh.ActiveHeroData != null ? hh.ActiveHeroData.id : string.Empty;
            Assert.AreEqual("knight", firstHeroId);
            int changesBefore = host.SelectionChanges;
            float heroYBefore = hh.transform.position.y;

            // Browsing the hero card (22.10): Mage, Ranger, then the locked Necromancer, which the card does not select.
            heroSel.SelectNext();
            yield return null;
            heroSel.SelectNext();
            yield return null;
            heroSel.SelectNext();
            yield return null;
            Assert.AreEqual(firstHeroId, hh.ActiveHeroData.id, "the background waits until browsing settles");

            float switchDeadline = Time.realtimeSinceStartup + 3f;
            while (hh.ActiveHeroData.id == firstHeroId && Time.realtimeSinceStartup < switchDeadline) yield return null;
            Assert.AreEqual("ranger", hh.ActiveHeroData.id, "the last unlocked hero of the series fights behind the menu");
            Assert.AreEqual(changesBefore + 1, host.SelectionChanges, "a series of presses gives one switch");

            // The new hero starts where the fight began, at its own height: the body's Y is frozen, and a reset to y = 0
            // sank the hero a metre into the floor (its lower half drawn as the occluded silhouette, stuck in the ground).
            var session = Object.FindAnyObjectByType<GameLifetimeScope>().Container.Resolve<AttractSessionController>();
            Rigidbody heroBody = hh.GetComponent<Rigidbody>();
            Assert.AreEqual(heroYBefore, session.HeroSpawn.y, 0.01f);
            Vector3 fromSpawn = hh.transform.position - session.HeroSpawn;
            Assert.AreEqual(0f, fromSpawn.y, 0.01f, "the hero keeps its height after the switch");
            fromSpawn.y = 0f;
            Assert.Less(fromSpawn.magnitude, 1.5f, "the switch puts the hero back where the fight began");
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(heroYBefore, hh.transform.position.y, 0.01f, "the hero stays at its height");
            Assert.AreEqual(heroYBefore, heroBody.position.y, 0.01f, "the body is where the transform is");

            // Browsing maps on the hub (22.5a6):
            // 1) Poison Swamp (Locked, inGame): background switches to Swamp_Attract while PLAY stays disabled.
            var mainMenu = Object.FindAnyObjectByType<MainMenuUI>();
            var mapSel = Object.FindAnyObjectByType<MapSelectionUI>();
            Assert.IsNotNull(mapSel);
            RootServices.TryResolve(out MapSelectionService maps);
            MapData forest = maps.Maps[0];
            MapData swamp = maps.Maps[1];
            mapSel.SelectNext();
            float mapDeadline = Time.realtimeSinceStartup + 8f;
            while ((host.AttractMap != swamp || !host.IsAttractLoaded || host.IsBusyForQuietWork)
                   && Time.realtimeSinceStartup < mapDeadline)
            {
                yield return null;
            }
            Assert.AreSame(swamp, host.AttractMap, "a locked in-game map must switch the menu background");
            Assert.IsTrue(host.IsAttractLoaded);
            if (mainMenu != null && mainMenu.PlayButton != null)
            {
                Assert.IsFalse(mainMenu.PlayButton.interactable, "PLAY must remain disabled on locked Swamp");
            }
            var swampScope = Object.FindAnyObjectByType<GameLifetimeScope>();
            Assert.IsNotNull(swampScope);
            Assert.AreSame(swamp.attractArena, swampScope.Container.Resolve<ArenaGenerator>().Config,
                "Swamp attract background must use ArenaConfig_Swamp_Attract");
            Assert.AreSame(swamp, swampScope.Container.Resolve<RunScheduleProvider>().Map);

            // 2) Ice Waste is locked and has its own live arena and four-minute roster.
            MapData ice = maps.Maps[2];
            mapSel.SelectNext();
            mapDeadline = Time.realtimeSinceStartup + 8f;
            while ((host.AttractMap != ice || !host.IsAttractLoaded || host.IsBusyForQuietWork)
                   && Time.realtimeSinceStartup < mapDeadline)
                yield return null;
            Assert.AreSame(ice, host.AttractMap);
            Assert.IsTrue(host.IsAttractLoaded);
            Assert.IsFalse(host.IsUsingStaticBackdrop);
            Assert.IsFalse(mainMenu.PlayButton.interactable, "PLAY must remain disabled on locked Ice Waste");
            Assert.IsTrue(RootServices.TryResolve<LocalizationService>(out var localization));
            Assert.IsTrue(mapSel.GetComponentsInChildren<TMPro.TMP_Text>()
                .Any(label => label.text == localization.Get(ice.unlockRequirementKey)));
            var iceScope = Object.FindAnyObjectByType<GameLifetimeScope>().Container;
            var iceArena = iceScope.Resolve<ArenaGenerator>();
            Assert.AreSame(ice.attractArena, iceArena.Config);
            Assert.AreSame(ice, iceScope.Resolve<RunScheduleProvider>().Map);
            Assert.That(iceArena.GeyserPositions.Count, Is.InRange(20, 34));
            Assert.AreEqual(iceArena.GeyserPositions.Count, iceScope.Resolve<IceGeyserSystem>().Count);
            Assert.That(iceArena.SpawnedBarrels, Is.Empty);
            Assert.IsNull(iceArena.ActiveShrine);
            Assert.IsNotNull(Shader.GetGlobalTexture("_FrozenLakes"));
            Assert.IsNotNull(iceScope.Resolve<AmbientParticlesService>().Instance);
            Assert.IsFalse(iceScope.Resolve<HailEvent>().IsActive);
            var spawner = iceScope.Resolve<EnemySpawner>();
            float spawnDeadline = Time.realtimeSinceStartup + 4f;
            while (spawner.Registry.Count == 0 && Time.realtimeSinceStartup < spawnDeadline) yield return null;
            Assert.That(spawner.Registry.Count, Is.Positive);
            var earlyEnemies = ice.runSchedule.enemies.Where(slot => slot.debutSeconds <= 240f)
                .Select(slot => slot.enemy).ToArray();
            Assert.IsTrue(spawner.Registry.Enemies.All(enemy => earlyEnemies.Contains(enemy.EnemyData)));

            // 3) Browsing the future fire map leaves the Ice Waste backdrop, then wraps to Forest.
            mapSel.SelectNext();
            yield return new WaitForSecondsRealtime(1f);
            Assert.AreSame(ice, host.AttractMap);
            mapSel.SelectNext();
            mapDeadline = Time.realtimeSinceStartup + 8f;
            while ((host.AttractMap != forest || !host.IsAttractLoaded || host.IsBusyForQuietWork)
                   && Time.realtimeSinceStartup < mapDeadline)
            {
                yield return null;
            }
            Assert.AreSame(forest, host.AttractMap, "browsing back must restore Forest menu background");
            Assert.IsTrue(host.IsAttractLoaded);

            // A device too slow even for the calm fight -> the static backdrop unloads Gameplay cleanly. The host gets a
            // state of its own, so the root one (shared by the next tests) keeps the live fight.
            Assert.IsTrue(RootServices.TryResolve<MenuBackgroundState>(out var rootState));
            RootServices.TryResolve<RunLaunchContext>(out var launchCtx);
            RootServices.TryResolve<SelectedHeroService>(out var heroService);
            RootServices.TryResolve<AudioManager>(out var audio);
            var slowDevice = new MenuBackgroundState();
            try
            {
                host.Construct(launchCtx, slowDevice, heroService, audio);
                slowDevice.ReportLiveTooSlow();
                slowDevice.ReportLiveTooSlow();
                float deadline = Time.realtimeSinceStartup + 4f;
                while (host.IsAttractLoaded && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsFalse(host.IsAttractLoaded, "Falling back to Static must unload additive Gameplay");
                Assert.IsTrue(host.IsUsingStaticBackdrop);
                Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length);
            }
            finally
            {
                MenuBackgroundState.SetCurrent(rootState);
            }
        }

        [UnityTest]
        public IEnumerator AttractMode_ThreeCycleMenuGameplayMenu_NoDuplicateListenersOrRunawayObjects()
        {
            yield return LoadBootAndWaitMenuAttract();

            double memStartMb = System.GC.GetTotalMemory(true) / (1024d * 1024d);
            var counts = new List<int>(3);
            for (int cycle = 0; cycle < 3; cycle++)
            {
                var mainMenu = Object.FindAnyObjectByType<MainMenuUI>();
                Assert.IsNotNull(mainMenu);
                mainMenu.StartGame();

                float deadline = Time.realtimeSinceStartup + 8f;
                GameManager gm = null;
                while (Time.realtimeSinceStartup < deadline)
                {
                    gm = Object.FindAnyObjectByType<GameManager>();
                    if (gm != null && !gm.IsAttractMode && SceneManager.GetSceneByName("Gameplay").isLoaded && !SceneManager.GetSceneByName("MainMenu").isLoaded)
                        break;
                    yield return null;
                }
                Assert.IsNotNull(gm);
                Assert.IsFalse(gm.IsAttractMode, $"Cycle {cycle}: PLAY must launch Normal Gameplay");
                Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length);
                Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude).Length);

                // Return to MainMenu
                SceneManager.LoadScene("MainMenu", LoadSceneMode.Single);
                deadline = Time.realtimeSinceStartup + 10f;
                MenuAttractHost host = null;
                while (Time.realtimeSinceStartup < deadline)
                {
                    host = Object.FindAnyObjectByType<MenuAttractHost>();
                    if (host != null && host.IsAttractLoaded) break;
                    yield return null;
                }
                Assert.IsTrue(host != null && host.IsAttractLoaded, $"Cycle {cycle}: returning to MainMenu reloads Attract");
                Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length);
                Assert.AreEqual(1, Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Exclude).Length);

                counts.Add(Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include).Length);
            }

            double memEndMb = System.GC.GetTotalMemory(true) / (1024d * 1024d);
            Debug.Log($"[AttractPlayMode] 3-cycle objects: {counts[0]} -> {counts[1]} -> {counts[2]}, managedMiB: {memStartMb:F2} -> {memEndMb:F2}");
            Assert.Less(Mathf.Abs(counts[2] - counts[0]), 250, $"Object count grew unboundedly across 3 cycles: {counts[0]} -> {counts[1]} -> {counts[2]}");
        }
    }
}
