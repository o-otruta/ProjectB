using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The Game Over "DAMAGE BREAKDOWN" panel by the author's mockup (16.12.2026): a dark panel (<c>kit_breakdown_panel</c>)
    /// with a white rim (<c>kit_breakdown_rim</c>) that <see cref="UiCornerGradient"/> tints corner to corner, halftone
    /// dots shrinking from both sides towards the middle (<c>kit_halftone</c>, tiled down the panel), and per source a
    /// share bar: a rounded bar (<c>kit_share_bar</c>) tinted dark to light, its rim (<c>kit_share_rim</c>) and a soft
    /// glow round it (<c>kit_share_glow</c>). Numbers are reference units, colours from the mockup and the author's notes;
    /// textures are drawn at <see cref="Scale"/> px per unit (the halftone at <see cref="HalftoneScale"/>) and 9-sliced.
    /// Change here, then run <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
    /// <c>GameOverBreakdownTool.ApplyMenu</c>.
    /// </summary>
    public static class BreakdownSpec
    {
        public const int Scale = 2;

        public const float PanelRadius = 15f;
        public const float PanelBorder = 5f;
        public static readonly Color32 PanelFill = UiTheme.Hex(0x232542);
        public const float PanelSlice = PanelRadius + 1f;
        public const int PanelPixelSize = (int)((PanelSlice * 2f + 4f) * Scale);

        /// <summary>
        /// Halftone: one row of dots on a <see cref="DotPeriod"/> grid, <see cref="DotMax"/> wide at the panel's edge and
        /// shrinking to nothing (and fading to 0.4 of <see cref="DotAlpha"/>) over <see cref="DotColumns"/> columns; the
        /// right half mirrors the left, the middle is empty. The sprite's left and right borders hold the dots, so <c>Image.Type.Tiled</c> repeats them down the
        /// panel at any width.
        /// </summary>
        public const int HalftoneScale = 1;
        public const float DotPeriod = 20f;
        public const float DotMax = 11f;
        public const int DotColumns = 20;
        public const float DotAlpha = 0.04f;
        public const float HalftoneSide = DotPeriod * DotColumns;
        public const int HalftonePixelWidth = (int)((HalftoneSide * 2f + 2f) * HalftoneScale);
        public const int HalftonePixelHeight = (int)(DotPeriod * HalftoneScale);

        /// <summary>The share bar: a capsule <see cref="BarHeight"/> tall with a <see cref="BarRim"/> rim and a soft glow.</summary>
        public const float BarHeight = 16f;
        public const float BarRim = 2f;
        public const float BarGlow = 14f;
        public const float BarGlowAlpha = 0.5f;
        public static readonly Color32 BarGlowColor = UiTheme.Hex(0xE8A040);
        public const float BarCap = BarHeight * 0.5f;
        public const int BarPixelWidth = (int)((BarHeight + 2f) * Scale);
        public const int BarPixelHeight = (int)(BarHeight * Scale);
        public const float GlowCap = BarGlow + BarCap;
        public const int GlowPixelWidth = (int)((GlowCap * 2f + 2f) * Scale);
        public const int GlowPixelHeight = (int)((BarHeight + BarGlow * 2f) * Scale);

        public const string PanelName = "kit_breakdown_panel";
        public const string RimName = "kit_breakdown_rim";
        public const string HalftoneName = "kit_halftone";
        public const string BarName = "kit_share_bar";
        public const string BarRimName = "kit_share_rim";
        public const string BarGlowName = "kit_share_glow";
    }

    public static class BreakdownArt
    {
        private const float S = BreakdownSpec.Scale;

        public static void DrawPanel(Color32[] buf, int w, int h)
        {
            Color fill = BreakdownSpec.PanelFill;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf((x + 0.5f) / S, (y + 0.5f) / S, w / S, h / S, BreakdownSpec.PanelRadius);
                Color c = fill;
                c.a = Mathf.Clamp01(0.5f - d * S);
                buf[y * w + x] = c;
            }
        }

        /// <summary>White ring, the panel's rim; its colour comes from the image's corner gradient.</summary>
        public static void DrawRim(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf((x + 0.5f) / S, (y + 0.5f) / S, w / S, h / S, BreakdownSpec.PanelRadius);
                float outer = Mathf.Clamp01(0.5f - d * S);
                float inner = Mathf.Clamp01(0.5f - (d + BreakdownSpec.PanelBorder) * S);
                buf[y * w + x] = new Color(1f, 1f, 1f, outer - inner);
            }
        }

        public static void DrawHalftone(Color32[] buf, int w, int h)
        {
            const float s = BreakdownSpec.HalftoneScale;
            const float period = BreakdownSpec.DotPeriod;
            float width = w / s;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / s, v = (y + 0.5f) / s;
                // Distance in from the nearer side; the middle strip stays empty.
                float fromSide = u < width * 0.5f ? u : width - u;
                float a = 0f;
                if (fromSide < BreakdownSpec.HalftoneSide)
                {
                    int column = Mathf.FloorToInt(fromSide / period);
                    float k = 1f - column / (float)BreakdownSpec.DotColumns;
                    float radius = BreakdownSpec.DotMax * 0.5f * k;
                    float dist = Vector2.Distance(new Vector2(fromSide, v), new Vector2((column + 0.5f) * period, period * 0.5f));
                    a = Mathf.Clamp01(0.5f - (dist - radius) * s) * Mathf.Clamp01(radius * 2f * s)
                        * BreakdownSpec.DotAlpha * (0.4f + 0.6f * k);
                }
                buf[y * w + x] = new Color(1f, 1f, 1f, a);
            }
        }

        /// <summary>White capsule: the share bar's track and fill (tinted).</summary>
        public static void DrawBar(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = CapsuleSdf((x + 0.5f) / S, (y + 0.5f) / S, w / S, h / S);
                buf[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d * S));
            }
        }

        /// <summary>White ring round the capsule: the bar's rim (tinted).</summary>
        public static void DrawBarRim(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = CapsuleSdf((x + 0.5f) / S, (y + 0.5f) / S, w / S, h / S);
                float outer = Mathf.Clamp01(0.5f - d * S);
                float inner = Mathf.Clamp01(0.5f - (d + BreakdownSpec.BarRim) * S);
                buf[y * w + x] = new Color(1f, 1f, 1f, outer - inner);
            }
        }

        /// <summary>Soft warm glow round a bar-sized capsule, fading out over <see cref="BreakdownSpec.BarGlow"/>.</summary>
        public static void DrawBarGlow(Color32[] buf, int w, int h)
        {
            Color glow = BreakdownSpec.BarGlowColor;
            float width = w / S, height = h / S;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = (x + 0.5f) / S, py = (y + 0.5f) / S;
                // The capsule inside the glow margin.
                float d = CapsuleSdf(px - BreakdownSpec.BarGlow, py - BreakdownSpec.BarGlow,
                    width - BreakdownSpec.BarGlow * 2f, height - BreakdownSpec.BarGlow * 2f);
                float t = Mathf.Clamp01(d / BreakdownSpec.BarGlow);
                float a = BreakdownSpec.BarGlowAlpha * (1f - t) * (1f - t);
                Color c = glow;
                c.a = a;
                buf[y * w + x] = c;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static float CapsuleSdf(float px, float py, float w, float h)
        {
            float r = h * 0.5f;
            float cx = Mathf.Clamp(px, r, w - r);
            return Vector2.Distance(new Vector2(px, py), new Vector2(cx, r)) - r;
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
