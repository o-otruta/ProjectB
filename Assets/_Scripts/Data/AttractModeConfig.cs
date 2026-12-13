using UnityEngine;
using UnityEngine.Serialization;

namespace ProjectB.Data
{
    /// <summary>
    /// Data-driven configuration for the main-menu live attract battle (Sprint 21.4b).
    /// </summary>
    [CreateAssetMenu(fileName = "AttractModeConfig", menuName = "ProjectB/Platform/Attract Mode Config")]
    public class AttractModeConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "AttractModeConfig";
        public const float DefaultAttractMinute = 4f;

        [Header("Arena")]
        [Tooltip("Lightweight ArenaConfig used in Attract mode (smaller arena, fewer props & grass for fast Web load).")]
        public ArenaConfig attractArenaConfig;

        [Header("Population & Moment")]
        [Tooltip("Run minute the attract fight holds for the whole session (22.1h; was wave 14, 4:04): its roster, enemy " +
                 "scaling and element power read this moment.")]
        [Min(0f)] public float attractMinute = DefaultAttractMinute;
        [Tooltip("Hero level the element power table uses behind the menu (22.4a): puddles, statuses and reactions " +
                 "hit as they would at this level, whatever the bot's own level")]
        [Min(1)] public int heroLevel = 12;
        [Tooltip("Live enemies the attract fight keeps (the calm fight keeps calmPopulationScale of them). 60 since 22.10 " +
                 "(was 85; the brief's guide was 40): on the tablet 85 and 40 drew within a frame of each other once the " +
                 "menu profile lowered the 3D resolution, so the number is a matter of look, not speed.")]
        [Min(10)] public int targetAlivePlateau = 60;

        [Header("Camera Framing")]
        [Range(0.8f, 1.8f)] public float cameraDistanceMultiplier = 1.15f;
        [Tooltip("Horizontal off-axis shift in Landscape so the hero sits right of the left navigation column.")]
        [Range(-0.5f, 0.5f)] public float landscapeHorizontalFrameShift = -0.22f;
        [Range(-0.5f, 0.5f)] public float portraitVerticalFrameShift = 0.04f;

        [Header("Showcase Build (no Black Hole)")]
        public string[] presetAbilityIds =
        {
            "orbital_small_sword",
            "Fireball",
            "ChainLightning",
            "Boomerang"
        };
        [Range(1, 20)] public int presetAbilityLevel = 7;

        [Header("Soft Cycle & Performance Guard")]
        [Min(15f)] public float cycleDurationSeconds = 105f;
        [Range(0.1f, 2f)] public float fadeDurationSeconds = 0.45f;
        [Tooltip("The hub's hero and map cards change the fight behind the menu once browsing stops for this long (22.10): " +
                 "several presses in a row run one change, for the last choice, under the fade.")]
        [Range(0f, 2f)] public float selectionSettleSeconds = 0.35f;
        [Tooltip("After a reset or a load under the veil the respawned fight's first frames stall (100-165 ms on the " +
                 "tablet, two or three frames after the reset, 22.10): the veil stays shut until frames have been short " +
                 "for 0.15 s, at most this long, so the fight never shows the stall.")]
        [Range(0f, 1.5f)] public float veilHoldMaxSeconds = 0.6f;
        [Tooltip("Seconds of the live fight skipped before a frame check: the first shader compiles and pool fills.")]
        [Min(0.1f)] public float perfWarmupSeconds = 2f;
        [Tooltip("Length of a frame check, run once after the live fight appears (and once more after it turns calm).")]
        [Min(0.5f)] public float perfSampleWindowSeconds = 3.0f;
        [Tooltip("Average frame above which the live fight turns calm for the session (slow motion, fewer enemies). " +
                 "34 ms: the device cannot hold 30 fps on a 60 Hz screen.")]
        [FormerlySerializedAs("perfFallbackAvgFrameMs")]
        [Min(10f)] public float perfCalmAvgFrameMs = 34f;
        [Tooltip("Average frame of the calm fight above which the menu shows the static backdrop for the session. 66 ms = 15 fps.")]
        [Min(10f)] public float perfStaticAvgFrameMs = 66f;

        [Header("Calm Live Fight (slow devices)")]
        [Tooltip("Game speed of the calm fight: slow motion costs less simulation per frame and reads as a deliberate menu backdrop.")]
        [Range(0.2f, 1f)] public float calmTimeScale = 0.6f;
        [Tooltip("Share of targetAlivePlateau the calm fight keeps alive: fewer enemies to tick, push and draw.")]
        [Range(0.2f, 1f)] public float calmPopulationScale = 0.5f;

        [Header("Static Fallback Backdrop")]
        public Sprite staticFallbackSprite;
        [Tooltip("How far the backdrop is tinted toward UiTheme.background, so it reads as a backdrop, not a frozen fight.")]
        [Range(0f, 1f)] public float staticBackdropDim = 0.4f;
        [Tooltip("Slow zoom of the backdrop: scale goes min → max → min over one drift period. Min must leave room for the pan.")]
        [Range(1f, 1.3f)] public float staticBackdropZoomMin = 1.06f;
        [Range(1f, 1.3f)] public float staticBackdropZoomMax = 1.12f;
        [Tooltip("Sideways drift of the backdrop, share of its size (at most half the zoom margin, so edges never show).")]
        [Range(0f, 0.1f)] public float staticBackdropPan = 0.02f;
        [Min(5f)] public float staticBackdropDriftPeriodSeconds = 40f;

        /// <summary>Run second the attract fight holds (<see cref="attractMinute"/>).</summary>
        public float AttractSeconds => Mathf.Max(0f, attractMinute) * 60f;

        public static AttractModeConfig CreateRuntimeDefault()
        {
            var cfg = CreateInstance<AttractModeConfig>();
            cfg.hideFlags = HideFlags.HideAndDontSave;
            return cfg;
        }

        private void OnValidate()
        {
            attractMinute = Mathf.Max(0f, attractMinute);
            heroLevel = Mathf.Max(1, heroLevel);
            targetAlivePlateau = Mathf.Max(10, targetAlivePlateau);
            presetAbilityLevel = Mathf.Clamp(presetAbilityLevel, 1, 20);
            perfStaticAvgFrameMs = Mathf.Max(perfCalmAvgFrameMs, perfStaticAvgFrameMs);
            staticBackdropZoomMax = Mathf.Max(staticBackdropZoomMin, staticBackdropZoomMax);
            staticBackdropPan = Mathf.Min(staticBackdropPan, (staticBackdropZoomMin - 1f) * 0.5f);
        }
    }
}
