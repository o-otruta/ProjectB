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
        [Tooltip("22.4f: fireballs fly at the nearest enemies at least this far from the hero, so their fire lands off " +
                 "him (his own fire burns him); with no enemy that far, at the nearest ones. 0 = the nearest enemies")]
        [Min(0f)] public float preferredMinTargetDistance = 3f;
        public float explosionRadius = 3f;
        [Tooltip("Sprint 21.18: radius the fire spills over where a fireball explodes, at level 1 (0 = no fire). Grows with the explosion as the shape's growth says")]
        public float firePuddleRadius = 1.8f;
        [Tooltip("Sprint 21.7d: how long that fire burns")]
        public float firePuddleDuration = 2.5f;
        [Tooltip("Sprint 21.18: a few fires merged into one spot where it hit; a bigger blast grows the spot a little and throws small fires round it")]
        public SurfaceShape firePuddleShape = SurfaceShape.Make(SurfaceShapeKind.Scatter, 3, 4, 0.22f, 0.355f,
            countGrowth: 0.72f, sizeGrowth: 0.1f, reachGrowth: 0.5f).GrowingFromCore(0.3f, 0.28f, 0.33f, 0.5f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent);
            go.transform.localPosition = Vector3.zero;
            return go.AddComponent<FireballAbility>();
        }
    }
}
