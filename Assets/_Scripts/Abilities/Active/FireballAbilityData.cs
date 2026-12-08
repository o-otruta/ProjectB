using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewFireballAbility", menuName = "ProjectB/Data/Abilities/Fireball Ability")]
    public class FireballAbilityData : ActiveAbilityData
    {
        [Header("Fireball Specs")]
        public GameObject projectilePrefab;
        public int projectileCount = 1;
        public float projectileSpeed = 8f;
        public float searchRadius = 12f;
        public float explosionRadius = 3f;
        [Tooltip("Sprint 21.7d: radius of the fire puddle left where a fireball explodes (× Area Tome)")]
        public float firePuddleRadius = 1.2f;
        [Tooltip("Sprint 21.7d: how long that fire puddle burns")]
        public float firePuddleDuration = 2.5f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent);
            go.transform.localPosition = Vector3.zero;
            return go.AddComponent<FireballAbility>();
        }
    }
}
