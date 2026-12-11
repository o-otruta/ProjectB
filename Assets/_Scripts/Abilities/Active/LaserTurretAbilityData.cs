using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewLaserTurretAbility", menuName = "ProjectB/Data/Abilities/Laser Turret Ability")]
    public class LaserTurretAbilityData : ActiveAbilityData
    {
        [Header("Laser Turret Specs")]
        public GameObject turretPrefab;
        public float turretLifetime = 8f;
        public float searchRadius = 8f;
        [Tooltip("Базовый урон в секунду (DPS); масштабируется AbilityDamageMultiplier из HeroRuntimeStats")]
        public float dps = 15f;

        [Header("Drips (Sprint 21.18)")]
        [Tooltip("A beam that took water, poison or tar from the puddle under the turret drips it along its path this often (0 = never)")]
        [Min(0f)] public float beamDripInterval = 0.7f;
        [Tooltip("Radius of one drop")]
        [Min(0.1f)] public float beamDripRadius = 0.45f;
        [Tooltip("How long the drops stay")]
        [Min(0.1f)] public float beamDripDuration = 4f;
        [Tooltip("Drops along the beam: count range, size as a share of the drop radius, sideways jitter")]
        public SurfaceShape beamDripShape = SurfaceShape.Make(SurfaceShapeKind.Trail, 2, 4, 0.7f, 1.1f, 0.6f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent);
            go.transform.localPosition = Vector3.zero;
            return go.AddComponent<LaserTurretAbility>();
        }
    }
}
