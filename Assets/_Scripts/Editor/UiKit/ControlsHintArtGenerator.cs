using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Smooth vector-style art of the first-run controls picture (plan 21.16, <see cref="FtueControlsHint"/>): the
    /// figure-eight move path, the mouse cursor, the touch hand (Kenney CC0 outline), the gamepad stick, the keyboard
    /// keycap and the arrow glyph of the arrow keys. Unlike the pixel-art kit icons these are drawn from signed distance fields with
    /// anti-aliased edges, two texels per canvas unit, so they stay crisp from the 800×450 iframe to 4K.
    /// Every sprite is greyscale (white face, near-black edge, soft-black hard shadow) and is coloured at runtime through
    /// <see cref="UiTheme"/>; each sprite's pivot is its hotspot (cursor tip, fingertip, keycap face centre, loop centre).
    /// Shapes live in <see cref="ControlsHintArtSpec"/>. Run <c>ProjectB/UI/Generate Controls Hint Art</c>, then
    /// <c>UiThemeApplier.EnsureThemeAsset()</c> binds the sprites. Idempotent: unchanged files are not rewritten.
    /// </summary>
    public static class ControlsHintArtGenerator
    {
        public const string CONTROLS_DIR = UiKitGenerator.KIT_DIR + "/Controls";

        /// <summary>Single place for the shapes of the controls picture (canvas units, y up).</summary>
        public static class ControlsHintArtSpec
        {
            public const float PxPerUnit = FtueControlsHint.ART_PX_PER_UNIT;
            /// <summary>Dark edge around every white shape (and between the parts of the hand).</summary>
            public const float Outline = 3.4f;
            public const float OutlineLum = 0.09f;
            public const float OutlineAlpha = 0.92f;
            /// <summary>Hard shadow without blur, like the Title / Number text presets over the arena.</summary>
            public static readonly Vector2 ShadowOffset = new Vector2(0f, -5f);
            public const float ShadowAlpha = 0.38f;

            public const float LoopStroke = 21f;
            public const int LoopSegments = 240;

            public const float KeyHalfWidth = 37f;
            public const float KeyHalfHeight = 39f;
            public const float KeyRadius = 12f;
            public const float KeyLip = 8f;
            public const float KeyLipLum = 0.70f;

            public const float StickBaseRadius = 54f;
            public const float StickBaseLum = 0.30f;
            public const float StickKnobRadius = 29f;
            public const float StickKnobLipLum = 0.72f;

            /// <summary>
            /// Silhouette of the touch hand (index finger leaning left, like a right hand reaching for the screen):
            /// Kenney "Input Prompts" touch_finger_one, CC0 (www.kenney.nl). SVG path in its 64-unit box, y down;
            /// absolute M / L / Q commands only.
            /// </summary>
            public const string HandPath =
                "M36 34.75 L36.8 34.8 Q38.3 33 40.3 33 42.65 32.95 43.65 34.65 44.75 33.75 46.25 33.75 47.75 33.75 " +
                "48.65 34.95 50.7 37.75 52.4 41.8 54 47.75 51.1 51.55 49.45 53.45 46.95 54.35 L41.7 54.75 Q39.65 54.2 " +
                "37.8 53.1 34.1 50.85 30.45 50.65 24.95 51 25 47.65 25 46.5 25.7 45.65 26.45 44.95 27.55 44.7 29.05 44.5 " +
                "30.75 44.7 32.85 44.6 32.4 43 L27.85 30.65 Q27.35 29.35 27.85 28.3 28.25 27.55 29.95 27.15 31.6 26.75 " +
                "32.5 27.45 L33.7 29.05 36 34.75";
            /// <summary>SVG point that lands on canvas (0, 0), and canvas units per SVG unit.</summary>
            public static readonly Vector2 HandPathOrigin = new Vector2(25f, 27f);
            public const float HandScale = 3.15f;
            /// <summary>Contact point just inside the fingertip (SVG box): the sprite's pivot, which rides the loop.</summary>
            public static readonly Vector2 HandTip = new Vector2(30.3f, 28.1f);
            /// <summary>Creases between the curled fingers (SVG box, pairs of segment ends), so the fist reads at a glance.</summary>
            public static readonly Vector2[] HandCreases =
            {
                new Vector2(37.0f, 35.7f), new Vector2(37.6f, 38.4f),
                new Vector2(43.55f, 35.5f), new Vector2(43.7f, 38.2f),
            };
            /// <summary>Crease width in canvas units (the edge is <see cref="Outline"/>).</summary>
            public const float HandCreaseWidth = 2.8f;
            public const int CurveSteps = 10;
        }

        private struct ArtDef
        {
            public string name;
            public Func<VectorCanvas> draw;
        }

        private static readonly ArtDef[] Arts =
        {
            new ArtDef { name = "ctl_loop", draw = DrawLoop },
            new ArtDef { name = "ctl_cursor", draw = DrawCursor },
            new ArtDef { name = "ctl_hand", draw = DrawHand },
            new ArtDef { name = "ctl_stick", draw = DrawStick },
            new ArtDef { name = "ctl_keycap", draw = DrawKeycap },
            new ArtDef { name = "ctl_key_arrow", draw = DrawKeyArrow },
        };

        public static Sprite Load(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{CONTROLS_DIR}/{name}.png");

        [MenuItem("ProjectB/UI/Generate Controls Hint Art")]
        public static void Generate()
        {
            UiKitGenerator.EnsureFolder(CONTROLS_DIR);
            var written = new List<KeyValuePair<string, Vector2>>();
            foreach (ArtDef art in Arts)
            {
                VectorCanvas canvas = art.draw();
                string path = $"{CONTROLS_DIR}/{art.name}.png";
                bool changed = WritePngIfChanged(path, canvas.Width, canvas.Height, canvas.ToPixels());
                if (changed || !(AssetImporter.GetAtPath(path) is TextureImporter))
                {
                    written.Add(new KeyValuePair<string, Vector2>(path, canvas.Pivot));
                }
                else
                {
                    ConfigureSprite(path, canvas.Pivot, reimportIfSame: false);
                }
            }

            if (written.Count > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                foreach (KeyValuePair<string, Vector2> file in written) ConfigureSprite(file.Key, file.Value, reimportIfSame: true);
            }
            Debug.Log($"[ControlsHintArt] {written.Count} of {Arts.Length} sprites written to {CONTROLS_DIR}.");
        }

        // ------------------------------------------------------------------ art

        private static VectorCanvas DrawLoop()
        {
            const float rx = FtueControlsHint.LOOP_RADIUS_X, ry = FtueControlsHint.LOOP_RADIUS_Y;
            float half = ControlsHintArtSpec.LoopStroke * 0.5f;
            float pad = half + ControlsHintArtSpec.Outline + 8f;
            var canvas = new VectorCanvas(new Rect(-rx - pad, -ry - pad - 6f, (rx + pad) * 2f, (ry + pad) * 2f + 6f), Vector2.zero);

            var points = new Vector2[ControlsHintArtSpec.LoopSegments + 1];
            for (int i = 0; i <= ControlsHintArtSpec.LoopSegments; i++)
            {
                float t = i / (float)ControlsHintArtSpec.LoopSegments * Mathf.PI * 2f;
                points[i] = FtueControlsHint.LoopPoint(t, rx, ry);
            }
            float[] field = canvas.Field(p => Sdf.Polyline(p, points) - half);
            canvas.StickerLayer(field, 1f, shadow: true);
            return canvas;
        }

        /// <summary>Classic arrow pointer; the pivot is the tip.</summary>
        private static VectorCanvas DrawCursor()
        {
            Vector2[] arrow =
            {
                new Vector2(0f, 0f), new Vector2(0f, -45f), new Vector2(10.5f, -35f), new Vector2(18f, -52f),
                new Vector2(26f, -48.5f), new Vector2(18.5f, -32f), new Vector2(32.5f, -32f)
            };
            var canvas = new VectorCanvas(new Rect(-8f, -64f, 50f, 72f), Vector2.zero);
            float[] field = canvas.Field(p => Sdf.Polygon(p, arrow) - 1.2f);
            canvas.StickerLayer(field, 1f, shadow: true);
            return canvas;
        }

        /// <summary>
        /// Touch hand: one silhouette with one edge (Kenney CC0 outline, <see cref="ControlsHintArtSpec.HandPath"/>) and
        /// short creases between the curled fingers; the pivot is the fingertip.
        /// </summary>
        private static VectorCanvas DrawHand()
        {
            Vector2 HandUnits(Vector2 svg) => new Vector2(
                (svg.x - ControlsHintArtSpec.HandPathOrigin.x) * ControlsHintArtSpec.HandScale,
                -(svg.y - ControlsHintArtSpec.HandPathOrigin.y) * ControlsHintArtSpec.HandScale);

            Vector2[] outline = SvgPath.Flatten(ControlsHintArtSpec.HandPath, ControlsHintArtSpec.CurveSteps);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < outline.Length; i++)
            {
                outline[i] = HandUnits(outline[i]);
                min = Vector2.Min(min, outline[i]);
                max = Vector2.Max(max, outline[i]);
            }

            float pad = ControlsHintArtSpec.Outline + 2f;
            float shadowPad = -ControlsHintArtSpec.ShadowOffset.y;
            var bounds = Rect.MinMaxRect(min.x - pad, min.y - pad - shadowPad, max.x + pad, max.y + pad);
            var canvas = new VectorCanvas(bounds, HandUnits(ControlsHintArtSpec.HandTip));
            canvas.StickerLayer(canvas.Field(p => Sdf.Polygon(p, outline)), 1f, shadow: true);

            float creaseRadius = ControlsHintArtSpec.HandCreaseWidth * 0.5f;
            Vector2[] creases = ControlsHintArtSpec.HandCreases;
            for (int i = 0; i + 1 < creases.Length; i += 2)
            {
                Vector2 a = HandUnits(creases[i]), b = HandUnits(creases[i + 1]);
                canvas.Fill(canvas.Field(p => Sdf.Capsule(p, a, b, creaseRadius)),
                    ControlsHintArtSpec.OutlineLum, ControlsHintArtSpec.OutlineAlpha);
            }
            return canvas;
        }

        /// <summary>Thumbstick from above: dark base with four direction marks, white knob with a lip and grip ring.</summary>
        private static VectorCanvas DrawStick()
        {
            const float r = ControlsHintArtSpec.StickBaseRadius, k = ControlsHintArtSpec.StickKnobRadius;
            float pad = ControlsHintArtSpec.Outline + 8f;
            var canvas = new VectorCanvas(new Rect(-r - pad, -r - pad - 6f, (r + pad) * 2f, (r + pad) * 2f + 6f), Vector2.zero);

            canvas.StickerLayer(canvas.Field(p => Sdf.Circle(p, Vector2.zero, r)), ControlsHintArtSpec.StickBaseLum, shadow: true);
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var side = new Vector2(-dir.y, dir.x);
                Vector2 tip = dir * (r - 7f);
                Vector2[] tri = { tip, dir * (r - 17f) + side * 8f, dir * (r - 17f) - side * 8f };
                canvas.Fill(canvas.Field(p => Sdf.Polygon(p, tri) - 1f), 0.82f, 1f);
            }

            var lipOffset = new Vector2(0f, -6f);
            canvas.StickerLayer(canvas.Field(p => Sdf.Circle(p, lipOffset, k)), ControlsHintArtSpec.StickKnobLipLum, shadow: false);
            canvas.StickerLayer(canvas.Field(p => Sdf.Circle(p, Vector2.zero, k)), 1f, shadow: false);
            canvas.Fill(canvas.Field(p => Mathf.Abs(Sdf.Circle(p, Vector2.zero, k * 0.58f)) - 1.6f), 0.84f, 1f);
            return canvas;
        }

        /// <summary>Keyboard key: white face over a grey bottom lip, dark edge, hard shadow; the pivot is the face centre.</summary>
        private static VectorCanvas DrawKeycap()
        {
            const float hw = ControlsHintArtSpec.KeyHalfWidth, hh = ControlsHintArtSpec.KeyHalfHeight;
            const float radius = ControlsHintArtSpec.KeyRadius, lip = ControlsHintArtSpec.KeyLip;
            float pad = ControlsHintArtSpec.Outline + 3f;
            float faceCenterY = lip * 0.5f;
            var canvas = new VectorCanvas(new Rect(-hw - pad, -hh - pad - 6f, (hw + pad) * 2f, (hh + pad) * 2f + 6f),
                new Vector2(0f, faceCenterY));

            canvas.StickerLayer(canvas.Field(p => Sdf.RoundedBox(p, Vector2.zero, new Vector2(hw, hh), radius)),
                ControlsHintArtSpec.KeyLipLum, shadow: true);
            canvas.Fill(canvas.Field(p => Sdf.RoundedBox(p, new Vector2(0f, faceCenterY), new Vector2(hw, hh - lip * 0.5f), radius)),
                1f, 1f);
            return canvas;
        }

        /// <summary>Arrow glyph of the arrow keys, pointing right (rotated at runtime), white for tinting.</summary>
        private static VectorCanvas DrawKeyArrow()
        {
            Vector2[] head = { new Vector2(19f, 0f), new Vector2(1.5f, -14f), new Vector2(1.5f, 14f) };
            var canvas = new VectorCanvas(new Rect(-22f, -19f, 44f, 38f), Vector2.zero);
            float[] field = canvas.Field(p => Mathf.Min(
                Sdf.Capsule(p, new Vector2(-16f, 0f), new Vector2(5f, 0f), 3.9f),
                Sdf.Polygon(p, head) - 1.6f));
            canvas.Fill(field, 1f, 1f);
            return canvas;
        }

        // ------------------------------------------------------------------ rasteriser

        /// <summary>Greyscale premultiplied canvas in canvas units (y up, row 0 at the bottom like Texture2D).</summary>
        private sealed class VectorCanvas
        {
            private readonly Rect bounds;
            private readonly float[] lum;
            private readonly float[] alpha;
            public readonly int Width;
            public readonly int Height;
            /// <summary>Normalised sprite pivot.</summary>
            public readonly Vector2 Pivot;

            public VectorCanvas(Rect boundsUnits, Vector2 pivotUnits)
            {
                bounds = boundsUnits;
                Width = Mathf.CeilToInt(boundsUnits.width * ControlsHintArtSpec.PxPerUnit);
                Height = Mathf.CeilToInt(boundsUnits.height * ControlsHintArtSpec.PxPerUnit);
                lum = new float[Width * Height];
                alpha = new float[Width * Height];
                Pivot = new Vector2((pivotUnits.x - bounds.xMin) / bounds.width, (pivotUnits.y - bounds.yMin) / bounds.height);
            }

            /// <summary>Samples a signed distance (units, negative inside) at every texel centre.</summary>
            public float[] Field(Func<Vector2, float> sdf)
            {
                var field = new float[Width * Height];
                float step = 1f / ControlsHintArtSpec.PxPerUnit;
                for (int y = 0; y < Height; y++)
                {
                    float v = bounds.yMin + (y + 0.5f) * step;
                    for (int x = 0; x < Width; x++)
                    {
                        field[y * Width + x] = sdf(new Vector2(bounds.xMin + (x + 0.5f) * step, v));
                    }
                }
                return field;
            }

            /// <summary>White-sticker look: optional hard shadow, dark edge, then the face.</summary>
            public void StickerLayer(float[] field, float faceLum, bool shadow)
            {
                if (shadow) Shadow(field);
                Paint(field, ControlsHintArtSpec.Outline, Vector2.zero, ControlsHintArtSpec.OutlineLum, ControlsHintArtSpec.OutlineAlpha);
                Paint(field, 0f, Vector2.zero, faceLum, 1f);
            }

            public void Shadow(float[] field)
            {
                Paint(field, ControlsHintArtSpec.Outline, ControlsHintArtSpec.ShadowOffset, 0f, ControlsHintArtSpec.ShadowAlpha);
            }

            public void Fill(float[] field, float faceLum, float a) => Paint(field, 0f, Vector2.zero, faceLum, a);

            /// <summary>"Over" composite of the shape grown by <paramref name="grow"/> units and moved by an offset.</summary>
            private void Paint(float[] field, float grow, Vector2 offsetUnits, float srcLum, float srcAlpha)
            {
                int dx = Mathf.RoundToInt(offsetUnits.x * ControlsHintArtSpec.PxPerUnit);
                int dy = Mathf.RoundToInt(offsetUnits.y * ControlsHintArtSpec.PxPerUnit);
                for (int y = 0; y < Height; y++)
                {
                    int sy = y - dy;
                    if (sy < 0 || sy >= Height) continue;
                    for (int x = 0; x < Width; x++)
                    {
                        int sx = x - dx;
                        if (sx < 0 || sx >= Width) continue;
                        float dPx = (field[sy * Width + sx] - grow) * ControlsHintArtSpec.PxPerUnit;
                        float coverage = Mathf.Clamp01(0.5f - dPx);
                        if (coverage <= 0f) continue;
                        float a = coverage * srcAlpha;
                        int i = y * Width + x;
                        lum[i] = srcLum * a + lum[i] * (1f - a);
                        alpha[i] = a + alpha[i] * (1f - a);
                    }
                }
            }

            public Color32[] ToPixels()
            {
                var pixels = new Color32[Width * Height];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float a = alpha[i];
                    byte l = a > 0.0001f ? (byte)Mathf.RoundToInt(Mathf.Clamp01(lum[i] / a) * 255f) : (byte)0;
                    pixels[i] = new Color32(l, l, l, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
                return pixels;
            }
        }

        /// <summary>Signed distance functions (units, negative inside).</summary>
        private static class Sdf
        {
            public static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

            public static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r) => Segment(p, a, b) - r;

            public static float RoundedBox(Vector2 p, Vector2 c, Vector2 halfSize, float r)
            {
                Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - halfSize + new Vector2(r, r);
                return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
            }

            public static float Segment(Vector2 p, Vector2 a, Vector2 b)
            {
                Vector2 pa = p - a, ba = b - a;
                float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
                return (pa - ba * h).magnitude;
            }

            public static float Polyline(Vector2 p, Vector2[] points)
            {
                float best = float.MaxValue;
                for (int i = 0; i + 1 < points.Length; i++)
                {
                    best = Mathf.Min(best, Segment(p, points[i], points[i + 1]));
                }
                return best;
            }

            /// <summary>Exact signed distance to a simple polygon (Inigo Quilez).</summary>
            public static float Polygon(Vector2 p, Vector2[] v)
            {
                float d = Vector2.Dot(p - v[0], p - v[0]);
                float s = 1f;
                for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
                {
                    Vector2 e = v[j] - v[i];
                    Vector2 w = p - v[i];
                    Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                    d = Mathf.Min(d, Vector2.Dot(b, b));
                    bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                    if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
                }
                return s * Mathf.Sqrt(d);
            }
        }

        /// <summary>Flattens an SVG path with absolute M / L / Q commands into a closed polygon (SVG units).</summary>
        private static class SvgPath
        {
            private static readonly Regex Command = new Regex(@"([A-Za-z])([^A-Za-z]*)");
            private static readonly Regex Number = new Regex(@"-?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?");

            public static Vector2[] Flatten(string d, int curveSteps)
            {
                var points = new List<Vector2>();
                Vector2 current = Vector2.zero;
                foreach (Match command in Command.Matches(d))
                {
                    char op = command.Groups[1].Value[0];
                    MatchCollection numbers = Number.Matches(command.Groups[2].Value);
                    var values = new float[numbers.Count];
                    for (int i = 0; i < values.Length; i++) values[i] = float.Parse(numbers[i].Value, CultureInfo.InvariantCulture);

                    switch (op)
                    {
                        case 'M':
                        case 'L':
                            // Extra pairs after M are implicit line-tos, as in SVG.
                            for (int i = 0; i + 1 < values.Length; i += 2)
                            {
                                current = new Vector2(values[i], values[i + 1]);
                                Add(points, current);
                            }
                            break;
                        case 'Q':
                            for (int i = 0; i + 3 < values.Length; i += 4)
                            {
                                var control = new Vector2(values[i], values[i + 1]);
                                var end = new Vector2(values[i + 2], values[i + 3]);
                                for (int s = 1; s <= curveSteps; s++)
                                {
                                    float t = s / (float)curveSteps, u = 1f - t;
                                    Add(points, u * u * current + 2f * u * t * control + t * t * end);
                                }
                                current = end;
                            }
                            break;
                        case 'Z':
                            break;
                        default:
                            throw new ArgumentException($"SVG path command '{op}' is not supported (absolute M, L, Q, Z only).");
                    }
                }
                // The polygon closes itself: a repeated first point would make a zero-length edge.
                if (points.Count > 1 && (points[points.Count - 1] - points[0]).sqrMagnitude < 1e-8f) points.RemoveAt(points.Count - 1);
                return points.ToArray();
            }

            private static void Add(List<Vector2> points, Vector2 p)
            {
                if (points.Count == 0 || (points[points.Count - 1] - p).sqrMagnitude > 1e-8f) points.Add(p);
            }
        }

        // ------------------------------------------------------------------ import

        private static bool WritePngIfChanged(string assetPath, int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (File.Exists(assetPath) && File.ReadAllBytes(assetPath).AsSpan().SequenceEqual(png)) return false;
            File.WriteAllBytes(assetPath, png);
            return true;
        }

        /// <summary>Sprite with its hotspot as pivot; mipmaps keep the edges smooth when the small iframe shrinks it.</summary>
        private static void ConfigureSprite(string assetPath, Vector2 pivot, bool reimportIfSame)
        {
            if (!(AssetImporter.GetAtPath(assetPath) is TextureImporter importer)) return;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            bool same = importer.textureType == TextureImporterType.Sprite
                && importer.mipmapEnabled
                && settings.spriteAlignment == (int)SpriteAlignment.Custom
                && (settings.spritePivot - pivot).sqrMagnitude < 1e-8f
                && Mathf.Approximately(importer.spritePixelsPerUnit, 100f);
            if (same && !reimportIfSame) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = 100f;
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }
    }
}
