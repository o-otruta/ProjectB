using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// A thrown flask that leaves a puddle: Poison Flask (poison) and, since Sprint 21.7d, Tar Flask (tar) share it.
    /// </summary>
    [CreateAssetMenu(fileName = "NewPoisonFlaskAbility", menuName = "ProjectB/Data/Abilities/Poison Flask Ability")]
    public class PoisonFlaskAbilityData : ActiveAbilityData
    {
        [Header("Poison Flask Specs")]
        public GameObject flaskPrefab;
        public Material puddleMaterial;
        [Tooltip("Radius of the puddle at level 1 (× area); the landing splash and the shape's reach")]
        public float puddleRadius = 2.5f;
        [Tooltip("Sprint 21.18: how the flask lays its puddle; a bigger flask flings more drops round a body that grows slowly")]
        public SurfaceShape puddleShape = SurfaceShape.Make(SurfaceShapeKind.Splash, 3, 5, 0.35f, 0.8f,
            countGrowth: 0.75f, sizeGrowth: 0.4f, reachGrowth: 1f);
        [Tooltip("How long the poison surface stays (Sprint 21.7c: enemies in it are Poisoned, fire explodes it).")]
        public float puddleDuration = 4f;
        public int flaskCount = 1;
        public float throwRange = 10f;
        [Tooltip("22.4f: a flask lands at the nearest enemy (the densest group with aimAtDensestGroups) at least this " +
                 "far from the hero, so its puddle stays off him (his own puddles hurt him); with none that far, at the " +
                 "nearest one. 0 = the nearest enemy")]
        [Min(0f)] public float preferredMinTargetDistance = 3f;
        public float flightDuration = 0.45f;

        [Header("Flask kind (Sprint 21.7d)")]
        [Tooltip("Surface the flask leaves: Poison (Poison Flask) or Tar (Tar Flask)")]
        public SurfaceType surfaceType = SurfaceType.Poison;
        [Tooltip("Radius of the landing splash; 0 = the puddle radius. Grows with the puddle radius cards")]
        [Min(0f)] public float splashRadius = 0f;
        [Tooltip("Cap of flasks per throw (the +1 flask card stops here); 0 = no cap")]
        [Min(0)] public int maxFlaskCount = 0;
        [Tooltip("Aim at the densest enemy groups instead of the nearest enemies")]
        public bool aimAtDensestGroups = false;
        [Min(0.5f)] public float clusterRadius = 2.2f;

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<PoisonFlaskAbility>();
        }
    }
}
