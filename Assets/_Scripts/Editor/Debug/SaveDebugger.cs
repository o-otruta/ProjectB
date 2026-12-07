#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using ProjectB.Meta;

namespace ProjectB.Editor
{
    public static class SaveDebugger
    {
        [MenuItem("ProjectB/Save Data/Print Save Data")]
        public static void PrintSaveData()
        {
            if (PlayerPrefs.HasKey(SaveManager.SAVE_KEY))
            {
                string json = PlayerPrefs.GetString(SaveManager.SAVE_KEY);
                Debug.Log($"<color=green><b>Current Save Data:</b></color>\n{json}");
            }
            else
            {
                Debug.LogWarning("No save data found in PlayerPrefs.");
            }
        }

        [MenuItem("ProjectB/Save Data/Clear Save Data")]
        public static void ClearSaveData()
        {
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
            Debug.Log("<color=red><b>Save Data Cleared!</b></color>");
        }
        
        [MenuItem("ProjectB/Save Data/Add 1000 Coins")]
        public static void AddCoins()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[SaveDebugger] Use runtime SaveManager in Play Mode to avoid desync!");
                return;
            }

            SaveData data = new SaveData();
            if (PlayerPrefs.HasKey(SaveManager.SAVE_KEY))
            {
                data = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(SaveManager.SAVE_KEY));
            }
            data.coins += 1000;
            PlayerPrefs.SetString(SaveManager.SAVE_KEY, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            Debug.Log($"<color=yellow><b>Added 1000 coins! Total: {data.coins}</b></color>");
        }

        [MenuItem("ProjectB/Save Data/Add 25 Boss Shards")]
        public static void AddBossShards()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[SaveDebugger] Use runtime SaveManager in Play Mode to avoid desync!");
                return;
            }

            string json = PlayerPrefs.GetString(SaveManager.SAVE_KEY, string.Empty);
            SaveData data = string.IsNullOrEmpty(json) ? new SaveData() : JsonUtility.FromJson<SaveData>(json) ?? new SaveData();
            data.bossShards += 25;
            data.totalBossShardsEarned += 25;
            PlayerPrefs.SetString(SaveManager.SAVE_KEY, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            Debug.Log($"<color=yellow><b>Added 25 Boss Shards! Total: {data.bossShards}</b></color>");
        }

        [MenuItem("ProjectB/Save Data/Add 5000 Coins")]
        public static void Add5000Coins()
        {
            if (!TryLoadOutsidePlayMode(out SaveData data)) return;
            data.coins += 5000;
            Store(data);
            Debug.Log($"<color=yellow><b>Added 5000 coins! Total: {data.coins}</b></color>");
        }

        /// <summary>Sprint 21.6: clears every bought Constellation star (no refund).</summary>
        [MenuItem("ProjectB/Save Data/Reset Constellation")]
        public static void ResetConstellation()
        {
            if (!TryLoadOutsidePlayMode(out SaveData data)) return;
            data.talentLevels?.Clear();
            Store(data);
            Debug.Log("<color=yellow><b>Constellation reset (no refund).</b></color>");
        }

        private static bool TryLoadOutsidePlayMode(out SaveData data)
        {
            data = null;
            if (Application.isPlaying)
            {
                Debug.LogWarning("[SaveDebugger] Use runtime SaveManager in Play Mode to avoid desync!");
                return false;
            }
            string json = PlayerPrefs.GetString(SaveManager.SAVE_KEY, string.Empty);
            data = string.IsNullOrEmpty(json) ? new SaveData() : JsonUtility.FromJson<SaveData>(json) ?? new SaveData();
            return true;
        }

        private static void Store(SaveData data)
        {
            PlayerPrefs.SetString(SaveManager.SAVE_KEY, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }
    }
}
#endif
