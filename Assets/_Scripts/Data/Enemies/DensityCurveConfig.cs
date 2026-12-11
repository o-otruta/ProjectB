using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    [CreateAssetMenu(fileName = "DensityCurveConfig", menuName = "ProjectB/Data/DensityCurveConfig")]
    public class DensityCurveConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "DensityCurveConfig";
        public const float DefaultFlankMinAngleDeg = 5f;
        public const float DefaultFlankMaxAngleDeg = 15f;

        [Header("Population Curve")]
        [Tooltip("Target alive enemy count as a function of play time in minutes. 21.10: ~70 at W15 (4.5 min), plateau ~225 from W50 (16 min).")]
        public AnimationCurve targetAliveByMinute = new AnimationCurve(
            new Keyframe(0f, 12f),
            new Keyframe(1f, 25f),
            new Keyframe(3f, 49f),
            new Keyframe(5f, 74f),
            new Keyframe(8f, 112f),
            new Keyframe(10f, 142f),
            new Keyframe(12f, 176f),
            new Keyframe(14f, 208f),
            new Keyframe(16f, 225f));

        [Min(0.05f)] public float spawnRateGainK = 1.0f;
        [Min(0f)] public float minSpawnRate = 0.5f;
        [Min(1f)] public float maxSpawnRate = 55f;
        [Min(0f)] public float initialStartDelay = 0.5f;

        [Header("Wave Numbers (LegacyWaveCounter, until 22.6)")]
        [Tooltip("Seconds of each wave number; the wave number is a function of run time (22.1d2), waves time nothing in the run")]
        public AnimationCurve wavePhaseDurationByWave = new AnimationCurve(
            new Keyframe(1f, 18f),
            new Keyframe(15f, 19f),
            new Keyframe(25f, 18f),
            new Keyframe(45f, 14f),
            new Keyframe(80f, 13f));

        [Header("Pack Sizes By Tier")]
        [Min(1)] public int fodderPackMin = 6;
        [Min(1)] public int fodderPackMax = 12;
        [Min(1)] public int regularPackMin = 1;
        [Min(1)] public int regularPackMax = 3;
        [Min(1)] public int heavyPackMin = 1;
        [Min(1)] public int heavyPackMax = 1;
        [Min(0f)] public float packSpreadMin = 0.8f;
        [Min(0f)] public float packSpreadMax = 2.0f;

        [Header("Tier Multipliers (HP / Damage / Weights / XP / Coins)")]
        [Min(0.1f)] public float fodderHpMultiplier = 0.65f;
        [Min(0.1f)] public float regularHpMultiplier = 1.0f;
        [Min(0.1f)] public float heavyHpMultiplier = 1.45f;

        [Min(0.1f)] public float fodderDamageMultiplier = 0.60f;
        [Min(0.1f)] public float regularDamageMultiplier = 0.78f;
        [Min(0.1f)] public float heavyDamageMultiplier = 0.90f;

        [Min(0.05f)] public float fodderSpawnWeightMultiplier = 2.6f;
        [Min(0.05f)] public float regularSpawnWeightMultiplier = 0.65f;
        [Min(0.05f)] public float heavySpawnWeightMultiplier = 0.35f;

        [Min(0f)] public float fodderXpMultiplier = 0.42f;
        [Min(0f)] public float regularXpMultiplier = 0.65f;
        [Min(0f)] public float heavyXpMultiplier = 1.0f;

        [Min(0f)] public float fodderCoinChanceMultiplier = 0.32f;
        [Min(0f)] public float regularCoinChanceMultiplier = 0.50f;
        [Min(0f)] public float heavyCoinChanceMultiplier = 0.85f;

        [Header("Formations Scheduler")]
        [Min(5f)] public float formationIntervalMin = 20f;
        [Min(5f)] public float formationIntervalMax = 32f;
        [Min(1f)] public float firstFormationDelay = 18f;
        [Min(0f)] public float formationMaxOvershoot = 35f;
        public List<SpawnPatternData> patterns = new List<SpawnPatternData>();

        [Header("Flanking Approach (M6)")]
        [Range(0f, 85f)] public float flankMinAngleDeg = DefaultFlankMinAngleDeg;
        [Range(0f, 89f)] public float flankMaxAngleDeg = DefaultFlankMaxAngleDeg;
        [Min(0.5f)] public float flankDirectRadius = 4f;

        [Header("Directional Pack Mix")]
        [Range(0f, 1f)] public float forwardPackChance = 0.35f;
        [Range(0f, 1f)] public float flankPackChance = 0.35f;

        public float EvaluateTargetAlive(float playTimeMinutes)
        {
            float m = Mathf.Max(0f, playTimeMinutes);
            float val = targetAliveByMinute != null && targetAliveByMinute.length > 0
                ? targetAliveByMinute.Evaluate(m)
                : 20f;
            return Mathf.Max(0f, val);
        }

        /// <summary>
        /// Alive target at <paramref name="playTimeMinutes"/>: the population curve times <paramref name="shareOfTarget"/>
        /// (the boss fight keeps the run schedule's <c>bossFodderShare</c>) and the mutator's count multiplier, capped.
        /// </summary>
        public float EvaluateEffectiveTargetAlive(
            float playTimeMinutes,
            float shareOfTarget,
            float mutatorCountMultiplier,
            int maxActiveEnemies)
        {
            float target = EvaluateTargetAlive(playTimeMinutes) * Mathf.Clamp01(shareOfTarget);
            target *= Mathf.Max(0.1f, mutatorCountMultiplier);
            return Mathf.Clamp(target, 0f, Mathf.Max(1, maxActiveEnemies));
        }

        /// <summary>Seconds of wave number <paramref name="wave"/> (the wave number only, 22.1d2).</summary>
        public float EvaluateWavePhaseDuration(int wave)
        {
            float raw = wavePhaseDurationByWave != null && wavePhaseDurationByWave.length > 0
                ? wavePhaseDurationByWave.Evaluate(Mathf.Max(1, wave))
                : 18f;
            return Mathf.Max(5f, raw);
        }

        public float GetHpMultiplier(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Fodder: return Mathf.Max(0.1f, fodderHpMultiplier);
                case EnemyTier.Heavy: return Mathf.Max(0.1f, heavyHpMultiplier);
                default: return Mathf.Max(0.1f, regularHpMultiplier);
            }
        }

        public float GetDamageMultiplier(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Fodder: return Mathf.Max(0.1f, fodderDamageMultiplier);
                case EnemyTier.Heavy: return Mathf.Max(0.1f, heavyDamageMultiplier);
                default: return Mathf.Max(0.1f, regularDamageMultiplier);
            }
        }

        public float GetSpawnWeightMultiplier(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Fodder: return Mathf.Max(0.05f, fodderSpawnWeightMultiplier);
                case EnemyTier.Heavy: return Mathf.Max(0.05f, heavySpawnWeightMultiplier);
                default: return Mathf.Max(0.05f, regularSpawnWeightMultiplier);
            }
        }

        /// <summary>
        /// Run second wave <paramref name="wave"/> starts at: the start delay plus the phases of the waves before it.
        /// The wave number is a function of run time (<c>LegacyWaveCounter</c>, 22.1d2); wave jumps move the run clock here.
        /// </summary>
        public float EvaluateWaveStartSeconds(int wave)
        {
            float seconds = Mathf.Max(0f, initialStartDelay);
            for (int w = 1; w < wave; w++)
            {
                seconds += EvaluateWavePhaseDuration(w);
            }
            return seconds;
        }

        /// <summary>XP multiplier of a tier (the run-time part comes from the run schedule).</summary>
        public float GetTierXpMultiplier(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Fodder: return Mathf.Max(0f, fodderXpMultiplier);
                case EnemyTier.Heavy: return Mathf.Max(0f, heavyXpMultiplier);
                default: return Mathf.Max(0f, regularXpMultiplier);
            }
        }

        /// <summary>Coin drop chance multiplier of a tier (the run-time part comes from the run schedule).</summary>
        public float GetTierCoinChanceMultiplier(EnemyTier tier)
        {
            switch (tier)
            {
                case EnemyTier.Fodder: return Mathf.Max(0f, fodderCoinChanceMultiplier);
                case EnemyTier.Heavy: return Mathf.Max(0f, heavyCoinChanceMultiplier);
                default: return Mathf.Max(0f, regularCoinChanceMultiplier);
            }
        }

        public void GetPackSizeRange(EnemyTier tier, out int min, out int max)
        {
            switch (tier)
            {
                case EnemyTier.Fodder:
                    min = Mathf.Max(1, fodderPackMin);
                    max = Mathf.Max(min, fodderPackMax);
                    break;
                case EnemyTier.Heavy:
                    min = Mathf.Max(1, heavyPackMin);
                    max = Mathf.Max(min, heavyPackMax);
                    break;
                default:
                    min = Mathf.Max(1, regularPackMin);
                    max = Mathf.Max(min, regularPackMax);
                    break;
            }
        }

        public static float ComputeSpawnRate(float targetAlive, int currentAlive, float k, float minRate, float maxRate)
        {
            if (currentAlive >= targetAlive) return 0f;
            float deficit = targetAlive - currentAlive;
            float safeMin = Mathf.Max(0f, minRate);
            float safeMax = Mathf.Max(safeMin, maxRate);
            return Mathf.Clamp(deficit * Mathf.Max(0f, k), safeMin, safeMax);
        }
    }
}
