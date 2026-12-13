using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// Rules for enemies beyond the map's schedule (22.1h3, was EnemyRulesConfig): elite archetypes, mini-boss and boss
    /// rewards, Boss Shards, Vacuum Magnet drops, the leash and anti-kite, the cap of living enemies, run events and
    /// mutators. When and how often an enemy spawns is the run schedule (<see cref="RunScheduleConfig"/>).
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyRulesConfig", menuName = "ProjectB/Data/Enemies/EnemyRulesConfig")]
    public class EnemyRulesConfig : ScriptableObject
    {
        [Tooltip("Мин. радиус спавна вокруг героя")]
        public float spawnRadiusMin = 15f;
        
        [Tooltip("Макс. радиус спавна вокруг героя")]
        public float spawnRadiusMax = 20f;

        [Header("Other maps' enemies (DEV menu)")]
        [Tooltip("Enemies of maps 2-4 (22.5) that no playable map spawns yet: the DEV spawn list offers them. " +
                 "The run's enemies are its map's schedule (RunScheduleConfig.enemies).")]
        public List<EnemyData> otherMapEnemies = new List<EnemyData>();

        [Header("Elite Enemies (chance by run time: RunScheduleConfig.eliteChanceByMinute)")]
        [Tooltip("Множитель здоровья для элитных врагов (Berserker)")]
        public float eliteHpMultiplier = 3f;

        [Tooltip("Множитель урона для элитных врагов (Berserker)")]
        public float eliteDamageMultiplier = 2f;

        [Tooltip("Множитель скорости для элитного архетипа Berserker")]
        public float berserkerSpeedMultiplier = 1.25f;

        [Tooltip("Множитель здоровья для элитного архетипа Juggernaut")]
        public float juggernautHpMultiplier = 4.5f;

        [Tooltip("Множитель урона для элитного архетипа Juggernaut")]
        public float juggernautDamageMultiplier = 1.5f;

        [Tooltip("Множитель размера для элитного архетипа Juggernaut")]
        public float juggernautScaleMultiplier = 1.35f;

        [Range(0f, 1f)]
        [Tooltip("Множитель сопротивления притяжению (0 = иммунитет, 1 = полное притяжение) для Juggernaut")]
        public float juggernautPullResistance = 0.2f;

        [Tooltip("Множитель здоровья для элитного архетипа HasteAura")]
        public float hasteAuraHpMultiplier = 3.0f;

        [Tooltip("Множитель урона для элитного архетипа HasteAura")]
        public float hasteAuraDamageMultiplier = 1.5f;

        [Tooltip("Радиус ауры ускорения союзников для HasteAura")]
        public float hasteAuraRadius = 3.5f;

        [Tooltip("Бонус к скорости союзных врагов в ауре HasteAura (0.2 = +20%)")]
        public float hasteAuraSpeedBonus = 0.2f;

        [Header("Mini-Bosses (moments: RunScheduleConfig.miniBossSeconds)")]
        [Tooltip("Множитель HP мини-босса относительно обычного врага")]
        public float miniBossHpMultiplier = 5f;

        [Tooltip("Множитель урона мини-босса")]
        public float miniBossDamageMultiplier = 2f;

        [Tooltip("Масштаб модели мини-босса")]
        public float miniBossScale = 1.85f;

        [Tooltip("Количество XP-кристаллов, выпадающих с мини-босса")]
        public int miniBossXpBurstCount = 5;

        [Tooltip("Количество монет, выпадающих с мини-босса")]
        public int miniBossCoinBurstCount = 5;

        [Header("Bosses (the map's boss: RunScheduleConfig.boss)")]
        [Tooltip("All bosses of the game: their pools are prepared for the DEV menu and staged scenes. " +
                 "A run gets only its map's boss (22.1d2); the other maps come in 22.5.")]
        public List<BossData> bosses = new List<BossData>();

        [Tooltip("Количество XP-кристаллов, выпадающих с босса")]
        public int bossXpBurstCount = 12;

        [Tooltip("Количество монет, выпадающих с босса")]
        public int bossCoinBurstCount = 15;

        [Header("Vacuum Magnet Drops")]
        [Range(0f, 1f)]
        [Tooltip("Шанс выпадения кристалла-пылесоса (Vacuum Magnet) с мини-босса")]
        public float miniBossVacuumDropChance = 0.25f;

        [Range(0f, 1f)]
        [Tooltip("Шанс выпадения кристалла-пылесоса (Vacuum Magnet) с босса")]
        public float bossVacuumDropChance = 1.0f;

        [Header("Boss Shards — Constellation currency (Sprint 11)")]
        [Min(0)] [Tooltip("Boss Shards granted for defeating a mini-boss")]
        public int miniBossShardReward = 1;
        [Min(0)] [Tooltip("Boss Shards granted for defeating a boss (Golem/Necromancer/Lich/Demon Lord)")]
        public int bossShardReward = 5;
        [Min(0)] [Tooltip("Boss Shards granted for clearing a Challenge Shrine")]
        public int shrineShardReward = 2;

        [Header("Leash")]
        [Tooltip("Максимальное расстояние от героя до врага. Дальше этого враг считается отставшим/застрявшим и телепортируется к герою")]
        public float leashDistance = 35f;

        [Tooltip("Интервал проверки отставших врагов в секундах")]
        public float leashCheckInterval = 2f;

        [Header("Anti-Kite: Forward Spawns & Trailing Relocation")]
        [Tooltip("Доля спавнов орды (и переносов отставших), которые ставятся в конус ПО ХОДУ движения героя. " +
                 "Бег по кругу упирается в свежую толпу. 0 = равномерно по кольцу")]
        [Range(0f, 1f)] public float forwardSpawnChance = 0.45f;

        [Tooltip("Полуугол конуса спавна по ходу движения, градусы")]
        [Range(10f, 180f)] public float forwardSpawnConeHalfAngle = 60f;

        [Tooltip("Минимальная скорость героя (м/с), при которой работает смещение спавна вперёд")]
        [Min(0f)] public float forwardSpawnMinHeroSpeed = 1.5f;

        [Tooltip("Переносить врагов, которые остались ЗА экраном позади бегущего героя, на кольцо спавна впереди. " +
                 "Убирает «змею» из мобов за спиной и держит плотность на экране")]
        public bool relocateTrailingEnemies = true;

        [Tooltip("Отступ (м) за радиусом внеэкранного спавна: дальше этого враг позади героя считается отставшим")]
        [Min(0f)] public float trailingRelocateMargin = 3f;

        [Tooltip("Насколько «позади» должен быть враг: dot(направление героя, направление на врага) ниже этого значения")]
        [Range(-1f, 0.5f)] public float trailingBehindDot = -0.2f;

        [Tooltip("Безопасный отступ от внешних стен арены при спавне")]
        public float arenaPadding = 3f;

        [Min(1)]
        [Tooltip("Глобальный лимит одновременно живых врагов на арене (орда, события, призывы).")]
        public int maxActiveEnemies = 300;

        [Header("Run Events (Sprint 10; slots: RunScheduleConfig.eventSlots)")]
        [Tooltip("Включить события из пула карты (Gold Goblin, Blood Moon, Elite Ambush)")]
        public bool eventsEnabled = true;

        [Tooltip("Данные убегающего лут-гоблина для события Gold Goblin")]
        public FleeingLootEnemyData goldGoblinData;

        public float goldGoblinDuration = 18f;

        public float bloodMoonDuration = 20f;
        public float bloodMoonEnemySpeedMultiplier = 1.2f;
        public float bloodMoonXpMultiplier = 2f;
        public float bloodMoonCoinMultiplier = 2f;

        public float eliteAmbushRadius = 12f;
        public int eliteAmbushCoinReward = 50;
        public int eliteAmbushCoinBurstCount = 10;

        [Header("Run Mutators (Sprint 16.3)")]
        [Tooltip("Let mutator slots of the run schedule start mutators (Fog, Elite Surge, Glass Horde)")]
        public bool mutatorsEnabled = true;

        [Tooltip("The mutators a mutator slot picks from")]
        public List<RunMutatorData> mutators = new List<RunMutatorData>();

        public RunMutatorData FindMutatorByType(RunMutatorType type)
        {
            if (type == RunMutatorType.None || mutators == null) return null;
            for (int i = 0; i < mutators.Count; i++)
            {
                RunMutatorData m = mutators[i];
                if (m != null && m.mutatorType == type)
                {
                    return m;
                }
            }
            return null;
        }
    }
}
