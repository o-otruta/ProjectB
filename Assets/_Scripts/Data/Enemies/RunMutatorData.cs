using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// A run mutator (Sprint 16.3: Fog, Elite Surge, Glass Horde): a mutator slot of the run's event stream starts one.
    /// </summary>
    [CreateAssetMenu(fileName = "RunMutatorData", menuName = "ProjectB/Data/Enemies/RunMutatorData")]
    public class RunMutatorData : ScriptableObject
    {
        [Header("Identity & Localization")]
        public string mutatorId;
        public RunMutatorType mutatorType = RunMutatorType.None;
        public string titleFallback;
        public string subtitleFallback;
        public string titleKey;
        public string subtitleKey;

        [Header("Scheduling")]
        [Min(0f)]
        [Tooltip("Run second from which a mutator slot may pick this mutator")]
        public float minSeconds = 535f;

        [Min(0.01f)]
        [Tooltip("Relative weighted selection probability among eligible mutators")]
        public float selectionWeight = 1f;

        [Min(1f)]
        [Tooltip("Combat seconds this mutator stays active")]
        public float durationSeconds = 18f;

        [Header("Gameplay Multipliers")]
        [Min(0.1f)]
        public float enemyHpMultiplier = 1f;

        [Min(0.1f)]
        public float enemyCountMultiplier = 1f;

        [Min(0f)]
        public float eliteChanceMultiplier = 1f;

        [Min(0.1f)]
        public float xpMultiplier = 1f;

        [Min(0.1f)]
        public float coinMultiplier = 1f;

        [Min(1)]
        public int miniBossShardMultiplier = 1;

        [Header("Fog Visuals")]
        public bool enableFogVisuals = false;
        public Color fogColor = new Color(0.10f, 0.13f, 0.22f, 1f);
        [Min(1f)] public float fogStartDistance = 12f;
        [Min(2f)] public float fogEndDistance = 26f;
        [Range(0f, 1f)] public float fogOverlayAlpha = 0.88f;
        public Color directionalLightTint = new Color(0.68f, 0.78f, 0.96f, 1f);
        [Range(0.2f, 1.2f)] public float directionalLightIntensityScale = 0.68f;

        public bool IsEligibleAt(float runSeconds)
        {
            return mutatorType != RunMutatorType.None
                && selectionWeight > 0f
                && runSeconds >= minSeconds;
        }
    }
}
