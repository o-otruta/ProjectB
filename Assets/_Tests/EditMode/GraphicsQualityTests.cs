using NUnit.Framework;
using ProjectB.Data.Platform;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Adaptive graphics quality for weak GPUs: the calibration verdicts and step checks, the ladder as it lands on
    /// devices with different pixel ratios, hit-stops versus pauses, the start level of a scene and the floor copy.
    /// </summary>
    public sealed class GraphicsQualityTests
    {
        private GraphicsQualityConfig config;

        [SetUp]
        public void SetUp()
        {
            config = GraphicsQualityConfig.CreateRuntimeDefault();
            config.targetFps = 30f;
            config.slowFactor = 1.05f;
            config.gpuBoundFactor = 1.15f;
            config.windowSeconds = 1f;
            config.settleSeconds = 0f;
            config.minFrames = 10;
            config.maxStepsPerDecision = 4;
            config.minStepGain = 0.07f;
            config.retryAfterSlowdown = 1.2f;
            config.pauseResetSeconds = 0.5f;
            config.startWindowSeconds = 30f;
            config.upHeadroomRefreshes = 1f;
            config.sceneChangeCpu = 0.25f;
        }

        [TearDown]
        public void TearDown()
        {
            if (config != null) Object.DestroyImmediate(config);
            LocalLightService.LightCap = LocalLightService.MaxLights;
            ProjectB.Arena.ArenaDecorationRenderer.GrassShare = 1f;
            Shader.DisableKeyword(GraphicsQualityService.LiteEffectsKeyword);
        }

        private static CalibrationVerdict Feed(GraphicsTierCalibrator calibrator, GraphicsQualityConfig config,
            float intervalMs, float cpuMs, int frames, out int steps)
        {
            steps = 0;
            CalibrationVerdict verdict = CalibrationVerdict.Sampling;
            for (int i = 0; i < frames && verdict == CalibrationVerdict.Sampling; i++)
                verdict = calibrator.AddFrame(intervalMs, cpuMs, config, out steps);
            return verdict;
        }

        [Test]
        public void Calibrator_FramesAtTarget_KeepTheLevel()
        {
            var calibrator = new GraphicsTierCalibrator();
            Assert.AreEqual(CalibrationVerdict.FastEnough, Feed(calibrator, config, 34f, 20f, 200, out int steps));
            Assert.AreEqual(0, steps);
        }

        [Test]
        public void Calibrator_SlowCpuBoundFrames_DoNotStepDown()
        {
            var calibrator = new GraphicsTierCalibrator();
            // The CPU work fills the interval: fewer pixels would not make the frame shorter.
            Assert.AreEqual(CalibrationVerdict.CpuBound, Feed(calibrator, config, 45f, 42f, 200, out int steps));
            Assert.AreEqual(0, steps);
        }

        [Test]
        public void Calibrator_SlowGpuBoundFrames_StepDownMoreTheSlowerTheyAre()
        {
            var calibrator = new GraphicsTierCalibrator();
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 40f, 15f, 200, out int small));
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 55f, 15f, 200, out int medium));
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 300f, 15f, 200, out int huge));
            Assert.AreEqual(1, small);
            Assert.Greater(medium, small);
            Assert.AreEqual(config.maxStepsPerDecision, huge, "one decision never skips more than the configured levels");
        }

        [Test]
        public void Calibrator_CpuSlowerThanTarget_AimsAtWhatTheCpuAllows()
        {
            var calibrator = new GraphicsTierCalibrator();
            // GPU-bound at 75 ms, but the CPU alone needs 45 ms: two steps towards ~47 ms, not four towards 33 ms.
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 75f, 45f, 200, out int steps));
            Assert.AreEqual(2, steps);
        }

        [Test]
        public void Calibrator_SettleTimeAndWindow_GateTheDecision()
        {
            config.settleSeconds = 1f;
            config.windowSeconds = 2f;
            var calibrator = new GraphicsTierCalibrator();
            calibrator.Reset(config.settleSeconds);
            // 60 ms frames: about 17 settle (1 s), then about 34 fill the 2 s window.
            Assert.AreEqual(CalibrationVerdict.Sampling, Feed(calibrator, config, 60f, 10f, 40, out _));
            CalibrationVerdict verdict = Feed(calibrator, config, 60f, 10f, 20, out int steps);
            Assert.AreEqual(CalibrationVerdict.StepDown, verdict);
            Assert.Greater(steps, 0);
        }

        [Test]
        public void Calibrator_FarTooSlowFrames_DecideBeforeTheWindowIsFull()
        {
            config.windowSeconds = 3f;
            config.minFrames = 15;
            var calibrator = new GraphicsTierCalibrator();
            // A 5 fps start on a weak GPU is what a new player sees: it must not last a whole 3 s window.
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 200f, 20f, 8, out int steps));
            Assert.AreEqual(config.maxStepsPerDecision, steps);
        }

        [Test]
        public void Calibrator_VsyncRoundedCpuBoundFrames_AreNotTakenForGpuBound()
        {
            var calibrator = new GraphicsTierCalibrator();
            // A 90 Hz screen: frames start every 11.1 ms, so 31 ms of work plus the browser's share lands on 44.4 ms.
            calibrator.ObserveInterval(11.1f);
            Assert.AreEqual(11.11f, calibrator.RefreshMs, 0.01f);
            Assert.AreEqual(CalibrationVerdict.CpuBound, Feed(calibrator, config, 44.4f, 31f, 200, out _));
            // Two more refreshes past the work is the GPU.
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 66.6f, 31f, 200, out _));
        }

        [Test]
        public void Calibrator_RefreshEstimate_StaysWithinRealDisplayRates()
        {
            var calibrator = new GraphicsTierCalibrator();
            Assert.AreEqual(16.67f, calibrator.RefreshMs, 0.01f, "until frames say otherwise it assumes 60 Hz");
            calibrator.ObserveInterval(2f);
            Assert.AreEqual(16.67f, calibrator.RefreshMs, 0.01f, "a double callback is not a refresh");
            calibrator.ObserveInterval(5f);
            Assert.AreEqual(6.9f, calibrator.RefreshMs, 1e-4f, "never shorter than 144 Hz");
        }

        [Test]
        public void Calibrator_RefreshEstimate_IgnoresALateFrameFollowedByAnEarlyOne()
        {
            // The tablet's 90 Hz screen read as 8 ms (shortest frame): one frame came late and the next early.
            var calibrator = new GraphicsTierCalibrator();
            for (int i = 0; i < 200; i++)
            {
                float jitter = (i % 5 - 2) * 0.3f;
                calibrator.ObserveInterval(i % 50 == 10 ? 14.2f : i % 50 == 11 ? 8.0f : 11.11f + jitter);
            }
            Assert.AreEqual(11.11f, calibrator.RefreshMs, 0.01f);
        }

        [Test]
        public void Calibrator_RefreshEstimate_ReadsThePeriodFromSlowVsyncFrames()
        {
            // A 90 Hz screen and a game near 30 fps: frames of three and four refreshes only, never one.
            var ninety = new GraphicsTierCalibrator();
            for (int i = 0; i < 120; i++) ninety.ObserveInterval(i % 3 == 0 ? 44.44f : 33.33f);
            Assert.AreEqual(11.11f, ninety.RefreshMs, 0.01f);

            // A 60 Hz screen: 16.7 and 33.3 ms frames also fit 120 Hz; the longer period is the cautious answer.
            var sixty = new GraphicsTierCalibrator();
            for (int i = 0; i < 120; i++) sixty.ObserveInterval(i % 2 == 0 ? 16.67f : 33.33f);
            Assert.AreEqual(16.67f, sixty.RefreshMs, 0.01f);

            var hundredTwenty = new GraphicsTierCalibrator();
            for (int i = 0; i < 120; i++) hundredTwenty.ObserveInterval(i % 2 == 0 ? 25f : 33.33f);
            Assert.AreEqual(8.33f, hundredTwenty.RefreshMs, 0.01f);
        }

        [Test]
        public void Calibrator_RefreshEstimate_WithoutVsync_FallsBackToTheShortFrames()
        {
            // A variable-refresh screen: intervals fit no rate, so their low end (clamped to 144..60 Hz) stands in.
            var calibrator = new GraphicsTierCalibrator();
            for (int i = 0; i < 200; i++) calibrator.ObserveInterval(9.3f + (i * 7 % 23) * 0.37f);
            Assert.Greater(calibrator.RefreshMs, 9f);
            Assert.Less(calibrator.RefreshMs, 11.5f);
        }

        [Test]
        public void Calibrator_StepThatDrawsFewerPixelsButDoesNotHelp_IsUndone()
        {
            var calibrator = new GraphicsTierCalibrator();
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 100f, 20f, 200, out _));
            calibrator.BeginStepCheck(fewerPixels: true);
            calibrator.Reset(0f);
            Assert.IsTrue(calibrator.StepCheckPending);
            Assert.AreEqual(100f, calibrator.StepCheckBaselineMs, 1e-4f);
            Assert.AreEqual(CalibrationVerdict.Revert, Feed(calibrator, config, 97f, 20f, 200, out int steps));
            Assert.AreEqual(0, steps);
            Assert.IsFalse(calibrator.StepCheckPending);
        }

        [Test]
        public void Calibrator_StepThatShortensTheFrame_IsKept_AndTheLadderGoesOn()
        {
            var calibrator = new GraphicsTierCalibrator();
            Feed(calibrator, config, 100f, 20f, 200, out _);
            calibrator.BeginStepCheck(fewerPixels: true);
            calibrator.Reset(0f);
            // 100 -> 60 ms paid off; still slow and GPU-bound, so the next step follows at once.
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 60f, 20f, 200, out int steps));
            Assert.Greater(steps, 0);
            Assert.IsFalse(calibrator.StepCheckPending);
        }

        [Test]
        public void Calibrator_CheaperEffectsWithoutGain_AreKept()
        {
            var calibrator = new GraphicsTierCalibrator();
            Feed(calibrator, config, 100f, 20f, 200, out _);
            // Cheaper puddles gain nothing while no puddle is on screen: no reason to undo them.
            calibrator.BeginStepCheck(fewerPixels: false);
            calibrator.Reset(0f);
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 99f, 20f, 200, out _));
        }

        [Test]
        public void Calibrator_StepCheckAcrossASceneChange_KeepsTheStep()
        {
            var calibrator = new GraphicsTierCalibrator();
            calibrator.ObserveInterval(11.1f);
            Assert.AreEqual(CalibrationVerdict.StepDown, Feed(calibrator, config, 43f, 14f, 200, out _));
            calibrator.BeginStepCheck(fewerPixels: true);
            // A crowd arrives together with the step: the frame stays as long, but the CPU work shows another scene.
            CalibrationVerdict verdict = Feed(calibrator, config, 45f, 24f, 200, out _);
            Assert.AreNotEqual(CalibrationVerdict.Revert, verdict);
            Assert.AreEqual(CalibrationVerdict.StepDown, verdict, "the heavier scene is still GPU-bound: the ladder goes on");
        }

        [Test]
        public void Calibrator_RareHitches_DoNotStepDown()
        {
            config.windowSeconds = 3f;
            var calibrator = new GraphicsTierCalibrator();
            CalibrationVerdict verdict = CalibrationVerdict.Sampling;
            for (int i = 0; i < 400 && verdict == CalibrationVerdict.Sampling; i++)
            {
                // A shader compile or a GC pause now and then (2 of ~80 frames) must not drag a 30 fps game down a level.
                float interval = i % 40 == 39 ? 400f : 33.3f;
                verdict = calibrator.AddFrame(interval, 20f, config, out _);
            }
            Assert.AreEqual(CalibrationVerdict.FastEnough, verdict);
            Assert.AreEqual(33.3f, calibrator.LastFrameMs, 0.05f, "the hitches are left out of the frame");
        }

        [Test]
        public void Calibrator_VsyncSplitFrames_CountAtTheRateThePlayerSees()
        {
            // A 90 Hz screen and a GPU just over the budget: every fourth frame misses its refresh and lasts 44.4 ms.
            // The median says 33.3 ms (30 fps); the player sees 27.7 fps.
            var calibrator = new GraphicsTierCalibrator();
            calibrator.ObserveInterval(11.1f);
            CalibrationVerdict verdict = CalibrationVerdict.Sampling;
            int steps = 0;
            for (int i = 0; i < 400 && verdict == CalibrationVerdict.Sampling; i++)
                verdict = calibrator.AddFrame(i % 4 == 3 ? 44.4f : 33.3f, 15f, config, out steps);
            Assert.AreEqual(CalibrationVerdict.StepDown, verdict);
            Assert.AreEqual(1, steps);
            Assert.Greater(calibrator.LastFrameMs, 35f);

            // Only a frame in twenty misses: 29.5 fps, within the target.
            var fine = new GraphicsTierCalibrator();
            fine.ObserveInterval(11.1f);
            verdict = CalibrationVerdict.Sampling;
            for (int i = 0; i < 400 && verdict == CalibrationVerdict.Sampling; i++)
                verdict = fine.AddFrame(i % 20 == 19 ? 44.4f : 33.3f, 15f, config, out _);
            Assert.AreEqual(CalibrationVerdict.FastEnough, verdict);
        }

        [Test]
        public void Calibrator_StepThatBringsTheFramesToTheTarget_IsKept_ThoughVsyncCapsTheGain()
        {
            var calibrator = new GraphicsTierCalibrator();
            calibrator.ObserveInterval(11.1f);
            CalibrationVerdict verdict = CalibrationVerdict.Sampling;
            for (int i = 0; i < 400 && verdict == CalibrationVerdict.Sampling; i++)
                verdict = calibrator.AddFrame(i % 4 == 3 ? 44.4f : 33.3f, 15f, config, out _);
            Assert.AreEqual(CalibrationVerdict.StepDown, verdict);
            float before = calibrator.LastFrameMs;
            calibrator.BeginStepCheck(fewerPixels: true);
            calibrator.Reset(0f);
            // Every frame makes its refresh now: 33.3 ms is as short as a 30 fps frame gets, under the 7% gain.
            Assert.Greater(33.3f, before * (1f - config.minStepGain));
            Assert.AreEqual(CalibrationVerdict.FastEnough, Feed(calibrator, config, 33.3f, 15f, 400, out _));
        }

        [Test]
        public void Median_HandlesOddAndEvenCounts()
        {
            Assert.AreEqual(2f, GraphicsTierCalibrator.Median(new[] { 3f, 1f, 2f }, 3));
            Assert.AreEqual(2.5f, GraphicsTierCalibrator.Median(new[] { 4f, 1f, 3f, 2f }, 4));
            Assert.AreEqual(0f, GraphicsTierCalibrator.Median(new float[4], 0));
        }

        [Test]
        public void TrimmedMean_LeavesOutTheLargestShare()
        {
            var values = new float[40];
            for (int i = 0; i < values.Length; i++) values[i] = i < 38 ? 10f : 1000f;
            Assert.AreEqual(10f, GraphicsTierCalibrator.TrimmedMean(values, 40, 0.05f), 1e-4f, "2 of 40 left out");
            Assert.AreEqual(4f, GraphicsTierCalibrator.TrimmedMean(new[] { 3f, 5f, 4f }, 3, 0.05f), 1e-4f,
                "5% of 3 rounds down to none");
            Assert.AreEqual(1f, GraphicsTierCalibrator.TrimmedMean(new[] { 9f, 1f }, 2, 1f), 1e-4f, "at least one value stays");
            Assert.AreEqual(0f, GraphicsTierCalibrator.TrimmedMean(new float[4], 0, 0.05f));
        }

        [Test]
        public void DefaultLadder_StartsFullAndOnlyGetsCheaper()
        {
            AssertLadderOnlyGetsCheaper(GraphicsQualityConfig.DefaultLevels());
        }

        private static long TimeManagerStepCount()
        {
            var settings = new UnityEditor.SerializedObject(
                UnityEditor.AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset")[0]);
            return settings.FindProperty("Fixed Timestep.m_Count").longValue;
        }

        private static void AssertLadderOnlyGetsCheaper(GraphicsLevel[] levels)
        {
            Assert.GreaterOrEqual(levels.Length, 8);
            Assert.AreEqual(FloorDetail.Full, levels[0].floor);
            Assert.GreaterOrEqual(levels[0].renderDensity, 2f, "level 0 draws the 3D at the canvas resolution up to ratio 2");
            Assert.AreEqual(LocalLightService.MaxLights, levels[0].lightCap);
            Assert.IsFalse(levels[0].liteEffects);
            for (int i = 1; i < levels.Length; i++)
            {
                GraphicsLevel a = levels[i - 1];
                GraphicsLevel b = levels[i];
                Assert.GreaterOrEqual((int)b.floor, (int)a.floor, $"level {i} floor");
                Assert.LessOrEqual(b.renderDensity, a.renderDensity, $"level {i} render density");
                Assert.LessOrEqual(b.lightCap, a.lightCap, $"level {i} light cap");
                Assert.IsTrue(b.liteEffects || !a.liteEffects, $"level {i} brings back the full effects");
                // 0 is the project's fixed timestep: once a level slows physics down, the cheaper ones never speed it up.
                if (a.physicsHz > 0)
                    Assert.That(b.physicsHz, Is.InRange(1, a.physicsHz), $"level {i} physics rate");
                Assert.IsTrue(b.noShadows || !a.noShadows, $"level {i} brings the shadows back");
                Assert.GreaterOrEqual(b.grassThinning, a.grassThinning, $"level {i} brings grass back");
                Assert.IsTrue(b.floor != a.floor || b.renderDensity < a.renderDensity || b.lightCap < a.lightCap ||
                              b.liteEffects != a.liteEffects || b.physicsHz != a.physicsHz || b.noShadows != a.noShadows ||
                              b.grassThinning > a.grassThinning,
                    $"level {i} saves nothing");
            }
        }

        [Test]
        public void Ladder_3DDensity_NeverGoesBelowTheAuthorsFloor()
        {
            Assert.AreEqual(0.75f, config.minRenderDensity, 1e-4f, "the author's floor (09.12.2026), in 3D pixels per CSS pixel");
            foreach (float loader in new[] { 0f, 0.75f, 1f, 1.5f, 2f, 2.625f, 3f })
            {
                for (int i = 0; i < config.LevelCount; i++)
                {
                    GraphicsLevelState state = config.Resolve(i, loader);
                    // A canvas below ratio 0.75 already draws the 3D at its full resolution.
                    float floor = Mathf.Min(0.75f, state.PixelRatio);
                    Assert.GreaterOrEqual(state.PixelRatio * state.RenderScale, floor - 1e-4f, $"loader {loader}, level {i}");
                }
            }
            Assert.AreEqual(0.5f, config.Resolve(config.LevelCount - 1, 1.5f).RenderScale, 1e-4f,
                "the weak tablet (ratio 1.5) bottoms out at render scale 0.5: the 3D of ratio 1 at scale 0.75");
            // A density below the floor draws at the floor (an edited asset cannot blur the 3D further).
            config.levels = new[] { new GraphicsLevel(FloorDetail.Grooves, 0.4f, 4, true) };
            Assert.AreEqual(0.75f, config.Resolve(0, 1f).RenderScale, 1e-4f);
            Assert.AreEqual(0.5f, config.Resolve(0, 1.5f).RenderScale, 1e-4f);
        }

        [Test]
        public void Ladder_ThinsGrass_OnlyOnTheBottomLevel()
        {
            // 22.3g4 (task 51): grass costs about 1 ms on the tablet at level 6; only the bottom level, which already
            // drops the sun shadows, gives up half of it.
            int bottom = config.LevelCount - 1;
            for (int i = 0; i < bottom; i++)
                Assert.AreEqual(1f, config.Resolve(i, 1.5f).GrassShare, 1e-4f, $"level {i} draws all the grass");
            Assert.AreEqual(0.5f, config.Resolve(bottom, 1.5f).GrassShare, 1e-4f);
            Assert.IsFalse(config.Resolve(bottom, 1.5f).SameAs(new GraphicsLevelState(FloorDetail.Baked, 1.5f, 0.5f, 4,
                true, 30, shadows: false)), "the grass share is part of a level's settings");

            var service = new GraphicsQualityService(config);
            try
            {
                service.SetLevel(bottom, persist: false);
                Assert.AreEqual(0.5f, ProjectB.Arena.ArenaDecorationRenderer.GrassShare, 1e-4f);
                service.SetLevel(0, persist: false);
                Assert.AreEqual(1f, ProjectB.Arena.ArenaDecorationRenderer.GrassShare, 1e-4f);
                service.SetLevel(bottom, persist: false);
            }
            finally
            {
                service.Dispose();
            }
            Assert.AreEqual(1f, ProjectB.Arena.ArenaDecorationRenderer.GrassShare, 1e-4f, "Dispose draws all the grass again");
        }

        [Test]
        public void GrassShare_DropsWholeInstancesOfGrassOnly()
        {
            Assert.AreEqual(10, ProjectB.Arena.ArenaDecorationRenderer.DrawnCount(ProjectB.Arena.ArenaDecorationRenderer.KindPrimary, 10, 1f));
            Assert.AreEqual(5, ProjectB.Arena.ArenaDecorationRenderer.DrawnCount(ProjectB.Arena.ArenaDecorationRenderer.KindPrimary, 10, 0.5f));
            Assert.AreEqual(2, ProjectB.Arena.ArenaDecorationRenderer.DrawnCount(ProjectB.Arena.ArenaDecorationRenderer.KindSeam, 3, 0.5f),
                "rounds to the nearest instance");
            Assert.AreEqual(0, ProjectB.Arena.ArenaDecorationRenderer.DrawnCount(ProjectB.Arena.ArenaDecorationRenderer.KindEdge, 4, 0f));
            Assert.AreEqual(7, ProjectB.Arena.ArenaDecorationRenderer.DrawnCount(ProjectB.Arena.ArenaDecorationRenderer.KindProp, 7, 0.2f),
                "small props stay whole: glows and roots are painted under them");
        }

        [Test]
        public void Ladder_KeepsTheProjectPhysicsRate_OnEveryLevel()
        {
            // Author's decision 15.12.2026: physics steps 30 times a second everywhere (the project's fixed timestep).
            Assert.AreEqual(1f / 30f, Time.fixedDeltaTime, 1e-6f, "the project's fixed timestep");
            for (int i = 0; i < config.LevelCount; i++)
                Assert.AreEqual(0, config.GetLevel(i).physicsHz, $"level {i} keeps the project's rate");
            Assert.IsFalse(config.Resolve(6, 1f).SameAs(new GraphicsLevelState(FloorDetail.Baked, 1f, 0.85f, 6, true, 20)),
                "the physics rate is part of a level's settings");
        }

        [Test]
        public void Service_PhysicsRate_FollowsTheLevel_AndDisposeRestoresIt()
        {
            float projectStep = Time.fixedDeltaTime;
            long projectCount = TimeManagerStepCount();
            // The default ladder keeps the project's rate everywhere: a level that slows physics down is the asset's choice.
            GraphicsLevel slow = config.GetLevel(config.LevelCount - 1);
            slow.physicsHz = 20;
            config.levels[config.LevelCount - 1] = slow;
            var service = new GraphicsQualityService(config);
            try
            {
                service.SetLevel(2, persist: false);
                Assert.AreEqual(projectStep, Time.fixedDeltaTime, 1e-6f, "levels without a rate keep the project's timestep");
                service.SetLevel(service.LevelCount - 1, persist: false);
                Assert.AreEqual(1f / 20f, Time.fixedDeltaTime, 1e-6f);
                Assert.AreEqual(20f, GraphicsQualityService.PhysicsRate, 1e-3f);
                service.SetLevel(0, persist: false);
                Assert.AreEqual(projectStep, Time.fixedDeltaTime, 1e-6f, "a better level brings the project's timestep back");
                service.SetLevel(service.LevelCount - 1, persist: false);
            }
            finally
            {
                service.Dispose();
            }
            Assert.AreEqual(projectStep, Time.fixedDeltaTime, 1e-6f, "Dispose restores the TimeManager setting");
            Assert.AreEqual(projectCount, TimeManagerStepCount(), "the stored fraction is exactly the one before (the Editor saves it)");
            // Writing the read float back would shift the stored fraction by one count each time (and the Editor saves it).
            Assert.AreEqual(1f / 50f, GraphicsQualityService.WholeRateStep(2822398f / 141120000f));
            Assert.AreEqual(1f / 50f, GraphicsQualityService.WholeRateStep(2822399f / 141120000f));
            Assert.AreEqual(0.0173f, GraphicsQualityService.WholeRateStep(0.0173f), "an odd step stays as it is");
        }

        [Test]
        public void Ladder_DropsTheShadowsOnlyAtTheBottom()
        {
            int last = config.LevelCount - 1;
            for (int i = 0; i < last; i++)
            {
                Assert.IsFalse(config.GetLevel(i).noShadows, $"level {i} keeps the shadows");
                Assert.IsTrue(config.Resolve(i, 1.5f).Shadows);
            }
            Assert.IsTrue(config.GetLevel(last).noShadows, "the bottom level drops them");
            Assert.IsFalse(config.Resolve(last, 1.5f).Shadows);
            Assert.IsFalse(config.Resolve(last, 1.5f).SameAs(config.Resolve(last - 1, 1.5f)));
        }

        [Test]
        public void Ladder_CpuBoundFrames_StepOnlyToALevelThatSavesCpuAndKeepsThePixels()
        {
            int last = config.LevelCount - 1;
            foreach (float ratio in new[] { 0f, 1f, 1.5f, 2f })
            {
                for (int level = 0; level <= last; level++)
                {
                    int target = config.CpuStepDown(level, ratio);
                    if (target == level) continue;
                    Assert.AreEqual(config.StepDown(level, 1, ratio), target, $"ratio {ratio}: level {level} steps one visible level");
                    GraphicsLevelState from = config.Resolve(level, ratio);
                    GraphicsLevelState to = config.Resolve(target, ratio);
                    Assert.IsFalse(to.HasFewerPixelsThan(from), $"ratio {ratio}: level {level} keeps the pixels");
                    Assert.IsTrue(to.SavesCpuOver(from), $"ratio {ratio}: level {level} saves main-thread work");
                }
                // The 3D is at its floor on the two bottom levels: the CPU step drops the shadows there.
                Assert.AreEqual(last, config.CpuStepDown(last - 1, ratio), $"ratio {ratio}");
                Assert.AreEqual(last, config.CpuStepDown(last, ratio), "the bottom stays");
                // The top of the ladder takes the same main-thread work on every level the CPU could step to.
                Assert.AreEqual(0, config.CpuStepDown(0, ratio), $"ratio {ratio}: the top holds");
            }
            // A step that lowers the 3D is the GPU's to take, not the CPU's.
            int slower = 0;
            while (config.GetLevel(slower).renderDensity >= 1f) slower++;
            Assert.AreEqual(slower - 1, config.CpuStepDown(slower - 1, 1.5f));

            GraphicsLevelState shadows = new GraphicsLevelState(FloorDetail.Baked, 1f, 1f, 8, true, 30);
            GraphicsLevelState none = new GraphicsLevelState(FloorDetail.Baked, 1f, 1f, 8, true, 30, shadows: false);
            Assert.IsTrue(none.SavesCpuOver(shadows));
            Assert.IsFalse(shadows.SavesCpuOver(none));
            Assert.IsTrue(new GraphicsLevelState(FloorDetail.Baked, 1f, 1f, 8, true, 20).SavesCpuOver(
                new GraphicsLevelState(FloorDetail.Baked, 1f, 1f, 8, true, 0)), "20 Hz under the project's 30");
            Assert.IsFalse(new GraphicsLevelState(FloorDetail.Baked, 1f, 1f, 4, true, 30).SavesCpuOver(shadows),
                "fewer lights are GPU work");
        }

        [Test]
        public void Service_CpuBoundFramesAtTheFloorOfThe3D_DropTheShadows_AndDisposeRestoresThem()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) Assert.Ignore("no URP asset in this quality level");
            float distanceBefore = asset.shadowDistance;
            float scaleBefore = asset.renderScale;
            Assert.Greater(distanceBefore, 0f, "the project draws sun shadows");
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                int last = service.LevelCount - 1;
                service.SetLevel(last - 1, persist: false);
                Assert.AreEqual(distanceBefore, asset.shadowDistance, 1e-4f);
                // 45 ms with 42 ms of main-thread work: fewer pixels would not help, no shadows does.
                for (int i = 0; i < 40 && service.Level == last - 1; i++) service.HandleFrame(45f, 42f, running: true);
                Assert.AreEqual(CalibrationVerdict.CpuBound, service.LastVerdict);
                Assert.AreEqual(last, service.Level);
                Assert.IsFalse(service.CurrentState.Shadows);
                Assert.AreEqual(0f, asset.shadowDistance, "no shadow casters culled or drawn");
                // Not undone although it draws the same pixels and the frame stays slow.
                for (int i = 0; i < 80; i++) service.HandleFrame(45f, 42f, running: true);
                Assert.AreEqual(last, service.Level);

                service.SetLevel(0, persist: false);
                Assert.AreEqual(distanceBefore, asset.shadowDistance, 1e-4f, "a better level draws them again");
                // At the top a CPU-bound frame holds: the next level takes the same main-thread work.
                for (int i = 0; i < 80; i++) service.HandleFrame(45f, 42f, running: true);
                Assert.AreEqual(0, service.Level);
                service.SetLevel(last, persist: false);
                Assert.AreEqual(0f, asset.shadowDistance);
            }
            finally
            {
                service.Dispose();
            }
            Assert.AreEqual(distanceBefore, asset.shadowDistance, 1e-6f, "Dispose restores the shared URP asset");
            Assert.AreEqual(scaleBefore, asset.renderScale, 1e-6f);
        }

        [Test]
        public void Ladder_CanvasKeepsTheLoadersPixelRatio_AtEveryLevel()
        {
            foreach (float loader in new[] { 0.75f, 1f, 1.5f, 2f, 2.625f, 3f })
            {
                // Only the 3D resolution steps down: the UI keeps the browser's sharpness (author's decision 09.12.2026).
                float canvas = Mathf.Min(loader, config.maxPixelRatio);
                for (int i = 0; i < config.LevelCount; i++)
                {
                    GraphicsLevelState state = config.Resolve(i, loader);
                    Assert.AreEqual(canvas, state.PixelRatio, 1e-4f, $"loader {loader}, level {i}");
                    Assert.That(state.RenderScale, Is.InRange(Mathf.Min(1f, config.minRenderDensity / canvas) - 1e-4f, 1f));
                }
            }
            // Other platforms have no canvas pixel ratio: everything is relative to the native framebuffer.
            Assert.AreEqual(1f, config.Resolve(0, 0f).PixelRatio);
            Assert.AreEqual(2f, config.Resolve(0, 2.625f).PixelRatio, 1e-4f, "CrazyGames gives an S10 2.625; level 0 draws at 2");
        }

        [Test]
        public void Ladder_StepUp_LandsWhereSteppingDownWould()
        {
            foreach (float loader in new[] { 0f, 1f, 1.5f, 2f, 2.625f })
            {
                // The levels this device can tell apart, top down.
                var visible = new System.Collections.Generic.List<int> { 0 };
                while (!config.IsBottom(visible[visible.Count - 1], loader))
                    visible.Add(config.StepDown(visible[visible.Count - 1], 1, loader));
                for (int i = 1; i < visible.Count; i++)
                    Assert.AreEqual(visible[i - 1], config.StepUp(visible[i], loader), $"loader {loader}: up from level {visible[i]}");
                Assert.AreEqual(0, config.StepUp(0, loader), "the top has nothing above it");
            }
        }

        [Test]
        public void Ladder_SkipsLevelsThatDrawTheSamePictureOnThisDevice()
        {
            const int lite = 2;
            Assert.IsTrue(config.GetLevel(lite).liteEffects);
            Assert.IsFalse(config.GetLevel(lite - 1).liteEffects);

            // On every screen the baked floor comes next: the same 3D, a cheaper floor.
            int baked = lite + 1;
            Assert.AreEqual(FloorDetail.Baked, config.GetLevel(baked).floor);
            foreach (float ratio in new[] { 1f, 1.5f, 2f })
                Assert.AreEqual(baked, config.StepDown(lite, 1, ratio), $"ratio {ratio}");
            Assert.AreEqual(1f, config.Resolve(baked, 1.5f).RenderScale, 1e-4f, "density 1.5 is the tablet's canvas");

            // Pixel ratio 1 (most desktops): the density steps above 1 change nothing there.
            int next1 = config.StepDown(baked, 1, 1f);
            Assert.Less(config.Resolve(next1, 1f).RenderScale, 1f, "the next visible step on a ratio-1 screen lowers the 3D");
            for (int i = baked + 1; i < next1; i++)
                Assert.IsTrue(config.Resolve(i, 1f).SameAs(config.Resolve(baked, 1f)), $"level {i} was skipped but differs");

            // Pixel ratio 1.5 (the weak tablet): density 1.5 is the canvas already; 1.25 is the first smaller 3D.
            int next15 = config.StepDown(baked, 1, 1.5f);
            GraphicsLevelState s15 = config.Resolve(next15, 1.5f);
            Assert.AreEqual(1.5f, s15.PixelRatio, 1e-4f);
            Assert.AreEqual(1.25f / 1.5f, s15.RenderScale, 1e-3f);
            GraphicsLevelState density1 = config.Resolve(config.StepDown(next15, 1, 1.5f), 1.5f);
            Assert.AreEqual(1.5f, density1.PixelRatio, 1e-4f, "the canvas keeps the loader's ratio");
            Assert.AreEqual(1f / 1.5f, density1.RenderScale, 1e-3f, "then one 3D pixel per CSS pixel");
            Assert.IsTrue(density1.HasFewerPixelsThan(s15));

            // Pixel ratio 2: every density step is visible.
            Assert.AreEqual(lite + 1, config.StepDown(lite, 1, 2f));
            Assert.AreEqual(0.75f, config.Resolve(lite + 1, 2f).RenderScale, 1e-4f);

            int last = config.LevelCount - 1;
            Assert.IsTrue(config.IsBottom(last, 1.5f));
            Assert.AreEqual(last, config.StepDown(last, 3, 1.5f));
            Assert.IsFalse(config.IsBottom(0, 1f));
        }

        [Test]
        public void Service_HitStopsKeepTheWindow_APauseRestartsIt()
        {
            config.windowSeconds = 1f;
            config.minFrames = 10;
            config.settleSeconds = 0f;
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                // 50 ms GPU-bound frames, a 4-frame hit-stop after every fifth: the 1 s window still fills.
                for (int i = 0; i < 24; i++)
                {
                    service.HandleFrame(50f, 10f, running: true);
                    if (i % 5 == 4)
                        for (int h = 0; h < 4; h++) service.HandleFrame(50f, 10f, running: false);
                }
                Assert.Greater(service.Level, 0, "hit-stops must not restart the window in a busy fight");
            }
            finally
            {
                service.Dispose();
            }

            var paused = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                for (int i = 0; i < 12; i++) paused.HandleFrame(50f, 10f, running: true);
                // A one-second stop (pause menu, LevelUp): the frames after it start a new window.
                for (int i = 0; i < 20; i++) paused.HandleFrame(50f, 10f, running: false);
                for (int i = 0; i < 12; i++) paused.HandleFrame(50f, 10f, running: true);
                Assert.AreEqual(0, paused.Level);
            }
            finally
            {
                paused.Dispose();
            }
        }

        [Test]
        public void Service_HiddenOrThrottledPage_DoesNotStepDown()
        {
            // A background tab gets a frame every 0.5–6 s; on a Galaxy S10 the ladder went 0 → 4 → 8 that way, and the
            // hidden tab still reported itself visible and focused (a debugger was attached), so long frames count as a stop.
            float max = config.maxFrameMs;
            Assert.IsFalse(GraphicsQualityService.CountsForCalibration(1f, true, pageHidden: true, 33f, max));
            Assert.IsFalse(GraphicsQualityService.CountsForCalibration(1f, focused: false, false, 33f, max));
            Assert.IsFalse(GraphicsQualityService.CountsForCalibration(0f, true, false, 33f, max));
            Assert.IsFalse(GraphicsQualityService.CountsForCalibration(1f, true, false, 1010f, max), "throttled frame");
            Assert.IsTrue(GraphicsQualityService.CountsForCalibration(1f, true, false, 33f, max));
            Assert.IsTrue(GraphicsQualityService.CountsForCalibration(1f, true, false, 120f, max), "a slow real frame counts");

            config.windowSeconds = 1f;
            config.minFrames = 5;
            config.settleSeconds = 0f;
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                for (int i = 0; i < 30; i++)
                    service.HandleFrame(1010f, 30f, GraphicsQualityService.CountsForCalibration(1f, true, false, 1010f, max));
                Assert.AreEqual(0, service.Level, "throttled background-tab frames must not move the ladder");
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_TouchWithoutAMovingFinger_StepsDownOnlyBelowTheIdleTarget()
        {
            // Backlog task 57: with no finger moving, Android keeps Chrome on the little cores (28 fps on every level of
            // the tablet), so those frames must not walk the ladder down; a menu at 10 fps on a weak GPU still must.
            Assert.IsTrue(TouchIdleFrames.IsIdle(ProjectB.Core.InputMode.Touch, 10.0, 9.5, 0.25f));
            Assert.IsFalse(TouchIdleFrames.IsIdle(ProjectB.Core.InputMode.Touch, 10.0, 9.9, 0.25f), "finger moving");
            Assert.IsFalse(TouchIdleFrames.IsIdle(ProjectB.Core.InputMode.KeyboardMouse, 10.0, double.NegativeInfinity,
                0.25f), "keyboard and mouse players are never idle here");
            Assert.IsFalse(TouchIdleFrames.IsIdle(ProjectB.Core.InputMode.Touch, 10.0, 0.0, 0f), "0 turns the filter off");

            config.windowSeconds = 1f;
            config.minFrames = 5;
            config.settleSeconds = 0f;
            config.touchIdleTargetFps = 20f;
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                // 36 ms frames: too slow for 30 fps, fine for the idle target.
                for (int i = 0; i < 60; i++) service.HandleFrame(36f, 10f, running: true, touchIdle: true);
                Assert.AreEqual(0, service.Level, "28 fps without a moving finger");

                // The same frames under a moving finger step down.
                for (int i = 0; i < 60 && service.Level == 0; i++) service.HandleFrame(36f, 10f, running: true);
                int active = service.Level;
                Assert.Greater(active, 0, "28 fps under a moving finger");

                // 100 ms idle frames (a weak GPU at a heavy level) still step down.
                for (int i = 0; i < 60 && service.Level == active; i++)
                    service.HandleFrame(100f, 10f, running: true, touchIdle: true);
                Assert.Greater(service.Level, active, "10 fps without a finger");
            }
            finally
            {
                service.Dispose();
            }

            var up = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                int last = up.LevelCount - 1;
                up.SetLevel(last, persist: true);
                up.BeginScene(run: true);
                // Idle frames far under the target never claim headroom for a step up.
                for (int i = 0; i < 300; i++) up.HandleFrame(15f, 5f, running: true, touchIdle: true);
                Assert.AreEqual(last, up.Level);
            }
            finally
            {
                up.Dispose();
            }
        }

        [Test]
        public void Service_StepWithFewerPixelsThatDoesNotHelp_IsUndone_AndHeld()
        {
            config.windowSeconds = 1f;
            config.minFrames = 10;
            config.settleSeconds = 0f;
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                // From the baked floor every step down draws fewer pixels (the steps above make effects or the floor
                // cheaper, and those are never undone).
                int start = FirstLevelWith(config, FloorDetail.Baked);
                service.SetLevel(start, persist: false);
                // GPU-bound by the numbers (60 ms against 20 ms of work), but the frame does not care about pixels.
                for (int i = 0; i < 40 && service.Level == start; i++) service.HandleFrame(60f, 20f, running: true);
                int stepped = service.Level;
                Assert.Greater(stepped, start);
                Assert.IsTrue(service.CurrentState.HasFewerPixelsThan(config.Resolve(start, service.LoaderPixelRatio)));
                for (int i = 0; i < 80 && service.Level == stepped; i++) service.HandleFrame(60f, 20f, running: true);
                Assert.Less(service.Level, stepped, "a step that did not shorten the frame is undone");
                int held = service.Level;
                Assert.AreEqual(held, service.HoldLevel);
                Assert.AreEqual(60f, service.HoldMs, 1e-3f);

                // The same frames: the ladder stays put.
                for (int i = 0; i < 80; i++) service.HandleFrame(60f, 20f, running: true);
                Assert.AreEqual(held, service.Level);
                // Clearly heavier frames: it tries again.
                for (int i = 0; i < 40 && service.Level == held; i++) service.HandleFrame(80f, 20f, running: true);
                Assert.Greater(service.Level, held);
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_StepsInTheOpening_SetTheStartLevel()
        {
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                for (int i = 0; i < 40 && service.Level == 0; i++) service.HandleFrame(60f, 10f, running: true);
                int stepped = service.Level;
                Assert.Greater(stepped, 0);
                Assert.IsTrue(service.InStartWindow);
                Assert.AreEqual(stepped, service.StartLevel, "a step in the opening of a scene is where the next scenes start");
                // The step shortened the frame: kept.
                for (int i = 0; i < 60; i++) service.HandleFrame(34f, 10f, running: true);
                Assert.AreEqual(stepped, service.Level);

                service.BeginScene(run: true);
                Assert.AreEqual(stepped, service.Level);
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_StepsLaterInAScene_LastUntilTheNextScene()
        {
            config.startWindowSeconds = 2f;
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                // A light opening at the target: nothing to change.
                for (int i = 0; i < 100; i++) service.HandleFrame(30f, 10f, running: true);
                Assert.AreEqual(0, service.Level);
                Assert.IsFalse(service.InStartWindow);

                // A crowd later in the scene: steps down, the start level stays.
                for (int i = 0; i < 40 && service.Level == 0; i++) service.HandleFrame(60f, 10f, running: true);
                Assert.Greater(service.Level, 0);
                Assert.AreEqual(0, service.StartLevel, "a heavy fight must not blur the next run");

                service.BeginScene(run: true);
                Assert.AreEqual(0, service.Level, "the next scene starts at the start level again");
                Assert.AreEqual(0f, service.SceneSeconds);
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_OpeningWithHeadroom_StepsUpOnce_AndTheStartLevelFollows()
        {
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                int last = service.LevelCount - 1;
                service.SetLevel(last, persist: true);
                service.BeginScene(run: true);
                Assert.AreEqual(last, service.StartLevel);

                // Frames far under the target (a level saved after a slow start or a busy moment).
                for (int i = 0; i < 200 && service.Level == last; i++) service.HandleFrame(15f, 5f, running: true);
                int up = service.Level;
                Assert.AreEqual(config.StepUp(last, 0f), up);
                Assert.AreEqual(last, service.StartLevel, "a step up becomes the start level only once frames confirm it");

                for (int i = 0; i < 300; i++) service.HandleFrame(15f, 5f, running: true);
                Assert.AreEqual(up, service.Level, "one step up per scene");
                Assert.AreEqual(up, service.StartLevel);

                // The next scene may climb one more.
                service.BeginScene(run: true);
                Assert.AreEqual(up, service.Level);
                for (int i = 0; i < 200 && service.Level == up; i++) service.HandleFrame(15f, 5f, running: true);
                Assert.AreEqual(config.StepUp(up, 0f), service.Level);
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_StepUpThatIsTooSlow_GoesBack_AndIsNotTriedAgain()
        {
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                int last = service.LevelCount - 1;
                service.SetLevel(last, persist: true);
                service.BeginScene(run: true);
                for (int i = 0; i < 200 && service.Level == last; i++) service.HandleFrame(15f, 5f, running: true);
                int up = service.Level;
                Assert.Less(up, last);

                // The better picture is too much for this GPU: straight back, the start level stays where it was.
                for (int i = 0; i < 200 && service.Level == up; i++) service.HandleFrame(60f, 5f, running: true);
                Assert.AreEqual(last, service.Level, "back to the level the step started from");
                Assert.AreEqual(last, service.StartLevel);
                Assert.AreEqual(up, service.FailedUpLevel);

                // No second try, in this scene or the next ones, even with fast frames again.
                for (int i = 0; i < 300; i++) service.HandleFrame(15f, 5f, running: true);
                Assert.AreEqual(last, service.Level);
                service.BeginScene(run: true);
                for (int i = 0; i < 300; i++) service.HandleFrame(15f, 5f, running: true);
                Assert.AreEqual(last, service.Level, "the failed level is remembered across scenes");
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_StepsUpWithOneRefreshOfHeadroom_OnA90HzScreen()
        {
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                int last = service.LevelCount - 1;
                service.SetLevel(last, persist: true);
                service.BeginScene(run: true);
                // 30 fps target on 90 Hz: 33.3 ms frames have no refresh to spare, no step up.
                for (int i = 0; i < 300; i++) service.HandleFrame(i % 10 == 0 ? 11.11f : 33.33f, 10f, running: true);
                Assert.AreEqual(last, service.Level);
                Assert.AreEqual(11.11f, service.RefreshMs, 0.01f);

                // 22.2 ms frames leave one refresh: a step up (the old 60 % bound, 20 ms, never allowed it).
                service.BeginScene(run: true);
                for (int i = 0; i < 300 && service.Level == last; i++) service.HandleFrame(22.22f, 10f, running: true);
                Assert.AreEqual(config.StepUp(last, 0f), service.Level);
                Assert.IsTrue(service.HasHeadroomForStepUp(22.22f));
                Assert.IsFalse(service.HasHeadroomForStepUp(33.33f));
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_ColdStartDrop_ClimbsBackToTheOpeningLevel_AndNoFurther()
        {
            config.startWindowSeconds = 60f;
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                const int opening = 2;
                service.SetLevel(opening, persist: true);
                service.BeginScene(run: true);

                // A first visit: the GPU process compiles shaders, a few frames a second, the ladder drops far.
                for (int i = 0; i < 100 && service.Level == opening; i++) service.HandleFrame(160f, 20f, running: true);
                int dropped = service.Level;
                Assert.Greater(config.StepUp(dropped, 0f), opening,
                    "the cold start drops more than one step (otherwise one step up would do)");

                // Compiled: fast frames. The opening climbs back step by step, each confirmed before the next.
                int ups = 0;
                service.LevelChanged += _ => ups++;
                for (int i = 0; i < 5000 && service.InStartWindow; i++) service.HandleFrame(15f, 5f, running: true);
                Assert.AreEqual(opening, service.Level, "back to the level the scene opened at");
                Assert.AreEqual(opening, service.StartLevel, "every confirmed step moves the start level");
                Assert.Greater(ups, 1, "more than the one step up a normal opening gets");
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void Service_MenuFrames_NeitherStepUpNorMoveTheStartLevel()
        {
            var service = new GraphicsQualityService(config) { AutoCalibrate = true };
            try
            {
                // A heavy attract fight behind the menu: steps down for this scene only.
                service.BeginScene(run: false);
                Assert.IsFalse(service.InRun);
                Assert.IsFalse(service.InStartWindow, "the menu has no start window");
                for (int i = 0; i < 40 && service.Level == 0; i++) service.HandleFrame(60f, 10f, running: true);
                Assert.Greater(service.Level, 0);
                Assert.AreEqual(0, service.StartLevel, "a menu fight must not blur the next run");
                service.BeginScene(run: true);
                Assert.AreEqual(0, service.Level, "the run starts at the start level");

                // A light menu page over the scene: lots of headroom, but no step up.
                int last = service.LevelCount - 1;
                service.SetLevel(last, persist: true);
                service.BeginScene(run: false);
                for (int i = 0; i < 300; i++) service.HandleFrame(11f, 4f, running: true);
                Assert.AreEqual(last, service.Level, "menu frames say little about a run: no step up");
                Assert.AreEqual(last, service.StartLevel);

                // The same frames in a run do step up.
                service.BeginScene(run: true);
                for (int i = 0; i < 200 && service.Level == last; i++) service.HandleFrame(11f, 4f, running: true);
                Assert.Less(service.Level, last);
            }
            finally
            {
                service.Dispose();
            }
        }

        [Test]
        public void MenuProfile_DrawsLighterThanEveryLevel_KeepingItsFloorEffectsAndCanvas()
        {
            foreach (float loaderRatio in new[] { 1f, 1.5f, 3f })
            {
                for (int level = 0; level < config.LevelCount; level++)
                {
                    GraphicsLevelState run = config.Resolve(level, loaderRatio);
                    GraphicsLevelState menu = config.ApplyMenuProfile(run);
                    string at = $"level {level}, loader ratio {loaderRatio}";
                    // These switch shader variants: the menu would compile what the run's warmup did not.
                    Assert.AreEqual(run.Floor, menu.Floor, at);
                    Assert.AreEqual(run.LiteEffects, menu.LiteEffects, at);
                    Assert.AreEqual(run.Shadows, menu.Shadows, at);
                    // The hub's UI keeps its sharpness; physics is the fight's, not the picture's.
                    Assert.AreEqual(run.PixelRatio, menu.PixelRatio, 1e-6f, at);
                    Assert.AreEqual(run.PhysicsHz, menu.PhysicsHz, at);

                    Assert.LessOrEqual(menu.LightCap, Mathf.Min(run.LightCap, config.menuLightCap), at);
                    Assert.LessOrEqual(menu.RenderScale, run.RenderScale + 1e-6f, at);
                    Assert.LessOrEqual(menu.RenderScale, Mathf.Max(run.RenderScale * config.menuRenderScale,
                        config.minRenderDensity / run.PixelRatio) + 1e-4f, at);
                    // Never blurrier than the ladder's floor, unless the level itself is.
                    Assert.GreaterOrEqual(menu.RenderScale * menu.PixelRatio + 1e-4f,
                        Mathf.Min(config.minRenderDensity, run.RenderScale * run.PixelRatio), at);
                }
            }

            config.menuProfile = false;
            GraphicsLevelState state = config.Resolve(0, 1.5f);
            Assert.IsTrue(config.ApplyMenuProfile(state).SameAs(state), "off, the menu draws as the level");
        }

        [Test]
        public void Service_MenuDrawsWithTheMenuProfile_TheRunDropsIt_LevelAndStartLevelKept()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float distanceBefore = asset != null ? asset.shadowDistance : 0f;
            var service = new GraphicsQualityService(config);
            try
            {
                service.SetLevel(1, persist: true);
                GraphicsLevelState run = service.CurrentState;
                Assert.IsFalse(service.MenuProfileActive);

                service.BeginScene(run: false);
                Assert.IsTrue(service.MenuProfileActive);
                Assert.IsTrue(service.CurrentState.SameAs(config.ApplyMenuProfile(run)), "the menu draws lighter");
                Assert.LessOrEqual(LocalLightService.LightCap, config.menuLightCap);
                if (asset != null) Assert.AreEqual(distanceBefore, asset.shadowDistance, 1e-4f, "shadows stay the level's");
                Assert.AreEqual(1, service.Level, "the menu profile is not a ladder step");
                Assert.AreEqual(1, service.StartLevel, "nor does it move the saved start level");

                service.BeginScene(run: true);
                Assert.IsFalse(service.MenuProfileActive);
                Assert.IsTrue(service.CurrentState.SameAs(run), "the run draws its level again");
                Assert.AreEqual(Mathf.Min(LocalLightService.MaxLights, run.LightCap), LocalLightService.LightCap);
                if (asset != null) Assert.AreEqual(distanceBefore, asset.shadowDistance, 1e-4f);
                Assert.AreEqual(1, service.Level);
                Assert.AreEqual(1, service.StartLevel);

                // Off in the config: the menu draws as the run.
                config.menuProfile = false;
                service.BeginScene(run: false);
                Assert.IsFalse(service.MenuProfileActive);
                Assert.IsTrue(service.CurrentState.SameAs(run));
            }
            finally
            {
                service.Dispose();
            }
            if (asset != null) Assert.AreEqual(distanceBefore, asset.shadowDistance, 1e-6f, "Dispose restores the URP asset");
        }

        [Test]
        public void ResourcesConfig_LoadsWithTheLadder()
        {
            var loaded = Resources.Load<GraphicsQualityConfig>(GraphicsQualityConfig.RESOURCE_PATH);
            Assert.IsNotNull(loaded, "Resources/GraphicsQualityConfig.asset");
            AssertLadderOnlyGetsCheaper(loaded.levels);
            Assert.LessOrEqual(loaded.maxPixelRatio, 2f, "the pixel ratio cap only ever lowers the loader's value");
            Assert.GreaterOrEqual(loaded.minRenderDensity, 0.75f, "the author's floor for the 3D resolution");
            Assert.IsTrue(loaded.postAtSceneResolution, "post-processing at the 3D resolution (same look, ~2 ms on the tablet)");
            GraphicsQualityConfig fresh = GraphicsQualityConfig.CreateRuntimeDefault();
            Assert.IsTrue(fresh.postAtSceneResolution, "the code default matches the asset");
            Object.DestroyImmediate(fresh);

            // The asset and the code defaults (runtime fallback, tests) describe the same ladder.
            GraphicsLevel[] defaults = GraphicsQualityConfig.DefaultLevels();
            Assert.AreEqual(defaults.Length, loaded.levels.Length, "level count");
            for (int i = 0; i < defaults.Length; i++)
            {
                GraphicsLevel a = defaults[i];
                GraphicsLevel b = loaded.levels[i];
                Assert.IsTrue(a.floor == b.floor && Mathf.Approximately(a.renderDensity, b.renderDensity) &&
                              a.lightCap == b.lightCap &&
                              a.liteEffects == b.liteEffects && a.physicsHz == b.physicsHz && a.noShadows == b.noShadows &&
                              Mathf.Approximately(a.grassThinning, b.grassThinning),
                    $"level {i} differs from DefaultLevels");
            }
        }

        [Test]
        public void FloorCopy_FollowsTheLevel_AndLeavesTheAssetAlone()
        {
            Shader shader = Shader.Find("ProjectB/ArenaGround");
            Assert.IsNotNull(shader);
            var source = new Material(shader);
            source.SetFloat("_GroundRelief", 1f);
            source.EnableKeyword("_GROUND_RELIEF");
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float scaleBefore = asset != null ? asset.renderScale : 1f;
            var service = new GraphicsQualityService(config);
            try
            {
                Material copy = service.GetFloorMaterial(source);
                Assert.AreNotSame(source, copy);
                Assert.IsTrue(copy.IsKeywordEnabled("_GROUND_RELIEF"));
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_GROOVES"));

                service.SetLevel(1, persist: false);
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_RELIEF"));
                Assert.IsTrue(copy.IsKeywordEnabled("_GROUND_GROOVES"));
                Assert.AreSame(copy, service.GetFloorMaterial(source), "one copy per source, updated in place");
                Assert.IsTrue(source.IsKeywordEnabled("_GROUND_RELIEF"), "the floor asset keeps its keywords");
                Assert.IsFalse(source.IsKeywordEnabled("_GROUND_GROOVES"));
                Assert.IsFalse(service.WantsBakedFloor);
                service.FloorBakeReady = true;
                Assert.IsFalse(service.FloorBakeReady, "a level that does not bake ignores a ready bake");
                Assert.IsFalse(copy.IsKeywordEnabled(GraphicsQualityService.BakedKeyword));

                // A baked level draws the grooves until its bake holds the view, then only samples the bake.
                int baked = FirstLevelWith(config, FloorDetail.Baked);
                service.SetLevel(baked, persist: false);
                Assert.IsTrue(service.WantsBakedFloor);
                Assert.IsTrue(copy.IsKeywordEnabled("_GROUND_GROOVES"), "grooves until the bake is ready");
                Assert.IsFalse(copy.IsKeywordEnabled(GraphicsQualityService.BakedKeyword));
                service.FloorBakeReady = true;
                Assert.IsTrue(copy.IsKeywordEnabled(GraphicsQualityService.BakedKeyword));
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_GROOVES"));
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_RELIEF"));
                service.FloorBakeReady = false;
                Assert.IsTrue(copy.IsKeywordEnabled("_GROUND_GROOVES"), "back to grooves while the bake is redone");
                service.FloorBakeReady = true;
                service.SetLevel(1, persist: false);
                Assert.IsFalse(service.FloorBakeReady, "leaving the baked levels forgets the bake");
                Assert.IsFalse(copy.IsKeywordEnabled(GraphicsQualityService.BakedKeyword));
                Assert.IsTrue(copy.IsKeywordEnabled("_GROUND_GROOVES"));
                service.SetLevel(baked, persist: false);
                Assert.IsFalse(copy.IsKeywordEnabled(GraphicsQualityService.BakedKeyword),
                    "coming back waits for a new bake");

                service.SetLevel(1, persist: false);
                Assert.IsFalse(Shader.IsKeywordEnabled(GraphicsQualityService.LiteEffectsKeyword));
                int last = service.LevelCount - 1;
                service.SetLevel(last, persist: false);
                Assert.AreEqual(config.GetLevel(last).lightCap, LocalLightService.LightCap);
                Assert.IsTrue(Shader.IsKeywordEnabled(GraphicsQualityService.LiteEffectsKeyword), "cheap effects at the bottom");
                if (asset != null)
                    Assert.AreEqual(scaleBefore * config.Resolve(last, 0f).RenderScale, asset.renderScale, 1e-4f);
            }
            finally
            {
                service.Dispose();
                Object.DestroyImmediate(source);
            }
            if (asset != null) Assert.AreEqual(scaleBefore, asset.renderScale, 1e-6f, "Dispose restores the shared URP asset");
            Assert.AreEqual(LocalLightService.MaxLights, LocalLightService.LightCap);
            Assert.IsFalse(Shader.IsKeywordEnabled(GraphicsQualityService.LiteEffectsKeyword), "Dispose clears the global keyword");
        }

        private static int FirstLevelWith(GraphicsQualityConfig config, FloorDetail floor)
        {
            for (int i = 0; i < config.LevelCount; i++)
                if (config.GetLevel(i).floor == floor) return i;
            Assert.Fail($"no {floor} level in the ladder");
            return -1;
        }

        [Test]
        public void Ladder_DrawsTheFloorPerPixelOnTop_AndBakesItBelow()
        {
            int first = FirstLevelWith(config, FloorDetail.Baked);
            Assert.Greater(first, 0, "the best level draws the floor per pixel");
            for (int i = 0; i < config.LevelCount; i++)
            {
                GraphicsLevel level = config.GetLevel(i);
                if (i >= first) Assert.AreEqual(FloorDetail.Baked, level.floor, $"level {i}: baking never stops lower down");
                // Strong devices drawing the 3D at the full density keep the floor drawn per pixel.
                if (level.renderDensity >= 2f) Assert.AreNotEqual(FloorDetail.Baked, level.floor, $"level {i}");
            }
            Assert.AreEqual(FloorDetail.Baked, config.GetLevel(config.LevelCount - 1).floor);
            Assert.That(config.bakedFloorMips, Is.InRange(1, 4));
            Assert.GreaterOrEqual(config.bakedFloorTexelsPerPixel, 1f, "as sharp as the floor drawn per pixel");
            Assert.LessOrEqual(config.bakedFloorMaxTexels, 4096, "the device limit applies on top (WebGL2 guarantees 2048)");
            Assert.Greater(config.bakedFloorRebuildRatio, 1f, "a rebuild needs a real drift, or it would repeat every frame");
            Assert.GreaterOrEqual(config.bakedFloorRebuildFrames, config.bakedFloorBakeFrames,
                "a rebuild runs behind the current bake: it may take longer and cost less per frame");
        }

        [Test]
        public void FloorCopy_WithoutRelief_StaysFlatAtEveryLevel()
        {
            var source = new Material(Shader.Find("ProjectB/ArenaGround"));
            source.SetFloat("_GroundRelief", 0f);
            source.DisableKeyword("_GROUND_RELIEF");
            var service = new GraphicsQualityService(config);
            try
            {
                Material copy = service.GetFloorMaterial(source);
                service.SetLevel(2, persist: false);
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_RELIEF"));
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_GROOVES"));
                // A floor without relief still bakes (bevels, moss caps, pebbles), never through the grooves path.
                service.SetLevel(FirstLevelWith(config, FloorDetail.Baked), persist: false);
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_GROOVES"));
                service.FloorBakeReady = true;
                Assert.IsTrue(copy.IsKeywordEnabled(GraphicsQualityService.BakedKeyword));
                Assert.IsFalse(copy.IsKeywordEnabled("_GROUND_RELIEF"));
            }
            finally
            {
                service.Dispose();
                Object.DestroyImmediate(source);
            }
        }
    }
}
