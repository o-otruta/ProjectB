#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Meta;

namespace ProjectB.Core.BalanceBot
{
    /// <summary>
    /// Isolates player SaveData (PlayerPrefs) during automated bot batches.
    /// Switches SaveManager to InMemorySaveStorage and keeps a persistent backup in PlayerPrefs
    /// so even an editor PlayMode stop or crash restores the exact pre-batch SaveData.
    /// A run started on the isolated save outlives the batch (a bot batch or a frame test ends with Gameplay still loaded),
    /// and that run keeps writing: checkpoints mark it in progress (the next load would count an interrupted run), its
    /// coins, kills and best-in-run achievement progress would land in the player's save. So the save is handed back
    /// only once no gameplay run is alive.
    /// </summary>
    public sealed class BalanceBotSaveIsolationScope : IDisposable
    {
        public const string BACKUP_ACTIVE_KEY = "ProjectB_SaveData_BotBackup_Active";
        public const string BACKUP_HAD_KEY = "ProjectB_SaveData_BotBackup_HasKey";
        public const string BACKUP_JSON_KEY = "ProjectB_SaveData_BotBackup_Json";

        private static BalanceBotSaveIsolationScope waitingScope;
        private static bool quitHookInstalled;
        private static bool applicationQuitting;

        private readonly SaveManager saveManager;
        private readonly ISaveStorage previousStorage;
        private readonly bool hadOriginalSave;
        private readonly string originalSaveJson;
        private bool restored;

        public bool HadOriginalSave => hadOriginalSave;
        public string OriginalSaveJson => originalSaveJson;
        /// <summary>Restore was asked for while a gameplay run was alive; it happens when that run's scene unloads.</summary>
        public bool IsWaitingForRun => ReferenceEquals(waitingScope, this) && !restored;

        public BalanceBotSaveIsolationScope(SaveManager saveManager)
        {
            InstallQuitHook();
            // A scope still waiting for its run hands the save back first, so this one backs up the player's save.
            waitingScope?.RestoreNow();

            this.saveManager = saveManager;
            previousStorage = saveManager != null ? saveManager.Storage : PlayerPrefsSaveStorage.Instance;
            saveManager?.SaveIfDirty();

            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;

            // Persist backup immediately in case PlayMode is aborted abruptly
            PlayerPrefs.SetInt(BACKUP_ACTIVE_KEY, 1);
            PlayerPrefs.SetInt(BACKUP_HAD_KEY, hadOriginalSave ? 1 : 0);
            if (hadOriginalSave)
            {
                PlayerPrefs.SetString(BACKUP_JSON_KEY, originalSaveJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(BACKUP_JSON_KEY);
            }
            PlayerPrefs.Save();

            if (this.saveManager != null)
            {
                this.saveManager.SetStorage(new InMemorySaveStorage(), reload: false);
            }
        }

        /// <summary>Hands the save back now, or once the gameplay run started on the isolated save is gone.</summary>
        public void Restore()
        {
            if (restored || IsWaitingForRun) return;

            if (Application.isPlaying && !applicationQuitting && IsGameplayRunAlive())
            {
                waitingScope = this;
                SceneManager.sceneUnloaded += HandleSceneUnloaded;
                return;
            }

            RestoreNow();
        }

        public void Dispose()
        {
            Restore();
        }

        private void RestoreNow()
        {
            if (restored) return;
            restored = true;
            if (ReferenceEquals(waitingScope, this))
            {
                waitingScope = null;
                SceneManager.sceneUnloaded -= HandleSceneUnloaded;
            }

            if (hadOriginalSave)
            {
                PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            }

            ClearBackupKeys();
            PlayerPrefs.Save();

            // Play Mode is ending: the player's save is already back in PlayerPrefs, and SaveManager stays on the
            // in-memory storage so whatever the teardown still writes (quit save, a destroyed run) goes nowhere.
            if (saveManager != null && !applicationQuitting)
            {
                saveManager.SetStorage(previousStorage ?? PlayerPrefsSaveStorage.Instance, reload: true);
            }
        }

        private void HandleSceneUnloaded(Scene scene)
        {
            if (!IsGameplayRunAlive()) RestoreNow();
        }

        private static bool IsGameplayRunAlive()
        {
            GameManager[] managers = UnityEngine.Object.FindObjectsByType<GameManager>(FindObjectsSortMode.None);
            for (int i = 0; i < managers.Length; i++)
            {
                if (!managers[i].IsAttractMode) return true;
            }
            return false;
        }

        private static void InstallQuitHook()
        {
            // A scope only exists in Play Mode; with domain reload off the flag survives the previous session.
            applicationQuitting = false;
            if (quitHookInstalled) return;
            quitHookInstalled = true;
            Application.quitting += HandleApplicationQuitting;
        }

        private static void HandleApplicationQuitting()
        {
            applicationQuitting = true;
            waitingScope?.RestoreNow();
        }

        public static bool HasPendingBackup()
        {
            return PlayerPrefs.GetInt(BACKUP_ACTIVE_KEY, 0) == 1;
        }

        public static bool RestorePendingBackupIfAny()
        {
            if (!HasPendingBackup()) return false;

            bool hadKey = PlayerPrefs.GetInt(BACKUP_HAD_KEY, 0) == 1;
            if (hadKey && PlayerPrefs.HasKey(BACKUP_JSON_KEY))
            {
                PlayerPrefs.SetString(SaveManager.SAVE_KEY, PlayerPrefs.GetString(BACKUP_JSON_KEY));
            }
            else
            {
                PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            }

            ClearBackupKeys();
            PlayerPrefs.Save();
            return true;
        }

        private static void ClearBackupKeys()
        {
            PlayerPrefs.DeleteKey(BACKUP_ACTIVE_KEY);
            PlayerPrefs.DeleteKey(BACKUP_HAD_KEY);
            PlayerPrefs.DeleteKey(BACKUP_JSON_KEY);
        }
    }
}
#endif
