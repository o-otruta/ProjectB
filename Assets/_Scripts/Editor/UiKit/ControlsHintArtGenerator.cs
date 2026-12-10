using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Smooth vector-style art of the first-run controls picture (plan 21.16, <see cref="FtueControlsHint"/>): the
    /// figure-eight move path, the mouse cursor, the pointing hand, the gamepad stick, the keyboard keycap and the arrow
    /// glyph of the arrow keys. Unlike the pixel-art kit icons these are drawn from signed distance fields with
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

        /// <summary>Pointing hand (index finger up), drawn as overlapping stickers; the pivot is the fingertip.</summary>
        private static VectorCanvas DrawHand()
        {
            // Back to front: palm, the three curled fingers, the raised index, the thumb lying across them.
            Func<Vector2, float> palm = p => Sdf.RoundedBox(p, new Vector2(13f, -18f), new Vector2(24f, 20f), 16f);
            Func<Vector2, float> pinky = p => Sdf.Capsule(p, new Vector2(33f, -10f), new Vector2(33f, -2f), 7f);
            Func<Vector2, float> ring = p => Sdf.Capsule(p, new Vector2(24f, -8f), new Vector2(24f, 3f), 7.5f);
            Func<Vector2, float> middle = p => Sdf.Capsule(p, new Vector2(14f, -6f), new Vector2(14f, 7f), 8f);
            Func<Vector2, float> index = p => Sdf.Capsule(p, new Vector2(0f, -8f), new Vector2(0f, 44f), 9.5f);
            Func<Vector2, float> thumb = p => Sdf.Capsule(p, new Vector2(-14f, -12f), new Vector2(12f, -24f), 8.5f);
            Func<Vector2, float>[] parts = { palm, pinky, ring, middle, index, thumb };

            const float tipY = 44f + 9.5f;
            var canvas = new VectorCanvas(new Rect(-36f, -50f, 88f, 112f), new Vector2(0f, tipY - 4f));
            float[] union = canvas.Field(p =>
            {
                float d = float.MaxValue;
                for (int i = 0; i < parts.Length; i++) d = Mathf.Min(d, parts[i](p));
                return d;
            });
            canvas.Shadow(union);
            foreach (Func<Vector2, float> part in parts) canvas.StickerLayer(canvas.Field(part), 1f, shadow: false);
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
