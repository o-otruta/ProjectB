using TMPro;
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>Sprint 21.11: what colours a number.</summary>
    public enum DamageNumberColorStyle
    {
        /// <summary>White numbers, cream killing blows (until 21.11).</summary>
        Neutral = 0,
        /// <summary>The hit's element colours the number; physical hits stay white.</summary>
        Element = 1
    }

    /// <summary>Sprint 21.11: how a crit stands out from a regular number (always with "!" and a pop).</summary>
    public enum DamageNumberCritStyle
    {
        /// <summary>Orange face (until 21.11): reads as fire next to element colours.</summary>
        Orange = 0,
        /// <summary>Same colour as a regular hit, noticeably larger.</summary>
        Size = 1,
        /// <summary>Same colour as a regular hit with a light outline instead of the dark one.</summary>
        LightOutline = 2,
        /// <summary>White face with an outline in the hit's element colour.</summary>
        WhiteFace = 3
    }

    /// <summary>
    /// Sprint 19.1b / 19.3: floating damage numbers — aggregation windows, importance sizing, limits, animation,
    /// colours and the SDF glyph source. Loaded from Resources and injected through <c>GameLifetimeScope</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "DamageNumberConfig", menuName = "ProjectB/Visuals/DamageNumberConfig")]
    public class DamageNumberConfig : ScriptableObject
    {
        public const string DEFAULT_RESOURCE_PATH = "DamageNumberConfig";

        /// <summary>Hard cap of the preallocated buffers; <see cref="maxActive"/> is clamped to it.</summary>
        public const int HARD_MAX_ACTIVE = 64;

        [Header("Glyph source")]
        [Tooltip("SDF font whose atlas provides the digits (theme display font). Needs 0-9, '!', '-', 'k', 'M'.")]
        public TMP_FontAsset font;

        [Tooltip("Material with the ProjectB/DamageNumberSDF shader; an instance gets the font atlas at runtime.")]
        public Material material;

        [Header("Mode and limits")]
        [Tooltip("Mode used when no saved setting is available (D5: Compact).")]
        public DamageNumberMode defaultMode = DamageNumberMode.Compact;

        [Range(1, HARD_MAX_ACTIVE)]
        [Tooltip("Maximum numbers on screen; on overflow the least important one is replaced.")]
        public int maxActive = 30;

        [Range(1, HARD_MAX_ACTIVE)]
        [Tooltip("Compact mode limit (Full uses maxActive).")]
        public int compactMaxActive = 20;

        [Tooltip("Compact mode: also show killing blows (otherwise only crits, hero damage and the boss summary).")]
        public bool compactShowKillingBlows = true;

        [Header("Aggregation (per target)")]
        [Min(0.01f)]
        [Tooltip("Window that sums hits on a regular enemy into one number (seconds).")]
        public float normalWindow = 0.25f;

        [Min(0.01f)]
        [Tooltip("Window for bosses and mini-bosses (seconds).")]
        public float bossWindow = 0.4f;

        [Header("Importance (size by share of target max HP)")]
        [Tooltip("Share of max HP (log scale) that maps to importance 0. 0.01 = 1% of max HP.")]
        [Min(0.0001f)]
        public float importanceMinFraction = 0.01f;

        [Tooltip("Share of max HP that maps to importance 1.")]
        [Min(0.001f)]
        public float importanceMaxFraction = 1f;

        [Tooltip("Killing blows count at most this share of max HP for size: a one-shot fodder kill is \"100% HP\" but should not fill the screen.")]
        [Range(0.01f, 1f)] public float killShareCap = 0.2f;

        [Range(0f, 1f)] public float critImportanceBonus = 0.3f;
        [Range(0f, 1f)] public float killImportanceBonus = 0.15f;

        [Header("Size and life")]
        [Tooltip("Glyph em size in UI reference pixels (short side = referenceShortSide), as the old TMP numbers (44).")]
        [Min(1f)] public float fontPixelSize = 44f;
        [Min(1f)] public float referenceShortSide = 1080f;
        [Min(0.05f)] public float minScale = 0.7f;
        [Min(0.05f)] public float maxScale = 1.15f;
        [Min(1f)] public float critScaleMultiplier = 1.15f;
        [Min(0.05f)] public float heroDamageScale = 1.3f;
        [Min(0.05f)] public float minLifetime = 0.45f;
        [Min(0.05f)] public float maxLifetime = 0.8f;
        [Range(0f, 1f)] public float minAlpha = 0.6f;

        [Header("Motion")]
        [Tooltip("Spawn height above the target pivot (random range, metres).")]
        public Vector2 spawnHeight = new Vector2(1.0f, 1.45f);
        [Min(0f)] public float horizontalJitter = 0.45f;
        [Min(0f)] public float riseSpeed = 2.4f;
        [Min(0f)] public float critRiseSpeed = 2.9f;
        [Min(0f)] public float sideDrift = 0.6f;
        [Min(0f)] public float gravity = 3.2f;
        [Min(0f)] public float minRiseSpeed = 0.4f;

        [Header("Stacking")]
        [Tooltip("Fresh numbers closer than this (XZ, metres) stack upward instead of overlapping.")]
        [Min(0f)] public float stackRadius = 0.7f;
        [Tooltip("Vertical step per fresh neighbour (metres).")]
        [Min(0f)] public float stackStep = 0.45f;
        [Tooltip("Numbers younger than this (seconds) count as fresh neighbours.")]
        [Min(0f)] public float stackWindow = 0.25f;

        [Header("Pop and fade (fractions of lifetime)")]
        [Range(0.01f, 0.9f)] public float popInFraction = 0.2f;
        [Min(0.05f)] public float popStartScale = 0.7f;
        [Min(0.05f)] public float popPeakScale = 1.15f;
        [Min(0.05f)] public float critPopPeakScale = 1.25f;
        [Min(0.05f)] public float popEndScale = 0.9f;
        [Range(0f, 0.99f)] public float fadeStartFraction = 0.55f;

        [Header("Hero zone")]
        [Min(0f)]
        [Tooltip("Numbers are not drawn closer than this to the hero on XZ; they are pushed outward (metres).")]
        public float heroExclusionRadius = 1.7f;

        [Min(0f)]
        [Tooltip("Height of the hero centre used for the zone (metres); the zone is tested along the camera view ray.")]
        public float heroZoneCenterHeight = 0.4f;

        [Tooltip("Screen-space keep-out box around the hero and its HP bar (UI reference px, short side = referenceShortSide): half width.")]
        [Min(0f)] public float heroScreenHalfWidth = 140f;
        [Tooltip("Keep-out box below the hero pivot (covers the HP bar) in UI reference px.")]
        [Min(0f)] public float heroScreenBelow = 130f;
        [Tooltip("Keep-out box above the projected hero head in UI reference px.")]
        [Min(0f)] public float heroScreenAboveMargin = 30f;
        [Tooltip("Hero head height above the pivot (metres) for the top of the keep-out box.")]
        [Min(0f)] public float heroHeadHeight = 1.0f;

        [Header("Bosses and mini-bosses")]
        [Tooltip("Large crits on a boss appear beside the silhouette: body radius + this offset (metres).")]
        [Min(0f)] public float bossSideOffset = 0.8f;
        [Tooltip("Minimum share of boss max HP in one window for a side crit number.")]
        [Min(0f)] public float bossSideCritMinFraction = 0.004f;
        [Tooltip("Running damage sum under the boss HP bar: visible while hits keep coming plus this hold (seconds).")]
        [Min(0.1f)] public float bossSummaryHoldSeconds = 2f;
        [Min(0.05f)] public float bossSummaryFadeSeconds = 0.5f;

        [Header("Colours")]
        public Color normalColor = Color.white;
        public Color critColor = new Color(1f, 0.56f, 0.08f, 1f);
        public Color bossColor = new Color(1f, 0.84f, 0.25f, 1f);
        public Color blockedColor = new Color(0.68f, 0.78f, 0.88f, 1f);
        public Color heroColor = new Color(1f, 0.28f, 0.28f, 1f);
        [Tooltip("Killing blow on a regular enemy (Compact keeps these).")]
        public Color killColor = new Color(1f, 0.93f, 0.7f, 1f);

        [Header("Element colours and crits (21.11)")]
        [Tooltip("Neutral: white numbers. Element: the hit's element colour from ElementConfig; physical stays white.")]
        public DamageNumberColorStyle colorStyle = DamageNumberColorStyle.Neutral;
        [Tooltip("How a crit stands out. Orange was the crit colour before 21.11 and merges with fire.")]
        public DamageNumberCritStyle critStyle = DamageNumberCritStyle.Orange;
        [Tooltip("Share of the way from the ElementConfig colour's saturation to full: the pale ones (frost, lightning) read as white in small digits.")]
        [Range(0f, 1f)] public float elementSaturation = 0.4f;
        [Tooltip("Lowest brightness (HSV value) of an element number, so dark ones (water, tar) read on the night floor.")]
        [Range(0f, 1f)] public float elementMinBrightness = 0.9f;
        [Tooltip("Crit style Size: extra scale on top of critScaleMultiplier.")]
        [Min(1f)] public float critSizeStyleScale = 1.25f;
        [Tooltip("Crit style LightOutline: the crit outline. WhiteFace: the outline of physical crits.")]
        public Color critOutlineColor = new Color(1f, 0.9f, 0.55f, 1f);

        public int MaxActiveClamped => Mathf.Clamp(maxActive, 1, HARD_MAX_ACTIVE);
        public int CompactMaxActiveClamped => Mathf.Clamp(compactMaxActive, 1, MaxActiveClamped);
    }
}
