using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Data.Platform;
using ProjectB.EditorScripts;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Web shader warmup: the variant list recorded on a device (tools/webcheck/shader_variants_web.txt) turns into the
    /// committed <see cref="ShaderWarmupConfig.variants"/> reproducibly (later marks included), and
    /// <see cref="WebShaderWarmup"/> holds the loading screen only while the boot part has something to compile, spends a
    /// frame budget per frame, leaves the later part and the quality ladder's other state to quiet moments (unless the
    /// ladder may cross into that state in the first seconds), leaves global keywords as it found them and does not
    /// allocate per frame.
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
            Assert.IsFalse(parsed.Later);
            Assert.AreEqual(0, WebShaderWarmupBuilder.ParseListLine(VOXEL_LIT + " | DepthOnly | ").Keywords.Length);

            var later = new WebShaderWarmupBuilder.Entry(VOXEL_LIT, "ForwardLit", new[] { "FOG_LINEAR" }, later: true);
            Assert.AreEqual(VOXEL_LIT + " | ForwardLit | FOG_LINEAR | later", later.ToLine());
            WebShaderWarmupBuilder.Entry parsedLater = WebShaderWarmupBuilder.ParseListLine(later.ToLine());
            Assert.AreEqual(later, parsedLater);
            Assert.IsTrue(parsedLater.Later);
            Assert.AreEqual(VOXEL_LIT + " | ForwardLit | FOG_LINEAR", parsedLater.Key, "the mark is not part of the variant");
            Assert.IsTrue(WebShaderWarmupBuilder.ParseListLine("TextMeshPro/Sprite | Default | | later").Later);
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
        public void BuildVariants_CarriesTheLaterMark_ToTwinsToo_AndDropsADuplicateVariant()
        {
            const string surface = "ProjectB/ElementSurface | UniversalForward | ";
            var report = new WebShaderWarmupBuilder.Report();
            ShaderWarmupVariant[] variants = WebShaderWarmupBuilder.BuildVariants(new[]
            {
                surface + "FOG_LINEAR PROJECTB_FX_LITE _KIND_FIRE | later",
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR _MAIN_LIGHT_SHADOWS",
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR _MAIN_LIGHT_SHADOWS | later",
            }, report);

            Assert.AreEqual(2, report.Added, report.ToString());
            Assert.AreEqual(1, report.Twins);
            Assert.AreEqual(2, report.Later, "the lite fire puddle and its full twin");
            Assert.AreEqual(3, variants.Length);
            Assert.IsTrue(variants[0].later);
            Assert.IsFalse(variants[1].later, "the first line of a variant wins");
            Assert.IsTrue(variants[2].later, "a twin waits like the variant it comes from");
            CollectionAssert.DoesNotContain(variants[2].keywords, GraphicsQualityService.LiteEffectsKeyword);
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
            Assert.That(config.bootFrameBudgetMs, Is.InRange(16f, 100f), "keep the loading screen moving");
            Assert.That(config.quietFrameBudgetMs, Is.InRange(4f, 50f), "a quiet moment still animates its UI");
            Assert.That(config.quietSettleSeconds, Is.InRange(0.2f, 2f), "let the LevelUp cards open first, but not miss short pauses");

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
                Assert.AreEqual(expected[i].later, config.variants[i].later, stale);
            }
            Assert.Greater(report.Later, 0, "puddles, auras and rare content wait for a quiet moment (21.17)");
            Assert.Less(report.Later, expected.Length, "the first seconds still need their variants behind the loading screen");
        }

        [Test]
        public void CommittedList_KeepsWhatTheFirstSecondsDraw_BehindTheLoadingScreen()
        {
            var bootKeys = new HashSet<string>();
            foreach (string line in WebShaderWarmupBuilder.ReadList())
            {
                WebShaderWarmupBuilder.Entry e = WebShaderWarmupBuilder.ParseListLine(line);
                if (!e.Later) bootKeys.Add(e.Key);
            }
            // Recorded on the S10 in the first 30 s of a first run (Builds/webcheck/rec2117): enemies' blob shadows, hit
            // particles, XP crystals and coins. A barrel can blow up at once, so the shockwave stays too.
            string[] firstSeconds =
            {
                "ProjectB/EnemyBlobShadow | <Unnamed Pass 0> | INSTANCING_ON",
                "Universal Render Pipeline/Particles/Unlit | ForwardLit | FOG_LINEAR INSTANCING_ON _SURFACE_TYPE_TRANSPARENT",
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR INSTANCING_ON _EMISSION _MAIN_LIGHT_SHADOWS _PICKUP_MOTION",
                VOXEL_LIT + " | ForwardLit | FOG_LINEAR INSTANCING_ON _MAIN_LIGHT_SHADOWS _PICKUP_MOTION",
                "Hidden/ProjectB/ExplosionShockwave | ExplosionShockwave | ",
            };
            foreach (string key in firstSeconds) CollectionAssert.Contains(bootKeys, key, "must not wait for a quiet moment");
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
        public void Service_IsPendingFromConstruction_AndDrawsAtLeastOneVariantPerFrame()
        {
            ShaderWarmupConfig config = NewConfig(
                Variant("ForwardLit", "FOG_LINEAR", "_MAIN_LIGHT_SHADOWS"),
                Variant("ShadowCaster", "INSTANCING_ON"),
                Variant("NoSuchPass"),
                Variant("DepthOnly"));
            config.maxLoaderWaitSeconds = 3.5f;
            config.bootFrameBudgetMs = 0f;

            var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true);
            Assert.IsFalse(warmup.BootDone, "BootRouter reads BootDone before the first tick");
            Assert.IsFalse(warmup.IsDone);
            Assert.AreEqual(0f, warmup.BootProgress);
            Assert.AreEqual(3.5f, warmup.MaxLoaderWaitSeconds);
            Assert.AreEqual(4, warmup.VariantCount);

            warmup.Tick();
            Assert.AreEqual(1, warmup.Warmed, "a spent budget still draws one variant");
            Assert.AreEqual(4, warmup.BootVariantCount);
            Assert.AreEqual(0.25f, warmup.BootProgress, 1e-5f);
            warmup.Tick();
            Assert.AreEqual(2, warmup.Warmed);
            Assert.IsFalse(warmup.BootDone);
            warmup.Tick();
            Assert.IsTrue(warmup.BootDone, "a pass the shader lacks is skipped, not waited for");
            Assert.IsTrue(warmup.IsDone);
            Assert.AreEqual(1f, warmup.BootProgress);
        }

        [Test]
        public void Service_DrawsUntilTheFrameBudgetIsSpent()
        {
            ShaderWarmupConfig config = NewConfig(
                Variant("ForwardLit", "FOG_LINEAR"),
                Variant("ShadowCaster"),
                Variant("DepthOnly"));
            config.bootFrameBudgetMs = 100000f;

            var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true);
            warmup.Tick();
            Assert.IsTrue(warmup.IsDone, "an unspent budget keeps drawing in the same frame");
        }

        [Test]
        public void Service_LaterVariants_WaitForAQuietMomentThatHasSettled()
        {
            ShaderWarmupVariant later1 = Variant("ShadowCaster");
            ShaderWarmupVariant later2 = Variant("DepthOnly");
            later1.later = true;
            later2.later = true;
            ShaderWarmupConfig config = NewConfig(later1, Variant("ForwardLit", "FOG_LINEAR"), later2);
            config.bootFrameBudgetMs = 100000f;
            config.quietFrameBudgetMs = 100000f;
            config.quietSettleSeconds = 0f;

            var quiet = new QuietMomentService();
            var source = new FakeQuietSource();
            quiet.Add(source);
            var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true, quiet);

            quiet.Tick();
            warmup.Tick();
            Assert.IsTrue(warmup.BootDone, "the loading screen does not wait for later variants");
            Assert.AreEqual(1, warmup.BootVariantCount);
            Assert.IsFalse(warmup.IsDone);
            Assert.IsFalse(warmup.MayStallNow);

            quiet.Tick();
            warmup.Tick();
            Assert.AreEqual(1, warmup.Warmed, "nothing drawn while the game is not quiet");

            source.Quiet = true;
            quiet.Tick();
            Assert.IsTrue(warmup.MayStallNow);
            warmup.Tick();
            Assert.IsTrue(warmup.IsDone);

            config.quietSettleSeconds = 1000f;
            var settling = new WebShaderWarmup(config, enabledOnThisPlatform: true, quiet);
            settling.Tick();
            settling.Tick();
            Assert.IsTrue(settling.BootDone);
            Assert.IsFalse(settling.MayStallNow, "a quiet moment that has just begun lets its opening animation play");
            Assert.IsFalse(settling.IsDone);
            settling.Dispose();
        }

        [Test]
        public void Service_LeavesTheQualityLadderOtherStateForLater()
        {
            Shader groundFx = Shader.Find("ProjectB/GroundFX");
            Assert.NotNull(groundFx);
            var full = new ShaderWarmupVariant { shader = groundFx, pass = "UniversalForward", keywords = new[] { "FOG_LINEAR" } };
            var lite = new ShaderWarmupVariant
            {
                shader = groundFx, pass = "UniversalForward", keywords = new[] { "FOG_LINEAR", GraphicsQualityService.LiteEffectsKeyword }
            };
            ShaderWarmupVariant voxel = Variant("ForwardLit", "FOG_LINEAR");

            Assert.IsTrue(WebShaderWarmup.IsBootVariant(full, liteEffectsOn: false));
            Assert.IsFalse(WebShaderWarmup.IsBootVariant(lite, liteEffectsOn: false), "a top-level device warms lite later");
            Assert.IsTrue(WebShaderWarmup.IsBootVariant(lite, liteEffectsOn: true));
            Assert.IsFalse(WebShaderWarmup.IsBootVariant(full, liteEffectsOn: true), "a weak device warms the full look later");
            Assert.IsTrue(WebShaderWarmup.IsBootVariant(voxel, liteEffectsOn: true), "VoxelLit has no ladder keyword");
            voxel.later = true;
            Assert.IsFalse(WebShaderWarmup.IsBootVariant(voxel, liteEffectsOn: false));

            GlobalKeyword liteKeyword = GlobalKeyword.Create(GraphicsQualityService.LiteEffectsKeyword);
            bool liteBefore = Shader.IsKeywordEnabled(liteKeyword);
            try
            {
                Shader.SetKeyword(liteKeyword, false);
                ShaderWarmupConfig config = NewConfig(lite, full);
                config.bootFrameBudgetMs = 100000f;
                var quiet = new QuietMomentService();
                var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true, quiet);
                warmup.Tick();
                Assert.AreEqual(1, warmup.BootVariantCount, "only the state the device starts in");
                Assert.IsTrue(warmup.BootDone);
                Assert.IsFalse(warmup.IsDone);
                warmup.Dispose();
            }
            finally
            {
                Shader.SetKeyword(liteKeyword, liteBefore);
            }
        }

        [Test]
        public void Service_WarmsBothLadderStatesAtBoot_WhenTheLadderMayFlipSoon()
        {
            Shader groundFx = Shader.Find("ProjectB/GroundFX");
            Assert.NotNull(groundFx);
            var full = new ShaderWarmupVariant { shader = groundFx, pass = "UniversalForward", keywords = new[] { "FOG_LINEAR" } };
            var lite = new ShaderWarmupVariant
            {
                shader = groundFx, pass = "UniversalForward", keywords = new[] { "FOG_LINEAR", GraphicsQualityService.LiteEffectsKeyword }
            };
            var liteLater = new ShaderWarmupVariant
            {
                shader = groundFx, pass = "UniversalForward", later = true,
                keywords = new[] { "FOG_LINEAR", "INSTANCING_ON", GraphicsQualityService.LiteEffectsKeyword }
            };
            Assert.IsTrue(WebShaderWarmup.IsBootVariant(lite, liteEffectsOn: false, bothLadderStates: true));
            Assert.IsFalse(WebShaderWarmup.IsBootVariant(liteLater, liteEffectsOn: false, bothLadderStates: true),
                "a later variant stays later in both states");

            GlobalKeyword liteKeyword = GlobalKeyword.Create(GraphicsQualityService.LiteEffectsKeyword);
            bool liteBefore = Shader.IsKeywordEnabled(liteKeyword);
            try
            {
                Shader.SetKeyword(liteKeyword, false);
                ShaderWarmupConfig config = NewConfig(lite, full, liteLater);
                config.bootFrameBudgetMs = 100000f;
                var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true, new QuietMomentService(), () => true);
                warmup.Tick();
                Assert.AreEqual(2, warmup.BootVariantCount, "a first visit warms the cheap effects it is about to step into");
                Assert.IsTrue(warmup.BootDone);
                Assert.IsFalse(warmup.IsDone, "the later variant waits for a quiet moment");
                warmup.Dispose();
            }
            finally
            {
                Shader.SetKeyword(liteKeyword, liteBefore);
            }
        }

        [Test]
        public void Ladder_LiteEffectsMayFlip_OnAFirstVisitOrNextToTheBoundary()
        {
            GraphicsQualityConfig config = GraphicsQualityConfig.CreateRuntimeDefault();
            try
            {
                int first = -1;
                for (int i = 0; i < config.LevelCount; i++)
                {
                    if (!config.GetLevel(i).liteEffects) continue;
                    first = i;
                    break;
                }
                Assert.Greater(first, 0, "the default ladder starts without the cheap effects and switches them on lower down");
                Assert.Less(first, config.LevelCount - 1);

                Assert.IsTrue(GraphicsQualityService.LiteEffectsMayFlip(config, 0, startLevelSaved: false),
                    "a first visit calibrates from level 0 and may drop into the cheap effects");
                Assert.IsTrue(GraphicsQualityService.LiteEffectsMayFlip(config, first - 1, startLevelSaved: true));
                Assert.IsTrue(GraphicsQualityService.LiteEffectsMayFlip(config, first, startLevelSaved: true));
                Assert.IsFalse(GraphicsQualityService.LiteEffectsMayFlip(config, config.LevelCount - 1, startLevelSaved: true),
                    "a saved bottom level stays in the cheap effects");
                if (first >= 2)
                    Assert.IsFalse(GraphicsQualityService.LiteEffectsMayFlip(config, 0, startLevelSaved: true),
                        "a saved top level two steps away from the boundary stays out of them");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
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
                Variant("DepthOnly"),
                Variant("ShadowCaster"));
            config.bootFrameBudgetMs = 0f;
            config.quietFrameBudgetMs = 0f;
            config.quietSettleSeconds = 0f;
            config.variants[5].later = true;
            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder unavailable");
            var quiet = new QuietMomentService();
            var source = new FakeQuietSource { Quiet = true };
            quiet.Add(source);

            // The editor compiles shaders asynchronously (and allocates for it); the player compiles synchronously.
            // Synchronous compiles plus a first pass keep the measured pass to the warmup's own code.
            bool asyncCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            try
            {
                quiet.Tick();
                var compile = new WebShaderWarmup(config, enabledOnThisPlatform: true, quiet);
                for (int i = 0; i < 10 && !compile.IsDone; i++) compile.Tick();

                var warmup = new WebShaderWarmup(config, enabledOnThisPlatform: true, quiet);
                warmup.Tick(); // creates the material, mesh and target once
                warmup.Tick(); // Unity allocates once on a material's first instanced draw (engine side, not the warmup)

                GcAllocs.Begin();
                warmup.Tick(); // keywords switched on the shared material
                warmup.Tick(); // another instanced variant of the same material
                int allocations = GcAllocs.End();
                Assert.IsFalse(warmup.BootDone);
                Assert.AreEqual(0, allocations, "a warmup frame allocates");

                warmup.Tick(); // the boot part ends and logs once
                Assert.IsTrue(warmup.BootDone);
                Assert.IsFalse(warmup.IsDone);

                source.Quiet = false;
                quiet.Tick();
                GcAllocs.Begin();
                warmup.Tick(); // waits: no quiet moment
                source.Quiet = true;
                quiet.Tick();
                int laterAllocations = GcAllocs.End();
                Assert.AreEqual(0, laterAllocations, "waiting for a quiet moment allocates");

                warmup.Tick(); // the later variant; finishes, releases and logs once
                Assert.IsTrue(warmup.IsDone);
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = asyncCompilation;
            }
        }

        private sealed class FakeQuietSource : IQuietMomentSource
        {
            public bool Quiet;
            public bool IsQuiet => Quiet;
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
