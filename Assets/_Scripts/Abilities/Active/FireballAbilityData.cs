using UnityEngine;
using ProjectB.Elements;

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
        [Tooltip("Sprint 21.18: radius the fire spills over where a fireball explodes, at level 1 (0 = no fire). Grows with the explosion as the shape's growth says")]
        public float firePuddleRadius = 1.8f;
        [Tooltip("Sprint 21.7d: how long that fire burns")]
        public float firePuddleDuration = 2.5f;
        [Tooltip("Sprint 21.18: a few small fires thrown round the blast; a bigger blast throws more of them, not bigger ones")]
        public SurfaceShape firePuddleShape = SurfaceShape.Make(SurfaceShapeKind.Scatter, 3, 4, 0.2f, 0.32f,
            countGrowth: 0.3f, sizeGrowth: 0.1f, reachGrowth: 0.75f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent);
            go.transform.localPosition = Vector3.zero;
            return go.AddComponent<FireballAbility>();
        }
    }
}
