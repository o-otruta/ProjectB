using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Compiles the recorded Web shader variants (<see cref="ShaderWarmupConfig.variants"/>) while the tiny <c>Boot</c>
    /// scene sits behind the HTML loader: each variant is one off-screen draw of a tiny mesh with exactly its pass and
    /// keywords, a few per frame, so the browser compiles the program there instead of on the first puddle, pickup
    /// or quality step mid-run. Exact on purpose: a <see cref="ShaderVariantCollection"/> warms every pass of a pass
    /// type (measured on the tablet: 133 programs for 74 entries), a <see cref="GraphicsStateCollection"/> without
    /// recorded graphics states warms nothing. <c>BootRouter</c> loads the start scene once <see cref="IsDone"/> or the
    /// configured wait runs out; whatever is left keeps warming behind it. WebGL player only (other platforms warm up
    /// front in <see cref="GameplayShaderWarmup"/>). Resources are created on the first tick and released at the end;
    /// the per-frame work allocates nothing.
    /// </summary>
    public sealed class WebShaderWarmup : ITickable, IDisposable
    {
        private const string INSTANCING_KEYWORD = "INSTANCING_ON";

        private readonly ShaderWarmupVariant[] variants;
        private readonly int variantsPerFrame;
        private readonly Matrix4x4[] oneMatrix = { Matrix4x4.identity };

        private Prepared[] prepared;
        private Material[] materials;
        private bool[] savedGlobals;
        private CommandBuffer commands;
        private RenderTexture target;
        private Mesh mesh;
        private int next;
        private float startedAt = -1f;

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

        /// <summary>True when there is nothing (left) to warm. Decided at construction, so readers never race the first tick.</summary>
        public bool IsDone { get; private set; } = true;

        /// <summary>Real seconds the warmup took (until done), for the DEV log and measurements.</summary>
        public float Seconds { get; private set; }

        /// <summary>Variants to warm; 0 when the warmup is off.</summary>
        public int VariantCount { get; }

        /// <summary>Variants drawn so far.</summary>
        public int Warmed => next;

        /// <summary>Longest time the loader waits for the warmup (0 when it does not wait).</summary>
        public float MaxLoaderWaitSeconds { get; }

        [Inject]
        public WebShaderWarmup(ShaderWarmupConfig config) : this(config, Application.platform == RuntimePlatform.WebGLPlayer)
        {
        }

        /// <summary>Tests pass <paramref name="enabledOnThisPlatform"/> to run the warmup outside the WebGL player.</summary>
        public WebShaderWarmup(ShaderWarmupConfig config, bool enabledOnThisPlatform)
        {
            if (!enabledOnThisPlatform || config == null || !config.warmOnWeb || config.variants == null || config.variants.Length == 0) return;
            variants = config.variants;
            VariantCount = variants.Length;
            variantsPerFrame = Mathf.Max(1, config.variantsPerFrame);
            MaxLoaderWaitSeconds = config.maxLoaderWaitSeconds;
            IsDone = false;
        }

        public void Tick()
        {
            if (IsDone) return;
            if (prepared == null)
            {
                startedAt = Time.realtimeSinceStartup;
                Prepare();
            }

            for (int drawn = 0; drawn < variantsPerFrame && next < prepared.Length; next++)
            {
                if (prepared[next].Material == null) continue;
                Draw(ref prepared[next]);
                drawn++;
            }
            if (next < prepared.Length) return;

            Seconds = Time.realtimeSinceStartup - startedAt;
            Release();
            IsDone = true;
            ProjectB.Core.DevLog.Log($"[WebShaderWarmup] {VariantCount} shader variants warmed in {Seconds:F2} s.");
        }

        public void Dispose()
        {
            Release();
            IsDone = true;
        }

        private void Prepare()
        {
            // One material per shader, keywords set per draw: fewer objects, and Unity allocates once on a material's
            // first instanced draw, not on every variant.
            var byShader = new Dictionary<Shader, Material>();
            prepared = new Prepared[variants.Length];
            int maxGlobals = 0;
            for (int i = 0; i < variants.Length; i++)
            {
                if (!TryPrepare(variants[i], byShader, out prepared[i])) continue;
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
