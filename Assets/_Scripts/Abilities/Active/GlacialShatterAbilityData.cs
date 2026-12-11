using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(fileName = "NewGlacialShatterAbility", menuName = "ProjectB/Data/Abilities/Glacial Shatter Ability")]
    public class GlacialShatterAbilityData : ActiveAbilityData
    {
        [Header("Glacial Shatter Specs")]
        [Min(0.5f)] public float waveRadius = 5f;
        [Tooltip("Sprint 21.7d: the second wave of shards strikes frozen enemies this long after the frost wave; it is " +
                 "a physical hit, so the general Shatter reaction breaks them (damage × ReactionConfig.shatterMultiplier, " +
                 "ice shards on neighbours)")]
        [Min(0.1f)] public float shatterDelay = 0.8f;
        [Tooltip("Ice left under the hero: radius as a share of the wave radius")]
        [Range(0f, 1f)] public float iceRadiusFactor = 0.6f;
        [Tooltip("How long that ice stays")]
        [Min(0f)] public float iceDuration = 3f;
        [Tooltip("Sprint 21.18: ice under the hero and patches round it; a wider wave leaves more patches, not one sheet")]
        public SurfaceShape iceShape = SurfaceShape.Make(SurfaceShapeKind.Scatter, 4, 6, 0.32f, 0.5f,
            countGrowth: 0.7f, sizeGrowth: 0.3f, reachGrowth: 1f);

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<GlacialShatterAbility>();
        }
    }
}
