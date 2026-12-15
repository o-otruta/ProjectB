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
        [Min(0.1f)] public float searchRadius = 8f;
        [Tooltip("Prefer drops away from the hero, who can also take damage from fire puddles.")]
        [Min(0f)] public float preferredMinTargetDistance = 3f;

        [Header("Flight")]
        [Min(0.1f)] public float patrolRadius = 5f;
        [Range(0.1f, 1f)] public float patrolWidthScale = 0.78f;
        [Min(0f)] public float patrolAngularSpeed = 1.12f;
        [Min(0f)] public float laneSpacing = 1.25f;
        [Min(0f)] public float laneAltitude = 0.35f;
        [Min(0.1f)] public float flightHeight = 3.3f;
        [Min(0f)] public float flightBob = 0.16f;
        [Min(0.05f)] public float followSmoothTime = 0.22f;

        [Header("Fire drops")]
        [Min(0.05f)] public float minDropDuration = 0.25f;
        [Min(0.05f)] public float maxDropDuration = 0.55f;
        [Min(0.1f)] public float impactRadius = 1f;
        [Min(0f)] public float burnPuddleRadius = 1f;
        [Min(0f)] public float burnPuddleDuration = 2f;
        [Tooltip("Sprint 21.18: a burning spot under the enemy; area bonuses grow it a little and throw small embers round it")]
        public SurfaceShape burnPuddleShape = SurfaceShape.Make(SurfaceShapeKind.Scatter, 2, 3, 0.37f, 0.56f,
            countGrowth: 0.72f, sizeGrowth: 0.1f, reachGrowth: 0.5f).GrowingFromCore(0.3f, 0.45f, 0.55f, 0.5f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<MiniDragonAbility>();
        }
    }
}
