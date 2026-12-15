using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewRepulseWaveAbility", menuName = "ProjectB/Data/Abilities/Repulse Wave Ability")]
    public sealed class RepulseWaveAbilityData : ActiveAbilityData
    {
        [Header("Repulse Wave")]
        [Min(0.1f)] public float radius = 4.5f;
        [Tooltip("Enemies inside the circle are thrown out to its edge plus this much (metres before pull resistance)")]
        [Min(0f)] public float edgeMargin = 0.3f;
        [Min(0.1f)] public float minCooldown = 0.75f;
        [Range(0.1f, 1f)] public float overdriveCooldownFactor = 0.9f;
        [Range(0f, 0.95f)] public float maxSlow = 0.8f;
        [Min(0f)] public float slowDuration = 1.5f;

        [Header("Visual")]
        public GameObject wavePrefab;
        [Tooltip("The dome grows to the full radius in this time; pushed enemies ride its front")]
        [Min(0.05f)] public float waveDuration = 0.36f;
        [Range(0.1f, 1f)] public float waveHeightScale = 0.35f;
        public float visualGroundOffset = 0.04f;

        public override bool HasElement => false;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<RepulseWaveAbility>();
        }
    }
}
