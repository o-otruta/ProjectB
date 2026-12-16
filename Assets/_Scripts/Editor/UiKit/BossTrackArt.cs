using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The boss's badge at the end of the bar to the boss and its ping (author's mockup 16.12.2026): a red disc under the
    /// skull, a light salmon rim, four long sharp spikes on the diagonals and a soft red glow. The ping ring
    /// (<c>kit_boss_ping</c>) is the same badge with an empty centre: shrunk to its size it closes exactly on the badge.
    /// Radii are in pixels of the <see cref="Size"/>-pixel texture; colours are the mockup's, baked into the sprite (drawn
    /// untinted, like the boss HP fills). Change here, then run <c>UiKitGenerator.GenerateFramesOnly</c>,
    /// <c>UiThemeApplier.EnsureThemeAsset</c> and <c>UiRedesignHudTool.ApplyRunHudMenu</c>.
    /// </summary>
    public static class BossBadgeSpec
    {
        public const int Size = 128;
        /// <summary>Red disc under the skull, up to here.</summary>
        public const float DiscRadius = 44f;
        /// <summary>Light rim around the disc, up to here.</summary>
        public const float RimRadius = 50f;
        /// <summary>The ping ring has no centre: it is empty inside this radius.</summary>
        public const float PingHoleRadius = 37f;
        /// <summary>Four spikes on the diagonals: base half-width at <see cref="SpikeBase"/>, tip at <see cref="SpikeTip"/>.</summary>
        public const float SpikeBase = 46f;
        public const float SpikeHalfWidth = 7.5f;
        public const float SpikeTip = 72f;
        /// <summary>Soft glow outside the silhouette: its alpha at the disc's edge and where it ends.</summary>
        public const float GlowAlpha = 0.45f;
        public const float PingGlowAlpha = 0.6f;
        public const float GlowRadius = 64f;
        /// <summary>Samples per pixel side (anti-aliasing of the hard edges).</summary>
        public const int Supersample = 4;

        public static readonly Color32 Disc = UiTheme.Hex(0xD0383A);
        public static readonly Color32 Rim = UiTheme.Hex(0xF4837B);
        public static readonly Color32 Spike = UiTheme.Hex(0xF4837B);
        public static readonly Color32 Glow = UiTheme.Hex(0xD0383A);
        /// <summary>Dark outline around the skull (a darker copy of the skull under it).</summary>
        public static readonly Color32 SkullOutline = UiTheme.Hex(0x750D15);

        public const string BadgeName = "kit_boss_badge";
        public const string PingName = "kit_boss_ping";
        public const string TwinkleName = "kit_twinkle";
        public const int TwinkleSize = 64;
    }

    /// <summary>
    /// The bar to the boss (author 16.12.2026): like the boss HP bar's track, a black outline around a dark track in two
    /// shades (<see cref="BossHpBarSpec.TrackTop"/> over <see cref="BossHpBarSpec.TrackBottom"/>), no shading or shadows,
    /// with rounded ends (<see cref="Radius"/>). The fill (<see cref="FillName"/>) is the track's shape inside the outline,
    /// rounded the same way, and grows by width, so its ends never stick out of the frame. Both are drawn at
    /// <see cref="Scale"/> px per unit and 9-sliced across (the Images take <c>pixelsPerUnitMultiplier = Scale</c>).
    /// </summary>
    public static class BossTrackBarSpec
    {
        public const float Height = 16f;
        public const float Outline = BossHpBarSpec.TrackLine;
        /// <summary>Corner radius of the frame; half the height makes round ends.</summary>
        public const float Radius = Height * 0.5f;
        public const int Scale = 2;
        public const int SliceBorderPixels = (int)(Radius * Scale) + 1;
        public const int PixelWidth = SliceBorderPixels * 2 + 2;
        public const int PixelHeight = (int)(Height * Scale);
        public const string FrameName = "kit_track_frame";

        /// <summary>The fill: the frame's track, <see cref="Outline"/> in from every edge.</summary>
        public const float FillHeight = Height - 2f * Outline;
        public const float FillRadius = Radius - Outline;
        public const int FillSliceBorderPixels = (int)(FillRadius * Scale + 0.999f) + 1;
        public const int FillPixelWidth = FillSliceBorderPixels * 2 + 2;
        public const int FillPixelHeight = (int)(FillHeight * Scale);
        public const string FillName = "kit_track_fill";
    }

    public static class BossTrackArt
    {
        /// <summary>The bar to the boss: black outline, track in two shades with a sharp step at 3/5 of its height.</summary>
        public static void DrawTrackFrame(Color32[] buf, int w, int h)
        {
            const float s = BossTrackBarSpec.Scale;
            const float o = BossTrackBarSpec.Outline;
            float width = w / s, height = h / s;
            float step = o + (height - 2f * o) * (1f - BossHpBarSpec.TrackTopShare);
            Color outline = BossHpBarSpec.OutlineColor;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ux = (x + 0.5f) / s, uy = (y + 0.5f) / s;
                float d = RoundedRectSdf(ux, uy, width, height, BossTrackBarSpec.Radius) * s;
                Color track = uy >= step ? (Color)BossHpBarSpec.TrackTop : BossHpBarSpec.TrackBottom;
                Color c = Color.Lerp(outline, track, Mathf.Clamp01(0.5f - (d + o * s)));
                c.a = Mathf.Clamp01(0.5f - d);
                buf[y * w + x] = c;
            }
        }

        /// <summary>The fill, white to be tinted: the frame's track shape, lighter in its top 30% like <c>kit_bar_fill</c>.</summary>
        public static void DrawTrackFill(Color32[] buf, int w, int h)
        {
            const float s = BossTrackBarSpec.Scale;
            float width = w / s, height = h / s;
            for (int y = 0; y < h; y++)
            {
                float l = UiKitGenerator.BarFillLum((y + 0.5f) / h);
                for (int x = 0; x < w; x++)
                {
                    float d = RoundedRectSdf((x + 0.5f) / s, (y + 0.5f) / s, width, height, BossTrackBarSpec.FillRadius) * s;
                    byte v = (byte)Mathf.RoundToInt(l * 255f);
                    buf[y * w + x] = new Color32(v, v, v, (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - d) * 255f));
                }
            }
        }

        /// <summary>Signed distance (units) to a rect from (0, 0) to (<paramref name="w"/>, <paramref name="h"/>) with
        /// corners of radius <paramref name="r"/>.</summary>
        private static float RoundedRectSdf(float x, float y, float w, float h, float r)
        {
            float qx = Mathf.Abs(x - w * 0.5f) - (w * 0.5f - r);
            float qy = Mathf.Abs(y - h * 0.5f) - (h * 0.5f - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private enum Region { None, Hole, Disc, Rim, Spike }

        /// <summary>The badge (<paramref name="hollow"/> = false) or the ping ring (true, no centre).</summary>
        public static void DrawBadge(Color32[] buf, int w, int h, bool hollow)
        {
            Color disc = BossBadgeSpec.Disc, rim = BossBadgeSpec.Rim, spike = BossBadgeSpec.Spike, glowColor = BossBadgeSpec.Glow;
            float holeRadius = hollow ? BossBadgeSpec.PingHoleRadius : 0f;
            float glowAlpha = hollow ? BossBadgeSpec.PingGlowAlpha : BossBadgeSpec.GlowAlpha;

            int n = BossBadgeSpec.Supersample;
            float cx = w * 0.5f, cy = h * 0.5f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color sum = default;
                float covered = 0f;
                for (int sy = 0; sy < n; sy++)
                for (int sx = 0; sx < n; sx++)
                {
                    float px = x + (sx + 0.5f) / n - cx, py = y + (sy + 0.5f) / n - cy;
                    Region region = Classify(px, py, holeRadius);
                    if (region == Region.None || region == Region.Hole) continue;
                    Color c = region == Region.Disc ? disc : region == Region.Rim ? rim : spike;
                    sum += c;
                    covered += 1f;
                }
                float coverage = covered / (n * n);
                Color body = covered > 0f ? sum / covered : default;

                // Glow under the silhouette: falls off from the disc's edge (inside too, for the ping's empty centre).
                float r = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                float g = r >= BossBadgeSpec.RimRadius
                    ? 1f - (r - BossBadgeSpec.RimRadius) / (BossBadgeSpec.GlowRadius - BossBadgeSpec.RimRadius)
                    : hollow ? 1f - (holeRadius - r) / holeRadius : 1f;
                float glow = glowAlpha * Mathf.Clamp01(g) * Mathf.Clamp01(g);

                // Silhouette over glow.
                float a = coverage + glow * (1f - coverage);
                Color c2 = a > 0f ? (body * coverage + glowColor * glow * (1f - coverage)) / a : default;
                c2.a = a;
                buf[y * w + x] = c2;
            }
        }

        private static Region Classify(float px, float py, float holeRadius)
        {
            float r = Mathf.Sqrt(px * px + py * py);
            if (r < holeRadius) return Region.Hole;
            if (r < BossBadgeSpec.DiscRadius) return Region.Disc;
            if (r < BossBadgeSpec.RimRadius) return Region.Rim;
            // A spike along a diagonal: the distance along it and across it.
            float u = Mathf.Abs(px + py) * 0.70710678f, v = Mathf.Abs(px - py) * 0.70710678f;
            float along = Mathf.Max(u, v);
            float across = Mathf.Min(u, v);
            if (along < BossBadgeSpec.SpikeBase || along > BossBadgeSpec.SpikeTip) return Region.None;
            float halfWidth = BossBadgeSpec.SpikeHalfWidth * (BossBadgeSpec.SpikeTip - along) / (BossBadgeSpec.SpikeTip - BossBadgeSpec.SpikeBase);
            return across < halfWidth ? Region.Spike : Region.None;
        }

        /// <summary>A white four-point glint with a soft core, drawn with alpha (tinted by the image).</summary>
        public static void DrawTwinkle(Color32[] buf, int w, int h)
        {
            float cx = w * 0.5f, cy = h * 0.5f, half = w * 0.5f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f - cx) / half, ny = (y + 0.5f - cy) / half;
                float ax = Mathf.Abs(nx), ay = Mathf.Abs(ny);
                // Two thin beams that taper to the ends, and a round core.
                float beamX = Mathf.Clamp01(1f - ax) * Mathf.Exp(-(ny * ny) / (0.004f + 0.02f * (1f - ax)));
                float beamY = Mathf.Clamp01(1f - ay) * Mathf.Exp(-(nx * nx) / (0.004f + 0.02f * (1f - ay)));
                float core = Mathf.Exp(-(nx * nx + ny * ny) / 0.03f);
                float a = Mathf.Clamp01(Mathf.Max(Mathf.Max(beamX, beamY), core));
                byte alpha = (byte)Mathf.RoundToInt(a * 255f);
                buf[y * w + x] = a > 0.004f ? new Color32(255, 255, 255, alpha) : default;
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            Color c = Color.Lerp(a, b, t);
            c.a = 1f;
            return c;
        }
    }
}
