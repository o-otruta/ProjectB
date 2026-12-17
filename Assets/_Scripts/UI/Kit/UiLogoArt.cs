using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Lays out the logo picture (<see cref="UiTheme.logoSprite"/>) by its art, not by the whole picture: the picture
    /// carries a long glow around the badge (<see cref="UiTheme.logoArtRect"/> marks the art inside it). The layout
    /// sizes a rect to the art, and the image under it reaches past that rect so the glow is drawn whole; the screen
    /// edge may cut it, and the image takes no raycasts, so it never blocks the buttons it overlaps.
    /// </summary>
    public static class UiLogoArt
    {
        /// <summary>Width over height of the art box inside the picture.</summary>
        public static float ArtAspect(Sprite sprite, Rect art)
        {
            float w = sprite.rect.width * Mathf.Max(0.01f, art.width);
            float h = sprite.rect.height * Mathf.Max(0.01f, art.height);
            return w / Mathf.Max(1f, h);
        }

        /// <summary>
        /// Stretches <paramref name="image"/> over its parent so that the picture's art box covers the parent exactly
        /// and the rest of the picture (the glow) reaches past it. Anchors only, so it follows the parent's size.
        /// </summary>
        public static void FitImageToArt(RectTransform image, Rect art)
        {
            float w = Mathf.Max(0.01f, art.width);
            float h = Mathf.Max(0.01f, art.height);
            image.anchorMin = new Vector2(-art.x / w, -art.y / h);
            image.anchorMax = new Vector2((1f - art.x) / w, (1f - art.y) / h);
            image.pivot = new Vector2(0.5f, 0.5f);
            image.offsetMin = Vector2.zero;
            image.offsetMax = Vector2.zero;
        }
    }
}
