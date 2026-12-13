using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Earth Spikes (Rare, Physical): erupts voxel rock spikes directly under several enemies around the hero.
    /// Physical hits go through ElementalSystem.OnHit, so they shatter Frozen enemies.
    /// </summary>
    [CreateAssetMenu(fileName = "NewEarthSpikesAbility", menuName = "ProjectB/Data/Abilities/Earth Spikes Ability")]
    public class EarthSpikesAbilityData : ActiveAbilityData
    {
        [Header("Earth Spikes Specs")]
        public GameObject spikePrefab;
        [Min(1)] public int spikeCount = 3;
        [Min(0.4f)] public float spikeRadius = 1.6f;
        [Min(1f)] public float searchRadius = 10f;
        [Min(0f)] public float minSpikeSeparation = 1.1f;
        [Min(0.02f)] public float eruptDuration = 0.08f;
        [Min(0.05f)] public float holdDuration = 0.40f;
        [Min(0.04f)] public float retractDuration = 0.14f;
        [Min(0.05f)] public float ringDuration = 0.28f;
        [Min(0.1f)] public float undergroundDepth = 1.5f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<EarthSpikesAbility>();
        }
    }
}
