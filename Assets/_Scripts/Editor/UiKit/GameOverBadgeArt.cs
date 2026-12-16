using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The run time badge under the Game Over title (author's second mockup 16.12.2026): two pills side by side — a dark
    /// one with a lavender rim (<c>kit_time_pill</c>) holding the stopwatch and "TIME 07:33", and, on a new record, a gold
    /// one (<c>kit_best_pill</c>) with a star and "NEW BEST!", a gloss on its upper half and a light streak
    /// (<c>kit_best_shine</c>) that sweeps across it (<c>ShineSweepUI</c>). The icons are smooth, not pixel art:
    /// <c>kit_icon_stopwatch</c> (white, tinted) and <c>kit_icon_star</c> (white outline round a gold fill, baked). Numbers
    /// are reference units; textures are drawn at <see cref="Scale"/> px per unit, the pills 9-sliced across. Change here,
    /// then run <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
    /// <c>GameOverTimeBadgeTool.ApplyMenu</c>.
    /// </summary>
    public static class TimeBadgeSpec
    {
        public const int Scale = 2;

        public const float PillHeight = 72f;
        public const float PillRadius = PillHeight * 0.5f;
        public const float PillSlice = PillRadius + 1f;
        public const int PillPixelWidth = (int)((PillSlice * 2f + 4f) * Scale);
        public const int PillPixelHeight = (int)(PillHeight * Scale);

        /// <summary>The time pill (author's colours 16.12.2026): a flat fill inside a rim.</summary>
        public const float TimeRim = 3f;
        public static readonly Color32 TimeRimColor = UiTheme.Hex(0x5D5E82);
        public static readonly Color32 TimeFill = UiTheme.Hex(0x272A44);

        /// <summary>
        /// The gold pill (author's colours 16.12.2026): fill <see cref="BestFill"/> with a glow across it — the gradient
        /// #DD973D → <see cref="BestGlowColor"/> → #DD973D from end to end (<c>kit_best_glow</c>, stretched over the pill);
        /// the rim <see cref="BestRimSide"/> at the rounded ends, <see cref="BestRimTop"/> along the top and
        /// <see cref="BestRimBottom"/> along the bottom, each over about the middle half of its edge and fading to the side
        /// colour towards the ends (<c>kit_best_rim</c>, stretched over the pill).
        /// </summary>
        public const float BestRim = 3f;
        public static readonly Color32 BestFill = UiTheme.Hex(0xDD973D);
        public static readonly Color32 BestGlowColor = UiTheme.Hex(0xFEEFA4);
        public static readonly Color32 BestRimSide = UiTheme.Hex(0xF2CE71);
        public static readonly Color32 BestRimTop = UiTheme.Hex(0xFBEE9D);
        public static readonly Color32 BestRimBottom = UiTheme.Hex(0xE5B550);
        /// <summary>The top and bottom rim colours are full over the middle of the edge and fade out between these shares of its length.</summary>
        public const float RimFadeFrom = 0.12f;
        public const float RimFadeTo = 0.3f;
        /// <summary>Width of the stretched overlays' textures (their profile is across the width).</summary>
        public const int OverlayPixelWidth = 256;

        /// <summary>The sweeping streak: a wide soft band and a thin one beside it, leaning by <see cref="ShineLean"/>.</summary>
        public const float ShineWidth = 56f;
        public const float ShineHeight = 112f;
        public const float ShineLean = 0.36f;
        public const int ShinePixelWidth = (int)(ShineWidth * Scale);
        public const int ShinePixelHeight = (int)(ShineHeight * Scale);

        public const float IconSize = 40f;
        public const int IconPixelSize = (int)(IconSize * Scale);
        public const float IconStroke = 3.2f;
        public static readonly Color32 StarFill = UiTheme.Hex(0xFFC53A);
        public static readonly Color32 StarRim = UiTheme.Hex(0xFFF8E2);

        public const string TimePillName = "kit_time_pill";
        public const string BestPillName = "kit_best_pill";
        public const string ShineName = "kit_best_shine";
        public const string GlowName = "kit_best_glow";
        public const string RimLightName = "kit_best_rim";
        public const string StopwatchName = "kit_icon_stopwatch";
        public const string StarName = "kit_icon_star";
    }

    /// <summary>
    /// The death tip's ornament (author's mockup 16.12.2026): <c>—« (i) tip »—</c>. <c>kit_tip_ornament</c> is the right
    /// half — a double chevron pointing out, then a thin line that fades out at its far end; the left half is the same
    /// sprite mirrored. <c>kit_info</c> is a ring with an "i". Both white, tinted by the theme; drawn at
    /// <see cref="Scale"/> px per unit.
    /// </summary>
    public static class TipOrnamentSpec
    {
        public const int Scale = 2;
        public const float Height = 32f;
        public const float Stroke = 2.8f;
        public const float ChevronHalfHeight = 9f;
        public const float ChevronWidth = 8.5f;
        public const float ChevronGap = 7f;
        public const float Pad = 2f;
        /// <summary>Where the line starts, after the two chevrons.</summary>
        public const float LineStart = Pad + ChevronWidth + ChevronGap + 4f;
        public const float LineThickness = 2.2f;
        /// <summary>The line fades out over this length at its far end.</summary>
        public const float Fade = 40f;
        public const float SliceLeft = LineStart + 3f;
        public const int PixelWidth = (int)((SliceLeft + Fade + 2f) * Scale);
        public const int PixelHeight = (int)(Height * Scale);
        public const string OrnamentName = "kit_tip_ornament";

        public const float InfoSize = 38f;
        public const float InfoRing = 2.8f;
        public const int InfoPixelSize = (int)(InfoSize * Scale);
        public const string InfoName = "kit_info";
    }

    public static class GameOverBadgeArt
    {
        // ------------------------------------------------------------------ pills

        public static void DrawTimePill(Color32[] buf, int w, int h) =>
            DrawRimmedPill(buf, w, h, TimeBadgeSpec.TimeFill, TimeBadgeSpec.TimeRimColor, TimeBadgeSpec.TimeRim);

        public static void DrawBestPill(Color32[] buf, int w, int h) =>
            DrawRimmedPill(buf, w, h, TimeBadgeSpec.BestFill, TimeBadgeSpec.BestRimSide, TimeBadgeSpec.BestRim);

        private static void DrawRimmedPill(Color32[] buf, int w, int h, Color fill, Color rim, float rimWidth)
        {
            const float s = TimeBadgeSpec.Scale;
            float width = w / s, height = h / s;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = CapsuleSdf((x + 0.5f) / s, (y + 0.5f) / s, width, height);
                float alpha = Mathf.Clamp01(0.5f - d * s);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                Color c = Color.Lerp(rim, fill, Mathf.Clamp01(0.5f - (d + rimWidth) * s));
                c.a = alpha;
                buf[y * w + x] = c;
            }
        }

        /// <summary>The glow across the gold pill: <see cref="TimeBadgeSpec.BestGlowColor"/>, opaque in the middle, gone at the ends.</summary>
        public static void DrawGlow(Color32[] buf, int w, int h)
        {
            Color32 c = TimeBadgeSpec.BestGlowColor;
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                c.a = (byte)Mathf.RoundToInt(Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(2f * u - 1f)) * 255f);
                for (int y = 0; y < h; y++) buf[y * w + x] = c;
            }
        }

        /// <summary>
        /// The top and bottom rim colours of the gold pill: bands as thick as the rim along its long edges, full over the
        /// middle and fading out towards the ends, so the side colour of the pill's own rim shows there.
        /// </summary>
        public static void DrawRimLight(Color32[] buf, int w, int h)
        {
            const float s = TimeBadgeSpec.Scale;
            float height = h / s;
            for (int y = 0; y < h; y++)
            {
                float uy = (y + 0.5f) / s;
                bool top = uy > height * 0.5f;
                float fromEdge = top ? height - uy : uy;
                float band = Mathf.Clamp01(0.5f - (fromEdge - TimeBadgeSpec.BestRim) * s);
                Color32 c = top ? TimeBadgeSpec.BestRimTop : TimeBadgeSpec.BestRimBottom;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float along = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TimeBadgeSpec.RimFadeFrom, TimeBadgeSpec.RimFadeTo, Mathf.Min(u, 1f - u)));
                    float a = band * along;
                    c.a = (byte)Mathf.RoundToInt(a * 255f);
                    buf[y * w + x] = a > 0.004f ? c : default;
                }
            }
        }

        /// <summary>Signed distance (units) to a horizontal capsule filling the <paramref name="w"/> × <paramref name="h"/> box.</summary>
        private static float CapsuleSdf(float px, float py, float w, float h)
        {
            float r = h * 0.5f;
            float cx = Mathf.Clamp(px, r, w - r);
            return Vector2.Distance(new Vector2(px, py), new Vector2(cx, r)) - r;
        }

        /// <summary>The sweeping light streak, white: a wide soft band and a thin one beside it, both leaning right.</summary>
        public static void DrawShine(Color32[] buf, int w, int h)
        {
            const float s = TimeBadgeSpec.Scale;
            float width = w / s, height = h / s;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ux = (x + 0.5f) / s, uy = (y + 0.5f) / s;
                float u = ux - width * 0.5f - (uy - height * 0.5f) * TimeBadgeSpec.ShineLean;
                float wide = Mathf.Exp(-((u + 6f) * (u + 6f)) / 60f) * 0.75f;
                float thin = Mathf.Exp(-((u - 12f) * (u - 12f)) / 6f) * 0.6f;
                float a = Mathf.Clamp01(Mathf.Max(wide, thin));
                buf[y * w + x] = a > 0.004f ? new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f)) : default;
            }
        }

        // ------------------------------------------------------------------ smooth icons

        /// <summary>Stopwatch outline, white: a ring, the crown on top, a side button and one hand.</summary>
        public static void DrawStopwatch(Color32[] buf, int w, int h)
        {
            const float s = TimeBadgeSpec.Scale;
            float size = w / s;
            float half = TimeBadgeSpec.IconStroke * 0.5f;
            var centre = new Vector2(size * 0.5f, size * 0.44f);
            float radius = size * 0.34f;
            var crownBase = new Vector2(centre.x, centre.y + radius + half);
            var crownTop = new Vector2(centre.x, size * 0.93f);
            var dir = new Vector2(0.7071f, 0.7071f);
            Vector2 buttonFrom = centre + dir * (radius + half);
            Vector2 buttonTo = centre + dir * (radius + half + size * 0.09f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float ring = Mathf.Abs(Vector2.Distance(p, centre) - radius) - half;
                float stem = Segment(p, crownBase, crownTop) - half;
                float cap = Segment(p, crownTop + new Vector2(-size * 0.1f, 0f), crownTop + new Vector2(size * 0.1f, 0f)) - half;
                float button = Segment(p, buttonFrom, buttonTo) - half;
                float hand = Segment(p, centre, centre + new Vector2(0f, radius * 0.62f)) - half;
                float hub = Vector2.Distance(p, centre) - half * 1.3f;
                float d = Mathf.Min(Mathf.Min(Mathf.Min(ring, stem), Mathf.Min(cap, button)), Mathf.Min(hand, hub));
                float a = Mathf.Clamp01(0.5f - d * s);
                buf[y * w + x] = a > 0.004f ? new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f)) : default;
            }
        }

        /// <summary>Five-point star with rounded points: a light rim round a gold fill (colours baked).</summary>
        public static void DrawStar(Color32[] buf, int w, int h)
        {
            const float s = TimeBadgeSpec.Scale;
            float size = w / s;
            var centre = new Vector2(size * 0.5f, size * 0.47f);
            float outer = size * 0.42f;
            const float round = 2f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s) - centre;
                float d = Star5Sdf(p, outer - round, 0.5f) - round;
                float alpha = Mathf.Clamp01(0.5f - d * s);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                Color c = Color.Lerp(TimeBadgeSpec.StarRim, TimeBadgeSpec.StarFill,
                    Mathf.Clamp01(0.5f - (d + TimeBadgeSpec.IconStroke) * s));
                c.a = alpha;
                buf[y * w + x] = c;
            }
        }

        /// <summary>Signed distance to a five-point star pointing up (outer radius <paramref name="r"/>, inner ratio <paramref name="rf"/>).</summary>
        private static float Star5Sdf(Vector2 p, float r, float rf)
        {
            var k1 = new Vector2(0.809016994f, -0.587785252f);
            var k2 = new Vector2(-k1.x, k1.y);
            p.x = Mathf.Abs(p.x);
            p -= 2f * Mathf.Max(Vector2.Dot(k1, p), 0f) * k1;
            p -= 2f * Mathf.Max(Vector2.Dot(k2, p), 0f) * k2;
            p.x = Mathf.Abs(p.x);
            p.y -= r;
            Vector2 ba = rf * new Vector2(-k1.y, k1.x) - new Vector2(0f, 1f);
            float t = Mathf.Clamp(Vector2.Dot(p, ba) / Vector2.Dot(ba, ba), 0f, r);
            return (p - ba * t).magnitude * Mathf.Sign(p.y * ba.x - p.x * ba.y);
        }

        // ------------------------------------------------------------------ tip ornament

        /// <summary>The right half of the tip's ornament, white: »—— fading out to the right.</summary>
        public static void DrawOrnament(Color32[] buf, int w, int h)
        {
            const float s = TipOrnamentSpec.Scale;
            float width = w / s, height = h / s, mid = height * 0.5f;
            float halfStroke = TipOrnamentSpec.Stroke * 0.5f;
            float tipA = TipOrnamentSpec.Pad + TipOrnamentSpec.ChevronWidth;
            float tipB = tipA + TipOrnamentSpec.ChevronGap;
            float fadeStart = width - TipOrnamentSpec.Fade;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float d = Mathf.Min(Chevron(p, tipA, mid), Chevron(p, tipB, mid)) - halfStroke;
                float chevron = Mathf.Clamp01(0.5f - d * s);

                float lineD = Mathf.Max(Mathf.Abs(p.y - mid) - TipOrnamentSpec.LineThickness * 0.5f, TipOrnamentSpec.LineStart - p.x);
                float line = Mathf.Clamp01(0.5f - lineD * s);
                float fade = p.x <= fadeStart ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (p.x - fadeStart) / TipOrnamentSpec.Fade);
                float a = Mathf.Max(chevron, line * fade);
                buf[y * w + x] = a > 0.004f ? new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f)) : default;
            }
        }

        /// <summary>Distance to a chevron pointing right with its tip at (<paramref name="tipX"/>, <paramref name="mid"/>).</summary>
        private static float Chevron(Vector2 p, float tipX, float mid)
        {
            var tip = new Vector2(tipX, mid);
            var top = new Vector2(tipX - TipOrnamentSpec.ChevronWidth, mid + TipOrnamentSpec.ChevronHalfHeight);
            var bottom = new Vector2(tipX - TipOrnamentSpec.ChevronWidth, mid - TipOrnamentSpec.ChevronHalfHeight);
            return Mathf.Min(Segment(p, top, tip), Segment(p, bottom, tip));
        }

        /// <summary>A ring with an "i" inside, white.</summary>
        public static void DrawInfo(Color32[] buf, int w, int h)
        {
            const float s = TipOrnamentSpec.Scale;
            float size = w / s, c = size * 0.5f;
            float ringOuter = c - 1f;
            float ringInner = ringOuter - TipOrnamentSpec.InfoRing;
            float stroke = TipOrnamentSpec.InfoRing * 1.15f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / s, (y + 0.5f) / s);
                float r = Vector2.Distance(p, new Vector2(c, c));
                float ring = Mathf.Max(r - ringOuter, ringInner - r);
                float stem = Segment(p, new Vector2(c, c - size * 0.22f), new Vector2(c, c + size * 0.06f)) - stroke * 0.5f;
                float dot = Vector2.Distance(p, new Vector2(c, c + size * 0.22f)) - stroke * 0.62f;
                float d = Mathf.Min(ring, Mathf.Min(stem, dot));
                float a = Mathf.Clamp01(0.5f - d * s);
                buf[y * w + x] = a > 0.004f ? new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f)) : default;
            }
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
