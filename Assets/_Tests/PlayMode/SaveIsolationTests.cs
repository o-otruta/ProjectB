using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Meta;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// A bot batch or a frame test ends with its Gameplay run still alive. That run keeps checkpointing and killing, so
    /// the isolation scope must not hand the player's save back until the run is gone: otherwise the next load counts an
    /// interrupted run and the bot's coins and best-in-run achievement progress land in the real save.
    /// </summary>
    public sealed class SaveIsolationTests
    {
        private const string KILLS_IN_RUN = "kills_in_run_2000";

        private bool hadSave;
        private string savedJson;
        private string playerJson;
        private SaveManager save;

        [SetUp]
        public void SetUp()
        {
            BalanceBotSaveIsolationScope.RestorePendingBackupIfAny();
            hadSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            savedJson = hadSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;

            playerJson = JsonUtility.ToJson(new SaveData { coins = 100 });
            PlayerPrefs.SetString(SaveManager.SAVE_KEY, playerJson);
            PlayerPrefs.Save();
            save = new SaveManager();
        }

        [TearDown]
        public void TearDown()
        {
            save?.Dispose();
            BalanceBotSaveIsolationScope.RestorePendingBackupIfAny();
            if (hadSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, savedJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
        }

        [UnityTest]
        public IEnumerator Restore_WaitsForTheIsolatedRun_ThenHandsBackTheUntouchedSave()
        {
            yield return EndLeftoverRuns();
            Scene runScene = SceneManager.CreateScene("IsolatedBotRun");
            var runGo = new GameObject("BotRun");
            SceneManager.MoveGameObjectToScene(runGo, runScene);
            runGo.AddComponent<GameManager>();

            var scope = new BalanceBotSaveIsolationScope(save);
            save.ApplyRunProgressDelta(5, 40, 1, 120, 30f, setRunInProgress: true);
            scope.Dispose();

            Assert.IsTrue(scope.IsWaitingForRun, "the batch ended with its run alive");
            Assert.IsInstanceOf<InMemorySaveStorage>(save.Storage);

            // The run keeps playing after the batch: checkpoints, kills and best-in-run progress.
            save.ApplyRunProgressDelta(6, 10, 0, 1480, 10f);
            save.UpdateAchievementProgress(KILLS_IN_RUN, 1480, saveImmediately: true);
            Assert.AreEqual(playerJson, PlayerPrefs.GetString(SaveManager.SAVE_KEY), "the player's save is untouched while the run lives");

            yield return SceneManager.UnloadSceneAsync(runScene);

            Assert.IsFalse(scope.IsWaitingForRun);
            Assert.IsFalse(BalanceBotSaveIsolationScope.HasPendingBackup());
            Assert.IsInstanceOf<PlayerPrefsSaveStorage>(save.Storage);
            Assert.AreEqual(playerJson, PlayerPrefs.GetString(SaveManager.SAVE_KEY));
            Assert.IsFalse(save.Data.runInProgress);
            Assert.AreEqual(0, save.Data.totalRuns, "no interrupted run is counted on reload");
            Assert.AreEqual(100, save.Data.coins);
            Assert.IsFalse(save.Data.achievementProgress.ContainsKey(KILLS_IN_RUN), "the bot's kills stay out of the save");
        }

        [UnityTest]
        public IEnumerator Restore_IsImmediate_WithoutAGameplayRun()
        {
            yield return EndLeftoverRuns();
            var scope = new BalanceBotSaveIsolationScope(save);
            save.AddCoins(500);
            scope.Dispose();

            Assert.IsFalse(scope.IsWaitingForRun);
            Assert.IsInstanceOf<PlayerPrefsSaveStorage>(save.Storage);
            Assert.AreEqual(100, save.Data.coins);
            Assert.AreEqual(playerJson, PlayerPrefs.GetString(SaveManager.SAVE_KEY));
        }

        /// <summary>Earlier Play Mode tests may leave Gameplay loaded; unload only the scenes that hold a run.</summary>
        private static IEnumerator EndLeftoverRuns()
        {
            var scenes = new List<Scene>();
            foreach (GameManager manager in Object.FindObjectsByType<GameManager>(FindObjectsSortMode.None))
            {
                Scene scene = manager.gameObject.scene;
                if (!manager.IsAttractMode && scene.IsValid() && !scenes.Contains(scene)) scenes.Add(scene);
            }
            if (scenes.Count == 0) yield break;

            Scene placeholder = SceneManager.CreateScene("SaveIsolationTests");
            SceneManager.SetActiveScene(placeholder);
            foreach (Scene scene in scenes)
            {
                if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            }
        }
    }
}
