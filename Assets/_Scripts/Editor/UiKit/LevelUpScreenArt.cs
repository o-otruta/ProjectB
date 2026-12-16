using System.Collections.Generic;
using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The LevelUp screen by the author's mockup (16.12.2026). Cards: a flat body (<c>kit_lu_face</c>) with a thin rim on
    /// top (<c>kit_lu_rim</c>), a header strip with rounded top corners (<c>kit_lu_header</c>) and a tab for the
    /// "RARITY · CATEGORY" label (<c>kit_lu_tab</c> / <c>kit_lu_tab_rim</c>: the card's top-left corner, a slanted right
    /// side), wide diagonal stripes over rare and better bodies (<c>kit_lu_wide_stripes</c>, tiled), a thin-rimmed icon
    /// frame (<c>kit_lu_icon_rim</c>), small rounded squares for the key / element badges and level pips
    /// (<c>kit_lu_small_face</c> / <c>kit_lu_small_rim</c>). Header: a glossy gold plate (<c>kit_lu_banner</c>) with ribbon
    /// wings (<c>kit_lu_banner_wing</c>) and four-point sparkles (<c>kit_lu_sparkle</c>). Every sprite but the banner's is
    /// white and tinted by <c>CardUI</c> from <see cref="UiTheme"/> (<see cref="LevelUpCardPalette"/>). Numbers are
    /// reference units measured on the mockup (1920 wide); textures are drawn at <see cref="Scale"/> px per unit, so the
    /// images take <c>pixelsPerUnitMultiplier = Scale</c>. Change here, then run
    /// <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
    /// <c>UiRedesignLevelUpTool.ApplyMenu</c>.
    /// </summary>
    public static class LevelUpScreenSpec
    {
        public const int Scale = 2;

        /// <summary>Card corner radius (about 32 px on the 2720-wide mockup) and its rim.</summary>
        public const float CardRadius = 22f;
        /// <summary>5 px at 1920×1080 (author 17.12.2026).</summary>
        public const float CardRim = 5f;
        public const float CardSlice = CardRadius + 1f;
        public const int CardPixelSize = (int)((CardSlice * 2f + 4f) * Scale);

        /// <summary>Header strip: from the card's outer top edge to the bottom of its line.</summary>
        public const float HeaderHeight = 66f;
        public const float HeaderLine = TabRim;
        /// <summary>The strip sits inside the card's rim, so its corners follow the rim's inner edge.</summary>
        public const float HeaderRadius = CardRadius - CardRim;
        public const float HeaderSlice = HeaderRadius + 1f;
        public const int HeaderPixelWidth = (int)((HeaderSlice * 2f + 4f) * Scale);
        public const int HeaderPixelHeight = (int)((HeaderSlice + 4f) * Scale);

        /// <summary>
        /// Label tab: the strip's height (its bottom rim lies on the strip's line), the strip's top-left corner, a right
        /// side leaning "/" by <see cref="TabSlant"/>, a sharp top-right corner and a well rounded bottom-right one. The
        /// rim runs only along the bottom and the right side (author 17.12.2026). Sliced across, never stretched down:
        /// its image is exactly <see cref="TabHeight"/> high.
        /// </summary>
        public const float TabHeight = HeaderHeight - CardRim;
        public const float TabSlant = 20f;
        public const float TabCornerRadius = 22f;
        /// <summary>4 px at 1920×1080 (author 17.12.2026); the strip's line under the tab is as thick.</summary>
        public const float TabRim = 4f;
        public const float TabLeftSlice = HeaderRadius + 2f;
        public const float TabRightSlice = TabSlant + TabCornerRadius + 4f;
        public const int TabPixelWidth = (int)((TabLeftSlice + TabRightSlice + 4f) * Scale);
        public const int TabPixelHeight = (int)(TabHeight * Scale);

        /// <summary>
        /// Wide "/" stripes of rare and better bodies, under the header (author 17.12.2026): the gap as wide as the band
        /// (the period across the bands is <see cref="WideStripeTile"/> / √2), full strength down to
        /// <see cref="WideStripeFadeStart"/> of the height, then a soft fade to nothing by the card's title. One tile across
        /// (seamless sideways) and the whole height, so the image repeats only sideways.
        /// </summary>
        /// <remarks>Bands and gaps about 100 px each across a row of the 2720-wide mockup: 140 units sideways.</remarks>
        public const float WideStripeTile = 140f;
        public const float WideStripeWidth = WideStripeTile * 0.70710678f * 0.5f;
        public const float WideStripeSoftness = 6f;
        public const float WideStripeHeight = 262f;
        public const float WideStripeFadeStart = 0.4f;
        public const int WideStripePixelWidth = (int)(WideStripeTile * Scale);
        public const int WideStripePixelHeight = (int)(WideStripeHeight * Scale);

        /// <summary>Thin "/" stripes of the header strip: about 13 units apart across the band on the mockup.</summary>
        public const float ThinStripeTile = 18f;
        public const float ThinStripeWidth = 6.4f;
        public const float ThinStripeSoftness = 1.5f;
        public const int ThinStripePixelSize = (int)(ThinStripeTile * Scale);

        /// <summary>
        /// Soft rarity glow round the card and its icon frame (author 17.12.2026: no visible edge): it reaches
        /// <see cref="GlowReach"/> out of the shape and fades as (1 − t)^<see cref="GlowFalloff"/>, so it thins out with
        /// no slope left at its end. White, empty inside the shape, 9-sliced; CardUI colours it by rarity.
        /// </summary>
        public const float GlowReach = 60f;
        public const float GlowFalloff = 3f;
        public const float GlowRadius = CardRadius;
        public const float GlowSlice = GlowReach + GlowRadius + 1f;
        public const int GlowPixelSize = (int)((GlowSlice * 2f + 4f) * Scale);

        /// <summary>Icon frame: a thin bright ring (about 8 px on the mockup) round a dark inside.</summary>
        public const float IconRadius = 20f;
        public const float IconRim = 5f;
        public const float IconSlice = IconRadius + 1f;
        public const int IconPixelSize = (int)((IconSlice * 2f + 4f) * Scale);

        /// <summary>Small rounded squares: the key and element badges on the icon frame, the level pips.</summary>
        public const float SmallRadius = 9f;
        public const float SmallRim = 3f;
        public const float SmallSlice = SmallRadius + 1f;
        public const int SmallPixelSize = (int)((SmallSlice * 2f + 4f) * Scale);

        /// <summary>Four-point sparkle with concave sides and a soft halo.</summary>
        public const int SparklePixelSize = 96;

        /// <summary>
        /// Banner plate, colours baked: a dark brown outline, a light rim inside it, a gold fill a little lighter in the
        /// upper middle. Sliced across; its image is exactly <see cref="BannerHeight"/> high.
        /// </summary>
        public const float BannerHeight = 94f;
        public const float BannerRadius = 12f;
        public const float BannerOutline = 3.5f;
        public const float BannerRimLight = 3f;
        public const float BannerSlice = BannerRadius + 4f;
        public const int BannerPixelWidth = (int)((BannerSlice * 2f + 4f) * Scale);
        public const int BannerPixelHeight = (int)(BannerHeight * Scale);
        public static readonly Color32 BannerOutlineColor = UiTheme.Hex(0x6E3A12);
        public static readonly Color32 BannerRimTop = UiTheme.Hex(0xFFDC77);
        public static readonly Color32 BannerRimBottom = UiTheme.Hex(0xFFCA51);
        public static readonly Color32 BannerFillTop = UiTheme.Hex(0xF6B434);
        public static readonly Color32 BannerFillBottom = UiTheme.Hex(0xF4A333);
        public static readonly Color32 BannerFillHighlight = UiTheme.Hex(0xFAC041);

        /// <summary>
        /// Ribbon wing (the left one; the right is mirrored), the tail of a ribbon folded back behind the plate (author's
        /// sketch 17.12.2026): a band with a V notch at its outer end that runs on under the plate past
        /// <see cref="WingVisible"/>. Below the plate's bottom edge its inner end shows as the fold — a darker triangle
        /// between the plate's edge, the wing's inner end and the crease running from the plate's corner down to the
        /// wing's inner bottom corner. Only the outer silhouette is outlined; the crease is a thin dark line.
        /// </summary>
        public const float WingWidth = 88f;
        public const float WingHeight = 87f;
        public const float WingVisible = 49f;
        public const float WingNotch = 24f;
        /// <summary>Height of the fold from the wing's bottom: the plate's bottom edge.</summary>
        public const float WingFold = 17f;
        /// <summary>Width of the dark crease line between the fold and the tail.</summary>
        public const float WingCrease = 1.6f;
        public const int WingPixelWidth = (int)(WingWidth * Scale);
        public const int WingPixelHeight = (int)(WingHeight * Scale);
        public static readonly Color32 WingFillOuter = UiTheme.Hex(0xF5A231);
        public static readonly Color32 WingFillInner = UiTheme.Hex(0xDA7726);
        public static readonly Color32 WingRimLight = UiTheme.Hex(0xFBC948);
        public static readonly Color32 WingFoldColor = UiTheme.Hex(0xB65C1D);

        public const string FaceName = "kit_lu_face";
        public const string RimName = "kit_lu_rim";
        public const string HeaderName = "kit_lu_header";
        public const string TabName = "kit_lu_tab";
        public const string TabRimName = "kit_lu_tab_rim";
        public const string WideStripesName = "kit_lu_wide_stripes";
        public const string ThinStripesName = "kit_lu_thin_stripes";
        public const string IconRimName = "kit_lu_icon_rim";
        public const string SmallFaceName = "kit_lu_small_face";
        public const string SmallRimName = "kit_lu_small_rim";
        public const string SparkleName = "kit_lu_sparkle";
        public const string BannerName = "kit_lu_banner";
        public const string WingName = "kit_lu_banner_wing";
        public const string GlowName = "kit_lu_glow";
    }

    public static class LevelUpScreenArt
    {
        private const float S = LevelUpScreenSpec.Scale;

        public static void DrawFace(Color32[] buf, int w, int h, float radius) =>
            Fill(buf, w, h, (px, py) => Cover(RoundedRectSdf(px, py, w / S, h / S, radius)));

        public static void DrawRing(Color32[] buf, int w, int h, float radius, float width) =>
            Fill(buf, w, h, (px, py) =>
            {
                float d = RoundedRectSdf(px, py, w / S, h / S, radius);
                return Cover(d) * (1f - Cover(d + width));
            });

        /// <summary>White glow round a rounded-rect hole, fading out over <see cref="LevelUpScreenSpec.GlowReach"/>.</summary>
        public static void DrawGlow(Color32[] buf, int w, int h)
        {
            const float reach = LevelUpScreenSpec.GlowReach;
            float faceW = w / S - reach * 2f, faceH = h / S - reach * 2f;
            Fill(buf, w, h, (px, py) =>
            {
                float d = RoundedRectSdf(px - reach, py - reach, faceW, faceH, LevelUpScreenSpec.GlowRadius);
                float t = Mathf.Clamp01(d / reach);
                return Mathf.Pow(1f - t, LevelUpScreenSpec.GlowFalloff) * Cover(-d);
            });
        }

        /// <summary>White strip with rounded top corners and a flat bottom (it runs on past the texture's bottom).</summary>
        public static void DrawHeader(Color32[] buf, int w, int h)
        {
            float r = LevelUpScreenSpec.HeaderRadius, height = h / S;
            Fill(buf, w, h, (px, py) => Cover(RoundedRectSdf(px, py + r * 2f, w / S, height + r * 2f, r)));
        }

        public static void DrawTab(Color32[] buf, int w, int h)
        {
            List<Vector2> shape = TabShape(w / S, h / S);
            Fill(buf, w, h, (px, py) => Cover(TabFaceSdf(shape, px, py, h / S)));
        }

        /// <summary>The rim follows only the bottom and the right side: the shape's top and left lie outside the texture.</summary>
        public static void DrawTabRim(Color32[] buf, int w, int h)
        {
            List<Vector2> shape = TabShape(w / S, h / S);
            Fill(buf, w, h, (px, py) =>
            {
                float d = PolygonSdf(new Vector2(px, py), shape);
                return Cover(TabFaceSdf(shape, px, py, h / S)) * (1f - Cover(d + LevelUpScreenSpec.TabRim));
            });
        }

        /// <summary>
        /// The tab's outline, counter-clockwise: the bottom edge, the bottom-right corner rounded by
        /// <see cref="LevelUpScreenSpec.TabCornerRadius"/>, the right side leaning "/" (its bottom
        /// <see cref="LevelUpScreenSpec.TabSlant"/> left of its top, which is the texture's sharp top-right corner) carried on
        /// past the texture's top, and the top and left edges far outside the texture.
        /// </summary>
        private static List<Vector2> TabShape(float width, float height)
        {
            const float far = 200f;
            float r = LevelUpScreenSpec.TabCornerRadius;
            var corner = new Vector2(width - LevelUpScreenSpec.TabSlant, 0f);
            Vector2 side = new Vector2(LevelUpScreenSpec.TabSlant, height).normalized;
            Vector2 sideInward = new Vector2(-side.y, side.x);
            // Centre of the corner arc: r above the bottom edge and r inside the slanted side.
            float t = (r - (sideInward * r).y) / side.y;
            Vector2 centre = corner + sideInward * r + side * t;
            float from = -90f, to = Mathf.Atan2(-sideInward.y, -sideInward.x) * Mathf.Rad2Deg;
            var shape = new List<Vector2> { new Vector2(-far, 0f) };
            const int steps = 24;
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                shape.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            Vector2 top = new Vector2(width, height) + side * far;
            shape.Add(top);
            shape.Add(new Vector2(-far, top.y));
            return shape;
        }

        /// <summary>The tab's face: its shape, cut by the strip's rounded top-left corner.</summary>
        private static float TabFaceSdf(List<Vector2> shape, float px, float py, float height)
        {
            float d = PolygonSdf(new Vector2(px, py), shape);
            float tl = LevelUpScreenSpec.HeaderRadius;
            if (px < tl && py > height - tl)
            {
                float dc = Vector2.Distance(new Vector2(px, py), new Vector2(tl, height - tl)) - tl;
                d = Mathf.Max(d, dc);
            }
            return d;
        }

        public static void DrawWideStripes(Color32[] buf, int w, int h)
        {
            DrawStripes(buf, w, h, LevelUpScreenSpec.WideStripeTile, LevelUpScreenSpec.WideStripeWidth,
                LevelUpScreenSpec.WideStripeSoftness);
            for (int y = 0; y < h; y++)
            {
                float fromTop = 1f - (y + 0.5f) / h;
                float keep = 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(LevelUpScreenSpec.WideStripeFadeStart, 1f, fromTop));
                for (int x = 0; x < w; x++)
                {
                    Color32 c = buf[y * w + x];
                    c.a = (byte)Mathf.RoundToInt(c.a * keep);
                    buf[y * w + x] = c;
                }
            }
        }

        public static void DrawThinStripes(Color32[] buf, int w, int h) =>
            DrawStripes(buf, w, h, LevelUpScreenSpec.ThinStripeTile, LevelUpScreenSpec.ThinStripeWidth,
                LevelUpScreenSpec.ThinStripeSoftness);

        /// <summary>One white "/" band per seamless tile, <paramref name="width"/> across, soft edges.</summary>
        private static void DrawStripes(Color32[] buf, int w, int h, float tile, float width, float softness)
        {
            Fill(buf, w, h, (px, py) =>
            {
                float u = Mathf.Repeat(px - py, tile);
                float dist = Mathf.Abs(u - tile * 0.5f) * 0.70710678f; // across the band
                float half = width * 0.5f;
                return 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dist - half + softness * 0.5f) / softness));
            });
        }

        /// <summary>Four-point star with concave sides (|x|^p + |y|^p ≤ 1) and a soft halo, white.</summary>
        public static void DrawSparkle(Color32[] buf, int w, int h)
        {
            const float p = 0.55f;
            float half = w * 0.5f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = Mathf.Abs((x + 0.5f - half) / half) * 1.05f, ny = Mathf.Abs((y + 0.5f - half) / half) * 1.05f;
                float f = Mathf.Pow(nx, p) + Mathf.Pow(ny, p);
                float star = Mathf.Clamp01((1f - f) * 18f + 0.5f);
                float halo = 0.35f * Mathf.Exp(-(nx * nx + ny * ny) / 0.06f);
                buf[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(star + halo * (1f - star)));
            }
        }

        public static void DrawBanner(Color32[] buf, int w, int h)
        {
            float width = w / S, height = h / S;
            Color outline = LevelUpScreenSpec.BannerOutlineColor;
            for (int y = 0; y < h; y++)
            {
                float py = (y + 0.5f) / S;
                float t = py / height; // 0 bottom, 1 top
                Color fill = Color.Lerp(LevelUpScreenSpec.BannerFillBottom, LevelUpScreenSpec.BannerFillTop, t);
                float glow = Mathf.Exp(-(t - 0.62f) * (t - 0.62f) / 0.018f);
                fill = Color.Lerp(fill, LevelUpScreenSpec.BannerFillHighlight, glow * 0.8f);
                Color rim = Color.Lerp(LevelUpScreenSpec.BannerRimBottom, LevelUpScreenSpec.BannerRimTop, t);
                for (int x = 0; x < w; x++)
                {
                    float d = RoundedRectSdf((x + 0.5f) / S, py, width, height, LevelUpScreenSpec.BannerRadius);
                    float alpha = Cover(d);
                    if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                    float inOutline = Cover(d + LevelUpScreenSpec.BannerOutline);
                    float inRim = Cover(d + LevelUpScreenSpec.BannerOutline + LevelUpScreenSpec.BannerRimLight);
                    Color c = Color.Lerp(outline, Color.Lerp(rim, fill, inRim), inOutline);
                    c.a = alpha;
                    buf[y * w + x] = c;
                }
            }
        }

        public static void DrawWing(Color32[] buf, int w, int h)
        {
            float vis = LevelUpScreenSpec.WingVisible, top = h / S, mid = top * 0.5f, fold = LevelUpScreenSpec.WingFold;
            float inner = w / S;
            // Counter-clockwise: the whole band with its notch; its inner end lies under the plate above the fold.
            var band = new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(inner, 0f), new Vector2(inner, top), new Vector2(0f, top),
                new Vector2(LevelUpScreenSpec.WingNotch, mid)
            };
            // The fold: from under the plate, where its straight bottom edge starts past the rounded corner (so the
            // triangle joins the plate, author 17.12.2026), down along the crease to the inner bottom corner, up the
            // inner end, and on under the plate (hidden there).
            var apex = new Vector2(vis + LevelUpScreenSpec.BannerRadius, fold + LevelUpScreenSpec.BannerOutline);
            var foldShape = new List<Vector2>
            {
                apex, new Vector2(inner, 0f), new Vector2(inner, fold + 8f), new Vector2(apex.x, fold + 8f)
            };
            Vector2 creaseA = apex, creaseB = new Vector2(inner, 0f);
            Color outline = LevelUpScreenSpec.BannerOutlineColor;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) / S, (y + 0.5f) / S);
                float dBand = PolygonSdf(p, band);
                float alpha = Cover(dBand);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                float edge = Cover(dBand + LevelUpScreenSpec.BannerOutline); // 0 on the outline, 1 inside it
                Color fill = Color.Lerp(LevelUpScreenSpec.WingFillOuter, LevelUpScreenSpec.WingFillInner,
                    Mathf.Clamp01(p.x / vis) * 0.85f);
                float inRim = Cover(dBand + LevelUpScreenSpec.BannerOutline + LevelUpScreenSpec.BannerRimLight * 0.8f);
                Color tail = Color.Lerp(LevelUpScreenSpec.WingRimLight, fill, inRim);
                Color body = Color.Lerp(tail, LevelUpScreenSpec.WingFoldColor, Cover(PolygonSdf(p, foldShape)));
                float crease = Cover(SegmentDistance(p, creaseA, creaseB) - LevelUpScreenSpec.WingCrease * 0.5f);
                body = Color.Lerp(body, outline, crease * 0.85f);
                body = Color.Lerp(outline, body, edge);
                body.a = alpha;
                buf[y * w + x] = body;
            }
        }

        // ------------------------------------------------------------------ helpers

        private delegate float Shape(float px, float py);

        private static void Fill(Color32[] buf, int w, int h, Shape alpha)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                buf[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha((x + 0.5f) / S, (y + 0.5f) / S)));
        }

        /// <summary>Pixel coverage of a shape from its signed distance in units (one-pixel anti-aliased edge).</summary>
        private static float Cover(float d) => Mathf.Clamp01(0.5f - d * S);

        private static float RoundedRectSdf(float px, float py, float w, float h, float r)
        {
            float cx = Mathf.Abs(px - w * 0.5f) - (w * 0.5f - r);
            float cy = Mathf.Abs(py - h * 0.5f) - (h * 0.5f - r);
            float ox = Mathf.Max(cx, 0f), oy = Mathf.Max(cy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(cx, cy), 0f) - r;
        }

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Vector2.Dot(ab, ab));
            return Vector2.Distance(p, a + ab * t);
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
