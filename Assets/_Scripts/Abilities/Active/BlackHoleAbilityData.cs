using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewBlackHoleAbility", menuName = "ProjectB/Data/Abilities/Black Hole Ability")]
    public class BlackHoleAbilityData : ActiveAbilityData
    {
        [Header("Black Hole Specs")]
        public float pullRadius = 5f;
        public float minPullDistance = 2.5f;
        public float pullForce = 3f;
        public float tickRate = 0.3f;
        [Tooltip("Sprint 21.7d: clouds in the pull radius drift to the centre at this share of the enemy pull speed.")]
        [Range(0f, 2f)] public float cloudPullFactor = 0.5f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent);
            go.transform.localPosition = Vector3.zero;
            return go.AddComponent<BlackHoleAbility>();
        }
    }
}
