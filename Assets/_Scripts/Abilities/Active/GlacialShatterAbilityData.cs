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
        [Tooltip("Ice left round the hero: outer radius as a share of the wave radius")]
        [Range(0f, 1f)] public float iceRadiusFactor = 0.6f;
        [Tooltip("How long that ice stays")]
        [Min(0f)] public float iceDuration = 3f;
        [Tooltip("Sprint 21.18: patches of ice round the hero; a wider wave leaves more patches, not one sheet. 22.4f: " +
                 "a ring - its inner radius is the bare ground left under the hero, whom his own ice chills")]
        public SurfaceShape iceShape = WithBareMiddle(SurfaceShape.Make(SurfaceShapeKind.Scatter, 4, 6, 0.32f, 0.5f,
            countGrowth: 0.7f, sizeGrowth: 0.3f, reachGrowth: 1f), 1.5f);

        private static SurfaceShape WithBareMiddle(SurfaceShape shape, float innerRadius)
        {
            shape.innerRadius = innerRadius;
            return shape;
        }

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Ability_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<GlacialShatterAbility>();
        }
    }
}
