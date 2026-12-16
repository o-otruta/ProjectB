using System.Collections.Generic;
using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The Game Over "RUN STATS" panel by the author's mockup (16.12.2026): a dark panel (<c>kit_stats_panel</c>) whose
    /// top is a band with faint diagonal stripes (<c>kit_stripes</c>, tiled under the <c>kit_stats_band_mask</c> mask)
    /// and a light line under it; a tab hanging from the top edge in the middle (<c>kit_stats_tab</c>: slanted sides,
    /// rounded bottom corners, a soft shadow under it) with a medal (<c>kit_icon_medal</c>) and the title; below, one
    /// rounded row per stat (<c>kit_stat_row</c>: white rim round a grey fill, tinted by the row's theme colour, so the
    /// fill is <see cref="RowFillValue"/> of the rim). Numbers are reference units, colours picked from the mockup;
    /// textures are drawn at <see cref="Scale"/> px per unit and 9-sliced. Change here, then run
    /// <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
    /// <c>GameOverRunStatsTool.ApplyMenu</c>.
    /// </summary>
    public static class RunStatsSpec
    {
        public const int Scale = 2;

        public const float PanelRadius = 15f;
        public const float PanelBorder = 3f;
        /// <summary>Height of the striped band from the panel's outer top edge, its bottom line included.</summary>
        public const float BandHeight = 56f;
        public const float BandLine = 3f;
        public static readonly Color32 PanelBorderColor = UiTheme.Hex(0x5F608A);
        public static readonly Color32 BandFill = UiTheme.Hex(0x2A2C49);
        public static readonly Color32 BandLineColor = UiTheme.Hex(0x44456B);
        public static readonly Color32 BodyFill = UiTheme.Hex(0x1F2239);
        public const float PanelSide = PanelRadius + 1f;
        public const float PanelTop = BandHeight + 2f;
        public const int PanelPixelWidth = (int)((PanelSide * 2f + 4f) * Scale);
        public const int PanelPixelHeight = (int)((PanelTop + PanelSide + 4f) * Scale);

        /// <summary>The band's mask: the panel's inner shape with rounded top corners.</summary>
        public const float MaskRadius = PanelRadius - PanelBorder;
        public const float MaskSlice = MaskRadius + 1f;
        public const int MaskPixelWidth = (int)((MaskSlice * 2f + 4f) * Scale);
        public const int MaskPixelHeight = (int)((MaskSlice + 4f) * Scale);

        /// <summary>Diagonal stripes "////": a seamless tile, white at <see cref="StripeAlpha"/> over the band.</summary>
        public const float StripeTile = 36f;
        public const float StripePeriod = 18f;
        public const float StripeWidth = 8f;
        public const float StripeAlpha = 0.04f;
        public const int StripePixelSize = (int)(StripeTile * Scale);

        /// <summary>
        /// The tab: its top sits under the panel's top rim, its bottom on the band's line. A soft shadow round it
        /// (<see cref="TabHalo"/> to the sides, <see cref="TabShadow"/> below) dims the stripes next to it.
        /// Within the band the "shadow" is the band's own colour (<see cref="BandFill"/>, up to <see cref="TabHaloAlpha"/>), so
        /// the stripes fade towards the tab and the band stays one colour; it stops above the band's line. Below the band,
        /// on the body, it is a short dark shadow.
        /// </summary>
        public const float TabHeight = BandHeight - PanelBorder;
        public const float TabSlant = 18f;
        public const float TabRadius = 16f;
        public const float TabBorder = 3f;
        public const float TabShadow = 8f;
        public const float TabHalo = 72f;
        public const float TabHaloAlpha = 0.9f;
        public const float TabShadowAlpha = 0.6f;
        public static readonly Color32 TabFill = UiTheme.Hex(0x444469);
        public static readonly Color32 TabBorderColor = UiTheme.Hex(0x7473A2);
        public static readonly Color32 TabShadowColor = UiTheme.Hex(0x0E0F22);
        public const float TabSide = TabHalo + TabSlant + TabRadius + TabBorder + 3f;
        public const int TabPixelWidth = (int)((TabSide * 2f + 4f) * Scale);
        public const int TabPixelHeight = (int)((TabHeight + TabShadow) * Scale);

        public const float RowHeight = 50f;
        public const float RowRadius = 9f;
        public const float RowBorder = 3f;
        /// <summary>The row's fill against its rim (the mockup's fills are about 0.72 of their rims).</summary>
        public const float RowFillValue = 0.72f;
        public const float RowSlice = RowRadius + 1f;
        public const int RowPixelSize = (int)((RowSlice * 2f + 4f) * Scale);

        public const float MedalSize = 34f;
        public static readonly Color32 MedalTop = UiTheme.Hex(0xFFD766);
        public static readonly Color32 MedalBottom = UiTheme.Hex(0xE9A23A);
        public static readonly Color32 RibbonLeft = UiTheme.Hex(0xF08B43);
        public static readonly Color32 RibbonRight = UiTheme.Hex(0xD9682F);
        public const int MedalPixelSize = (int)(MedalSize * Scale);

        public const string PanelName = "kit_stats_panel";
        public const string MaskName = "kit_stats_band_mask";
        public const string StripesName = "kit_stripes";
        public const string TabName = "kit_stats_tab";
        public const string RowName = "kit_stat_row";
        public const string MedalName = "kit_icon_medal";
    }

    public static class RunStatsArt
    {
        private const float S = RunStatsSpec.Scale;

        public static void DrawPanel(Color32[] buf, int w, int h)
        {
            float width = w / S, height = h / S;
            Color border = RunStatsSpec.PanelBorderColor;
            for (int y = 0; y < h; y++)
            {
                float py = (y + 0.5f) / S;
                float fromTop = height - py;
                float line = Mathf.Clamp01(0.5f - (Mathf.Abs(fromTop - (RunStatsSpec.BandHeight - RunStatsSpec.BandLine * 0.5f)) - RunStatsSpec.BandLine * 0.5f) * S);
                Color fill = fromTop < RunStatsSpec.BandHeight ? (Color)RunStatsSpec.BandFill : (Color)RunStatsSpec.BodyFill;
                fill = Color.Lerp(fill, RunStatsSpec.BandLineColor, line);
                for (int x = 0; x < w; x++)
                {
                    float d = RoundedRectSdf((x + 0.5f) / S, py, width, height, RunStatsSpec.PanelRadius);
                    float alpha = Mathf.Clamp01(0.5f - d * S);
                    if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                    Color c = Color.Lerp(border, fill, Mathf.Clamp01(0.5f - (d + RunStatsSpec.PanelBorder) * S));
                    c.a = alpha;
                    buf[y * w + x] = c;
                }
            }
        }

        /// <summary>White, the panel's inner shape: rounded top corners, open at the bottom.</summary>
        public static void DrawBandMask(Color32[] buf, int w, int h)
        {
            float width = w / S, height = h / S, r = RunStatsSpec.MaskRadius;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf((x + 0.5f) / S, (y + 0.5f) / S + r * 2f, width, height + r * 2f, r);
                buf[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d * S));
            }
        }

        public static void DrawStripes(Color32[] buf, int w, int h)
        {
            const float period = RunStatsSpec.StripePeriod;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / S - (y + 0.5f) / S;
                float f = Mathf.Repeat(u, period);
                float dx = Mathf.Abs(f - period * 0.5f) - RunStatsSpec.StripeWidth * 0.5f;
                float a = Mathf.Clamp01(0.5f - dx * 0.70710678f * S) * RunStatsSpec.StripeAlpha;
                buf[y * w + x] = new Color(1f, 1f, 1f, a);
            }
        }

        /// <summary>
        /// The tab: a trapezoid narrowing downwards with rounded bottom corners and a rim on its sides and bottom. Round it,
        /// in the band, a halo of the band's colour fades the stripes; under it, on the body, a short dark shadow. Its top
        /// runs past the texture, so the top corners are not rounded.
        /// </summary>
        public static void DrawTab(Color32[] buf, int w, int h)
        {
            float width = w / S;
            float bottom = RunStatsSpec.TabShadow, top = bottom + RunStatsSpec.TabHeight;
            float slope = RunStatsSpec.TabSlant / RunStatsSpec.TabHeight;
            float over = RunStatsSpec.TabRadius * 2f + 4f;
            float x0 = RunStatsSpec.TabHalo + 1f;
            // The shape before rounding: the trapezoid shrunk by the radius; rounding dilates it back.
            var shape = new List<Vector2>
            {
                new Vector2(x0 + RunStatsSpec.TabSlant, bottom),
                new Vector2(width - x0 - RunStatsSpec.TabSlant, bottom),
                new Vector2(width - x0 + slope * over, top + over),
                new Vector2(x0 - slope * over, top + over)
            };
            List<Vector2> core = Shrink(shape, RunStatsSpec.TabRadius);
            Color border = RunStatsSpec.TabBorderColor, fill = RunStatsSpec.TabFill;
            Color shadow = RunStatsSpec.TabShadowColor, band = RunStatsSpec.BandFill;
            float bandFrom = bottom + RunStatsSpec.BandLine;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / S, (y + 0.5f) / S);
                float d = PolygonSdf(p, core) - RunStatsSpec.TabRadius;
                float shade;
                if (p.y >= bandFrom)
                {
                    // Within the band: the band's colour, fading out with the distance from the tab.
                    shade = RunStatsSpec.TabHaloAlpha * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d / RunStatsSpec.TabHalo)));
                    shadow = band;
                }
                else if (p.y < bottom)
                {
                    float ds = PolygonSdf(p + new Vector2(0f, 2f), core) - RunStatsSpec.TabRadius;
                    shade = RunStatsSpec.TabShadowAlpha * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(ds / RunStatsSpec.TabShadow)));
                    shadow = RunStatsSpec.TabShadowColor;
                }
                else
                {
                    shade = 0f; // the band's line stays as it is
                }
                float alpha = Mathf.Clamp01(0.5f - d * S);
                Color c = Color.Lerp(border, fill, Mathf.Clamp01(0.5f - (d + RunStatsSpec.TabBorder) * S));
                // The shape over its shadow.
                float outA = alpha + shade * (1f - alpha);
                Color outC = outA > 0f ? (c * alpha + shadow * shade * (1f - alpha)) / outA : Color.clear;
                outC.a = outA;
                buf[y * w + x] = outC;
            }
        }

        /// <summary>White rim round a grey fill (<see cref="RunStatsSpec.RowFillValue"/>); the row's tint colours both.</summary>
        public static void DrawRow(Color32[] buf, int w, int h)
        {
            float width = w / S, height = h / S;
            Color rim = Color.white;
            float v = RunStatsSpec.RowFillValue;
            Color fill = new Color(v, v, v, 1f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf((x + 0.5f) / S, (y + 0.5f) / S, width, height, RunStatsSpec.RowRadius);
                float alpha = Mathf.Clamp01(0.5f - d * S);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                Color c = Color.Lerp(rim, fill, Mathf.Clamp01(0.5f - (d + RunStatsSpec.RowBorder) * S));
                c.a = alpha;
                buf[y * w + x] = c;
            }
        }

        /// <summary>A smooth medal: a gold ring (lighter at the top) over two orange ribbon tails with notched ends.</summary>
        public static void DrawMedal(Color32[] buf, int w, int h)
        {
            float size = w / S;
            var centre = new Vector2(size * 0.5f, size * 0.62f);
            float outer = size * 0.3f, inner = size * 0.17f;
            float hw = size * 0.095f;
            var leftA = new Vector2(size * 0.44f, size * 0.42f);
            var leftB = new Vector2(size * 0.27f, size * 0.06f);
            var rightA = new Vector2(size * 0.56f, size * 0.42f);
            var rightB = new Vector2(size * 0.73f, size * 0.06f);
            float notch = size * 0.09f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / S, (y + 0.5f) / S);
                Color c = Color.clear;
                c = Over(c, RunStatsSpec.RibbonRight, Mathf.Clamp01(0.5f - Ribbon(p, rightA, rightB, hw, notch) * S));
                c = Over(c, RunStatsSpec.RibbonLeft, Mathf.Clamp01(0.5f - Ribbon(p, leftA, leftB, hw, notch) * S));
                float r = Vector2.Distance(p, centre);
                float ring = Mathf.Max(r - outer, inner - r);
                float t = Mathf.InverseLerp(centre.y - outer, centre.y + outer, p.y);
                Color gold = Color.Lerp(RunStatsSpec.MedalBottom, RunStatsSpec.MedalTop, t);
                c = Over(c, gold, Mathf.Clamp01(0.5f - ring * S));
                buf[y * w + x] = c;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static Color Over(Color under, Color top, float a)
        {
            if (a <= 0f) return under;
            float outA = a + under.a * (1f - a);
            Color c = (top * a + under * under.a * (1f - a)) / outA;
            c.a = outA;
            return c;
        }

        /// <summary>Distance to a ribbon tail from <paramref name="a"/> to <paramref name="b"/> with a V notch at b.</summary>
        private static float Ribbon(Vector2 p, Vector2 a, Vector2 b, float halfWidth, float notch)
        {
            Vector2 axis = b - a;
            float length = axis.magnitude;
            axis /= length;
            Vector2 rel = p - a;
            float u = Vector2.Dot(rel, axis);
            float v = Mathf.Abs(axis.x * rel.y - axis.y * rel.x);
            float side = v - halfWidth;
            float start = -u;
            float end = u - (length - notch * (1f - Mathf.Clamp01(v / halfWidth)));
            return Mathf.Max(side, Mathf.Max(start, end));
        }

        private static float RoundedRectSdf(float px, float py, float w, float h, float r)
        {
            float cx = Mathf.Abs(px - w * 0.5f) - (w * 0.5f - r);
            float cy = Mathf.Abs(py - h * 0.5f) - (h * 0.5f - r);
            float ox = Mathf.Max(cx, 0f), oy = Mathf.Max(cy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(cx, cy), 0f) - r;
        }

        /// <summary>Exact signed distance to a polygon (negative inside).</summary>
        private static float PolygonSdf(Vector2 p, List<Vector2> v)
        {
            float d = Vector2.Dot(p - v[0], p - v[0]);
            float s = 1f;
            for (int i = 0, j = v.Count - 1; i < v.Count; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 wv = p - v[i];
                Vector2 b = wv - e * Mathf.Clamp01(Vector2.Dot(wv, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, Vector2.Dot(b, b));
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * wv.y > e.y * wv.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * Mathf.Sqrt(d);
        }

        /// <summary>A convex polygon (counter-clockwise) with every edge moved inwards by <paramref name="r"/>.</summary>
        private static List<Vector2> Shrink(List<Vector2> v, float r)
        {
            int n = v.Count;
            var result = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 a0 = v[(i - 1 + n) % n], a1 = v[i], b1 = v[(i + 1) % n];
                Vector2 da = (a1 - a0).normalized, db = (b1 - a1).normalized;
                Vector2 na = new Vector2(-da.y, da.x), nb = new Vector2(-db.y, db.x);
                Vector2 pa = a0 + na * r, pb = a1 + nb * r;
                float cross = da.x * db.y - da.y * db.x;
                float t = ((pb.x - pa.x) * db.y - (pb.y - pa.y) * db.x) / cross;
                result.Add(pa + da * t);
            }
            return result;
        }
    }
}
