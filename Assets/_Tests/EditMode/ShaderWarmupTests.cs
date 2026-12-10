using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.EditorScripts;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Web shader warmup: the variant list recorded on a device (tools/webcheck/shader_variants_web.txt) turns into the
    /// committed <see cref="ShaderWarmupConfig.variants"/> reproducibly, and <see cref="WebShaderWarmup"/> holds the Boot
    /// loader only while there is something to compile, leaves global keywords as it found them and does not allocate
    /// per frame.
    /// </summary>
    public class ShaderWarmupTests
    {
        private const string VOXEL_LIT = "ProjectB/VoxelLit";

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created) Object.DestroyImmediate(o);
            created.Clear();
        }

        [Test]
        public void ParseLog_ReadsUploadLines_SortsKeywords_DropsDuplicatesAndDevOnlyShaders()
        {
            const string log =
                "noise before\n" +
                "Uploaded shader variant to the GPU driver: ProjectB/VoxelLit (instance 0x166), pass: ForwardLit, stage: all, keywords _SHADOWS_SOFT _MAIN_LIGHT_SHADOWS, time: 1.3e+02 ms\n" +
                "Uploaded shader variant to the GPU driver: ProjectB/VoxelLit (instance 0x166), pass: ForwardLit, stage: all, keywords _MAIN_LIGHT_SHADOWS _SHADOWS_SOFT, time: 63 ms\n" +
                "Uploaded shader variant to the GPU driver: TextMeshPro/Mobile/Distance Field (instance 0x1B2), pass: <Unnamed Pass 0>, stage: all, keywords <no keywords>, time: 38 ms\n" +
                "Uploaded shader variant to the GPU driver: Hidden/Internal-GUITexture (instance 0x3E), pass: <Unnamed Pass 0>, stage: all, keywords <no keywords>, time: 26 ms\n";

            List<WebShaderWarmupBuilder.Entry> entries = WebShaderWarmupBuilder.ParseLog(log);

            Assert.AreEqual(2, entries.Count, "one entry per variant; the DEV menu's IMGUI shader is not listed");
            Assert.AreEqual("ProjectB/VoxelLit | ForwardLit | _MAIN_LIGHT_SHADOWS _SHADOWS_SOFT", entries[0].ToLine());
            Assert.AreEqual("TextMeshPro/Mobile/Distance Field | <Unnamed Pass 0> | ", entries[1].ToLine());
        }

        [Test]
        public void ListLine_RoundTrips()
        {
            var entry = new WebShaderWarmupBuilder.Entry(VOXEL_LIT, "ShadowCaster", new[] { "B_KEY", "A_KEY" });
            WebShaderWarmupBuilder.Entry parsed = WebShaderWarmupBuilder.ParseListLine(entry.ToLine());

            Assert.AreEqual(entry, parsed);
            CollectionAssert.AreEqual(new[] { "A_KEY", "B_KEY" }, parsed.Keywords);
            Assert.AreEqual(0, WebShaderWarmupBuilder.ParseListLine(VOXEL_LIT + " | DepthOnly | ").Keywords.Length);
        }

        [Test]
        public void HasPass_FindsNamedAndUnnamedPasses()
        {
            Shader voxelLit = Shader.Find(VOXEL_LIT);
            Shader tmp = Shader.Find("TextMeshPro/Mobile/Distance Field");
            Assert.NotNull(voxelLit);
            Assert.NotNull(tmp);

            Assert.IsTrue(WebShaderWarmupBuilder.HasPass(voxelLit, "ForwardLit"));
            Assert.IsTrue(WebShaderWarmupBuilder.HasPass(voxelLit, "ShadowCaster"));
            Assert.IsTrue(WebShaderWarmupBuilder.HasPass(tmp, "<Unnamed Pass 0>"));
            Assert.IsFalse(WebShaderWarmupBuilder.HasPass(tmp, "<Unnamed Pass 7>"));
            Assert.IsFalse(WebShaderWarmupBuilder.HasPass(voxelLit, "NoSuchPass"));
        }

        [Test]
        public void BuildVariants_KeepsResolvableLines_AndReportsStaleOnes()
        {
            var report = new WebShaderWarmupBuilder.Report();
            ShaderWarmupVariant[] variants = WebShaderWarmupBuilder.BuildVariants(new[]
            {
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR _MAIN_LIGHT_SHADOWS",
                VOXEL_LIT + " | ShadowCaster | INSTANCING_ON",
                VOXEL_LIT + " | ShadowCaster | PB_NOT_A_KEYWORD",
                "ProjectB/NoSuchShader | ForwardLit | ",
                VOXEL_LIT + " | NoSuchPass | ",
            }, report);

            Assert.AreEqual(5, report.Lines);
            Assert.AreEqual(2, report.Added, report.ToString());
            Assert.AreEqual(2, variants.Length);
            Assert.AreEqual("ForwardLit", variants[0].pass);
            CollectionAssert.AreEqual(new[] { "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS" }, variants[0].keywords);
            CollectionAssert.AreEqual(new[] { "ProjectB/NoSuchShader" }, report.MissingShaders);
            CollectionAssert.AreEqual(new[] { VOXEL_LIT + "/NoSuchPass" }, report.MissingPasses);
            CollectionAssert.AreEqual(new[] { VOXEL_LIT + " | ShadowCaster | PB_NOT_A_KEYWORD" }, report.InvalidVariants);
        }

        [Test]
        public void BuildVariants_WarmsTheQualityLadderKeywordInBothStates()
        {
            const string groundFx = "ProjectB/GroundFX | UniversalForward | ";
            const string surface = "ProjectB/ElementSurface | UniversalForward | ";
            var report = new WebShaderWarmupBuilder.Report();
            ShaderWarmupVariant[] variants = WebShaderWarmupBuilder.BuildVariants(new[]
            {
                groundFx + "FOG_LINEAR INSTANCING_ON PROJECTB_FX_LITE",
                surface + "FOG_LINEAR _KIND_FIRE",
                surface + "FOG_LINEAR PROJECTB_FX_LITE _KIND_ICE",
                surface + "FOG_LINEAR _KIND_ICE",
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR _MAIN_LIGHT_SHADOWS",
            }, report);

            var lines = new List<string>();
            foreach (ShaderWarmupVariant v in variants) lines.Add(v.shader.name + " | " + v.pass + " | " + string.Join(" ", v.keywords));
            Assert.AreEqual(5, report.Added, report.ToString());
            Assert.AreEqual(2, report.Twins, "recorded in one state only: the full GroundFX and the lite fire puddle");
            CollectionAssert.AreEqual(new[]
            {
                groundFx + "FOG_LINEAR INSTANCING_ON PROJECTB_FX_LITE",
                surface + "FOG_LINEAR _KIND_FIRE",
                surface + "FOG_LINEAR PROJECTB_FX_LITE _KIND_ICE",
                surface + "FOG_LINEAR _KIND_ICE",
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR _MAIN_LIGHT_SHADOWS",
                groundFx + "FOG_LINEAR INSTANCING_ON",
                surface + "FOG_LINEAR PROJECTB_FX_LITE _KIND_FIRE",
            }, lines, "recorded lines first, then each missing twin once; VoxelLit has no lite keyword");
        }

        [Test]
        public void CommittedConfig_MatchesTheRecordedList()
        {
            List<string> lines = WebShaderWarmupBuilder.ReadList();
            Assert.Greater(lines.Count, 0, WebShaderWarmupBuilder.LIST_PATH + " is empty: record it on a device (Docs/workflow.md).");

            var config = Resources.Load<ShaderWarmupConfig>(ShaderWarmupConfig.RESOURCE_PATH);
            Assert.NotNull(config, "ShaderWarmupConfig missing from Resources");
            Assert.IsTrue(config.warmOnWeb);
            Assert.IsFalse(config.logCompilesInDevelopmentBuilds, "compile logging is for recording sessions only");
            Assert.LessOrEqual(config.maxLoaderWaitSeconds, 8f, "CrazyGames allows 20 s from the click to gameplay");

            var report = new WebShaderWarmupBuilder.Report();
            ShaderWarmupVariant[] expected = WebShaderWarmupBuilder.BuildVariants(lines, report);

            Assert.IsEmpty(report.MissingShaders, "the list names shaders the project no longer has: re-record it");
            Assert.IsEmpty(report.MissingPasses, "the list names passes the shaders no longer have: re-record it");
            Assert.IsEmpty(report.InvalidVariants, "shader keywords changed since the list was recorded: re-record it");
            const string stale = "the config is stale: run ProjectB/Rendering/Rebuild Web Shader Warmup";
            Assert.AreEqual(expected.Length, config.variants.Length, stale);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.AreEqual(expected[i].shader, config.variants[i].shader, stale);
                Assert.AreEqual(expected[i].pass, config.variants[i].pass, stale);
                CollectionAssert.AreEqual(expected[i].keywords, config.variants[i].keywords, stale);
            }
        }

        [Test]
        public void Service_OffThePlayer_OrWithoutVariants_DoesNotHoldTheLoader()
        {
            ShaderWarmupConfig config = NewConfig(Variant("ForwardLit"));

            var offPlatform = new WebShaderWarmup(config, enabledOnThisPlatform: false);
            offPlatform.Tick();
            Assert.IsTrue(offPlatform.IsDone);
            Assert.AreEqual(0f, offPlatform.MaxLoaderWaitSeconds);

            Assert.IsTrue(new WebShaderWarmup(NewConfig(), true).IsDone);
            Assert.IsTrue(new WebShaderWarmup(null, true).IsDone);

            config.warmOnWeb = false;
            Assert.IsTrue(new WebShaderWarmup(config, true).IsDone);
        }

        [Test]
        public void Service_IsPendingFromConstruction_AndDrawsAFewVariantsPerFrame()
        {
            ShaderWarmupConfig config = NewConfig(
                Variant("ForwardLit", "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS"),
                Variant("ShadowCaster", "INSTANCING_ON"),
                Variant("NoSuchPass"),
                Variant("DepthOnly"));
            config.maxLoaderWaitSeconds = 3.5f;
            config.variantsPerFrame = 2;

            var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true);
            Assert.IsFalse(warmup.IsDone, "BootRouter reads IsDone before the first tick");
            Assert.AreEqual(3.5f, warmup.MaxLoaderWaitSeconds);
            Assert.AreEqual(4, warmup.VariantCount);

            warmup.Tick();
            Assert.IsFalse(warmup.IsDone);
            Assert.AreEqual(2, warmup.Warmed);
            warmup.Tick();
            Assert.IsTrue(warmup.IsDone, "a pass the shader lacks is skipped, not waited for");
        }

        [Test]
        public void Service_RestoresGlobalKeywords()
        {
            GlobalKeyword fog = GlobalKeyword.Create("FOG_LINEAR");
            GlobalKeyword shadows = GlobalKeyword.Create("_MAIN_LIGHT_SHADOWS");
            bool fogBefore = Shader.IsKeywordEnabled(fog);
            bool shadowsBefore = Shader.IsKeywordEnabled(shadows);
            try
            {
                Shader.SetKeyword(fog, true);
                Shader.SetKeyword(shadows, false);
                var warmup = new WebShaderWarmup(NewConfig(
                    Variant("ForwardLit", "_MAIN_LIGHT_SHADOWS"),
                    Variant("ForwardLit", "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS")), true);
                warmup.Tick();
                warmup.Tick();

                Assert.IsTrue(warmup.IsDone);
                Assert.IsTrue(Shader.IsKeywordEnabled(fog), "the warmup left FOG_LINEAR off");
                Assert.IsFalse(Shader.IsKeywordEnabled(shadows), "the warmup left _MAIN_LIGHT_SHADOWS on");
            }
            finally
            {
                Shader.SetKeyword(fog, fogBefore);
                Shader.SetKeyword(shadows, shadowsBefore);
            }
        }

        [Test]
        public void Service_Tick_DoesNotAllocate()
        {
            ShaderWarmupConfig config = NewConfig(
                Variant("ForwardLit", "FOG_LINEAR"),
                Variant("ShadowCaster", "INSTANCING_ON"),
                Variant("ForwardLit", "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS"),
                Variant("ForwardLit", "FOG_LINEAR", "INSTANCING_ON"),
                Variant("ShadowCaster"));
            config.variantsPerFrame = 1;
            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder unavailable");

            // The editor compiles shaders asynchronously (and allocates for it); the player compiles synchronously.
            // Synchronous compiles plus a first pass keep the measured pass to the warmup's own code.
            bool asyncCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            try
            {
                var compile = new WebShaderWarmup(config, enabledOnThisPlatform: true);
                for (int i = 0; i < 10 && !compile.IsDone; i++) compile.Tick();

                var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true);
                warmup.Tick(); // creates the material, mesh and target once
                warmup.Tick(); // Unity allocates once on a material's first instanced draw (engine side, not the warmup)

                GcAllocs.Begin();
                warmup.Tick(); // keywords switched on the shared material
                warmup.Tick(); // another instanced variant of the same material
                int allocations = GcAllocs.End();
                Assert.IsFalse(warmup.IsDone);
                Assert.AreEqual(0, allocations, "a warmup frame allocates");

                warmup.Tick(); // finishes, releases and logs once; later ticks return before any work
                Assert.IsTrue(warmup.IsDone);
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = asyncCompilation;
            }
        }

        private static ShaderWarmupVariant Variant(string pass, params string[] keywords)
        {
            return new ShaderWarmupVariant { shader = Shader.Find(VOXEL_LIT), pass = pass, keywords = keywords };
        }

        private ShaderWarmupConfig NewConfig(params ShaderWarmupVariant[] variants)
        {
            ShaderWarmupConfig config = Track(ScriptableObject.CreateInstance<ShaderWarmupConfig>());
            config.variants = variants;
            return config;
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
