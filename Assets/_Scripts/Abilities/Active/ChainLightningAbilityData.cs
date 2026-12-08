using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewChainLightningAbility", menuName = "ProjectB/Data/Abilities/Chain Lightning Ability")]
    public class ChainLightningAbilityData : ActiveAbilityData
    {
        [Header("Chain Lightning Specs")]
        public int bounceCount = 3;
        public float searchRadius = 9f;
        public float bounceRadius = 5f;
        public float boltVisualDuration = 0.16f;
        [Header("Conductivity (Sprint 21.7d)")]
        [Tooltip("A jump from a Wet enemy, or one standing in water or steam, reaches this much further")]
        public float conductiveRangeMultiplier = 1.5f;
        [Tooltip("Extra targets a chain gets once it jumps through water")]
        public int conductiveExtraTargets = 1;
        [Tooltip("Each strike touches surfaces this far around the enemy: water and steam become electrified")]
        public float surfaceTouchRadius = 0.8f;
        public Material lineMaterial;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<ChainLightningAbility>();
        }
    }
}
