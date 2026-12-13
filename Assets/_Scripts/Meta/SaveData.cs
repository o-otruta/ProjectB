using System.Collections.Generic;

namespace ProjectB.Meta
{
    [System.Serializable]
    public class SaveData
    {
        // --- Валюта ---
        public int coins;

        // --- Ачивки ---
        // Ключ: string ID ачивки, Значение: текущий прогресс (int)
        public SerializableDictionary<string, int> achievementProgress = new SerializableDictionary<string, int>();
        
        // Список ID выполненных ачивок
        public List<string> completedAchievements = new List<string>();

        // Члены «множественных» ачивок (уникальные герои, реакции, события): записи вида "achievementId|memberId"
        public List<string> achievementSetEntries = new List<string>();

        // Sprint 21.7e: реакции, которые игрок уже видел (id из ReactionIds) — справочник и плашка «Новая реакция»
        public List<string> discoveredReactions = new List<string>();

        // --- Разблокировки ---
        // ID разблокированных способностей (через ачивки)
        public List<string> unlockedAbilityIds = new List<string>();
        // ID разблокированных героев
        public List<string> unlockedHeroIds = new List<string>();
        // ID выбранного героя для старта забега
        public string selectedHeroId = "knight";
        public string selectedMapId = "";
        public SerializableDictionary<string, int> mapVictories = new SerializableDictionary<string, int>();
        public SerializableDictionary<string, float> mapBestRunSeconds = new SerializableDictionary<string, float>();
        // Дополнительные слоты способностей, открытые через ачивки
        public int bonusActiveSlots;
        public int bonusPassiveSlots;

        // --- Кумулятивная статистика (для ачивок) ---
        public int totalKills;
        public int totalRuns;
        // 22.1e: runs won by killing the map's boss
        public int victories;
        // 22.1f: the longest run in combat seconds (the record on Game Over and in the menu); old saves start at 0
        public float bestRunSeconds;
        public float totalPlayTime; // секунды
        // Sprint 15.1: чекпоинт активного забега, чтобы при холодном старте после выгрузки ОС не задвоить totalRuns
        public bool runInProgress;
        // 22.7: the most coins one run earned (victory bonus included); every retention coin reward scales with it
        public int bestRunCoins;

        // --- Offline income (22.7a) ---
        // Last moment the player was in the game, Unix seconds (UTC); 0 = never seen
        public long lastSeenUtc;
        // Income earned while away and not yet claimed (the hub window credits it)
        public int offlinePendingCoins;
        // Away time behind the pending income, for the window
        public long offlinePendingSeconds;

        // --- Playtime gifts (22.7b) ---
        // Local date the gifts belong to, "yyyy-MM-dd"; a later date resets them
        public string giftDay;
        // Seconds in the game that day (tab visible and focused)
        public float giftSecondsToday;
        // Bit i = gift i of the day claimed
        public int giftsClaimedMask;
        // Days in which at least one gift was opened (achievement "Regular")
        public int giftDays;

        // --- Lucky wheel (22.7c) ---
        // Tickets for the wheel (from gifts and quests); no cap
        public int wheelTickets;
        // Spins made, for the stats and later achievements
        public int wheelSpins;

        // --- Endless quests (22.7d) ---
        // The quests on the board (QuestService keeps RetentionConfig.activeQuests of them)
        public List<QuestSlotData> quests = new List<QuestSlotData>();
        // Completions per quest id: each one raises that quest's next target
        public SerializableDictionary<string, int> questCompletions = new SerializableDictionary<string, int>();
        // Quests completed in total (every third gives a wheel ticket)
        public int questsCompleted;
        // questsCompleted when the quests window was last opened (the hub badge counts the rest)
        public int questsSeen;

        // --- Настройки ---
        public const float DEFAULT_MUSIC_VOLUME = 0.85f;
        public const float DEFAULT_SFX_VOLUME = 0.85f;

        public float musicVolume = DEFAULT_MUSIC_VOLUME;
        public float sfxVolume = DEFAULT_SFX_VOLUME;
        public string languageCode = "";
        // Sprint 19.3: режим цифр урона (0 = Full, 1 = Compact, 2 = Off), по умолчанию Compact
        public int damageNumberMode = 1;
        public int screenShakeMode;
        public bool autoPickCards;

        // --- Реклама и IAP ---
        public int rewardedAdsWatchedToday;
        public string lastAdWatchDate; // ISO 8601 yyyy-MM-dd (UTC)
        public int runsSinceLastInterstitial;
        public bool adsRemoved;

        // --- Дерево Созвездий (Sprint 11, saveVersion 2) ---
        // Валюта Boss Shards: мини-боссы (+1), боссы (+5), Алтари (+2)
        public int bossShards;
        // Суммарно заработано осколков за всё время (статистика)
        public int totalBossShardsEarned;
        // Sprint 21.6: уровни звёзд Созвездия (ID звезды → купленный уровень; ключевые звёзды — 0 или 1)
        public SerializableDictionary<string, int> talentLevels = new SerializableDictionary<string, int>();

        // --- Онбординг / FTUE ---
        // Недостающие до самой дешёвой круглой звезды монеты выданы после первого забега
        public bool ftueStarterCoinsGranted;
        // Цепочка меню после первого забега пройдена: Созвездие → покупка звезды → вкладка «Играть»
        public bool ftueMenuFlowCompleted;

        // --- Версионирование ---
        public const int CURRENT_SAVE_VERSION = 3;
        public int saveVersion = CURRENT_SAVE_VERSION;
    }

    /// <summary>One quest on the board (22.7d): which quest, its target and the progress toward it, in progress units.</summary>
    [System.Serializable]
    public class QuestSlotData
    {
        public string id;
        public int target;
        public int progress;
    }
}
