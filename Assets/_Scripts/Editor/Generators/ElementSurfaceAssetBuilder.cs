using System;
using System.Collections.Generic;
using System.IO;
using ProjectB.Elements;
using UnityEditor;
using UnityEngine;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Sprint 21.7g: builds the assets of the element surfaces — the tileable noise texture of
    /// <c>ProjectB/ElementSurface</c> (RG: equalized fbm, B: distance to the cell point, A: distance to the cell
    /// border), the soft dot of the glow particles, the pixel flame flipbook, one surface material per kind, the
    /// glow particle materials and
    /// <c>Resources/SurfaceVisualConfig.asset</c>; for steam clouds the soft puff texture and material and the
    /// lightning sheet, wired into <c>Resources/ReactionConfig.asset</c>. Idempotent: existing materials keep their
    /// tuned look unless the "Reset Looks" item is used. The looks below are the defaults; colours are given in linear
    /// space.
    /// </summary>
    public static class ElementSurfaceAssetBuilder
    {
        private const string TextureFolder = "Assets/_Shaders/Textures";
        // Half floats in a native texture asset: 8-bit noise steps under bilinear filtering and shows as pixel grain on
        // thin lines and in the glint normals, and the EXR importer rescales and clips the channels (all R above
        // ~0.6 came out as 1, A shrank to 0.03-0.2), so the data skips the texture import pipeline altogether.
        private const string NoisePath = TextureFolder + "/ElementNoise.asset";
        private static readonly string[] LegacyNoisePaths = { TextureFolder + "/ElementNoise.png", TextureFolder + "/ElementNoise.exr" };
        private const string DotPath = TextureFolder + "/ElementGlowDot.png";
        private const string FlamePath = TextureFolder + "/ElementFlameSheet.png";
        private const string SteamPuffPath = TextureFolder + "/ElementSteamPuff.png";
        private const string BoltSheetPath = TextureFolder + "/ElementBoltSheet.png";
        private const string SteamMaterialPath = "Assets/_Materials/SteamCloudMat.mat";
        private const string ReactionConfigPath = "Assets/Resources/" + ReactionConfig.DEFAULT_RESOURCE_PATH + ".asset";
        private const string ParticlesUnlitShaderName = "Universal Render Pipeline/Particles/Unlit";
        private const string MaterialFolder = "Assets/_Materials/Elements";
        private const string ConfigPath = "Assets/Resources/" + SurfaceVisualConfig.DEFAULT_RESOURCE_PATH + ".asset";
        private const string DropMaterialPath = "Assets/_Materials/BurstParticleMat.mat";
        private const string SurfaceShaderName = "ProjectB/ElementSurface";
        private const string GlowShaderName = "ProjectB/ElementGlowParticle";

        private const int NoiseSize = 256;
        private const int DotSize = 64;
        private const int FlameWidth = 16;
        private const int FlameHeight = 24;
        private const int FlameFrames = 8;
        private const int SteamPuffSize = 128;
        private const int BoltFrameSize = 64;
        private const int BoltFrames = 4;

        private enum Kind { Fire, Poison, Water, Electric, Tar, Ice }

        private static readonly string[] KindKeywords =
            { "_KIND_FIRE", "_KIND_POISON", "_KIND_WATER", "_KIND_ELECTRIC", "_KIND_TAR", "_KIND_ICE" };

        private struct Look
        {
            public Color Deep, Mid, Bright, Accent, Rim, Danger;
            public Vector4 Pattern, Features, Shading, Gloss, Arcs;
        }

        [MenuItem("ProjectB/VFX/Build Element Surface Assets")]
        public static void BuildMenu() => Build(false);

        [MenuItem("ProjectB/VFX/Build Element Surface Assets (Reset Looks)")]
        public static void ResetLooksMenu() => Build(true);

        /// <summary>Creates missing assets; with <paramref name="resetLooks"/> also re-applies the default looks.</summary>
        public static string Build(bool resetLooks)
        {
            EnsureFolder(TextureFolder);
            EnsureFolder(MaterialFolder);

            foreach (string legacy in LegacyNoisePaths)
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(legacy) != null) AssetDatabase.DeleteAsset(legacy);
            Texture2D noise = EnsureNoiseAsset(resetLooks);
            Texture2D dot = EnsureTexture(DotPath, GenerateDot, TextureWrapMode.Clamp, resetLooks, false, FilterMode.Trilinear, true);
            // Pixel art: colour, point filtering, no mips (frames sit side by side).
            Texture2D flameSheet = EnsureTexture(FlamePath, GenerateFlameSheet, TextureWrapMode.Clamp, resetLooks, true, FilterMode.Point, false);
            // Steam: a soft lumpy puff (colour, mips). Lightning: forked bolts on a sheet (data, like the dot).
            Texture2D steamPuff = EnsureTexture(SteamPuffPath, GenerateSteamPuff, TextureWrapMode.Clamp, resetLooks, true, FilterMode.Trilinear, true);
            Texture2D boltSheet = EnsureTexture(BoltSheetPath, GenerateBoltSheet, TextureWrapMode.Clamp, resetLooks, false, FilterMode.Trilinear, true);

            Shader surfaceShader = Shader.Find(SurfaceShaderName);
            Shader glowShader = Shader.Find(GlowShaderName);
            if (surfaceShader == null || glowShader == null)
                throw new InvalidOperationException("Element surface shaders are missing or failed to compile.");

            Material fire = EnsureSurfaceMaterial("Surface Fire", Kind.Fire, surfaceShader, noise, resetLooks);
            Material poison = EnsureSurfaceMaterial("Surface Poison", Kind.Poison, surfaceShader, noise, resetLooks);
            Material water = EnsureSurfaceMaterial("Surface Water", Kind.Water, surfaceShader, noise, resetLooks);
            Material electric = EnsureSurfaceMaterial("Surface Electrified Water", Kind.Electric, surfaceShader, noise, resetLooks);
            Material tar = EnsureSurfaceMaterial("Surface Tar", Kind.Tar, surfaceShader, noise, resetLooks);
            Material ice = EnsureSurfaceMaterial("Surface Ice", Kind.Ice, surfaceShader, noise, resetLooks);
            Material glowCube = EnsureGlowMaterial("Surface Glow Cube", glowShader, null, 2.2f, resetLooks);
            Material glowDot = EnsureGlowMaterial("Surface Glow Dot", glowShader, dot, 2f, resetLooks);
            Material flame = EnsureGlowMaterial("Surface Flame Sprite", glowShader, flameSheet, 1.6f, resetLooks);
            Material cloudBolt = EnsureGlowMaterial("Cloud Lightning Sprite", glowShader, boltSheet, 2.6f, resetLooks);
            Material steam = EnsureSteamMaterial(steamPuff);

            var config = AssetDatabase.LoadAssetAtPath<SurfaceVisualConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<SurfaceVisualConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            else if (resetLooks)
            {
                // Back to the defaults of the class (particles, lights, animation), keeping the asset and its GUID.
                var defaults = ScriptableObject.CreateInstance<SurfaceVisualConfig>();
                defaults.name = config.name;
                EditorUtility.CopySerialized(defaults, config);
                UnityEngine.Object.DestroyImmediate(defaults);
            }
            config.fireMaterial = fire;
            config.poisonMaterial = poison;
            config.waterMaterial = water;
            config.electrifiedWaterMaterial = electric;
            config.tarMaterial = tar;
            config.iceMaterial = ice;
            config.flameMaterial = flame;
            config.flameSheetFrames = FlameFrames;
            config.flameAspect = FlameWidth / (float)FlameHeight;
            config.glowCubeMaterial = glowCube;
            config.glowDotMaterial = glowDot;
            if (config.dropMaterial == null) config.dropMaterial = AssetDatabase.LoadAssetAtPath<Material>(DropMaterialPath);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssetIfDirty(config);

            var reactions = AssetDatabase.LoadAssetAtPath<ReactionConfig>(ReactionConfigPath);
            if (reactions != null)
            {
                reactions.cloudParticleMaterial = steam;
                reactions.cloudSparkMaterial = glowDot;
                reactions.cloudBoltMaterial = cloudBolt;
                reactions.cloudBoltSheetFrames = BoltFrames;
                EditorUtility.SetDirty(reactions);
                AssetDatabase.SaveAssetIfDirty(reactions);
            }
            AssetDatabase.SaveAssets();
            return $"Element surface assets ready (reset looks: {resetLooks}): {ConfigPath}";
        }

        // ── Looks (linear colours) ───────────────────────────────────────────────────────────

        // Tuned for the night preset (dusk grading: contrast +18, bloom from 1.0): the liquid colours stay well below 1,
        // only flames, glints, arcs and sparkles go above it and glow. Danger.a: how far enemy surfaces lean to crimson.
        private static Look DefaultLook(Kind kind)
        {
            switch (kind)
            {
                case Kind.Fire:
                    // Scorched ground (Deep) under a heat ramp: dull red -> orange -> yellow -> white-hot (rare).
                    return new Look
                    {
                        Deep = new Color(0.025f, 0.006f, 0.003f, 0.82f),
                        Mid = new Color(0.55f, 0.05f, 0.01f, 1f),
                        Bright = new Color(1.25f, 0.32f, 0.03f, 1f),
                        Accent = new Color(1.7f, 0.95f, 0.15f, 1f),
                        Rim = new Color(2.3f, 1.9f, 0.9f, 1f),
                        Danger = new Color(1f, 0.07f, 0.04f, 0.6f),
                        // Features: ember cell scale, -, ember strength, ember threshold.
                        Pattern = new Vector4(0.32f, 1f, 0.35f, 0.12f),
                        Features = new Vector4(2f, 0f, 0.9f, 0.1f),
                        Shading = new Vector4(0.7f, 1.2f, 0.4f, 1f),
                        Gloss = new Vector4(0f, 32f, 0f, 0f)
                    };
                case Kind.Poison:
                    return new Look
                    {
                        Deep = new Color(0.008f, 0.06f, 0f, 0.9f),
                        Mid = new Color(0.04f, 0.2f, 0f, 0.8f),
                        Bright = new Color(0.45f, 0.9f, 0.12f, 1f),
                        Accent = new Color(0.55f, 1.3f, 0.08f, 1f),
                        Rim = new Color(0.35f, 1f, 0.05f, 0.9f),
                        Danger = new Color(1f, 0.07f, 0.04f, 0.25f),
                        // Features: bubble cell (m), rate (1/s), density, largest radius (share of the cell).
                        Pattern = new Vector4(0.35f, 1f, 0.3f, 0.14f),
                        Features = new Vector4(0.55f, 0.5f, 0.7f, 0.3f),
                        Shading = new Vector4(0.7f, 1.2f, 0.6f, 1f),
                        Gloss = new Vector4(0.45f, 32f, 2.2f, 0.22f)
                    };
                case Kind.Water:
                    return new Look
                    {
                        Deep = new Color(0.004f, 0.02f, 0.09f, 0.88f),
                        Mid = new Color(0.012f, 0.055f, 0.19f, 0.78f),
                        Bright = new Color(0.25f, 0.5f, 0.9f, 1f),
                        Accent = new Color(0.7f, 0.85f, 1f, 1f),
                        Rim = new Color(0.35f, 0.55f, 0.85f, 0.8f),
                        Danger = new Color(1f, 0.07f, 0.04f, 0.2f),
                        // Features: ripple cell (m), rate (1/s), density, -.
                        Pattern = new Vector4(0.4f, 1f, 0.28f, 0.12f),
                        Features = new Vector4(0.7f, 0.5f, 0.45f, 0f),
                        Shading = new Vector4(0.7f, 1.2f, 0.6f, 1f),
                        Gloss = new Vector4(0.42f, 48f, 2.2f, 0.22f)
                    };
                case Kind.Electric:
                    return new Look
                    {
                        Deep = new Color(0.006f, 0.012f, 0.1f, 0.88f),
                        Mid = new Color(0.02f, 0.035f, 0.2f, 0.8f),
                        Bright = new Color(0.35f, 0.5f, 1.3f, 1f),
                        Accent = new Color(2.4f, 3.1f, 4.4f, 1f),
                        Rim = new Color(0.5f, 0.75f, 1.8f, 1f),
                        Danger = new Color(1f, 0.07f, 0.04f, 0.2f),
                        Pattern = new Vector4(0.4f, 1f, 0.28f, 0.12f),
                        Features = new Vector4(0.7f, 0.6f, 0.4f, 0f),
                        Shading = new Vector4(0.7f, 1.2f, 0.6f, 1.2f),
                        Gloss = new Vector4(0.35f, 48f, 2.2f, 0.22f),
                        // Arcs: bolt cell (m), zigzag (m), share of cells with a bolt, re-rolls per second.
                        Arcs = new Vector4(1.1f, 0.13f, 0.6f, 9f)
                    };
                case Kind.Tar:
                    return new Look
                    {
                        Deep = new Color(0.006f, 0.0045f, 0.003f, 0.94f),
                        Mid = new Color(0.08f, 0.045f, 0.015f, 1f),
                        Bright = new Color(0.6f, 0.45f, 0.25f, 1f),
                        Accent = Color.white,
                        Rim = new Color(0.03f, 0.02f, 0.01f, 0.95f),
                        Danger = new Color(1f, 0.07f, 0.04f, 0f),
                        Pattern = new Vector4(0.3f, 1f, 0.25f, 0.16f),
                        Features = new Vector4(0.8f, 0.18f, 0.4f, 0.22f),
                        Shading = new Vector4(0.7f, 1.2f, 0.6f, 1f),
                        Gloss = new Vector4(0.8f, 40f, 2.6f, 0.22f)
                    };
                default: // Ice
                    return new Look
                    {
                        Deep = new Color(0.07f, 0.2f, 0.36f, 0.82f),
                        Mid = new Color(0.16f, 0.38f, 0.56f, 0.7f),
                        Bright = new Color(0.75f, 0.9f, 1f, 1f),
                        Accent = new Color(1.6f, 1.9f, 2.1f, 1f),
                        Rim = new Color(0.7f, 0.85f, 0.95f, 0.9f),
                        Danger = new Color(1f, 0.07f, 0.04f, 0.1f),
                        // Features: glint cell (m), rate (1/s), density, -.
                        Pattern = new Vector4(0.4f, 1f, 0.22f, 0.14f),
                        Features = new Vector4(0.45f, 0.35f, 0.5f, 0f),
                        Shading = new Vector4(0.7f, 1.2f, 0.6f, 1f),
                        Gloss = new Vector4(0.45f, 40f, 1.8f, 0.12f)
                    };
            }
        }

        private static Material EnsureSurfaceMaterial(string name, Kind kind, Shader shader, Texture2D noise, bool resetLook)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;
            if (created)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.shader != shader) material.shader = shader;
            material.SetTexture("_NoiseTex", noise);
            material.SetFloat("_Kind", (int)kind);
            for (int i = 0; i < KindKeywords.Length; i++)
            {
                if (i == (int)kind) material.EnableKeyword(KindKeywords[i]);
                else material.DisableKeyword(KindKeywords[i]);
            }
            // No GPU instancing: every puddle carries its own property block (a handful of quads), and an instanced
            // material compiles twice in the browser (instance arrays of 2 and of 32), on the loading screen.
            material.enableInstancing = false;
            material.renderQueue = -1;
            if (created || resetLook) ApplyLook(material, DefaultLook(kind));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static void ApplyLook(Material material, Look look)
        {
            // The colour properties are [HDR]: Unity hands them to the shader as stored (no gamma-to-linear step), so
            // the linear look goes in as is.
            material.SetColor("_Deep", look.Deep);
            material.SetColor("_Mid", look.Mid);
            material.SetColor("_Bright", look.Bright);
            material.SetColor("_Accent", look.Accent);
            material.SetColor("_Rim", look.Rim);
            material.SetColor("_Danger", look.Danger);
            material.SetVector("_Pattern", look.Pattern);
            material.SetVector("_Features", look.Features);
            material.SetVector("_Shading", look.Shading);
            material.SetVector("_Gloss", look.Gloss);
            material.SetVector("_Arcs", look.Arcs);
        }

        private static Material EnsureGlowMaterial(string name, Shader shader, Texture2D texture, float intensity, bool resetLook)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = material == null;
            if (created)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.shader != shader) material.shader = shader;
            material.SetTexture("_MainTex", texture);
            material.enableInstancing = true;
            if (created || resetLook) material.SetFloat("_Intensity", intensity);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        /// <summary>Steam puffs: URP Particles/Unlit, transparent, alpha blended, the puff texture times vertex colour.</summary>
        private static Material EnsureSteamMaterial(Texture2D puff)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SteamMaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find(ParticlesUnlitShaderName);
                if (shader == null) throw new InvalidOperationException("URP Particles/Unlit shader is missing.");
                material = new Material(shader) { name = Path.GetFileNameWithoutExtension(SteamMaterialPath) };
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                AssetDatabase.CreateAsset(material, SteamMaterialPath);
            }
            material.SetTexture("_BaseMap", puff);
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        // ── Textures ─────────────────────────────────────────────────────────────────────────

        private static Texture2D EnsureTexture(string path, Func<Texture2D> generate, TextureWrapMode wrap, bool regenerate,
            bool colour, FilterMode filter, bool mips)
        {
            if (regenerate || !File.Exists(path))
            {
                Texture2D source = generate();
                File.WriteAllBytes(path, source.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(source);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            TextureImporterPlatformSettings platform = importer.GetDefaultPlatformTextureSettings();
            const TextureImporterFormat format = TextureImporterFormat.Automatic;
            bool changed = importer.textureType != TextureImporterType.Default || importer.sRGBTexture != colour
                || importer.alphaSource != TextureImporterAlphaSource.FromInput || importer.alphaIsTransparency
                || importer.wrapMode != wrap || importer.filterMode != filter || importer.mipmapEnabled != mips
                || importer.textureCompression != TextureImporterCompression.Uncompressed
                || importer.npotScale != TextureImporterNPOTScale.None || platform.format != format;
            if (changed)
            {
                importer.textureType = TextureImporterType.Default;
                // Noise and dot are data, not colour: the shaders read the channels as numbers.
                importer.sRGBTexture = colour;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.wrapMode = wrap;
                importer.filterMode = filter;
                importer.mipmapEnabled = mips;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                platform.format = format;
                platform.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SetPlatformTextureSettings(platform);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// The noise as a native RGBAHalf texture asset with a box-filtered mip chain, regenerated in place (the GUID
        /// and the material references survive). Not readable at runtime: the shaders only sample it.
        /// </summary>
        private static Texture2D EnsureNoiseAsset(bool regenerate)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(NoisePath);
            if (existing != null && !regenerate) return existing;

            Texture2D source = GenerateNoise();
            source.name = Path.GetFileNameWithoutExtension(NoisePath);
            source.wrapMode = TextureWrapMode.Repeat;
            source.filterMode = FilterMode.Trilinear;
            source.anisoLevel = 1;
            source.Apply(true, false);
            Texture2D texture;
            if (existing == null)
            {
                AssetDatabase.CreateAsset(source, NoisePath);
                texture = source;
            }
            else
            {
                EditorUtility.CopySerialized(source, existing);
                UnityEngine.Object.DestroyImmediate(source);
                texture = existing;
            }
            var serialized = new SerializedObject(texture);
            SerializedProperty readable = serialized.FindProperty("m_IsReadable");
            if (readable != null && readable.boolValue)
            {
                readable.boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(texture);
            AssetDatabase.SaveAssetIfDirty(texture);
            // Reload from disk, so the GPU copy matches the saved data.
            AssetDatabase.ImportAsset(NoisePath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(NoisePath);
        }

        /// <summary>
        /// 256² tileable data texture in half floats. R and G: fbm of tileable gradient noise (4 octaves, base periods 4 and 5),
        /// histogram-equalized so thresholds split the area predictably. B: distance to the nearest point of an
        /// 8×8 jittered grid (1 at the farthest). A: distance to the nearest cell border (0 on the border), for
        /// caustics and cracks of even width.
        /// </summary>
        private static Texture2D GenerateNoise()
        {
            int n = NoiseSize * NoiseSize;
            var r = new float[n];
            var g = new float[n];
            var b = new float[n];
            var a = new float[n];
            const int cells = 8;
            var points = new Vector2[cells * cells];
            var rng = new System.Random(2107);
            for (int i = 0; i < points.Length; i++)
                points[i] = new Vector2(0.12f + 0.76f * (float)rng.NextDouble(), 0.12f + 0.76f * (float)rng.NextDouble());

            for (int y = 0; y < NoiseSize; y++)
            {
                for (int x = 0; x < NoiseSize; x++)
                {
                    float u = (x + 0.5f) / NoiseSize;
                    float v = (y + 0.5f) / NoiseSize;
                    int i = y * NoiseSize + x;
                    r[i] = Fbm(u, v, 4, 4, 11);
                    g[i] = Fbm(u, v, 5, 4, 23);
                    Worley(u * cells, v * cells, cells, points, out b[i], out a[i]);
                }
            }

            Equalize(r);
            Equalize(g);
            Normalize(b);
            Normalize(a);

            var pixels = new Color[n];
            for (int i = 0; i < n; i++) pixels[i] = new Color(r[i], g[i], b[i], a[i]);
            var texture = new Texture2D(NoiseSize, NoiseSize, TextureFormat.RGBAHalf, true, true);
            texture.SetPixels(pixels);
            return texture;
        }

        /// <summary>64² soft round dot (white, alpha falls off to 0 at the edge) for glowing billboards.</summary>
        private static Texture2D GenerateDot()
        {
            var pixels = new Color32[DotSize * DotSize];
            for (int y = 0; y < DotSize; y++)
            {
                for (int x = 0; x < DotSize; x++)
                {
                    float dx = (x + 0.5f) / DotSize * 2f - 1f;
                    float dy = (y + 0.5f) / DotSize * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float soft = Mathf.Pow(Mathf.Clamp01(1f - d), 1.8f);
                    float core = Mathf.Exp(-d * d * 28f);
                    float alpha = Mathf.Clamp01(soft * 0.75f + core * 0.35f);
                    pixels[y * DotSize + x] = new Color32(255, 255, 255, ToByte(alpha));
                }
            }
            var texture = new Texture2D(DotSize, DotSize, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }

        /// <summary>
        /// Pixel-art flame flipbook: <see cref="FlameFrames"/> frames of 16×24 in one row, a looping flicker. A
        /// teardrop that sways and breaks up at the edges, white-hot core, yellow, orange and a red rim.
        /// </summary>
        private static Texture2D GenerateFlameSheet()
        {
            var core = new Color32(255, 250, 215, 255);
            var yellow = new Color32(255, 214, 80, 255);
            var orange = new Color32(255, 138, 28, 255);
            var red = new Color32(214, 46, 10, 255);
            int width = FlameWidth * FlameFrames;
            var pixels = new Color32[width * FlameHeight];
            for (int f = 0; f < FlameFrames; f++)
            {
                float phase = f / (float)FlameFrames * Mathf.PI * 2f;
                for (int y = 0; y < FlameHeight; y++)
                {
                    float v = (y + 0.5f) / FlameHeight;
                    for (int x = 0; x < FlameWidth; x++)
                    {
                        float u = (x + 0.5f) / FlameWidth - 0.5f;
                        float sway = 0.07f * Mathf.Sin(phase + v * 4.5f) * v + 0.03f * Mathf.Sin(2f * phase + v * 9f) * v * v;
                        float half = 0.44f * Mathf.Pow(1f - v, 0.62f) * Mathf.Sqrt(Mathf.Clamp(v / 0.2f, 0.12f, 1f));
                        half *= 1f + 0.1f * Mathf.Sin(2f * phase + v * 8f);
                        float d = Mathf.Abs(u - sway) / Mathf.Max(1e-3f, half);
                        // Edge breakup that loops with the flipbook (the noise origin circles once per loop).
                        float n = ValueNoise(x / 3.2f + 2f * Mathf.Cos(phase), y / 3.2f + 2f * Mathf.Sin(phase), 7);
                        float heat = 1f - d - 0.35f * (n - 0.5f) * (0.4f + v) - 0.15f * v;
                        if (heat <= 0f) continue;
                        Color32 c = heat > 0.6f && v < 0.5f ? core : heat > 0.36f ? yellow : heat > 0.16f ? orange : red;
                        pixels[y * width + f * FlameWidth + x] = c;
                    }
                }
            }
            var texture = new Texture2D(width, FlameHeight, TextureFormat.RGBA32, false, false);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }

        private static float ValueNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float fx = x - xi;
            float fy = y - yi;
            float u = fx * fx * (3f - 2f * fx);
            float v = fy * fy * (3f - 2f * fy);
            float a = (Hash((uint)xi, (uint)yi, (uint)seed) & 0xFFFF) / 65535f;
            float b = (Hash((uint)(xi + 1), (uint)yi, (uint)seed) & 0xFFFF) / 65535f;
            float c = (Hash((uint)xi, (uint)(yi + 1), (uint)seed) & 0xFFFF) / 65535f;
            float d = (Hash((uint)(xi + 1), (uint)(yi + 1), (uint)seed) & 0xFFFF) / 65535f;
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Fbm(float u, float v, int period, int octaves, int seed)
        {
            float sum = 0f;
            float amplitude = 1f;
            for (int o = 0; o < octaves; o++)
            {
                int p = period << o;
                sum += amplitude * Perlin(u * p, v * p, p, seed + o * 101);
                amplitude *= 0.5f;
            }
            return sum;
        }

        /// <summary>Gradient noise on a lattice that wraps every <paramref name="period"/> cells.</summary>
        private static float Perlin(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            float u = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            float v = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            float n00 = Gradient(x0, y0, period, seed, fx, fy);
            float n10 = Gradient(x0 + 1, y0, period, seed, fx - 1f, fy);
            float n01 = Gradient(x0, y0 + 1, period, seed, fx, fy - 1f);
            float n11 = Gradient(x0 + 1, y0 + 1, period, seed, fx - 1f, fy - 1f);
            return Mathf.Lerp(Mathf.Lerp(n00, n10, u), Mathf.Lerp(n01, n11, u), v);
        }

        private static float Gradient(int x, int y, int period, int seed, float dx, float dy)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            uint h = Hash((uint)x, (uint)y, (uint)seed);
            float angle = (h & 0xFFFF) / 65536f * Mathf.PI * 2f;
            return Mathf.Cos(angle) * dx + Mathf.Sin(angle) * dy;
        }

        private static uint Hash(uint x, uint y, uint seed)
        {
            uint h = x * 374761393u + y * 668265263u + seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        /// <summary>
        /// Distance to the nearest point (<paramref name="f1"/>) and to the nearest cell border
        /// (<paramref name="border"/>, exact for the jittered grid: the bisector of the two nearest points).
        /// </summary>
        private static void Worley(float x, float y, int cells, Vector2[] points, out float f1, out float border)
        {
            int cx = Mathf.FloorToInt(x);
            int cy = Mathf.FloorToInt(y);
            var p = new Vector2(x, y);
            Vector2 nearest = Vector2.zero;
            float best = float.MaxValue;
            for (int oy = -2; oy <= 2; oy++)
            {
                for (int ox = -2; ox <= 2; ox++)
                {
                    Vector2 q = Feature(cx + ox, cy + oy, cells, points) - p;
                    float d = q.sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        nearest = q;
                    }
                }
            }
            f1 = Mathf.Sqrt(best);

            border = float.MaxValue;
            for (int oy = -2; oy <= 2; oy++)
            {
                for (int ox = -2; ox <= 2; ox++)
                {
                    Vector2 q = Feature(cx + ox, cy + oy, cells, points) - p;
                    Vector2 diff = q - nearest;
                    if (diff.sqrMagnitude < 1e-8f) continue;
                    float d = Vector2.Dot((nearest + q) * 0.5f, diff.normalized);
                    if (d < border) border = d;
                }
            }
        }

        private static Vector2 Feature(int cx, int cy, int cells, Vector2[] points)
        {
            int wx = ((cx % cells) + cells) % cells;
            int wy = ((cy % cells) + cells) % cells;
            return new Vector2(cx, cy) + points[wy * cells + wx];
        }

        private static void Equalize(float[] values)
        {
            int n = values.Length;
            var keys = (float[])values.Clone();
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(keys, order);
            for (int rank = 0; rank < n; rank++) values[order[rank]] = rank / (float)(n - 1);
        }

        private static void Normalize(float[] values)
        {
            float min = float.MaxValue;
            float max = float.MinValue;
            foreach (float v in values)
            {
                if (v < min) min = v;
                if (v > max) max = v;
            }
            float range = Mathf.Max(1e-6f, max - min);
            for (int i = 0; i < values.Length; i++) values[i] = (values[i] - min) / range;
        }

        /// <summary>
        /// 128² soft steam puff: a radial falloff with a noisy (warped) edge times wispy value noise, so a puff has no
        /// outline of its own and overlapping puffs blend into mist (lobed shapes read as rounded squares from above).
        /// White, slightly brighter in the dense wisps; alpha 0 well inside the border.
        /// </summary>
        private static Texture2D GenerateSteamPuff()
        {
            const int size = SteamPuffSize;
            var random = new System.Random(99);
            int[] octaves = { 5, 10, 20 };
            float[] weights = { 0.55f, 0.3f, 0.15f };
            var lattices = new float[octaves.Length][,];
            for (int o = 0; o < octaves.Length; o++) lattices[o] = Lattice(octaves[o], random);
            float[,] warp = Lattice(4, random);

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float v = (y + 0.5f) / size;
                    float cu = u * 2f - 1f;
                    float cv = v * 2f - 1f;
                    float n = 0f;
                    for (int o = 0; o < octaves.Length; o++) n += weights[o] * ValueNoise(lattices[o], octaves[o], u, v);
                    float radius = Mathf.Sqrt(cu * cu + cv * cv);
                    float d = radius + 0.25f * (ValueNoise(warp, 4, u, v) - 0.5f) * 2f;
                    float falloff = 1f - Smooth(0f, 0.95f, d);
                    float window = 1f - Smooth(0.82f, 0.98f, radius);
                    float wisps = Mathf.Clamp01(0.55f + 0.9f * (n - 0.5f) * 2f);
                    float alpha = Mathf.Clamp01(falloff * wisps * window * 1.25f);
                    byte c = ToByte(0.82f + 0.18f * n);
                    pixels[y * size + x] = new Color32(c, c, c, ToByte(alpha));
                }
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }

        private static float[,] Lattice(int cells, System.Random random)
        {
            var lattice = new float[cells + 1, cells + 1];
            for (int j = 0; j <= cells; j++)
                for (int i = 0; i <= cells; i++) lattice[j, i] = (float)random.NextDouble();
            return lattice;
        }

        /// <summary>Smooth value noise over a (cells + 1)² lattice, <paramref name="u"/>, <paramref name="v"/> in 0..1.</summary>
        private static float ValueNoise(float[,] lattice, int cells, float u, float v)
        {
            float x = u * cells;
            float y = v * cells;
            int i = Mathf.Min((int)x, cells - 1);
            int j = Mathf.Min((int)y, cells - 1);
            float fx = x - i;
            float fy = y - j;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(lattice[j, i], lattice[j, i + 1], fx),
                Mathf.Lerp(lattice[j + 1, i], lattice[j + 1, i + 1], fx), fy);
        }

        /// <summary>
        /// Forked lightning: <see cref="BoltFrames"/> frames of 64² in one row, each a jagged bolt across the frame
        /// (midpoint displacement) with one fork, a thin core and a soft glow, fading out towards the ends.
        /// White, the shape in alpha; empty along the frame borders.
        /// </summary>
        private static Texture2D GenerateBoltSheet()
        {
            const int frame = BoltFrameSize;
            int width = frame * BoltFrames;
            var alpha = new float[width * frame];
            var random = new System.Random(2172);
            var main = new List<Vector2>();
            var fork = new List<Vector2>();
            for (int f = 0; f < BoltFrames; f++)
            {
                Vector2 a = new Vector2(0.1f, 0.5f + Rand(random, -0.2f, 0.2f)) * frame;
                Vector2 b = new Vector2(0.9f, 0.5f + Rand(random, -0.2f, 0.2f)) * frame;
                main.Clear();
                Jag(main, a, b, 0.2f * frame, 5, random);
                DrawBolt(alpha, width, frame, f * frame, main, 1.25f, 1f, false);

                // A fork leaves the middle third of the bolt, turned away from it.
                int at = main.Count / 3 + random.Next(Mathf.Max(1, main.Count / 3));
                Vector2 start = main[at];
                Vector2 dir = (b - a).normalized;
                float turn = (random.Next(2) == 0 ? -1f : 1f) * Rand(random, 0.5f, 0.9f);
                var forkDir = new Vector2(dir.x * Mathf.Cos(turn) - dir.y * Mathf.Sin(turn),
                    dir.x * Mathf.Sin(turn) + dir.y * Mathf.Cos(turn));
                Vector2 end = start + forkDir * Rand(random, 0.25f, 0.38f) * frame;
                fork.Clear();
                Jag(fork, start, end, 0.12f * frame, 4, random);
                DrawBolt(alpha, width, frame, f * frame, fork, 0.85f, 0.75f, true);
            }

            var pixels = new Color32[width * frame];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, ToByte(alpha[i]));
            var texture = new Texture2D(width, frame, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }

        /// <summary>A jagged polyline from <paramref name="a"/> to <paramref name="b"/> by midpoint displacement.</summary>
        private static void Jag(List<Vector2> points, Vector2 a, Vector2 b, float amplitude, int levels, System.Random random)
        {
            points.Add(a);
            Subdivide(points, a, b, amplitude, levels, random);
            points.Add(b);
        }

        private static void Subdivide(List<Vector2> points, Vector2 a, Vector2 b, float amplitude, int levels,
            System.Random random)
        {
            if (levels == 0) return;
            Vector2 along = b - a;
            Vector2 normal = new Vector2(-along.y, along.x).normalized;
            Vector2 mid = (a + b) * 0.5f + normal * Rand(random, -amplitude, amplitude);
            Subdivide(points, a, mid, amplitude * 0.55f, levels - 1, random);
            points.Add(mid);
            Subdivide(points, mid, b, amplitude * 0.55f, levels - 1, random);
        }

        /// <summary>
        /// Draws a polyline into one frame: a core of <paramref name="core"/> px half-width and a glow. A bolt fades
        /// towards both ends, a fork from where it leaves the bolt to its tip.
        /// </summary>
        private static void DrawBolt(float[] alpha, int width, int frame, int offsetX, List<Vector2> points, float core,
            float strength, bool isFork)
        {
            var lengths = new float[points.Count];
            float total = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                total += Vector2.Distance(points[i - 1], points[i]);
                lengths[i] = total;
            }
            total = Mathf.Max(1e-4f, total);

            for (int y = 0; y < frame; y++)
            {
                for (int x = 0; x < frame; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float best = float.MaxValue;
                    float along = 0f;
                    for (int i = 1; i < points.Count; i++)
                    {
                        Vector2 s0 = points[i - 1];
                        Vector2 seg = points[i] - s0;
                        float t = Mathf.Clamp01(Vector2.Dot(p - s0, seg) / Mathf.Max(1e-5f, seg.sqrMagnitude));
                        float d = Vector2.Distance(p, s0 + seg * t);
                        if (d < best)
                        {
                            best = d;
                            along = (lengths[i - 1] + seg.magnitude * t) / total;
                        }
                    }
                    float taper = isFork ? Mathf.Pow(1f - along, 0.7f) : Mathf.Sqrt(Mathf.Clamp01(Mathf.Sin(Mathf.PI * along)));
                    float line = Mathf.Clamp01(core * taper + 0.5f - best);
                    float glow = 0.4f * Mathf.Exp(-best / 2.6f) * taper;
                    float edge = Mathf.Min(Mathf.Min(x, frame - 1 - x), Mathf.Min(y, frame - 1 - y));
                    float v = Mathf.Max(line, glow) * strength * Mathf.Clamp01(edge / 3f);
                    int index = y * width + offsetX + x;
                    alpha[index] = Mathf.Max(alpha[index], v);
                }
            }
        }

        private static float Rand(System.Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();

        /// <summary>Hermite step from 0 at <paramref name="edge0"/> to 1 at <paramref name="edge1"/> (HLSL smoothstep).</summary>
        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
