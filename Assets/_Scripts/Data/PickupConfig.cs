using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(fileName = "PickupConfig", menuName = "ProjectB/Data/PickupConfig")]
    public class PickupConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "PickupConfig";

        public const int DEFAULT_MAX_ACTIVE_XP_CRYSTALS = 300;
        public const int DEFAULT_MAX_ACTIVE_COINS = 300;
        public const float DEFAULT_MAX_MERGED_SCALE_MULTIPLIER = 2.0f;
        public const float DEFAULT_MERGE_SCALE_STEP = 0.15f;

        [Header("Active Pickup Limits")]
        [Min(1)]
        [Tooltip("Максимум одновременно активных XP-кристаллов на арене; сверх порога XP сливается в ближайший кристалл.")]
        public int maxActiveXpCrystals = DEFAULT_MAX_ACTIVE_XP_CRYSTALS;

        [Min(1)]
        [Tooltip("Максимум одновременно активных монет на арене; сверх порога сумма сливается в ближайшую монету.")]
        public int maxActiveCoins = DEFAULT_MAX_ACTIVE_COINS;

        [Header("Merged Visual Scale")]
        [Min(1f)]
        [Tooltip("Максимальный множитель масштаба укрупнённого пикапа после слияний.")]
        public float maxMergedScaleMultiplier = DEFAULT_MAX_MERGED_SCALE_MULTIPLIER;

        [Min(0.01f)]
        [Tooltip("Прирост масштаба на шаг log2(1 + mergeCount).")]
        public float mergeScaleStep = DEFAULT_MERGE_SCALE_STEP;

        public const float DEFAULT_HEART_DROP_CHANCE = 0.05f;
        public const float DEFAULT_HEART_HEAL_PERCENT = 0.10f;
        public const int DEFAULT_MAX_ACTIVE_HEARTS = 20;

        [Header("Healing Hearts")]
        [Tooltip("Модель сердечка (HeartPickup.prefab). Сердечки появляются только в настоящем забеге, не в фоне меню.")]
        public GameObject heartPrefab;

        [Range(0f, 1f)]
        [Tooltip("Шанс, что обычный враг или мини-босс уронит сердечко. Звезда «Шанс сердечка» прибавляет к нему. Призванные миньоны и босс карты сердечек не роняют.")]
        public float heartDropChance = DEFAULT_HEART_DROP_CHANCE;

        [Range(0f, 1f)]
        [Tooltip("Доля максимального здоровья, которую лечит сердечко (до множителя звезды «Лечение»).")]
        public float heartHealPercent = DEFAULT_HEART_HEAL_PERCENT;

        [Min(1)]
        [Tooltip("Максимум сердечек на арене; сверх него новые не выпадают.")]
        public int maxActiveHearts = DEFAULT_MAX_ACTIVE_HEARTS;

        [Min(0.1f)]
        [Tooltip("Скорость полёта сердечка к герою, когда оно попало в радиус магнита.")]
        public float heartMagnetSpeed = 15f;

        [Tooltip("При полном здоровье магнит не тянет сердечки: они ждут на земле, пока герой не получит урон.")]
        public bool heartsWaitAtFullHealth = true;

        public float EvaluateMergedScaleMultiplier(int mergeCount)
        {
            return EvaluateMergedScaleMultiplier(mergeCount, maxMergedScaleMultiplier, mergeScaleStep);
        }

        public static float EvaluateDefaultMergedScaleMultiplier(int mergeCount)
        {
            return EvaluateMergedScaleMultiplier(mergeCount, DEFAULT_MAX_MERGED_SCALE_MULTIPLIER, DEFAULT_MERGE_SCALE_STEP);
        }

        public static float EvaluateMergedScaleMultiplier(int mergeCount, float maxScaleMultiplier, float scaleStep)
        {
            if (mergeCount <= 0) return 1f;
            float maxScale = Mathf.Max(1f, maxScaleMultiplier);
            float step = Mathf.Max(0.01f, scaleStep);
            float scaled = 1f + Mathf.Log(1f + mergeCount, 2f) * step;
            return Mathf.Min(maxScale, scaled);
        }
    }
}
