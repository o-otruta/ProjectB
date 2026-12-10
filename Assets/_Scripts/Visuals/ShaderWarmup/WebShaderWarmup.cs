using System;
using System.Collections.Generic;
using ProjectB.Core;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Compiles the recorded Web shader variants (<see cref="ShaderWarmupConfig.variants"/>): each variant is one
    /// off-screen draw of a tiny mesh with exactly its pass and keywords, so the browser compiles the program here instead
    /// of on the first puddle, pickup or quality step mid-run. Exact on purpose: a <see cref="ShaderVariantCollection"/>
    /// warms every pass of a pass type (measured on the tablet: 133 programs for 74 entries), a
    /// <see cref="GraphicsStateCollection"/> without recorded graphics states warms nothing.
    /// <para>Two parts (21.17). The boot part (what the first seconds of the start scene draw) runs while the tiny
    /// <c>Boot</c> scene shows the loading screen; <c>BootRouter</c> loads the start scene once <see cref="BootDone"/> or
    /// the configured wait runs out. The later part (variants marked <see cref="ShaderWarmupVariant.later"/>: ability and
    /// element content, rare events; and the variants of the quality ladder's other state, unless the ladder may cross
    /// into it in the first seconds: <see cref="GraphicsQualityService.LiteEffectsMayFlipSoon"/>) waits for a quiet moment
    /// (<see cref="QuietMomentService"/>: LevelUp, pause, Game Over panel, menu) that has lasted
    /// <see cref="ShaderWarmupConfig.quietSettleSeconds"/>. A frame keeps drawing until it has spent its budget
    /// (<see cref="ShaderWarmupConfig.bootFrameBudgetMs"/> / <see cref="ShaderWarmupConfig.quietFrameBudgetMs"/>), at least
    /// one variant per frame: on WebGL the program is compiled inside the draw, so the time is measured where it is spent.</para>
    /// WebGL player only (other platforms warm up front in <see cref="GameplayShaderWarmup"/>). Resources are created on
    /// the first tick and released at the end; the per-frame work allocates nothing.
    /// </summary>
    public sealed class WebShaderWarmup : ITickable, IDisposable
    {
        private const string INSTANCING_KEYWORD = "INSTANCING_ON";

        private readonly ShaderWarmupVariant[] variants;
        private readonly double bootBudgetSeconds;
        private readonly double quietBudgetSeconds;
        private readonly float quietSettleSeconds;
        private readonly QuietMomentService quietMoments;
        private readonly Func<bool> bothLadderStatesAtBoot;
        private readonly Matrix4x4[] oneMatrix = { Matrix4x4.identity };

        private Prepared[] prepared;
        private Material[] materials;
        private bool[] savedGlobals;
        private CommandBuffer commands;
        private RenderTexture target;
        private Mesh mesh;
        private int next;
        private int bootCount;
        private double startedAt;
        private double laterDrawSeconds;

        private struct Prepared
        {
            public Material Material;
            public int Pass;
            public bool Instanced;
            public LocalKeyword[] Locals;
            public bool[] LocalOn;
            public GlobalKeyword[] Globals;
            public bool[] GlobalOn;
        }

        /// <summary>
        /// True when the boot part is warmed (or there is none): the loading screen may give way to the start scene.
        /// Decided at construction, so readers never race the first tick.
        /// </summary>
        public bool BootDone { get; private set; } = true;

        /// <summary>True when there is nothing left to warm at all.</summary>
        public bool IsDone { get; private set; } = true;

        /// <summary>Share of the boot part warmed, 0–1, for the loading screen's bar.</summary>
        public float BootProgress => BootDone ? 1f : bootCount > 0 ? (float)next / bootCount : 0f;

        /// <summary>Real seconds from the first tick until the boot part was done, for the DEV log and measurements.</summary>
        public float BootSeconds { get; private set; }

        /// <summary>Real seconds the later part spent drawing in quiet moments.</summary>
        public float LaterSeconds => (float)laterDrawSeconds;

        /// <summary>Variants to warm; 0 when the warmup is off.</summary>
        public int VariantCount { get; }

        /// <summary>Variants of the boot part (known after the first tick: it depends on the quality ladder's state).</summary>
        public int BootVariantCount => bootCount;

        /// <summary>Variants drawn or skipped so far.</summary>
        public int Warmed => next;

        /// <summary>Longest time the loading screen waits for the boot part (0 when it does not wait).</summary>
        public float MaxLoaderWaitSeconds { get; }

        /// <summary>
        /// A long frame would go unnoticed now: a quiet moment has lasted <see cref="ShaderWarmupConfig.quietSettleSeconds"/>.
        /// Always true without a <see cref="QuietMomentService"/> (tests). <c>FirstDrawPrewarmer</c> follows the same rule.
        /// </summary>
        public bool MayStallNow => quietMoments == null || (quietMoments.IsQuiet && quietMoments.QuietSeconds >= quietSettleSeconds);

        [Inject]
        public WebShaderWarmup(ShaderWarmupConfig config, QuietMomentService quietMoments, GraphicsQualityService ladder)
            : this(config, Application.platform == RuntimePlatform.WebGLPlayer, quietMoments,
                   ladder != null ? () => ladder.LiteEffectsMayFlipSoon : null)
        {
        }

        /// <summary>
        /// Tests pass <paramref name="enabledOnThisPlatform"/> to run the warmup outside the WebGL player; without
        /// <paramref name="quietMoments"/> the later part does not wait for a quiet moment.
        /// <paramref name="bothLadderStatesAtBoot"/> is asked on the first tick (after the ladder has started): true puts
        /// the ladder's other state into the boot part; without it that state waits for a quiet moment.
        /// </summary>
        public WebShaderWarmup(ShaderWarmupConfig config, bool enabledOnThisPlatform, QuietMomentService quietMoments = null,
                               Func<bool> bothLadderStatesAtBoot = null)
        {
            this.quietMoments = quietMoments;
            this.bothLadderStatesAtBoot = bothLadderStatesAtBoot;
            if (!enabledOnThisPlatform || config == null || !config.warmOnWeb || config.variants == null || config.variants.Length == 0) return;
            variants = config.variants;
            VariantCount = variants.Length;
            bootBudgetSeconds = Mathf.Max(0f, config.bootFrameBudgetMs) / 1000.0;
            quietBudgetSeconds = Mathf.Max(0f, config.quietFrameBudgetMs) / 1000.0;
            quietSettleSeconds = Mathf.Max(0f, config.quietSettleSeconds);
            MaxLoaderWaitSeconds = config.maxLoaderWaitSeconds;
            BootDone = false;
            IsDone = false;
        }

        public void Tick()
        {
            if (IsDone) return;
            if (prepared == null)
            {
                startedAt = Time.realtimeSinceStartupAsDouble;
                Prepare();
            }

            bool boot = next < bootCount;
            if (!boot && !MayStallNow) return;

            double budget = boot ? bootBudgetSeconds : quietBudgetSeconds;
            int end = boot ? bootCount : prepared.Length;
            double frameStart = Time.realtimeSinceStartupAsDouble;
            while (next < end)
            {
                int index = next++;
                if (prepared[index].Material == null) continue;
                Draw(ref prepared[index]);
                if (Time.realtimeSinceStartupAsDouble - frameStart >= budget) break;
            }
            if (!boot) laterDrawSeconds += Time.realtimeSinceStartupAsDouble - frameStart;

            if (!BootDone && next >= bootCount)
            {
                BootDone = true;
                BootSeconds = (float)(Time.realtimeSinceStartupAsDouble - startedAt);
                DevLog.Log($"[WebShaderWarmup] {bootCount} boot shader variants warmed in {BootSeconds:F2} s; " +
                           $"{prepared.Length - bootCount} left for quiet moments.");
            }
            if (next < prepared.Length) return;

            Release();
            IsDone = true;
            DevLog.Log($"[WebShaderWarmup] {VariantCount - bootCount} later shader variants warmed in quiet moments " +
                       $"({LaterSeconds * 1000f:F0} ms of draws).");
        }

        public void Dispose()
        {
            Release();
            BootDone = true;
            IsDone = true;
        }

        /// <summary>
        /// The boot part: variants not marked later and, unless <paramref name="bothLadderStates"/>, not of the quality
        /// ladder's other state. Then the later ones of the current state, then the other state's (needed only if the
        /// ladder steps).
        /// </summary>
        public static bool IsBootVariant(ShaderWarmupVariant variant, bool liteEffectsOn, bool bothLadderStates = false) =>
            variant != null && !variant.later && (bothLadderStates || !IsOtherLadderState(variant, liteEffectsOn));

        /// <summary>
        /// The variant sets the ladder's cheap-effects keyword differently from now. The keyword is global, so only the
        /// shaders that declare it care.
        /// </summary>
        public static bool IsOtherLadderState(ShaderWarmupVariant variant, bool liteEffectsOn)
        {
            if (variant == null || variant.shader == null) return false;
            if (!variant.shader.keywordSpace.FindKeyword(GraphicsQualityService.LiteEffectsKeyword).isValid) return false;
            bool lite = variant.keywords != null && Array.IndexOf(variant.keywords, GraphicsQualityService.LiteEffectsKeyword) >= 0;
            return lite != liteEffectsOn;
        }

        private void Prepare()
        {
            bool liteOn = Shader.IsKeywordEnabled(GraphicsQualityService.LiteEffectsKeyword);
            bool bothStates = bothLadderStatesAtBoot != null && bothLadderStatesAtBoot();
            var bootOrder = new List<ShaderWarmupVariant>(variants.Length);
            var laterOrder = new List<ShaderWarmupVariant>(variants.Length);
            var otherStateOrder = new List<ShaderWarmupVariant>(variants.Length);
            foreach (ShaderWarmupVariant variant in variants)
            {
                if (IsBootVariant(variant, liteOn, bothStates)) bootOrder.Add(variant);
                else if (IsOtherLadderState(variant, liteOn)) otherStateOrder.Add(variant);
                else laterOrder.Add(variant);
            }
            bootCount = bootOrder.Count;
            bootOrder.AddRange(laterOrder);
            bootOrder.AddRange(otherStateOrder);

            // One material per shader, keywords set per draw: fewer objects, and Unity allocates once on a material's
            // first instanced draw, not on every variant.
            var byShader = new Dictionary<Shader, Material>();
            prepared = new Prepared[bootOrder.Count];
            int maxGlobals = 0;
            for (int i = 0; i < bootOrder.Count; i++)
            {
                if (!TryPrepare(bootOrder[i], byShader, out prepared[i])) continue;
                maxGlobals = Mathf.Max(maxGlobals, prepared[i].Globals.Length);
            }
            materials = new Material[byShader.Count];
            byShader.Values.CopyTo(materials, 0);
            savedGlobals = new bool[maxGlobals];

            commands = new CommandBuffer { name = "WebShaderWarmup" };
            target = new RenderTexture(4, 4, 16) { name = "WebShaderWarmup" };
            target.Create();
            mesh = new Mesh { name = "WebShaderWarmup" };
            mesh.SetVertices(new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0.01f, 0f), new Vector3(0.01f, 0f, 0f) });
            mesh.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back });
            mesh.SetUVs(0, new[] { Vector2.zero, Vector2.up, Vector2.right });
            mesh.SetColors(new[] { Color.white, Color.white, Color.white });
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
        }

        /// <summary>
        /// Local keywords go on the shader's material, global-scope keywords (fog, shadows, the quality ladder's
        /// PROJECTB_FX_LITE…) are set to exactly the recorded state around the draw and restored after it; INSTANCING_ON
        /// comes from drawing instanced.
        /// </summary>
        private static bool TryPrepare(ShaderWarmupVariant variant, Dictionary<Shader, Material> byShader, out Prepared result)
        {
            result = default;
            if (variant == null || variant.shader == null || !variant.shader.isSupported) return false;

            if (!byShader.TryGetValue(variant.shader, out Material material))
            {
                material = new Material(variant.shader) { name = "WebShaderWarmup", hideFlags = HideFlags.HideAndDontSave, enableInstancing = true };
                byShader.Add(variant.shader, material);
            }
            int pass = FindPass(material, variant.pass);
            if (pass < 0) return false;

            string[] keywords = variant.keywords ?? Array.Empty<string>();
            LocalKeyword[] declared = variant.shader.keywordSpace.keywords;
            int globalCount = 0, localCount = 0;
            foreach (LocalKeyword keyword in declared)
            {
                if (keyword.name == INSTANCING_KEYWORD) continue;
                if (keyword.isOverridable) globalCount++;
                else localCount++;
            }
            var globals = new GlobalKeyword[globalCount];
            var globalOn = new bool[globalCount];
            var locals = new LocalKeyword[localCount];
            var localOn = new bool[localCount];
            int g = 0, l = 0;
            foreach (LocalKeyword keyword in declared)
            {
                if (keyword.name == INSTANCING_KEYWORD) continue;
                bool on = Array.IndexOf(keywords, keyword.name) >= 0;
                if (keyword.isOverridable)
                {
                    globals[g] = GlobalKeyword.Create(keyword.name);
                    globalOn[g++] = on;
                }
                else
                {
                    locals[l] = keyword;
                    localOn[l++] = on;
                }
            }

            result = new Prepared
            {
                Material = material, Pass = pass, Instanced = Array.IndexOf(keywords, INSTANCING_KEYWORD) >= 0,
                Locals = locals, LocalOn = localOn, Globals = globals, GlobalOn = globalOn
            };
            return true;
        }

        private static int FindPass(Material material, string pass)
        {
            if (string.IsNullOrEmpty(pass)) return -1;
            const string unnamed = "<Unnamed Pass ";
            if (pass.StartsWith(unnamed, StringComparison.Ordinal) && pass.EndsWith(">", StringComparison.Ordinal) &&
                int.TryParse(pass.Substring(unnamed.Length, pass.Length - unnamed.Length - 1), out int index))
            {
                return index < material.passCount ? index : -1;
            }
            return material.FindPass(pass);
        }

        private void Draw(ref Prepared variant)
        {
            for (int i = 0; i < variant.Locals.Length; i++) variant.Material.SetKeyword(variant.Locals[i], variant.LocalOn[i]);
            GlobalKeyword[] globals = variant.Globals;
            for (int i = 0; i < globals.Length; i++)
            {
                savedGlobals[i] = Shader.IsKeywordEnabled(globals[i]);
                Shader.SetKeyword(globals[i], variant.GlobalOn[i]);
            }

            commands.Clear();
            commands.SetRenderTarget(target);
            if (variant.Instanced) commands.DrawMeshInstanced(mesh, 0, variant.Material, variant.Pass, oneMatrix, 1);
            else commands.DrawMesh(mesh, Matrix4x4.identity, variant.Material, 0, variant.Pass);
            Graphics.ExecuteCommandBuffer(commands);

            for (int i = 0; i < globals.Length; i++) Shader.SetKeyword(globals[i], savedGlobals[i]);
        }

        private void Release()
        {
            if (materials != null)
            {
                foreach (Material material in materials)
                {
                    if (material != null) DestroyObject(material);
                }
            }
            materials = null;
            prepared = null;
            commands?.Release();
            commands = null;
            if (target != null) DestroyObject(target);
            target = null;
            if (mesh != null) DestroyObject(mesh);
            mesh = null;
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
