using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectB.Elements;
using ProjectB.Visuals;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Builds <see cref="GameplayShaderWarmup.RESOURCE_PATH"/> containing gameplay shaders
    /// with and without <c>FOG_LINEAR</c> variants and keeps it out of GraphicsSettings.m_PreloadedShaders.
    /// </summary>
    public static class ShaderWarmupBuilder
    {
        private const string ASSET_PATH = "Assets/Resources/" + GameplayShaderWarmup.RESOURCE_PATH + ".shadervariants";

        private static readonly string[] TargetShaders =
        {
            "ProjectB/VoxelLit",
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Unlit",
            "ProjectB/IceAuraGround",
            "ProjectB/GroundFX",
            "ProjectB/GroundMark",
            "ProjectB/DamageNumberSDF",
            "Hidden/ProjectB/ExplosionShockwave",
            "ProjectB/ElementSurface",
            "ProjectB/ElementGlowParticle"
        };

        private static readonly string[][] StandardUrpKeywordSets =
        {
            Array.Empty<string>(),
            new[] { "FOG_LINEAR" },
            new[] { "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_EMISSION" },
            new[] { "FOG_LINEAR", "_EMISSION", "INSTANCING_ON" },
            new[] { "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_EMISSION" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_EMISSION", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_EMISSION", "_PICKUP_MOTION", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_EMISSION" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_ADDITIONAL_LIGHTS", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_EMISSION", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_EMISSION" },
            new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS", "_SHADOWS_SOFT", "_EMISSION", "INSTANCING_ON" },
            new[] { "_SURFACE_TYPE_TRANSPARENT" },
            new[] { "FOG_LINEAR", "_SURFACE_TYPE_TRANSPARENT" },
            new[] { "FOG_LINEAR", "_SURFACE_TYPE_TRANSPARENT", "INSTANCING_ON" },
            new[] { "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON" },
            new[] { "FOG_LINEAR", "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON" },
            new[] { "FOG_LINEAR", "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON", "INSTANCING_ON" }
        };

        private static readonly string[][] NoKeywords = { Array.Empty<string>() };

        private static readonly string[][] CustomGroundKeywordSets =
        {
            Array.Empty<string>(),
            new[] { "FOG_LINEAR" },
            new[] { "INSTANCING_ON" },
            new[] { "FOG_LINEAR", "INSTANCING_ON" }
        };

        /// <summary>Cheap-effects keyword of the low graphics levels (GraphicsQualityService).</summary>
        private const string LiteEffectsKeyword = GraphicsQualityService.LiteEffectsKeyword;

        // GroundFX also has the cheap variants of the low graphics levels.
        private static readonly string[][] GroundFxKeywordSets = WithLiteVariants(CustomGroundKeywordSets);

        // 21.7g: one variant family per surface kind (shader_feature_local). The shader has no instancing variants:
        // each kind is one mesh of map tiles (21.18).
        private static readonly string[] ElementSurfaceKinds =
            { "_KIND_FIRE", "_KIND_POISON", "_KIND_WATER", "_KIND_ELECTRIC", "_KIND_TAR", "_KIND_ICE" };

        private static readonly string[][] ElementSurfaceKeywordSets = BuildElementSurfaceKeywordSets();

        // Billboard particles draw plain; mesh particles (embers) use procedural instancing.
        private static readonly string[][] ElementGlowKeywordSets =
        {
            Array.Empty<string>(),
            new[] { "FOG_LINEAR" },
            new[] { "PROCEDURAL_INSTANCING_ON" },
            new[] { "FOG_LINEAR", "PROCEDURAL_INSTANCING_ON" },
            new[] { "INSTANCING_ON", "PROCEDURAL_INSTANCING_ON" },
            new[] { "FOG_LINEAR", "INSTANCING_ON", "PROCEDURAL_INSTANCING_ON" }
        };

        private static string[][] BuildElementSurfaceKeywordSets()
        {
            var sets = new List<string[]>();
            foreach (string kind in ElementSurfaceKinds)
            {
                sets.Add(new[] { kind });
                sets.Add(new[] { kind, "FOG_LINEAR" });
            }
            return WithLiteVariants(sets.ToArray());
        }

        /// <summary>Each set as it is, then each set with the cheap-effects keyword.</summary>
        private static string[][] WithLiteVariants(string[][] sets)
        {
            var result = new List<string[]>(sets);
            foreach (string[] set in sets)
            {
                var lite = new string[set.Length + 1];
                Array.Copy(set, lite, set.Length);
                lite[set.Length] = LiteEffectsKeyword;
                result.Add(lite);
            }
            return result.ToArray();
        }

        [MenuItem("ProjectB/Rendering/Rebuild Shader Warmup Collection")]
        public static void RebuildMenu()
        {
            int added = Rebuild();
            Debug.Log($"[ShaderWarmupBuilder] Rebuilt {ASSET_PATH} with {added} shader variants.");
        }

        public static int Rebuild()
        {
            string dir = Path.GetDirectoryName(ASSET_PATH);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            ShaderVariantCollection collection = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(ASSET_PATH);
            if (collection == null)
            {
                collection = new ShaderVariantCollection();
                AssetDatabase.CreateAsset(collection, ASSET_PATH);
            }
            else
            {
                collection.Clear();
            }

            var seenShaders = new HashSet<Shader>();
            int added = 0;

            for (int i = 0; i < TargetShaders.Length; i++)
            {
                Shader shader = Shader.Find(TargetShaders[i]);
                if (shader == null || !seenShaders.Add(shader)) continue;

                string[][] sets = TargetShaders[i] switch
                {
                    "ProjectB/IceAuraGround" or "ProjectB/GroundMark" => CustomGroundKeywordSets,
                    "ProjectB/GroundFX" => GroundFxKeywordSets,
                    "ProjectB/DamageNumberSDF" or "Hidden/ProjectB/ExplosionShockwave" => NoKeywords,
                    "ProjectB/ElementSurface" => ElementSurfaceKeywordSets,
                    "ProjectB/ElementGlowParticle" => ElementGlowKeywordSets,
                    _ => StandardUrpKeywordSets
                };

                PassType pass = shader.name is "ProjectB/DamageNumberSDF" or "Hidden/ProjectB/ExplosionShockwave"
                    ? PassType.Normal
                    : PassType.ScriptableRenderPipeline;
                for (int s = 0; s < sets.Length; s++)
                {
                    if (TryAddVariant(collection, shader, pass, sets[s]))
                    {
                        added++;
                    }
                }
            }

            // Also scan materials in Assets/_Materials to pick up any other shaders used in gameplay
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/_Materials" }))
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (mat == null || mat.shader == null) continue;
                Shader shader = mat.shader;

                // Add exact material keywords + FOG_LINEAR variant
                string[] matKw = mat.shaderKeywords ?? Array.Empty<string>();
                if (TryAddVariant(collection, shader, PassType.ScriptableRenderPipeline, matKw))
                {
                    added++;
                }

                bool hasFog = Array.IndexOf(matKw, "FOG_LINEAR") >= 0;
                if (!hasFog)
                {
                    string[] withFog = new string[matKw.Length + 1];
                    Array.Copy(matKw, withFog, matKw.Length);
                    withFog[matKw.Length] = "FOG_LINEAR";
                    if (TryAddVariant(collection, shader, PassType.ScriptableRenderPipeline, withFog))
                    {
                        added++;
                    }
                }
            }

            EditorUtility.SetDirty(collection);
            RemoveFromPreloadedShaders(collection);
            AssetDatabase.SaveAssets();
            return added;
        }

        // ---------------------------------------------------------------------------------------------
        // WebGL first-draw prewarm (RenderPrewarmConfig)
        // ---------------------------------------------------------------------------------------------

        public const string PREWARM_CONFIG_PATH = "Assets/Resources/" + RenderPrewarmConfig.RESOURCE_PATH + ".asset";
        public const string PREFABS_ROOT = "Assets/_Prefabs";
        /// <summary>Shared burst ParticleSystem material created at runtime by VfxFeedbackManager (mesh + GPU instancing).</summary>
        public const string BURST_PARTICLE_MATERIAL_PATH = "Assets/_Materials/BurstParticleMat.mat";

        /// <summary>Prefab folders whose renderers are static scenery or UI (already on screen at load).</summary>
        private static readonly string[] PrewarmExcludedPrefabFolders = { "/UI/", "/Decorations/", "/Obstacles/" };

        /// <summary>
        /// MVP placeholders no scene, pool or config spawns (Enemy.prefab is only kept by the unused DefaultEnemyData).
        /// They carry URP's default Lit material, so warming them compiled an opaque Lit program nothing else draws.
        /// </summary>
        private static readonly string[] PrewarmExcludedPrefabFiles =
        {
            PREFABS_ROOT + "/Enemy.prefab", PREFABS_ROOT + "/CubeObstacle.prefab"
        };

        /// <summary>
        /// Prefabs no run draws in its first seconds: abilities (they come from the LevelUp cards) and secrets (rare, far
        /// from the start). Their materials are drawn in quiet moments (<see cref="RenderPrewarmConfig.laterMaterials"/>).
        /// </summary>
        private static readonly string[] PrewarmLaterPrefabFolders = { "/Abilities/", "/Secrets/" };
        private static readonly string[] PrewarmLaterPrefabFiles = { PREFABS_ROOT + "/LaserTurret.prefab" };

        [MenuItem("ProjectB/Rendering/Rebuild Render Prewarm Config")]
        public static void RebuildRenderPrewarmConfigMenu()
        {
            RenderPrewarmConfig cfg = RebuildRenderPrewarmConfig();
            Debug.Log($"[ShaderWarmupBuilder] {PREWARM_CONFIG_PATH}: {cfg.materials.Length} materials, " +
                      $"{cfg.instancedParticleMaterials.Length} instanced particle materials; later: " +
                      $"{cfg.laterMaterials.Length} materials, {cfg.laterInstancedParticleMaterials.Length} instanced particle materials.");
        }

        public static RenderPrewarmConfig RebuildRenderPrewarmConfig()
        {
            var byVariant = new SortedDictionary<string, Material>(StringComparer.Ordinal);
            var instanced = new SortedDictionary<string, Material>(StringComparer.Ordinal);
            var laterByVariant = new SortedDictionary<string, Material>(StringComparer.Ordinal);
            var laterInstanced = new SortedDictionary<string, Material>(StringComparer.Ordinal);

            var immediate = new List<Material>();
            var later = new List<Material>();
            CollectPrewarmCandidates(immediate, instanced, later, laterInstanced);
            foreach (Material mat in immediate)
            {
                string key = GetVariantKey(mat);
                if (!byVariant.ContainsKey(key)) byVariant.Add(key, mat);
            }
            // A variant the first seconds draw anyway is not warmed twice.
            foreach (Material mat in later)
            {
                string key = GetVariantKey(mat);
                if (!byVariant.ContainsKey(key) && !laterByVariant.ContainsKey(key)) laterByVariant.Add(key, mat);
            }
            foreach (string key in instanced.Keys) laterInstanced.Remove(key);

            string dir = Path.GetDirectoryName(PREWARM_CONFIG_PATH);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            RenderPrewarmConfig cfg = AssetDatabase.LoadAssetAtPath<RenderPrewarmConfig>(PREWARM_CONFIG_PATH);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<RenderPrewarmConfig>();
                AssetDatabase.CreateAsset(cfg, PREWARM_CONFIG_PATH);
            }

            cfg.materials = new List<Material>(byVariant.Values).ToArray();
            cfg.instancedParticleMaterials = new List<Material>(instanced.Values).ToArray();
            cfg.laterMaterials = new List<Material>(laterByVariant.Values).ToArray();
            cfg.laterInstancedParticleMaterials = new List<Material>(laterInstanced.Values).ToArray();
            EditorUtility.SetDirty(cfg);
            AssetDatabase.SaveAssets();
            return cfg;
        }

        /// <summary>Shader + sorted keywords: materials with the same key compile to the same shader programs.</summary>
        public static string GetVariantKey(Material mat)
        {
            string[] kws = mat.shaderKeywords ?? Array.Empty<string>();
            var sorted = new List<string>(kws);
            sorted.Sort(StringComparer.Ordinal);
            return mat.shader.name + " [" + string.Join(" ", sorted) + "]";
        }

        /// <summary>
        /// Every material of combat prefabs (enemies, projectiles, pickups, abilities, arena props) plus runtime VFX
        /// materials (shared burst particles, damage-number font, element surfaces and clouds). Instanced mesh particle
        /// materials go to <paramref name="instanced"/> as well.
        /// </summary>
        public static List<Material> CollectPrewarmCandidateMaterials(IDictionary<string, Material> instanced)
        {
            var all = new List<Material>();
            var later = new List<Material>();
            CollectPrewarmCandidates(all, instanced, later, instanced);
            all.AddRange(later);
            return all;
        }

        /// <summary>
        /// <see cref="CollectPrewarmCandidateMaterials"/> split in two: what the first seconds of a run draw
        /// (<paramref name="immediate"/>) and the content of abilities, element surfaces, clouds and secrets
        /// (<paramref name="later"/>, drawn in quiet moments).
        /// </summary>
        public static void CollectPrewarmCandidates(List<Material> immediate, IDictionary<string, Material> instanced,
                                                    List<Material> later, IDictionary<string, Material> laterInstanced)
        {
            List<Material> result = immediate;

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PREFABS_ROOT }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsExcludedPrefabPath(path)) continue;
                bool isLater = IsLaterPrefabPath(path);
                List<Material> into = isLater ? later : immediate;
                IDictionary<string, Material> intoInstanced = isLater ? laterInstanced : instanced;

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;

                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    bool instancedMeshParticles = r is ParticleSystemRenderer psr
                                                  && psr.renderMode == ParticleSystemRenderMode.Mesh
                                                  && psr.enableGPUInstancing;
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null || m.shader == null) continue;
                        into.Add(m);
                        if (instancedMeshParticles) AddInstanced(intoInstanced, m);
                    }
                }
            }

            Material burst = AssetDatabase.LoadAssetAtPath<Material>(BURST_PARTICLE_MATERIAL_PATH);
            if (burst != null)
            {
                result.Add(burst);
                AddInstanced(instanced, burst);
            }

            var groundFx = Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH);
            var hitFeel = Resources.Load<ProjectB.Data.HitFeelConfig>(ProjectB.Data.HitFeelConfig.DEFAULT_RESOURCE_PATH);
            if (hitFeel != null && hitFeel.markMaterial != null) result.Add(hitFeel.markMaterial);

            var damageNumbers = Resources.Load<DamageNumberConfig>(DamageNumberConfig.DEFAULT_RESOURCE_PATH);
            if (groundFx != null && groundFx.material != null) result.Add(groundFx.material);
            if (damageNumbers != null && damageNumbers.material != null) result.Add(damageNumbers.material);

            ProjectB.UI.UiTheme theme = ProjectB.UI.UiTheme.Current;
            if (theme != null && theme.numberMaterial != null) result.Add(theme.numberMaterial);

            // 21.7g: element surfaces (one material per kind) and their particles; embers are instanced mesh particles.
            // Puddles and clouds come only from abilities: later content (21.17).
            result = later;
            instanced = laterInstanced;
            var surfaces = Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            if (surfaces != null)
            {
                Material[] surfaceMaterials =
                {
                    surfaces.fireMaterial, surfaces.poisonMaterial, surfaces.waterMaterial,
                    surfaces.electrifiedWaterMaterial, surfaces.tarMaterial, surfaces.iceMaterial,
                    surfaces.flameMaterial, surfaces.glowDotMaterial
                };
                foreach (Material m in surfaceMaterials)
                    if (m != null && m.shader != null) result.Add(m);
                if (surfaces.glowCubeMaterial != null)
                {
                    result.Add(surfaces.glowCubeMaterial);
                    AddInstanced(instanced, surfaces.glowCubeMaterial);
                }
                if (surfaces.dropMaterial != null)
                {
                    result.Add(surfaces.dropMaterial);
                    AddInstanced(instanced, surfaces.dropMaterial);
                }
            }

            // Steam clouds: soft puff billboards, glowing sparks and lightning flashes (21.7g).
            var reactions = Resources.Load<ReactionConfig>(ReactionConfig.DEFAULT_RESOURCE_PATH);
            if (reactions != null)
            {
                Material[] cloudMaterials = { reactions.cloudParticleMaterial, reactions.cloudSparkMaterial, reactions.cloudBoltMaterial };
                foreach (Material m in cloudMaterials)
                    if (m != null && m.shader != null) result.Add(m);
            }
        }

        private static void AddInstanced(IDictionary<string, Material> instanced, Material m)
        {
            if (instanced == null) return;
            string key = GetVariantKey(m);
            if (!instanced.ContainsKey(key)) instanced.Add(key, m);
        }

        private static bool IsLaterPrefabPath(string path)
        {
            if (Array.IndexOf(PrewarmLaterPrefabFiles, path) >= 0) return true;
            for (int i = 0; i < PrewarmLaterPrefabFolders.Length; i++)
            {
                if (path.IndexOf(PrewarmLaterPrefabFolders[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static bool IsExcludedPrefabPath(string path)
        {
            if (Array.IndexOf(PrewarmExcludedPrefabFiles, path) >= 0) return true;
            for (int i = 0; i < PrewarmExcludedPrefabFolders.Length; i++)
            {
                if (path.IndexOf(PrewarmExcludedPrefabFolders[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static bool TryAddVariant(ShaderVariantCollection collection, Shader shader, PassType passType, string[] keywords)
        {
            try
            {
                var variant = new ShaderVariantCollection.ShaderVariant(shader, passType, keywords);
                return collection.Add(variant);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// The collection must NOT be in GraphicsSettings Preloaded Shaders: Unity warms those synchronously at player
        /// startup on every platform, which freezes WebGL for tens of seconds. Runtime warmup is done by
        /// <see cref="GameplayShaderWarmup"/> (skipped on WebGL).
        /// </summary>
        private static void RemoveFromPreloadedShaders(ShaderVariantCollection collection)
        {
            UnityEngine.Object gs = GraphicsSettings.GetGraphicsSettings();
            if (gs == null || collection == null) return;

            var so = new SerializedObject(gs);
            SerializedProperty preloaded = so.FindProperty("m_PreloadedShaders");
            if (preloaded == null || !preloaded.isArray) return;

            bool removed = false;
            for (int i = preloaded.arraySize - 1; i >= 0; i--)
            {
                SerializedProperty element = preloaded.GetArrayElementAtIndex(i);
                if (element.objectReferenceValue == collection)
                {
                    element.objectReferenceValue = null;
                    preloaded.DeleteArrayElementAtIndex(i);
                    removed = true;
                }
            }

            if (removed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(gs);
            }
        }
    }
}
