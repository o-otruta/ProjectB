using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewMiniDragonAbility", menuName = "ProjectB/Data/Abilities/Mini Dragon Ability")]
    public class MiniDragonAbilityData : ActiveAbilityData
    {
        [Header("Mini Dragon Specs")]
        public GameObject followerPrefab;
        public GameObject flamePrefab;
        public Material dragonMaterial;
        public Material flameMaterial;
        public int dragonCount = 1;
        public int coneProjectileCount = 3;
        public float coneSpreadAngle = 26f;
        public float searchRadius = 8f;
        public float projectileSpeed = 14f;
        public float followDistance = 2.0f;
        public float followSmoothTime = 0.22f;

        [Header("Burn puddles (Sprint 21.7d)")]
        [Tooltip("Flame hits leave a small fire puddle under the enemy, at most once per interval for the whole ability.")]
        [Min(0f)] public float burnPuddleRadius = 1f;
        [Min(0f)] public float burnPuddleDuration = 2f;
        [Min(0.05f)] public float burnPuddleInterval = 0.5f;
        [Tooltip("Sprint 21.18: a burning spot under the enemy and a couple of embers round it")]
        public SurfaceShape burnPuddleShape = SurfaceShape.Make(SurfaceShapeKind.Scatter, 2, 3, 0.4f, 0.6f,
            countGrowth: 0.5f, sizeGrowth: 0.3f, reachGrowth: 1f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<MiniDragonAbility>();
        }
    }
}
