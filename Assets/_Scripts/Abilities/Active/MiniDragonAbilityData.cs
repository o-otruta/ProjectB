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
        [Tooltip("22.4f: a dragon breathes at the enemy nearest to it among those at least this far from the hero, so " +
                 "its fire lands off him (his own fire burns him); with no enemy that far, at the nearest one. 0 = the nearest enemy")]
        [Min(0f)] public float preferredMinTargetDistance = 3f;
        public float projectileSpeed = 14f;
        public float followDistance = 2.0f;
        public float followSmoothTime = 0.22f;

        [Header("Burn puddles (Sprint 21.7d)")]
        [Tooltip("Flame hits leave a small fire puddle under the enemy, at most once per interval for the whole ability.")]
        [Min(0f)] public float burnPuddleRadius = 1f;
        [Min(0f)] public float burnPuddleDuration = 2f;
        [Min(0.05f)] public float burnPuddleInterval = 0.5f;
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
