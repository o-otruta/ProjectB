using System;
using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Sprint 20.10g: data-driven parameters for explosion screen-space shockwaves,
    /// camera FOV kick, and per-source strength/priority scaling.
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectB/Rendering/Shockwave Config", fileName = "ShockwaveConfig")]
    public sealed class ShockwaveConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "ShockwaveConfig";
        public const int HardMaxActiveWaves = 8;

        private static ShockwaveConfig fallback;

        public static ShockwaveConfig Default => fallback != null
            ? fallback
            : fallback = Resources.Load<ShockwaveConfig>(DEFAULT_RESOURCE_PATH) ?? CreateRuntimeDefault();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        public static ShockwaveConfig CreateRuntimeDefault()
        {
            var instance = CreateInstance<ShockwaveConfig>();
            instance.hideFlags = HideFlags.HideAndDontSave;
            return instance;
        }

        public enum ShockwaveSource
        {
            Barrel = 0,
            BombSlime = 1,
            BossImpact = 2,
            HeroUltimate = 3,
            SeismicHammer = 4,
            SkyfallStrike = 5
        }

        [Serializable]
        public struct ShockwavePreset
        {
            public bool enabled;
            [Range(0f, 2f)] public float strength;
            [Range(0.2f, 2f)] public float durationScale;
            [Range(0.5f, 2f)] public float radiusScale;
            [Range(0f, 2f)] public float cameraKick;
            [Range(0, 10)] public int priority;

            public ShockwavePreset(
                bool enabled,
                float strength,
                float durationScale,
                float radiusScale,
                float cameraKick,
                int priority)
            {
                this.enabled = enabled;
                this.strength = strength;
                this.durationScale = durationScale;
                this.radiusScale = radiusScale;
                this.cameraKick = cameraKick;
                this.priority = priority;
            }
        }

        [Header("Budget & Limits")]
        [Range(1, HardMaxActiveWaves)] public int maxConcurrentWaves = 6;
        [Min(0f)] public float mergeDistance = 1.6f;
        [Min(0f)] public float mergeWindow = 0.06f;
        [Range(0.005f, 0.2f)] public float maxTotalUvOffset = 0.03f;
        [Range(0f, 1f)] public float reducedModeScale = 0.5f;
        [Min(0f)] public float viewportPadding = 0.30f;

        [Header("Wave Shape & Scaling")]
        [Min(0.05f)] public float baseDuration = 0.42f;
        [Min(0.005f)] public float ringWidth = 0.05f;
        [Range(0.002f, 0.1f)] public float baseStrength = 0.026f;
        [Range(0f, 0.4f)] public float crestHighlight = 0.22f;
        [Min(0.1f)] public float referenceWorldRadius = 4f;
        [Range(0.3f, 2f)] public float minRadiusScale = 0.55f;
        [Range(0.5f, 3f)] public float maxRadiusScale = 1.65f;
        [Range(0.5f, 2.5f)] public float screenRadiusMultiplier = 1.35f;
        [Range(0.05f, 0.5f)] public float minScreenRadius = 0.16f;
        [Range(0.15f, 1.0f)] public float maxScreenRadius = 0.62f;
        [Min(0f)] public float chainStrengthStep = 0.12f;
        [Min(0)] public int chainMaxDepth = 3;

        [Header("Hero Readability")]
        [Tooltip("Height above the hero pivot (m) used as the centre of the no-distortion zone.")]
        [Min(0f)] public float heroMaskHeight = 0.9f;
        [Tooltip("World radius (m) around the hero with no distortion at all.")]
        [Min(0f)] public float heroMaskInnerRadius = 1.0f;
        [Tooltip("World radius (m) where distortion reaches full strength again.")]
        [Min(0f)] public float heroMaskOuterRadius = 1.9f;

        [Header("Camera Kick")]
        [Range(-6f, 6f)] public float maxCameraKickFov = 1.8f;
        [Min(0.005f)] public float cameraKickAttack = 0.025f;
        [Min(0.02f)] public float cameraKickDecay = 0.14f;

        [Header("Sources")]
        public ShockwavePreset barrel = new(true, 1.05f, 1.00f, 1.05f, 0.85f, 3);
        public ShockwavePreset bombSlime = new(true, 0.85f, 0.90f, 1.00f, 0.60f, 2);
        public ShockwavePreset bossImpact = new(true, 1.20f, 1.15f, 1.15f, 1.00f, 4);
        public ShockwavePreset heroUltimate = new(true, 0.95f, 1.05f, 1.05f, 0.75f, 3);
        public ShockwavePreset seismicHammer = new(true, 0.72f, 0.90f, 0.95f, 0.45f, 1);
        public ShockwavePreset skyfallStrike = new(true, 0.80f, 0.92f, 1.00f, 0.50f, 1);

        public int ResolvedMaxWaves => Mathf.Clamp(maxConcurrentWaves, 1, HardMaxActiveWaves);

        public ShockwavePreset GetPreset(ShockwaveSource source) => source switch
        {
            ShockwaveSource.Barrel => barrel,
            ShockwaveSource.BombSlime => bombSlime,
            ShockwaveSource.BossImpact => bossImpact,
            ShockwaveSource.HeroUltimate => heroUltimate,
            ShockwaveSource.SeismicHammer => seismicHammer,
            ShockwaveSource.SkyfallStrike => skyfallStrike,
            _ => barrel
        };

        public float EvaluateRadiusScale(float worldRadius)
        {
            float ratio = Mathf.Max(0.25f, worldRadius) / Mathf.Max(0.1f, referenceWorldRadius);
            return Mathf.Clamp(Mathf.Sqrt(ratio), minRadiusScale, maxRadiusScale);
        }
    }
}
