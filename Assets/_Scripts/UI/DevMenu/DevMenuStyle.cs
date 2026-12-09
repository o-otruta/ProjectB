#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Colours and sizes of the DEV menu in one place. The menu exists only in the Editor and Development builds and is
    /// never shown to players, so it keeps its own plain look instead of <see cref="UiTheme"/>: flat rectangles that
    /// stay readable over any scene and cost nothing to build.
    /// </summary>
    public static class DevMenuStyle
    {
        public static readonly Color Panel = new Color(0.05f, 0.06f, 0.09f, 0.94f);
        public static readonly Color Scroll = new Color(0.07f, 0.08f, 0.12f, 0.6f);
        public static readonly Color ToggleButton = new Color(0.16f, 0.18f, 0.24f, 0.85f);

        public static readonly Color Neutral = new Color(0.26f, 0.28f, 0.36f, 1f);
        public static readonly Color Action = new Color(0.22f, 0.42f, 0.68f, 1f);
        public static readonly Color On = new Color(0.16f, 0.56f, 0.36f, 1f);
        public static readonly Color Warn = new Color(0.78f, 0.44f, 0.14f, 1f);
        public static readonly Color Danger = new Color(0.66f, 0.17f, 0.17f, 1f);
        public static readonly Color Boss = new Color(0.58f, 0.16f, 0.2f, 1f);
        public static readonly Color Gold = new Color(0.72f, 0.58f, 0.14f, 1f);
        public static readonly Color Magic = new Color(0.5f, 0.24f, 0.72f, 1f);

        public static readonly Color TabIdle = new Color(0.14f, 0.16f, 0.22f, 1f);
        public static readonly Color TabActive = new Color(0.82f, 0.62f, 0.16f, 1f);

        public static readonly Color Fire = new Color(0.86f, 0.46f, 0.16f, 1f);
        public static readonly Color Water = new Color(0.22f, 0.44f, 0.82f, 1f);
        public static readonly Color Frost = new Color(0.36f, 0.66f, 0.86f, 1f);
        public static readonly Color Lightning = new Color(0.52f, 0.56f, 0.9f, 1f);
        public static readonly Color Poison = new Color(0.4f, 0.68f, 0.2f, 1f);
        public static readonly Color Tar = new Color(0.4f, 0.28f, 0.14f, 1f);
        public static readonly Color Steam = new Color(0.55f, 0.6f, 0.68f, 1f);

        public static readonly Color Title = new Color(1f, 0.86f, 0.3f, 1f);
        public static readonly Color Status = new Color(0.6f, 0.9f, 1f, 1f);
        public static readonly Color Notice = new Color(1f, 0.6f, 0.35f, 1f);
        public static readonly Color Section = new Color(0.98f, 0.8f, 0.36f, 1f);
        public static readonly Color Body = new Color(0.82f, 0.86f, 0.92f, 1f);
        public static readonly Color Ladder = new Color(0.75f, 1f, 0.7f, 1f);

        public const float RowHeight = 64f;
        public const float Spacing = 10f;
        public const float Padding = 16f;
        public const float ButtonFont = 24f;
        public const float ButtonFontMin = 16f;
        public const float SectionFont = 22f;
        public const float BodyFont = 22f;
        /// <summary>Narrowest button a flow row allows; the row holds as many as fit the content width.</summary>
        public const float MinButtonWidth = 170f;
        public const int MaxButtonsPerRow = 6;
    }
}
#endif
