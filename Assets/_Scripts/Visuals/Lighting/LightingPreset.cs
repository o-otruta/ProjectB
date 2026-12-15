using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 19.7 (D3): one arena look — key light, trilight ambient, fog and a grading profile layered over
    /// the shared ProjectB_PostFX. Applied at run start by <see cref="LightingPresetService"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "LightingPreset", menuName = "ProjectB/Visuals/Lighting Preset")]
    public sealed class LightingPreset : ScriptableObject
    {
        [Tooltip("Short id for DEV labels and benchmark folders (\"day\", \"dusk\").")]
        public string id = "day";

        [Header("Key light")]
        public Color sunColor = new(1f, 0.957f, 0.839f);
        [Min(0f)] public float sunIntensity = 1f;
        [Tooltip("Directional light rotation (pitch, yaw, roll).")]
        public Vector3 sunEuler = new(50f, -30f, 0f);
        [Range(0f, 1f)] public float shadowStrength = 1f;

        [Header("Ambient (trilight)")]
        public Color ambientSky = new(0.212f, 0.227f, 0.259f);
        public Color ambientEquator = new(0.114f, 0.125f, 0.133f);
        public Color ambientGround = new(0.047f, 0.043f, 0.035f);

        [Header("Fog (linear)")]
        public bool fog = true;
        public Color fogColor = new(0.098f, 0.129f, 0.212f);
        [Min(0f)] public float fogStart = 30f;
        [Min(0f)] public float fogEnd = 90f;

        [Header("Ground (ProjectB/ArenaGround)")]
        public Color groundBase = new(0.40f, 0.56f, 0.29f);
        public Color groundLight = new(0.47f, 0.63f, 0.33f);
        public Color groundDark = new(0.32f, 0.48f, 0.24f);
        [Tooltip("Low-frequency patches (moss, dry grass, stone).")]
        public Color groundPatch = new(0.27f, 0.43f, 0.23f);
        public Color groundPath = new(0.58f, 0.49f, 0.35f);
        [Tooltip("Olive-moss colour on overgrown cobblestone lawns (ProjectB/ArenaGround _GroundMoss).")]
        [FormerlySerializedAs("groundSoil")]
        public Color groundMoss = new(0.265f, 0.33f, 0.165f);
        [Tooltip("Lawn ground of a soil-lawn floor (ArenaGround _GROUND_SOIL, _GroundLawn); the mud uses groundPatch.")]
        public Color groundLawn = new(0.16f, 0.24f, 0.17f);

        [Header("Hero light (20.2)")]
        [Tooltip("Warm pool of light carried by the hero (LocalLightService, not a URP light). Intensity 0 disables it.")]
        public Color heroLightColor = new(1f, 0.78f, 0.52f);
        [Tooltip("Multiplies albedo at the centre of the pool (1 ≈ as bright as the key light straight on).")]
        [Min(0f)] public float heroLightIntensity;
        [Tooltip("Radius of the pool, metres (smooth falloff to zero).")]
        [Min(0.5f)] public float heroLightRange = 7f;
        [Tooltip("Height of the light above the hero's pivot, metres.")]
        [Min(0f)] public float heroLightHeight = 2.5f;

        [Header("Arena lights (20.6)")]
        [Tooltip("Multiplies the light pools of lanterns and braziers (0 = off, e.g. by day; the flames still glow).")]
        [Min(0f)] public float arenaLightScale;

        [Header("Boss light (20.9)")]
        public Color bossLightColor = new(0.73f, 0.85f, 1f);
        [Min(0f)] public float bossLightIntensity;
        [Min(0.5f)] public float bossLightRange = 7f;
        [Min(0f)] public float bossLightHeight = 4f;
        [Min(0f)] public float bossLightCameraOffset = 2f;

        [Header("Ambient particles (20.6)")]
        [Tooltip("World-space particle prefab; null = none. Follows the hero unless camera anchored.")]
        public GameObject ambientParticles;
        [Tooltip("Anchors particles to the camera target plane so coverage follows the camera framing.")]
        public bool ambientParticlesFollowCamera;

        [Header("Grading")]
        [Tooltip("Volume profile layered over ProjectB_PostFX (color adjustments, split toning, bloom tint).")]
        public VolumeProfile grading;
    }
}
