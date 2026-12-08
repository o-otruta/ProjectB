using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewSkyfallSpireAbility", menuName = "ProjectB/Data/Abilities/Skyfall Spire Ability")]
    public class SkyfallSpireAbilityData : ActiveAbilityData
    {
        [Header("Skyfall Spire Specs")]
        public GameObject spirePrefab;
        [Min(1)] public int strikeCount = 1;
        [Min(0.5f)] public float strikeRadius = 3.2f;
        [Min(0.1f)] public float telegraphDelay = 0.7f;
        [Min(1f)] public float searchRadius = 12f;
        [Min(0.5f)] public float clusterRadius = 3f;
        [Min(1f)] public float spireDropHeight = 11f;

        [Header("Lightning (Sprint 21.7d)")]
        [Tooltip("The strike blinds the survivors (shooters stop shooting, -25% speed) for this long. Bosses ignore it.")]
        [Min(0f)] public float blindDuration = 1.6f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<SkyfallSpireAbility>();
        }
    }
}
