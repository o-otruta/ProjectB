using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Boss HP bar at the top of the screen (author's mockup 16.12.2026): a steel frame with pointed ends around a dark
    /// track, a fill split into <see cref="Segments"/> segments by dark lines, the boss's name above it. Every map boss
    /// has its own fill in the colours of its map's element (<see cref="Palettes"/>); mini-bosses and bosses without one
    /// take <c>kit_boss_fill</c>. All numbers are reference units; textures are drawn at <see cref="Scale"/> px per unit.
    /// Change here, then run <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> (it also
    /// puts the fills on <c>BossData.hpBarFill</c>) and <c>UiRedesignHudTool.ApplyRunHudMenu</c>.
    /// </summary>
    public static class BossHpBarSpec
    {
        public const float BarHeight = 44f;
        /// <summary>Length of each pointed end of the frame: the point's angle is 2·atan(BarHeight / 2 / Tip) ≈ 100°, as on
        /// the mockup (author 16.12.2026; 12 gave ≈ 123°).</summary>
        public const float Tip = 18.5f;
        /// <summary>Black outline around the whole frame.</summary>
        public const float Outline = 2.5f;
        /// <summary>The track (and the fill over it) starts this far in from the frame's left and right ends: past the
        /// pointed end and a steel band, so the fill never reaches into the point (author 16.12.2026).</summary>
        public const float TrackInsetX = Tip + 4f;
        /// <summary>... and this far in from its top and bottom.</summary>
        public const float TrackInsetY = 11f;
        /// <summary>Black line around the track, outside it: the fill covers exactly the track, and the track has square
        /// corners, so no corner of the fill sticks out over the line (author 16.12.2026).</summary>
        public const float TrackLine = 2.5f;
        public const float TrackHeight = BarHeight - 2f * TrackInsetY;
        /// <summary>Left / right 9-slice border of the frame: the pointed end and the line left of the track.</summary>
        public const float SliceBorder = TrackInsetX + 1f;
        public const int Segments = 6;
        public const float DividerWidth = 3f;
        public const int Scale = 2;
        public const int FramePixelWidth = (int)((SliceBorder * 2f + 4f) * Scale);
        public const int FramePixelHeight = (int)(BarHeight * Scale);
        /// <summary>Fill texture width: it is stretched over 550–820 units of track, ~700 on average.</summary>
        public const int FillPixelWidth = 512;
        public const float FillAverageWidth = 700f;
        public const int FillPixelHeight = (int)(TrackHeight * Scale);
        /// <summary>Pattern block of the fills (voxel language: blocks, a few discrete shades): a quarter of the track,
        /// ~3 px in the 800×450 iframe — 4-unit blocks turned into noise (first frames 16.12.2026).</summary>
        public const float Block = TrackHeight / 4f;
        /// <summary>Top share of the track lit as a bright band, bottom share in shade.</summary>
        public const float LightBand = 0.30f;
        public const float ShadeBand = 0.15f;
        /// <summary>Steel of the frame in two halves with a sharp step at mid height, as on the mockup (author's colours
        /// 16.12.2026): the upper half from <see cref="SteelTop"/> at the top edge to <see cref="SteelUpperMid"/>, the lower
        /// from <see cref="SteelLowerMid"/> to <see cref="SteelBottom"/> at the bottom edge.</summary>
        public static readonly Color32 SteelTop = UiTheme.Hex(0x858190);
        public static readonly Color32 SteelUpperMid = UiTheme.Hex(0x736F76);
        public static readonly Color32 SteelLowerMid = UiTheme.Hex(0x49454F);
        public static readonly Color32 SteelBottom = UiTheme.Hex(0x494A53);
        /// <summary>Empty track: the upper 2/5 <see cref="TrackTop"/>, a sharp step to <see cref="TrackBottom"/> below.</summary>
        public static readonly Color32 TrackTop = UiTheme.Hex(0x211F2B);
        public static readonly Color32 TrackBottom = UiTheme.Hex(0x262431);
        public const float TrackTopShare = 0.4f;
        /// <summary>The black of the outline and of the line around the track.</summary>
        public static readonly Color32 OutlineColor = UiTheme.Hex(0x09080C);

        public const string FrameName = "kit_boss_frame";
        public const string DefaultFillName = "kit_boss_fill";
        public static string FillName(string bossId) => DefaultFillName + "_" + bossId;
    }

    /// <summary>One fill's colours: three shades of the bar and a two-shade pattern drawn in blocks.</summary>
    public struct BossFillPalette
    {
        public string bossId;          // null = the default fill (mini-bosses)
        public Color32 baseColor, light, shade;
        public Color32 pattern, patternLight;
        public float densityLeft, densityRight;
        public PatternKind kind;

        public enum PatternKind { None, Lava, Bubbles, Crystals, OilBlobs }
    }

    public static class BossHpBarArt
    {
        /// <summary>
        /// Fills by map boss (decision 20: Golem — oil, Necromancer — poison, Lich — ice, Demon Lord — fire). Oil takes the
        /// amber-brown of <c>ElementConfig.tarColor</c> with glossy light blobs, poison the lime of the poison puddles, ice cyan
        /// with white crystals, fire the mockup's red with lava growing hotter to the right. The default fill (mini-bosses)
        /// is plain <c>UiTheme.warning</c> orange, as their bar was before 15.12.2026.
        /// </summary>
        public static BossFillPalette[] Palettes => new[]
        {
            new BossFillPalette
            {
                bossId = null, kind = BossFillPalette.PatternKind.None,
                baseColor = UiTheme.Current.warning, light = Mix(UiTheme.Current.warning, Color.white, 0.35f),
                shade = Mix(UiTheme.Current.warning, Color.black, 0.3f)
            },
            new BossFillPalette
            {
                // Glossy crude oil: amber-brown with light sheen blobs. Dark blobs merged with the segment lines and read
                // as a bug (author 16.12.2026), so the pattern is only lighter than the base.
                bossId = "golem", kind = BossFillPalette.PatternKind.OilBlobs,
                baseColor = Hex(0x9A5A1E), light = Hex(0xD9963F), shade = Hex(0x6A3A14),
                pattern = Hex(0xC27A30), patternLight = Hex(0xFFD48A), densityLeft = 0.16f, densityRight = 0.16f
            },
            new BossFillPalette
            {
                bossId = "necromancer", kind = BossFillPalette.PatternKind.Bubbles,
                baseColor = Hex(0x48B43A), light = Hex(0x96E866), shade = Hex(0x2C7430),
                pattern = Hex(0xB4F05C), patternLight = Hex(0xE6FFA6), densityLeft = 0.16f, densityRight = 0.16f
            },
            new BossFillPalette
            {
                bossId = "frost_lich", kind = BossFillPalette.PatternKind.Crystals,
                baseColor = Hex(0x369EDC), light = Hex(0xA2E2FF), shade = Hex(0x226AAE),
                pattern = Hex(0xCFF2FF), patternLight = Hex(0xFFFFFF), densityLeft = 0.09f, densityRight = 0.09f
            },
            new BossFillPalette
            {
                bossId = "demon_lord", kind = BossFillPalette.PatternKind.Lava,
                baseColor = Hex(0xCD1E1C), light = Hex(0xF0604A), shade = Hex(0x962024),
                pattern = Hex(0xE8582A), patternLight = Hex(0xF7A040), densityLeft = 0.06f, densityRight = 0.6f
            }
        };

        // ------------------------------------------------------------------ frame

        /// <summary>
        /// Steel frame by the mockup: a black outline around the pointed silhouette, steel in two halves
        /// (<see cref="BossHpBarSpec.SteelTop"/> … <see cref="BossHpBarSpec.SteelBottom"/>), a black line around the
        /// square track, and the empty track in two shades (<see cref="BossHpBarSpec.TrackTop"/>,
        /// <see cref="BossHpBarSpec.TrackBottom"/>).
        /// </summary>
        public static void DrawFrame(Color32[] buf, int w, int h)
        {
            const float s = BossHpBarSpec.Scale;
            float width = w / s, height = h / s;
            Color edge = BossHpBarSpec.OutlineColor;
            float trackW = width - 2f * BossHpBarSpec.TrackInsetX;
            float mid = height * 0.5f;
            float trackStep = BossHpBarSpec.TrackInsetY + BossHpBarSpec.TrackHeight * (1f - BossHpBarSpec.TrackTopShare);

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ux = (x + 0.5f) / s, uy = (y + 0.5f) / s;
                float outer = HexSdf(ux, uy, width, height, BossHpBarSpec.Tip);
                float alpha = Mathf.Clamp01(0.5f - outer * s);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }

                float inTrack = BoxSdf(ux - BossHpBarSpec.TrackInsetX, uy - BossHpBarSpec.TrackInsetY, trackW,
                    BossHpBarSpec.TrackHeight);
                Color c;
                if (inTrack < 0f)
                {
                    c = uy >= trackStep ? BossHpBarSpec.TrackTop : BossHpBarSpec.TrackBottom;
                    c = Color.Lerp(c, edge, Mathf.Clamp01(0.5f + inTrack * s));
                }
                else
                {
                    c = uy >= mid
                        ? Color.Lerp(BossHpBarSpec.SteelUpperMid, BossHpBarSpec.SteelTop, (uy - mid) / mid)
                        : Color.Lerp(BossHpBarSpec.SteelBottom, BossHpBarSpec.SteelLowerMid, uy / mid);
                    float outline = Mathf.Clamp01(0.5f - (-outer - BossHpBarSpec.Outline) * s);
                    float line = Mathf.Clamp01(0.5f - (inTrack - BossHpBarSpec.TrackLine) * s);
                    c = Color.Lerp(c, edge, Mathf.Max(outline, line));
                }
                c.a = alpha;
                buf[y * w + x] = c;
            }
        }

        /// <summary>Signed distance to a horizontal bar with pointed ends (negative inside), in units.</summary>
        private static float HexSdf(float px, float py, float w, float h, float tip)
        {
            float half = h * 0.5f;
            float dy = Mathf.Abs(py - half) - half;
            float dx = Mathf.Abs(px - w * 0.5f) - w * 0.5f;
            // The slanted end: the point is at the bar's mid height, the corners `tip` further in.
            float ex = w * 0.5f - Mathf.Abs(px - w * 0.5f); // distance from the nearer end
            float ey = Mathf.Abs(py - half);
            float len = Mathf.Sqrt(tip * tip + half * half);
            float slant = (ey * tip - ex * half) / len;
            return Mathf.Max(Mathf.Max(dy, dx), slant);
        }

        /// <summary>Signed distance to a box from (0, 0) to (<paramref name="w"/>, <paramref name="h"/>), negative inside.</summary>
        private static float BoxSdf(float px, float py, float w, float h)
        {
            float cx = Mathf.Abs(px - w * 0.5f) - w * 0.5f;
            float cy = Mathf.Abs(py - h * 0.5f) - h * 0.5f;
            float ox = Mathf.Max(cx, 0f), oy = Mathf.Max(cy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(cx, cy), 0f);
        }

        // ------------------------------------------------------------------ fills

        public static void DrawFill(Color32[] buf, int w, int h, BossFillPalette p)
        {
            float unitsPerPxX = BossHpBarSpec.FillAverageWidth / w;
            float unitsPerPxY = BossHpBarSpec.TrackHeight / h;
            int rows = Mathf.RoundToInt(BossHpBarSpec.TrackHeight / BossHpBarSpec.Block);
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                int by = Mathf.Min(rows - 1, Mathf.FloorToInt((y + 0.5f) * unitsPerPxY / BossHpBarSpec.Block));
                bool lit = v >= 1f - BossHpBarSpec.LightBand;
                bool shaded = v < BossHpBarSpec.ShadeBand;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    int bx = Mathf.FloorToInt((x + 0.5f) * unitsPerPxX / BossHpBarSpec.Block);
                    Color32 c = lit ? p.light : shaded ? p.shade : p.baseColor;
                    if (p.kind != BossFillPalette.PatternKind.None && IsPattern(p, bx, by, rows, u))
                    {
                        c = lit ? p.patternLight : p.pattern;
                    }
                    buf[y * w + x] = c;
                }
            }
        }

        /// <summary>Whether the block (<paramref name="bx"/>, <paramref name="by"/>) carries the pattern of the fill.</summary>
        private static bool IsPattern(BossFillPalette p, int bx, int by, int rows, float u)
        {
            float density = Mathf.Lerp(p.densityLeft, p.densityRight, u * u);
            switch (p.kind)
            {
                case BossFillPalette.PatternKind.Lava:
                    // Molten blocks in short horizontal runs, denser and hotter towards the right.
                    return Hash(bx / 2, by) < density || Hash(bx, by + 17) < density * 0.5f;
                case BossFillPalette.PatternKind.Bubbles:
                    // Single bubbles below the bright top band.
                    return by < rows - 1 && Hash(bx, by) < density;
                case BossFillPalette.PatternKind.Crystals:
                    // Diagonal crystal streaks: a seed block and its neighbour up and to the right.
                    return Hash(bx, by) < density || Hash(bx - 1, by - 1) < density;
                case BossFillPalette.PatternKind.OilBlobs:
                    // Glossy oil blobs two blocks wide below the bright top band.
                    return by < rows - 1 && Hash(bx / 2, by) < density;
                default:
                    return false;
            }
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65535f;
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            Color c = Color.Lerp(a, b, t);
            c.a = 1f;
            return c;
        }

        private static Color32 Hex(int rgb) => UiTheme.Hex(rgb);
    }
}
