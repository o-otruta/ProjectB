using UnityEngine;

namespace ProjectB.Abilities
{
    [CreateAssetMenu(menuName = "ProjectB/Rendering/Ability Visual Config", fileName = "AbilityVisualConfig")]
    public sealed class AbilityVisualConfig : ScriptableObject
    {
        public const string ResourcePath = "AbilityVisualConfig";
        private static AbilityVisualConfig fallback;
        public static AbilityVisualConfig Default => fallback != null ? fallback :
            fallback = Resources.Load<AbilityVisualConfig>(ResourcePath) ?? CreateInstance<AbilityVisualConfig>();

        [Range(0f, 1f)] public float growth = 0.45f;
        [Min(1f)] public float maxScale = 1.6f;
        [Range(0.5f, 1f)] public float dragonFlameSize = 0.72f;
        [Range(0.5f, 1f)] public float shooterBoltSize = 0.86f;
        [Range(0.5f, 1f)] public float turretBodySize = 0.75f;

        [ColorUsage(true, true)] public Color swordOverdriveGlow = new Color(1.4f, 1.32f, 1.17f, 1f);
        [ColorUsage(true, true)] public Color swordAwakenedGlow = new Color(1.8f, 1.8f, 1.85f, 1f);
        public Color lightningStart = new Color(0.72f, 0.86f, 1f, 1f);
        public Color lightningEnd = new Color(0.28f, 0.52f, 1f, 0.95f);
        public Color turretBeam = new Color(0.40f, 0.73f, 1f, 1f);

        public float EvaluateScale(float mechanicalScale) =>
            Mathf.Clamp(1f + (mechanicalScale - 1f) * growth, 0.5f, maxScale);
    }
}
