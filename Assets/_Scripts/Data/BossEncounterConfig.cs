using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(menuName = "ProjectB/Bosses/Encounter Config", fileName = "BossEncounterConfig")]
    public sealed class BossEncounterConfig : ScriptableObject
    {
        public const string ResourcePath = "BossEncounterConfig";

        [Header("Intro")]
        [Range(1f, 1.5f)] public float introDuration = 1.35f;
        [Min(0f)] public float slowMotionDuration = 1.2f;
        [Range(0.05f, 1f)] public float slowMotionScale = 0.5f;
        [Min(0f)] public float entryTimeout = 3f;
        [Tooltip("Share of the boss rect that must be on screen (below entryViewportTop) to start the intro.")]
        [Range(0f, 1f)] public float entryVisibleFraction = 0.35f;
        [Tooltip("Viewport height above which the top HUD (boss bar, wave strip) hides the boss; that part does not count as entered.")]
        [Range(0.5f, 1f)] public float entryViewportTop = 0.78f;
        [Range(0f, 0.15f)] public float introPullback = 0.08f;
        [Range(0f, 1f)] public float introTrauma = 0.22f;
        [Min(0.1f)] public float crackRadius = 6f;
        [Min(0.1f)] public float crackDuration = 0.85f;

        [Header("Camera")]
        [Range(0f, 0.15f)] public float maxPullback = 0.15f;
        [Min(0.01f)] public float framingSmoothTime = 0.22f;
        [Range(0f, 0.2f)] public float viewportPadding = 0.04f;
        [Min(0f)] public float framingPadding = 1.4f;

        [Header("Rendering")]
        public Color silhouetteColor = new Color(0.52f, 0.94f, 1f, 0.78f);
    }
}
