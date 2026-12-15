using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using static ProjectB.EditorScripts.UiKit.UiKitIcons;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Pixel-art Constellation star icons (Sprint 21.6, author request 07.12.2026): the same 16×16 technique as the UI kit
    /// (<see cref="PixelCanvas"/>, voxel bevel, dark outline, ×8 upscale to 128 px). Kit drawings are reused where the meaning
    /// matches (coin, heart, sword, skull, clock, star, shard, boot). Star icons are coloured; <c>ban</c> and <c>list</c>
    /// sit on buttons and stay white so <c>ThemedButton</c> can tint them.
    /// The stroke icons in the parent folder stay on disk; the style is picked by <c>ConstellationTreeBuilder.ICON_STYLE</c>.
    /// </summary>
    public static class ConstellationPixelIcons
    {
        public const string OUTPUT_FOLDER = "Assets/_UI/Icons/Constellation/Pixel";
        private const int GRID = 16;
        private const int SCALE = 8;

        private struct Icon
        {
            public string name;
            public bool mono;
            public Action<PixelCanvas> draw;
        }

        private static readonly string[] KitReused = { "coin", "heart", "sword", "skull", "clock", "star", "shard" };

        private static IEnumerable<Icon> All()
        {
            foreach (string kit in KitReused)
            {
                IconDef? def = UiKitIcons.Find(kit);
                if (def.HasValue) yield return new Icon { name = kit, mono = false, draw = def.Value.draw };
            }
            IconDef? boot = UiKitIcons.Find("speed");
            if (boot.HasValue) yield return new Icon { name = "bolt", mono = false, draw = boot.Value.draw };

            yield return Coloured("target", p =>
            {
                p.Ring(8, 8, 3.7f, 5.3f, R);
                p.Rect(7, 1, 8, 3, R);
                p.Rect(7, 12, 8, 14, R);
                p.Rect(1, 7, 3, 8, R);
                p.Rect(12, 7, 14, 8, R);
                p.Circle(8, 8, 1.6f, W);
            });
            yield return Coloured("burst", p =>
            {
                p.Poly(O, Burst(8, 8, 7.2f, 3.6f, 8, -90f));
                p.Poly(Y, Burst(8, 8, 4.6f, 2.4f, 8, -67.5f));
                p.Circle(8, 8, 1.6f, YL);
            });
            yield return Coloured("area", p =>
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 45f * Mathf.Deg2Rad;
                    p.Line(8 + Mathf.Cos(a) * 5.4f, 8 + Mathf.Sin(a) * 5.4f, 8 + Mathf.Cos(a) * 7.1f, 8 + Mathf.Sin(a) * 7.1f, 1.5f, Y);
                }
                p.Ring(8, 8, 2.9f, 4.4f, O);
                p.Circle(8, 8, 1.7f, YL);
            });
            yield return Coloured("shield", p =>
            {
                p.Poly(SD, V2(8, 1.2f), V2(13.8f, 3.2f), V2(13.4f, 9.2f), V2(8, 14.8f), V2(2.6f, 9.2f), V2(2.2f, 3.2f));
                p.Poly(S, V2(8, 2.8f), V2(12.2f, 4.3f), V2(11.9f, 8.8f), V2(8, 12.9f), V2(4.1f, 8.8f), V2(3.8f, 4.3f));
                p.Poly(B, V2(8, 2.8f), V2(12.2f, 4.3f), V2(11.9f, 8.8f), V2(8, 12.9f));
                p.Rect(7, 4, 8, 11, W);
            });
            // 22.4g "Elemental Protection": a shield in the Defense branch teal with a flame on its face.
            yield return Coloured("element_shield", p =>
            {
                p.Poly(CD, V2(8, 1.2f), V2(13.8f, 3.2f), V2(13.4f, 9.2f), V2(8, 14.8f), V2(2.6f, 9.2f), V2(2.2f, 3.2f));
                p.Poly(C, V2(8, 2.8f), V2(12.2f, 4.3f), V2(11.9f, 8.8f), V2(8, 12.9f), V2(4.1f, 8.8f), V2(3.8f, 4.3f));
                p.Poly(O, V2(8.4f, 3.4f), V2(10.7f, 7.2f), V2(11.0f, 9.4f), V2(9.9f, 11.4f), V2(8, 12.2f), V2(6.1f, 11.4f),
                    V2(5.0f, 9.4f), V2(5.4f, 7.4f), V2(6.6f, 6.0f), V2(7.0f, 7.4f));
                p.Poly(Y, V2(8.2f, 6.2f), V2(9.7f, 8.8f), V2(9.5f, 10.7f), V2(8, 11.4f), V2(6.5f, 10.7f), V2(6.3f, 9.0f), V2(7.2f, 8.2f));
                p.Circle(8, 10, 1.1f, YL);
            });
            // 22.7a "Offline Income": a crescent moon (time away) over a gold coin (income).
            yield return Coloured("offline_income", p =>
            {
                p.Circle(6.4f, 6.4f, 5.2f, BL);
                p.Circle(8.9f, 4.3f, 4.3f, X);
                p.Circle(10.6f, 10.6f, 4.6f, YD);
                p.Circle(10.6f, 10.6f, 3.7f, Y);
                p.Rect(10, 8, 11, 13, YD);
                p.Set(8, 8, YL); p.Set(9, 7, YL);
                p.Set(12, 2, YL); p.Set(14, 5, W);
            });
            // 22.7 "Coins for Quests": the hub's quest scroll with a tick over a gold coin (income), like Offline Income.
            yield return Coloured("quest_income", p =>
            {
                p.Rect(2, 3, 10, 10, YL);
                p.Rect(2, 3, 3, 10, Y);
                p.Rect(1, 1, 11, 2, T);
                p.Rect(1, 11, 11, 12, T);
                p.Line(4.2f, 6.4f, 5.6f, 8.0f, 1.4f, N);
                p.Line(5.6f, 8.0f, 8.8f, 4.2f, 1.4f, N);
                p.Circle(11.2f, 11.2f, 4.4f, YD);
                p.Circle(11.2f, 11.2f, 3.5f, Y);
                p.Rect(11, 9, 11, 13, YD);
                p.Set(9, 9, YL); p.Set(10, 8, YL);
            });
            yield return Coloured("heal", p =>
            {
                p.Circle(5.4f, 6, 3.3f, R);
                p.Circle(10.6f, 6, 3.3f, R);
                p.Poly(R, V2(2.2f, 7), V2(13.8f, 7), V2(8, 14));
                p.Rect(7, 4, 8, 10, W);
                p.Rect(5, 6, 10, 7, W);
            });
            // Two hearts, a big one and a small one behind it: "more hearts drop" (star Heart Chance).
            yield return Coloured("heart_drop", p =>
            {
                // Small heart drawn pixel by pixel: circles this small rasterise into a flag.
                p.Set(10, 1, RD); p.Set(11, 1, RD); p.Set(13, 1, RD); p.Set(14, 1, RD);
                p.Rect(10, 2, 14, 2, RD);
                p.Rect(10, 3, 14, 3, RD);
                p.Rect(11, 4, 13, 4, RD);
                p.Set(12, 5, RD);
                p.Set(10, 2, RL);
                p.Circle(4.6f, 8, 3.0f, R);
                p.Circle(9.4f, 8, 3.0f, R);
                p.Poly(R, V2(1.7f, 8.8f), V2(12.3f, 8.8f), V2(7, 15));
                p.Set(3, 6, RL); p.Set(4, 6, RL); p.Set(3, 7, RL);
            });
            yield return Coloured("regen", p =>
            {
                p.Circle(8, 8, 6.6f, ND);
                p.Circle(8, 8, 5.6f, N);
                p.Rect(7, 4, 8, 11, W);
                p.Rect(4, 7, 11, 8, W);
                p.Set(5, 4, NL); p.Set(4, 5, NL);
            });
            yield return Coloured("revive", p =>
            {
                p.Ring(8, 4.6f, 1.4f, 3.2f, Y);
                p.Rect(3, 8, 12, 9, Y);
                p.Rect(7, 8, 8, 14, Y);
                p.Set(6, 2, YL); p.Set(5, 3, YL);
            });
            yield return Coloured("magnet", p =>
            {
                p.Arc(8, 7.4f, 2.4f, 5.6f, 0f, 180f, R);
                p.Rect(2, 2, 5, 7, R);
                p.Rect(10, 2, 13, 7, R);
                p.Rect(2, 2, 5, 3, S);
                p.Rect(10, 2, 13, 3, S);
            });
            yield return Coloured("dice", p =>
            {
                p.Rect(2, 2, 13, 13, W);
                p.Set(2, 2, X); p.Set(13, 2, X); p.Set(2, 13, X); p.Set(13, 13, X);
                p.Rect(4, 4, 5, 5, K);
                p.Rect(7, 7, 8, 8, K);
                p.Rect(10, 10, 11, 11, K);
            });
            yield return Coloured("up", p =>
            {
                p.Poly(N, V2(8, 1.2f), V2(14.4f, 7.8f), V2(10.6f, 7.8f), V2(10.6f, 14.6f), V2(5.4f, 14.6f), V2(5.4f, 7.8f), V2(1.6f, 7.8f));
                p.Poly(NL, V2(8, 1.2f), V2(8, 3.4f), V2(3.8f, 7.8f), V2(1.6f, 7.8f));
                p.Rect(6, 8, 6, 14, NL);
            });
            yield return Coloured("cap", p =>
            {
                p.Rect(2, 1, 13, 3, Y);
                p.Poly(Y, V2(8, 4.6f), V2(13.4f, 10), V2(10.4f, 10), V2(10.4f, 14.8f), V2(5.6f, 14.8f), V2(5.6f, 10), V2(2.6f, 10));
                p.Rect(3, 1, 12, 1, YL);
            });
            yield return Coloured("barrel", p =>
            {
                p.Rect(4, 1, 11, 14, T);
                p.Rect(3, 3, 12, 12, T);
                p.Rect(5, 2, 5, 13, TD);
                p.Rect(10, 2, 10, 13, TD);
                p.Rect(3, 4, 12, 5, SD);
                p.Rect(3, 10, 12, 11, SD);
                p.Rect(7, 2, 7, 13, BootLight);
            });
            yield return Coloured("chest", p =>
            {
                p.Rect(2, 7, 13, 14, T);
                p.Rect(3, 3, 12, 6, T);
                p.Rect(2, 4, 13, 6, T);
                p.Rect(2, 7, 13, 7, TD);
                p.Rect(2, 4, 2, 14, YD);
                p.Rect(13, 4, 13, 14, YD);
                p.Rect(6, 6, 9, 10, Y);
                p.Rect(7, 8, 8, 9, K);
            });
            yield return Coloured("ult", p =>
            {
                p.Poly(V, V2(8, 0.8f), V2(9.9f, 6.1f), V2(15.2f, 8), V2(9.9f, 9.9f), V2(8, 15.2f), V2(6.1f, 9.9f), V2(0.8f, 8), V2(6.1f, 6.1f));
                p.Poly(VL, V2(8, 3.6f), V2(9, 7), V2(12.4f, 8), V2(9, 9), V2(8, 12.4f), V2(7, 9), V2(3.6f, 8), V2(7, 7));
                p.Rect(7, 7, 8, 8, W);
            });
            yield return Coloured("slot", p =>
            {
                p.Rect(1, 1, 14, 14, S);
                p.Rect(3, 3, 12, 12, X);
                p.Rect(7, 4, 8, 11, N);
                p.Rect(4, 7, 11, 8, N);
            });

            // Button glyphs (white, tinted by ThemedButton).
            yield return Mono("ban", p =>
            {
                p.Ring(8, 8, 5.2f, 7.3f, W);
                p.Line(4.2f, 4.2f, 11.8f, 11.8f, 2.2f, W);
            });
            yield return Mono("list", p =>
            {
                for (int i = 0; i < 3; i++)
                {
                    int y = 3 + i * 4;
                    p.Rect(1, y, 3, y + 1, W);
                    p.Rect(5, y, 14, y + 1, W);
                }
            });
        }

        [MenuItem("ProjectB/Meta/Generate Constellation Pixel Icons")]
        public static void GenerateMenu()
        {
            int written = Generate();
            Debug.Log($"[ConstellationPixelIcons] {written} icon(s) written to {OUTPUT_FOLDER}.");
        }

        /// <summary>Writes every icon as a 128 px PNG and configures it as a sprite. Returns the number of icons.</summary>
        public static int Generate()
        {
            Directory.CreateDirectory(OUTPUT_FOLDER);
            var paths = new List<string>();
            foreach (Icon icon in All())
            {
                Color32[] pixels = Render(icon, out int size);
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.SetPixels32(pixels);
                tex.Apply();
                string path = $"{OUTPUT_FOLDER}/{icon.name}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                paths.Add(path);
            }
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            foreach (string path in paths)
            {
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = 256;
                ti.spritePixelsPerUnit = 100f;
                ti.SaveAndReimport();
            }
            return paths.Count;
        }

        /// <summary>Preview sheet of every icon on the dark surface colour (for review, not imported).</summary>
        public static string WritePreviewSheet(string absolutePath)
        {
            var icons = new List<Icon>(All());
            const int cell = 144;
            const int cols = 7;
            int rows = (icons.Count + cols - 1) / cols;
            var sheet = new Texture2D(cols * cell, rows * cell, TextureFormat.RGBA32, false);
            var bg = new Color32(30, 28, 62, 255);
            var fill = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < fill.Length; i++) fill[i] = bg;
            sheet.SetPixels32(fill);
            for (int i = 0; i < icons.Count; i++)
            {
                Color32[] px = Render(icons[i], out int size);
                int ox = (i % cols) * cell + (cell - size) / 2;
                int oy = (rows - 1 - i / cols) * cell + (cell - size) / 2;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color32 c = px[y * size + x];
                    if (c.a == 0) continue;
                    sheet.SetPixel(ox + x, oy + y, c);
                }
            }
            sheet.Apply();
            File.WriteAllBytes(absolutePath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            var names = new List<string>();
            foreach (Icon icon in icons) names.Add(icon.name);
            return string.Join(", ", names);
        }

        private static Color32[] Render(Icon icon, out int size)
        {
            var canvas = new PixelCanvas(GRID);
            icon.draw(canvas);
            canvas.Bevel(icon.mono ? 0f : 0.28f, icon.mono ? 0.18f : 0.3f);
            canvas.Outline(PixelCanvas.OutlineColor);
            return canvas.ToPixels(SCALE, out size);
        }

        private static Icon Coloured(string name, Action<PixelCanvas> draw) => new Icon { name = name, mono = false, draw = draw };
        private static Icon Mono(string name, Action<PixelCanvas> draw) => new Icon { name = name, mono = true, draw = draw };
        private static Vector2 V2(float x, float y) => new Vector2(x, y);

        private static Vector2[] Burst(float cx, float cy, float outer, float inner, int points, float startDeg)
        {
            var pts = new Vector2[points * 2];
            for (int i = 0; i < pts.Length; i++)
            {
                float r = i % 2 == 0 ? outer : inner;
                float a = (startDeg + i * 180f / points) * Mathf.Deg2Rad;
                pts[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return pts;
        }
    }
}
