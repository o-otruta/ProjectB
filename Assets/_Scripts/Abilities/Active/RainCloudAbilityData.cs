using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Sprint 21.7d, Rain Cloud (Common, water): a cloud over the densest enemy group soaks the enemies under it and
    /// leaves a water puddle. DOS2 analogue: Rain.
    /// </summary>
    [CreateAssetMenu(fileName = "NewRainCloudAbility", menuName = "ProjectB/Data/Abilities/Rain Cloud Ability")]
    public class RainCloudAbilityData : ActiveAbilityData
    {
        [Header("Rain Cloud Specs")]
        public GameObject cloudPrefab;
        [Tooltip("Radius soaked under the cloud and of its puddle (× area)")]
        [Min(0.5f)] public float rainRadius = 2.6f;
        [Min(0.5f)] public float rainDuration = 3.5f;
        [Tooltip("The cloud soaks and hits the enemies under it this often")]
        [Min(0.1f)] public float tickInterval = 0.5f;
        [Tooltip("The water puddle under the cloud lives this long and is refreshed while it rains")]
        [Min(0.5f)] public float puddleDuration = 7f;
        [Tooltip("Sprint 21.18: each rain tick drops an uneven blot round the middle of the cloud; a bigger cloud wets a wider patch, but not its whole radius")]
        public SurfaceShape puddleShape = SurfaceShape.Make(SurfaceShapeKind.Splat, 3, 4, 0.4f, 0.6f, 1.6f,
            countGrowth: 0.5f, sizeGrowth: 0.35f, reachGrowth: 0.6f);
        [Tooltip("Clouds appear over the densest enemy groups within this distance of the hero")]
        [Min(1f)] public float searchRadius = 10f;
        [Min(0.5f)] public float clusterRadius = 2.6f;
        [Tooltip("22.4f: the cloud rains on the densest group whose centre is farther from the hero than this many rain " +
                 "radii, so the rain and its water stay off him (his own puddles hurt him); with no such group, on the " +
                 "densest near one. 0 = the densest group anywhere")]
        [Min(0f)] public float preferredMinGroupDistance = 1f;
        [Min(1)] public int cloudCount = 1;
        [Tooltip("Cap of clouds per cast (the +1 cloud card stops here)")]
        [Min(1)] public int maxCloudCount = 3;
        [Tooltip("Height of the cloud above the ground")]
        [Min(0.5f)] public float cloudHeight = 3.5f;
        [Tooltip("From Overdrive (Lv 10) the cloud drifts after its group at this speed")]
        [Min(0f)] public float followSpeed = 1.2f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<RainCloudAbility>();
        }
    }
}
