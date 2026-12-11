using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    [Serializable]
    public class EnemyWaveEntry
    {
        public EnemyData enemy;

        [Min(1)]
        [Tooltip("Legacy debut wave: the DEV spawn list's label only (the debut is RunScheduleConfig.enemies)")]
        public int minWave = 1;

        [Min(0)]
        [Tooltip("Legacy last wave (0 = no upper limit); test schedules only")]
        public int maxWave = 0;

        [Min(0.01f)]
        [Tooltip("Legacy weight; test schedules only (the spawn weight is RunScheduleConfig.enemies)")]
        public float spawnWeight = 1f;
    }

    [CreateAssetMenu(fileName = "WaveConfig", menuName = "ProjectB/Data/Enemies/WaveConfig")]
    public class WaveConfig : ScriptableObject
    {
        [Tooltip("Мин. радиус спавна вокруг героя")]
        public float spawnRadiusMin = 15f;
        
        [Tooltip("Макс. радиус спавна вокруг героя")]
        public float spawnRadiusMax = 20f;

        [Header("Enemy List (pools, events, DEV menu)")]
        [Tooltip("Enemies whose pools the run prepares, and the source of Swarm Rush / DEV spawn lists. " +
                 "When and how often an enemy spawns is the run schedule's roster (RunScheduleConfig.enemies, 22.1c).")]
        public List<EnemyWaveEntry> enemySchedule = new List<EnemyWaveEntry>();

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

        [Header("Safety & Wave Flow")]
        [Tooltip("Максимальное расстояние от героя до врага. Дальше этого враг считается отставшим/застрявшим и телепортируется к герою")]
        public float leashDistance = 35f;

        [Tooltip("Интервал проверки отставших врагов в секундах")]
        public float leashCheckInterval = 2f;

        [Header("Anti-Kite: Forward Spawns & Trailing Relocation")]
        [Tooltip("Доля спавнов волны (и переносов отставших), которые ставятся в конус ПО ХОДУ движения героя. " +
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
        [Tooltip("Глобальный лимит одновременно живых врагов на арене (волны, события, призывы).")]
        public int maxActiveEnemies = 300;

        [Header("Wave Events (Sprint 10; slots: RunScheduleConfig.eventSlots)")]
        [Tooltip("Включить события из пула карты (Swarm Rush, Gold Goblin, Blood Moon, Elite Ambush)")]
        public bool waveEventsEnabled = true;

        [Tooltip("Враг, спавнящийся кольцом во время Swarm Rush (по умолчанию SkeletonData)")]
        public EnemyData swarmRushEnemyData;

        [Min(1)]
        public int swarmRushMinCount = 24;

        [Min(1)]
        public int swarmRushMaxCount = 32;

        public float swarmRushRadius = 12f;
        public float swarmRushDuration = 12f;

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

        [Header("Corridor Horde Event (Sprint 16.1)")]
        [Tooltip("Let event slots pick the one-sided Corridor Horde from the map's event pool")]
        public bool corridorHordeEnabled = true;

        [Min(3f)]
        [Tooltip("Duration in seconds of the directional Corridor Horde stream")]
        public float corridorHordeDuration = 12f;

        [Min(0.05f)]
        [Tooltip("Seconds between directional horde batches during Corridor Horde")]
        public float corridorHordeSpawnInterval = 0.30f;

        [Min(1)]
        [Tooltip("Number of weak mobs spawned per batch during Corridor Horde")]
        public int corridorHordeBatchSize = 2;

        [Range(0.2f, 1f)]
        [Tooltip("HP multiplier applied to Corridor Horde mobs so AoE builds mow them down")]
        public float corridorHordeHpMultiplier = 0.55f;

        [Min(1f)]
        [Tooltip("Half-width in meters of the directional spawn corridor")]
        public float corridorHordeCorridorHalfWidth = 3.5f;

        [Tooltip("Weak horde enemy spawned during Corridor Horde (defaults to SwarmRush / Skeleton)")]
        public EnemyData corridorHordeEnemyData;

        [Header("Wave Mutators (Sprint 16.3)")]
        [Tooltip("Let mutator slots of the run schedule start Wave Mutators (Fog, Elite Surge, Glass Horde)")]
        public bool waveMutatorsEnabled = true;

        [Tooltip("Configured Wave Mutator SO assets")]
        public List<WaveMutatorData> waveMutators = new List<WaveMutatorData>();

        public WaveMutatorData FindMutatorByType(WaveMutatorType type)
        {
            if (type == WaveMutatorType.None || waveMutators == null) return null;
            for (int i = 0; i < waveMutators.Count; i++)
            {
                WaveMutatorData m = waveMutators[i];
                if (m != null && m.mutatorType == type)
                {
                    return m;
                }
            }
            return null;
        }
    }
}
