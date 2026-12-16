using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using TMPro;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Sprint 13.1 — builds the theme fonts (OFL, with Cyrillic) as static TMP SDF atlases and the TMP material presets:
    /// <b>Russo One</b> (display: titles, numbers, buttons) and <b>Rubik</b> Medium / Bold (body text).
    /// Character set: ASCII + Latin-1 + Cyrillic (А–я, Ёё) + × → • … № and punctuation.
    /// Glyphs the theme fonts lack (arrows → ← ↑ ↓, ≈, ʼ in Russo One) come from <b>UiSymbols SDF</b>, a small static
    /// atlas baked from LiberationSans, so the dynamic LiberationSans fallback atlas is never touched at runtime.
    /// </summary>
    public static class UiFontBuilder
    {
        public const string FONT_DIR = "Assets/_UI/Fonts";
        public const string DISPLAY_TTF = FONT_DIR + "/RussoOne-Regular.ttf";
        public const string BODY_TTF = FONT_DIR + "/Rubik-Medium.ttf";
        public const string BODY_BOLD_TTF = FONT_DIR + "/Rubik-Bold.ttf";
        public const string DISPLAY_ASSET = FONT_DIR + "/RussoOne SDF.asset";
        public const string BODY_ASSET = FONT_DIR + "/Rubik-Medium SDF.asset";
        public const string BODY_BOLD_ASSET = FONT_DIR + "/Rubik-Bold SDF.asset";
        public const string TITLE_MATERIAL = FONT_DIR + "/RussoOne SDF - Title.mat";
        public const string NUMBER_MATERIAL = FONT_DIR + "/RussoOne SDF - Number.mat";
        public const string OUTLINED_TITLE_MATERIAL = FONT_DIR + "/RussoOne SDF - OutlinedTitle.mat";
        public const string BANNER_TITLE_MATERIAL = FONT_DIR + "/RussoOne SDF - BannerTitle.mat";
        public const string BODY_MATERIAL = FONT_DIR + "/Rubik-Medium SDF - Body.mat";
        public const string CARD_TITLE_MATERIAL = FONT_DIR + "/Rubik-Bold SDF - CardTitle.mat";
        public const string HEAVY_FLAT_MATERIAL = FONT_DIR + "/Rubik-Bold SDF - HeavyFlat.mat";
        public const string LIBERATION_PATH = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        public const string LIBERATION_TTF = "Assets/TextMesh Pro/Fonts/LiberationSans.ttf";
        public const string SYMBOL_ASSET = FONT_DIR + "/UiSymbols SDF.asset";
        public static readonly string[] ThemeFontAssets = { DISPLAY_ASSET, BODY_ASSET, BODY_BOLD_ASSET };

        private static readonly Color OutlineColor = new Color32(12, 10, 28, 255);
        private static readonly Color ShadowColor = new Color(0.03f, 0.02f, 0.09f, 1f);

        /// <summary>One TMP material preset: face weight (dilate), dark outline and drop shadow (underlay).</summary>
        public struct TextMaterialSpec
        {
            public float dilate;
            public float outline;
            public bool shadow;
            public float shadowOffsetY;
            public float shadowSoftness;
            public float shadowDilate;
            public float shadowAlpha;
            /// <summary>The underlay takes the outline's colour at full alpha: an outline thicker on one side.</summary>
            public bool shadowAsOutline;
            /// <summary>With <see cref="shadowAsOutline"/>: the outline's colour instead of the dark navy one.</summary>
            public bool customOutlineColor;
            public Color outlineColor;
            /// <summary>
            /// TMP <c>_Sharpness</c>: narrows the edge's anti-aliasing. At 0 the half-covered pixels round a letter read
            /// as a dark rim on 10–15 px text (800×450), like an outline (author 16.12.2026); 1 halves that band.
            /// </summary>
            public float sharpness;
        }

        /// <summary>
        /// Single source of truth for text WEIGHT across the whole UI (like <c>UiKitGenerator.ButtonKitSpec</c> for button
        /// shapes). Edit here and run <c>ProjectB/UI/Rebuild Text Materials</c> (no atlas rebake) — every text using a
        /// <see cref="ProjectB.UI.UiTextStyle"/> picks it up. Fonts per style are mapped in <c>UiTheme.GetFont</c>.
        /// Rule of thumb: no outlines — an SDF outline goes mushy at the 9–15 px sizes of a small Web iframe. Text over the
        /// live arena (logo, titles, HUD numbers, currency) gets a hard drop shadow (zero softness) instead; text on panels
        /// and buttons is flat. The exceptions are <see cref="OutlinedTitle"/> (the boss's name, author 16.12.2026) and
        /// <see cref="BannerTitle"/> (the LEVEL UP! title, author's mockup 16.12.2026), both drawn by the underlay, not the
        /// SDF outline.
        /// </summary>
        public static class TextWeightSpec
        {
            /// <summary>Russo One — Display / H1: logo and screen titles, readable over the live arena via a hard drop shadow.</summary>
            public static readonly TextMaterialSpec Title = new TextMaterialSpec
            {
                dilate = 0.02f, outline = 0f, shadow = true,
                shadowOffsetY = -0.9f, shadowSoftness = 0f, shadowDilate = 0.1f, shadowAlpha = 0.9f
            };

            /// <summary>
            /// Russo One — the boss's name over its HP bar (author 16.12.2026): a black outline instead of the drop shadow,
            /// thicker at the bottom. The outline is the underlay, dilated in the outline's colour and shifted down, not
            /// the SDF outline: TMP's shader fades an outline thinner than a screen pixel into the face colour
            /// (<c>lerp(face, outline, sqrt(min(1, width)))</c>), so at 800×450 (letters ≈ 14 px) the old 0.28 outline
            /// came out light grey and smeared over 2–3 px. The underlay sits under the face and keeps its colour at any
            /// size (author 16.12.2026). Its width is capped by the atlas padding (12 at 72 pt): dilate 1 is about all
            /// there is past the face. Letters as heavy as the outlined face was (dilate 0.22 minus half of 0.28).
            /// </summary>
            public static readonly TextMaterialSpec OutlinedTitle = new TextMaterialSpec
            {
                dilate = 0.08f, outline = 0f, shadow = true, shadowAsOutline = true,
                shadowOffsetY = -0.3f, shadowSoftness = 0f, shadowDilate = 1f, shadowAlpha = 1f
            };

            /// <summary>
            /// Russo One — the LEVEL UP! title on its gold plate (author's mockup 16.12.2026): a thick brown outline,
            /// thicker at the bottom, drawn by the underlay like <see cref="OutlinedTitle"/>. The letters are large (about
            /// 37 px at 800×450), so the outline stays solid there; the gold face is a vertex gradient set on the text.
            /// </summary>
            public static readonly TextMaterialSpec BannerTitle = new TextMaterialSpec
            {
                dilate = 0.05f, outline = 0f, shadow = true, shadowAsOutline = true,
                customOutlineColor = true, outlineColor = new Color32(0x5A, 0x2E, 0x0C, 0xFF),
                shadowOffsetY = -0.45f, shadowSoftness = 0f, shadowDilate = 0.85f, shadowAlpha = 1f
            };

            /// <summary>Russo One — Number: currency readouts and HUD counters (on buttons they render flat).</summary>
            public static readonly TextMaterialSpec Number = new TextMaterialSpec
            {
                dilate = 0f, outline = 0f, shadow = true,
                shadowOffsetY = -0.8f, shadowSoftness = 0f, shadowDilate = 0.1f, shadowAlpha = 0.9f
            };

            /// <summary>Rubik Bold — H2: card / row titles, thinned slightly towards SemiBold. No outline, only a soft shadow.</summary>
            public static readonly TextMaterialSpec CardTitle = new TextMaterialSpec
            {
                dilate = -0.05f, outline = 0f, shadow = true,
                shadowOffsetY = -0.7f, shadowSoftness = 0.35f, shadowDilate = 0.1f, shadowAlpha = 0.55f
            };

            /// <summary>Rubik Bold — button labels, badges and numbers on panels: flat, the font's own Bold weight, crisp edges.</summary>
            public static readonly TextMaterialSpec ButtonFlat = new TextMaterialSpec { dilate = 0f, sharpness = 1f };

            /// <summary>
            /// Rubik Medium — Body / Caption / Micro: plain, thinned towards Regular weight (negative dilate) so long
            /// descriptions read light; still legible at 15 px in the 907×510 iframe.
            /// </summary>
            public static readonly TextMaterialSpec Body = new TextMaterialSpec { dilate = -0.1f, sharpness = 1f };
        }

        public static uint[] BuildCharacterSet()
        {
            var set = new SortedSet<uint>();
            for (uint c = 0x20; c <= 0x7E; c++) set.Add(c);
            for (uint c = 0xA0; c <= 0xFF; c++) set.Add(c);
            for (uint c = 0x410; c <= 0x44F; c++) set.Add(c);
            set.Add(0x401); // Ё
            set.Add(0x451); // ё
            // Ukrainian letters (Sprint 12.3)
            set.Add(0x0404); // Є
            set.Add(0x0454); // є
            set.Add(0x0406); // І
            set.Add(0x0456); // і
            set.Add(0x0407); // Ї
            set.Add(0x0457); // ї
            set.Add(0x0490); // Ґ
            set.Add(0x0491); // ґ
            set.Add(0x02BC); // ʼ
            foreach (char c in "×→←↑↓•…№–—«»‘’“”‹›€₽‑ ") set.Add(c);
            set.Add(0x202F); // narrow no-break space (thousands separator)
            return new List<uint>(set).ToArray();
        }

        /// <summary>Glyphs missing from Russo One and/or Rubik that LiberationSans has (baked into <see cref="SYMBOL_ASSET"/>).</summary>
        public static uint[] BuildSymbolCharacterSet()
        {
            var set = new SortedSet<uint>();
            foreach (char c in "→←↑↓≈") set.Add(c);
            set.Add(0x02BC); // ʼ — Ukrainian apostrophe, absent in Russo One
            set.Add(0x2212); // Mathematical minus in cooldown descriptions
            return new List<uint>(set).ToArray();
        }

        [MenuItem("ProjectB/UI/Build Theme Fonts")]
        public static void BuildAll()
        {
            List<TMP_FontAsset> fallbacks = BuildFallbackChain();
            TMP_FontAsset display = BuildFont(DISPLAY_TTF, DISPLAY_ASSET, 72, 12, 2048, BuildCharacterSet(), fallbacks);
            TMP_FontAsset body = BuildFont(BODY_TTF, BODY_ASSET, 48, 7, 1024, BuildCharacterSet(), fallbacks);
            TMP_FontAsset bodyBold = BuildFont(BODY_BOLD_TTF, BODY_BOLD_ASSET, 72, 12, 2048, BuildCharacterSet(), fallbacks);

            BuildTextMaterials(display, body, bodyBold);

            if (bodyBold != null && body != null)
            {
                // Bold fallback chain so <b> in body text keeps working.
                body.fontWeightTable[7].regularTypeface = bodyBold;
                EditorUtility.SetDirty(body);
            }

            AssetDatabase.SaveAssets();
        }

        /// <summary>Re-applies <see cref="TextWeightSpec"/> to the seven TMP material presets without rebaking atlases.</summary>
        [MenuItem("ProjectB/UI/Rebuild Text Materials")]
        public static void RebuildTextMaterials()
        {
            BuildTextMaterials(
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DISPLAY_ASSET),
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BODY_ASSET),
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BODY_BOLD_ASSET));
            AssetDatabase.SaveAssets();
        }

        private static void BuildTextMaterials(TMP_FontAsset display, TMP_FontAsset body, TMP_FontAsset bodyBold)
        {
            if (display != null)
            {
                BuildMaterial(display, TITLE_MATERIAL, TextWeightSpec.Title);
                BuildMaterial(display, NUMBER_MATERIAL, TextWeightSpec.Number);
                BuildMaterial(display, OUTLINED_TITLE_MATERIAL, TextWeightSpec.OutlinedTitle);
                BuildMaterial(display, BANNER_TITLE_MATERIAL, TextWeightSpec.BannerTitle);
            }
            if (body != null)
            {
                BuildMaterial(body, BODY_MATERIAL, TextWeightSpec.Body);
            }
            if (bodyBold != null)
            {
                BuildMaterial(bodyBold, CARD_TITLE_MATERIAL, TextWeightSpec.CardTitle);
                BuildMaterial(bodyBold, HEAVY_FLAT_MATERIAL, TextWeightSpec.ButtonFlat);
            }
        }

        /// <summary>
        /// Rebuilds only <see cref="SYMBOL_ASSET"/> and puts it first in the fallback chain of the existing theme fonts,
        /// without regenerating their atlases.
        /// </summary>
        [MenuItem("ProjectB/UI/Build Symbol Fallback Font")]
        public static void BuildSymbolFallback()
        {
            List<TMP_FontAsset> fallbacks = BuildFallbackChain();
            foreach (string path in ThemeFontAssets)
            {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                if (font == null) continue;
                font.fallbackFontAssetTable = new List<TMP_FontAsset>(fallbacks);
                EditorUtility.SetDirty(font);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Theme font fallbacks: baked symbols first, then LiberationSans for anything else.</summary>
        private static List<TMP_FontAsset> BuildFallbackChain()
        {
            var chain = new List<TMP_FontAsset>();
            TMP_FontAsset symbols = BuildFont(LIBERATION_TTF, SYMBOL_ASSET, 72, 12, 256, BuildSymbolCharacterSet(), null);
            if (symbols != null) chain.Add(symbols);
            TMP_FontAsset liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LIBERATION_PATH);
            if (liberation != null) chain.Add(liberation);
            return chain;
        }

        private static TMP_FontAsset BuildFont(string ttfPath, string assetPath, int samplingSize, int padding, int atlasSize, uint[] characters, List<TMP_FontAsset> fallbacks)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (font == null)
            {
                Debug.LogError($"[UiFontBuilder] Missing font file {ttfPath}");
                return null;
            }

            TMP_FontAsset asset = TMP_FontAsset.CreateFontAsset(font, samplingSize, padding, GlyphRenderMode.SDFAA, atlasSize, atlasSize, AtlasPopulationMode.Dynamic, enableMultiAtlasSupport: false);
            if (asset == null)
            {
                Debug.LogError($"[UiFontBuilder] Failed to create font asset for {ttfPath}");
                return null;
            }

            string baseName = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            asset.name = baseName;

            asset.TryAddCharacters(characters, out uint[] missing);
            if (missing != null && missing.Length > 0)
            {
                var sb = new System.Text.StringBuilder();
                foreach (uint u in missing) sb.Append(char.ConvertFromUtf32((int)u)).Append(' ');
                Debug.Log($"[UiFontBuilder] {baseName}: {missing.Length} glyph(s) not in font (fallback used): {sb}");
            }

            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            asset.fallbackFontAssetTable = fallbacks != null ? new List<TMP_FontAsset>(fallbacks) : new List<TMP_FontAsset>();

            Texture2D builtAtlas = asset.atlasTextures[0];
            builtAtlas.Apply(false, false);
            Material builtMat = asset.material;

            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
            {
                Texture2D existingAtlas = null;
                Material existingMat = null;
                foreach (Object sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(assetPath))
                {
                    if (existingAtlas == null && sub is Texture2D tex) existingAtlas = tex;
                    else if (existingMat == null && sub is Material mat) existingMat = mat;
                    else if (sub is Texture2D || sub is Material) AssetDatabase.RemoveObjectFromAsset(sub);
                }

                EditorUtility.CopySerialized(asset, existing);
                existing.name = baseName;

                if (existingAtlas != null)
                {
                    EditorUtility.CopySerialized(builtAtlas, existingAtlas);
                    existingAtlas.name = baseName + " Atlas";
                    Object.DestroyImmediate(builtAtlas);
                }
                else
                {
                    existingAtlas = builtAtlas;
                    existingAtlas.name = baseName + " Atlas";
                    AssetDatabase.AddObjectToAsset(existingAtlas, existing);
                }

                if (existingMat != null)
                {
                    existingMat.shader = builtMat.shader;
                    existingMat.CopyPropertiesFromMaterial(builtMat);
                    existingMat.name = baseName + " Material";
                    Object.DestroyImmediate(builtMat);
                }
                else
                {
                    existingMat = builtMat;
                    existingMat.name = baseName + " Material";
                    AssetDatabase.AddObjectToAsset(existingMat, existing);
                }

                existingMat.SetTexture(ShaderUtilities.ID_MainTex, existingAtlas);
                existing.atlasTextures = new[] { existingAtlas };
                existing.material = existingMat;
                existing.ReadFontAssetDefinition();

                EditorUtility.SetDirty(existingAtlas);
                EditorUtility.SetDirty(existingMat);
                EditorUtility.SetDirty(existing);

                Object.DestroyImmediate(asset);
                asset = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(asset, assetPath);
                builtAtlas.name = baseName + " Atlas";
                AssetDatabase.AddObjectToAsset(builtAtlas, asset);
                builtMat.name = baseName + " Material";
                builtMat.SetTexture(ShaderUtilities.ID_MainTex, builtAtlas);
                AssetDatabase.AddObjectToAsset(builtMat, asset);
                asset.ReadFontAssetDefinition();
                EditorUtility.SetDirty(asset);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(assetPath);
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        }

        private static void BuildMaterial(TMP_FontAsset font, string path, TextMaterialSpec spec)
        {
            float outline = spec.outline;
            float dilate = spec.dilate;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;
            if (isNew) mat = new Material(font.material);
            else mat.CopyPropertiesFromMaterial(font.material);

            mat.shader = font.material.shader;
            mat.SetTexture(ShaderUtilities.ID_MainTex, font.atlasTexture);
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, dilate);
            mat.SetFloat(ShaderUtilities.ID_Sharpness, spec.sharpness);

            if (outline > 0f)
            {
                mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, OutlineColor);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
            }
            else
            {
                mat.DisableKeyword(ShaderUtilities.Keyword_Outline);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, 0f);
            }

            if (spec.shadow)
            {
                Color shadow = spec.shadowAsOutline ? (spec.customOutlineColor ? spec.outlineColor : OutlineColor) : ShadowColor;
                shadow.a = spec.shadowAlpha;
                mat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                mat.SetColor(ShaderUtilities.ID_UnderlayColor, shadow);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
                mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, spec.shadowOffsetY);
                mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, spec.shadowSoftness);
                mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, spec.shadowDilate);
            }
            else
            {
                mat.DisableKeyword(ShaderUtilities.Keyword_Underlay);
            }

            mat.name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (isNew) AssetDatabase.CreateAsset(mat, path);
            EditorUtility.SetDirty(mat);
        }
    }
}
