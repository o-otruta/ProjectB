using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewShadowDecoyAbility", menuName = "ProjectB/Data/Abilities/Shadow Decoy Ability")]
    public class ShadowDecoyAbilityData : ActiveAbilityData
    {
        [Header("Shadow Decoy Specs")]
        public GameObject decoyPrefab;
        [Min(1)] public int decoyCount = 1;
        [Min(0.5f)] public float decoyLifetime = 3.5f;
        [Min(1f)] public float tauntRadius = 7f;
        [Min(0.1f)] public float tauntPulseInterval = 0.4f;
        [Min(0.5f)] public float explosionRadius = 3.5f;
        [Min(0f)] public float deployDistance = 2.5f;

        [Header("Totem (Sprint 21.7d)")]
        [Tooltip("A decoy exploding on fire, water, poison or tar spreads a puddle of it: radius as a share of the explosion radius.")]
        [Range(0.1f, 1.5f)] public float puddleRadiusFactor = 0.75f;
        [Min(0.5f)] public float puddleDuration = 4f;
        [Tooltip("Sprint 21.18: the spread puddle is splashed round the decoy; a bigger blast flings more drops")]
        public SurfaceShape puddleShape = SurfaceShape.Make(SurfaceShapeKind.Splash, 3, 5, 0.35f, 0.8f,
            countGrowth: 0.7f, sizeGrowth: 0.4f, reachGrowth: 1f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<ShadowDecoyAbility>();
        }
    }
}
