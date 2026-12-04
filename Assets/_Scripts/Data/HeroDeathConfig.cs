using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Sprint 20.10e: the hero's death beat before the Game Over panel. All timings are unscaled seconds from death.
    /// Loaded from <c>Resources/HeroDeathConfig</c> and injected through <c>GameLifetimeScope</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "HeroDeathConfig", menuName = "ProjectB/Data/HeroDeathConfig")]
    public sealed class HeroDeathConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "HeroDeathConfig";

        [Header("Time")]
        [Tooltip("Full freeze right at the killing blow.")]
        [Min(0f)] public float hitStopSeconds = 0.08f;
        [Range(0.05f, 1f)] public float slowMotionScale = 0.25f;
        [Tooltip("Slow motion after the freeze; then the world eases back to full speed until the panel.")]
        [Min(0f)] public float slowMotionSeconds = 0.8f;
        [Min(0f)] public float speedUpSeconds = 0.3f;
        [Tooltip("The Game Over panel appears this long after death.")]
        [Min(0.1f)] public float panelDelaySeconds = 1.6f;

        [Header("Hero")]
        [Min(0.05f)] public float fallSeconds = 0.42f;
        [Range(0f, 90f)] public float fallTiltDegrees = 78f;
        [Min(0f)] public float fallSink = 0.25f;
        [Tooltip("The hero shatters into voxels at this time.")]
        [Min(0f)] public float shatterSeconds = 0.5f;
        [Min(1)] public int debrisCount = 64;
        public Vector2 debrisSize = new(0.12f, 0.24f);
        public Color debrisColor = new(0.62f, 0.68f, 0.82f, 1f);
        public Color debrisAccent = new(1f, 0.82f, 0.36f, 1f);
        [Range(0f, 1f)] public float shatterTrauma = 0.32f;

        [Header("Frame")]
        [Tooltip("Share by which the camera moves closer to the hero. Screen shake Off disables it.")]
        [Range(0f, 0.5f)] public float cameraFocus = 0.16f;
        [Min(0.05f)] public float cameraFocusSeconds = 0.7f;
        [Range(-100f, 0f)] public float gradeSaturation = -55f;
        [Range(-3f, 0f)] public float gradeExposure = -0.35f;
        [Min(0.05f)] public float gradeSeconds = 0.6f;

        [Header("Audio")]
        [Range(0f, 2f)] public float stingVolume = 1f;
    }
}
