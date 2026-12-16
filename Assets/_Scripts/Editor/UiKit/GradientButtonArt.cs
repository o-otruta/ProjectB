using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Gradient button by the author's mockup (16.12.2026, the Game Over RESTART), the look of every button: a flat
    /// rounded face, a <see cref="Rim"/>-wide rim lighter than the face, both tinted top to bottom by
    /// <see cref="UiVerticalTint"/>, and a soft glow round the button. White sprites, tinted by
    /// <see cref="GradientButtonSkin"/> from the style's <see cref="GradientButtonColors"/>: <c>kit_gbutton_face</c>,
    /// <c>kit_gbutton_rim</c> (9-sliced at <see cref="Scale"/> px per unit), <c>kit_gbutton_glow</c> (zero inside the
    /// face, fading out over <see cref="Glow"/>), and for round icon buttons <c>kit_gbutton_circle_face</c> /
    /// <c>kit_gbutton_circle_rim</c> (a disc of <see cref="CircleDiameter"/>, drawn whole). Numbers are reference units
    /// measured on the mockup (1 px of the 800×450 iframe ≈ 2.4 units). Change here, then run
    /// <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
    /// <c>UiThemeApplier.ApplyThemeMenu</c>.
    /// </summary>
    public static class GradientButtonSpec
    {
        public const int Scale = 2;

        /// <summary>Corner radius: 10 px on the mockup.</summary>
        public const float Radius = 24f;
        /// <summary>Rim width: 2 px at 800×450 (author 16.12.2026).</summary>
        public const float Rim = 5f;
        /// <summary>How far the glow reaches out of the face: about 11 px on the mockup.</summary>
        public const float Glow = 28f;
        /// <summary>
        /// Glow falloff exponent: the mockup's glow is faint and long, close to straight (alpha ∝ (1 − t)^1.3). Its strength
        /// is the alpha of the style's glow colour; the UI blends in linear space, so 0.08 reads as about 0.2 on screen.
        /// </summary>
        public const float GlowFalloff = 1.3f;
        /// <summary>
        /// The glow's source sits this much lower than the face, so more of it shows under the button (mockup: 8 px above,
        /// 11 below); the face-shaped hole stays on the face, so no gap opens under it.
        /// </summary>
        public const float GlowOffsetY = 5f;
        /// <summary>Glow margins round the face in the glow sprite and its image: less above, more below.</summary>
        public const float GlowTop = Glow - GlowOffsetY;
        public const float GlowBottom = Glow + GlowOffsetY;

        public const float Slice = Radius + 1f;
        public const int PixelSize = (int)((Slice * 2f + 4f) * Scale);
        public const float GlowSideSlice = Glow + Slice;
        public const float GlowTopSlice = GlowTop + Slice;
        public const float GlowBottomSlice = GlowBottom + Slice;
        public const int GlowPixelWidth = (int)((GlowSideSlice * 2f + 4f) * Scale);
        public const int GlowPixelHeight = (int)((GlowTopSlice + GlowBottomSlice + 4f) * Scale);

        public const string FaceName = "kit_gbutton_face";
        public const string RimName = "kit_gbutton_rim";
        public const string GlowName = "kit_gbutton_glow";

        /// <summary>Round icon buttons are 84–108 units; their disc is drawn whole and scaled, rim included.</summary>
        public const float CircleDiameter = 96f;
        public const int CirclePixelSize = (int)((CircleDiameter + 2f) * Scale);
        public const string CircleFaceName = "kit_gbutton_circle_face";
        public const string CircleRimName = "kit_gbutton_circle_rim";
    }

    public static class GradientButtonArt
    {
        private const float S = GradientButtonSpec.Scale;

        /// <summary>White rounded rectangle: the face, tinted top to bottom.</summary>
        public static void DrawFace(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf((x + 0.5f) / S, (y + 0.5f) / S, w / S, h / S, GradientButtonSpec.Radius);
                buf[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d * S));
            }
        }

        /// <summary>White ring along the face's edge: the rim, tinted top to bottom.</summary>
        public static void DrawRim(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf((x + 0.5f) / S, (y + 0.5f) / S, w / S, h / S, GradientButtonSpec.Radius);
                float outer = Mathf.Clamp01(0.5f - d * S);
                float inner = Mathf.Clamp01(0.5f - (d + GradientButtonSpec.Rim) * S);
                buf[y * w + x] = new Color(1f, 1f, 1f, outer - inner);
            }
        }

        /// <summary>
        /// White glow round a face-shaped hole: it fades to nothing over <see cref="GradientButtonSpec.Glow"/> from a face
        /// shape <see cref="GradientButtonSpec.GlowOffsetY"/> lower, and is empty inside the face itself, so the glow may
        /// lie over the face. Rows run bottom to top; the face sits <see cref="GradientButtonSpec.GlowBottom"/> above the
        /// bottom edge.
        /// </summary>
        public static void DrawGlow(Color32[] buf, int w, int h)
        {
            const float side = GradientButtonSpec.Glow, bottom = GradientButtonSpec.GlowBottom, top = GradientButtonSpec.GlowTop;
            float faceW = w / S - side * 2f, faceH = h / S - bottom - top;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = (x + 0.5f) / S - side, py = (y + 0.5f) / S - bottom;
                float d = RoundedRectSdf(px, py, faceW, faceH, GradientButtonSpec.Radius);
                float source = RoundedRectSdf(px, py + GradientButtonSpec.GlowOffsetY, faceW, faceH, GradientButtonSpec.Radius);
                float t = Mathf.Clamp01(source / GradientButtonSpec.Glow);
                float fade = Mathf.Pow(1f - t, GradientButtonSpec.GlowFalloff);
                buf[y * w + x] = new Color(1f, 1f, 1f, fade * Mathf.Clamp01(0.5f + d * S));
            }
        }

        /// <summary>White disc (<paramref name="rim"/> false) or the ring along its edge.</summary>
        public static void DrawCircle(Color32[] buf, int w, int h, bool rim)
        {
            float r = GradientButtonSpec.CircleDiameter * 0.5f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f) / S - w / S * 0.5f, dy = (y + 0.5f) / S - h / S * 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float outer = Mathf.Clamp01(0.5f - d * S);
                float inner = rim ? Mathf.Clamp01(0.5f - (d + GradientButtonSpec.Rim) * S) : 0f;
                buf[y * w + x] = new Color(1f, 1f, 1f, outer - inner);
            }
        }

        private static float RoundedRectSdf(float px, float py, float w, float h, float r)
        {
            float cx = Mathf.Abs(px - w * 0.5f) - (w * 0.5f - r);
            float cy = Mathf.Abs(py - h * 0.5f) - (h * 0.5f - r);
            float ox = Mathf.Max(cx, 0f), oy = Mathf.Max(cy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(cx, cy), 0f) - r;
        }
    }
}
