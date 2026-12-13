using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(fileName = "RunRulesConfig", menuName = "ProjectB/Data/RunRulesConfig")]
    public class RunRulesConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "RunRulesConfig";

        public const int DEFAULT_FREE_REROLLS_PER_RUN = 1;
        public const float DEFAULT_AUTO_PICK_RARITY_WEIGHT = 1f;
        public const float DEFAULT_AUTO_PICK_REACTION_BONUS = 40f;
        public const float DEFAULT_AUTO_PICK_ACTIVE_UPGRADE_BONUS = 25f;
        public const float DEFAULT_AUTO_PICK_NEW_RARE_BONUS = 12f;
        public const float DEFAULT_REACTIVE_ABILITY_CARD_WEIGHT = 2f;
        public const int DEFAULT_BASE_ABILITY_MAX_LEVEL = 5;
        public const int DEFAULT_COIN_BAG_BASE_COINS = 20;
        public const int DEFAULT_COIN_BAG_COINS_PER_MINUTE = 6;
        public const float DEFAULT_POST_HIT_IFRAMES = 0.18f;
        public const float DEFAULT_SECOND_WIND_HP_PERCENT = 0.30f;
        public const float DEFAULT_SECOND_WIND_INVULNERABILITY = 2.5f;
        public const float DEFAULT_SECOND_WIND_KNOCKBACK_RADIUS = 5.0f;
        public const float DEFAULT_SECOND_WIND_KNOCKBACK_DISTANCE = 3.0f;
        public const int DEFAULT_CRYSTALS_PER_GREED_BONUS = 25;
        public const int DEFAULT_MAX_ACTIVE_ENEMIES_FOR_SUMMON = 80;
        public const float DEFAULT_REVIVE_SAFE_RADIUS = 4.5f;
        public const float DEFAULT_REVIVE_PUSH_DISTANCE = 5.5f;
        public const float DEFAULT_SUMMONED_XP_MULTIPLIER = 0.2f;
        public const float DEFAULT_SUMMONED_COIN_CHANCE_MULTIPLIER = 0f;
        public const bool DEFAULT_SUMMONED_COUNTS_AS_KILL = true;

        [Header("LevelUp Rerolls")]
        [Min(0)]
        [Tooltip("Базовое количество бесплатных рероллов карточек за забег.")]
        public int freeRerollsPerRun = DEFAULT_FREE_REROLLS_PER_RUN;

        [Header("LevelUp Offer")]
        [Min(0f)]
        [Tooltip("Множитель веса карты новой способности, чья стихия реагирует со стихией уже взятой активной способности. 1 — только редкость.")]
        public float reactiveAbilityCardWeight = DEFAULT_REACTIVE_ABILITY_CARD_WEIGHT;

        [Header("LevelUp Auto-Pick")]
        [Min(0f)] public float autoPickRarityWeight = DEFAULT_AUTO_PICK_RARITY_WEIGHT;
        [Min(0f)] public float autoPickReactionBonus = DEFAULT_AUTO_PICK_REACTION_BONUS;
        [Min(0f)] public float autoPickActiveUpgradeBonus = DEFAULT_AUTO_PICK_ACTIVE_UPGRADE_BONUS;
        [Min(0f)] public float autoPickNewRareBonus = DEFAULT_AUTO_PICK_NEW_RARE_BONUS;

        [Header("Ability Level Cap")]
        [Min(1)]
        [Tooltip("Базовый максимальный уровень способности за забег. Звёзды Созвездия поднимают потолок (10 / 15 / 20).")]
        public int baseAbilityMaxLevel = DEFAULT_BASE_ABILITY_MAX_LEVEL;

        [Header("LevelUp Coin Bag")]
        [Min(0)]
        [Tooltip("Базовое число монет карты «Мешок монет» на 0:00.")]
        public int coinBagBaseCoins = DEFAULT_COIN_BAG_BASE_COINS;

        [Min(0)]
        [Tooltip("Прибавка монет за каждую полную минуту забега (на 10:00 = 20 + 6 * 10 = 80).")]
        public int coinBagCoinsPerMinute = DEFAULT_COIN_BAG_COINS_PER_MINUTE;

        [Header("Hero Defense & Second Wind")]
        [Min(0f)]
        [Tooltip("Базовая длительность пост-хит неуязвимости героя (секунды).")]
        public float postHitInvulnerabilityDuration = DEFAULT_POST_HIT_IFRAMES;

        [Range(0.05f, 1f)]
        [Tooltip("Доля Max HP, с которой срабатывает Second Wind.")]
        public float secondWindHpPercent = DEFAULT_SECOND_WIND_HP_PERCENT;

        [Min(0f)]
        [Tooltip("Длительность неуязвимости после срабатывания Second Wind.")]
        public float secondWindInvulnerability = DEFAULT_SECOND_WIND_INVULNERABILITY;

        [Min(0f)]
        [Tooltip("Радиус отбрасывания врагов при срабатывании Second Wind.")]
        public float secondWindKnockbackRadius = DEFAULT_SECOND_WIND_KNOCKBACK_RADIUS;

        [Min(0f)]
        [Tooltip("Дистанция отбрасывания врагов при срабатывании Second Wind.")]
        public float secondWindKnockbackDistance = DEFAULT_SECOND_WIND_KNOCKBACK_DISTANCE;

        [Header("Meta & Economy")]
        [Min(1)]
        [Tooltip("Сколько XP-кристаллов нужно собрать для бонуса монет Collector's Greed.")]
        public int crystalsPerGreedBonus = DEFAULT_CRYSTALS_PER_GREED_BONUS;

        [Header("Wave Summons & Revive")]
        [Min(1)]
        [Tooltip("Максимум одновременно живых призванных миньонов (боссы и саммонеры). С 19.2 считает только призванных, а не всех врагов: при плотной толпе призыв не отключается. Общий лимит maxActiveEnemies действует отдельно.")]
        public int maxActiveEnemiesForSummon = DEFAULT_MAX_ACTIVE_ENEMIES_FOR_SUMMON;

        [Min(0f)]
        [Tooltip("Безопасный радиус вокруг героя при воскрешении за рекламу.")]
        public float reviveSafeRadius = DEFAULT_REVIVE_SAFE_RADIUS;

        [Min(0f)]
        [Tooltip("Дистанция, на которую отталкиваются враги внутри безопасного радиуса при воскрешении.")]
        public float revivePushDistance = DEFAULT_REVIVE_PUSH_DISTANCE;

        [Header("Summoned Minion Rewards (anti-farm)")]
        [Range(0f, 1f)]
        [Tooltip("Множитель XP за миньонов, призванных боссами и Void Summoner. Дробный остаток выпадает с вероятностью (0.4 XP = 40% шанс 1 XP).")]
        public float summonedXpMultiplier = DEFAULT_SUMMONED_XP_MULTIPLIER;

        [Range(0f, 1f)]
        [Tooltip("Множитель шанса выпадения монеты с призванных миньонов. 0 — монет нет.")]
        public float summonedCoinChanceMultiplier = DEFAULT_SUMMONED_COIN_CHANCE_MULTIPLIER;

        [Tooltip("Считать ли призванных миньонов убийствами: статистика забега, комбо, ачивки на убийства. По умолчанию — да (решение автора); фарм ограничен урезанным XP и отсутствием монет.")]
        public bool summonedCountsAsKill = DEFAULT_SUMMONED_COUNTS_AS_KILL;

        public static float GetSummonedXpMultiplier(RunRulesConfig rules) =>
            rules != null ? Mathf.Clamp01(rules.summonedXpMultiplier) : DEFAULT_SUMMONED_XP_MULTIPLIER;

        public static float GetSummonedCoinChanceMultiplier(RunRulesConfig rules) =>
            rules != null ? Mathf.Clamp01(rules.summonedCoinChanceMultiplier) : DEFAULT_SUMMONED_COIN_CHANCE_MULTIPLIER;

        public static bool GetSummonedCountsAsKill(RunRulesConfig rules) =>
            rules != null ? rules.summonedCountsAsKill : DEFAULT_SUMMONED_COUNTS_AS_KILL;

        public static int CalculateCoinBagAmount(RunRulesConfig rules, float runSeconds)
        {
            int baseCoins = rules != null ? Mathf.Max(0, rules.coinBagBaseCoins) : DEFAULT_COIN_BAG_BASE_COINS;
            int perMinute = rules != null ? Mathf.Max(0, rules.coinBagCoinsPerMinute) : DEFAULT_COIN_BAG_COINS_PER_MINUTE;
            int minutes = Mathf.Max(0, Mathf.FloorToInt(runSeconds / 60f));
            return Mathf.Max(0, baseCoins + perMinute * minutes);
        }
    }
}
