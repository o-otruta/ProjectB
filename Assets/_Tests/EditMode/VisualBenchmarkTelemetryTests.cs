using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Benchmark;
using ProjectB.Core.Telemetry;
using ProjectB.Data.Platform;
using ProjectB.EditorScripts;
using ProjectB.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.0: horde density / surround telemetry, landscape FOV override and Visual Benchmark options.</summary>
    public class VisualBenchmarkTelemetryTests
    {
        [Test]
        public void SurroundSector_SplitsPlaneIntoFourScreenAlignedSectors()
        {
            Assert.AreEqual(0, HordeSurroundMath.GetSector(5f, 1f), "right");
            Assert.AreEqual(1, HordeSurroundMath.GetSector(1f, 5f), "up");
            Assert.AreEqual(2, HordeSurroundMath.GetSector(-5f, -1f), "left");
            Assert.AreEqual(3, HordeSurroundMath.GetSector(-1f, -5f), "down");
        }

        [Test]
        public void SurroundOccupied_CountsOnlySectorsReachingMinimum()
        {
            Assert.AreEqual(3, HordeSurroundMath.CountOccupied(2, 5, 1, 2, minPerSector: 2));
            Assert.AreEqual(4, HordeSurroundMath.CountOccupied(1, 1, 1, 1, minPerSector: 0), "minimum is clamped to 1");
            Assert.AreEqual(0, HordeSurroundMath.CountOccupied(0, 0, 0, 0, minPerSector: 1));
        }

        [Test]
        public void DensitySampler_TakesOneSamplePerSecond_AndComputesSegmentPercentiles()
        {
            var sampler = new HordeDensitySampler();
            sampler.ResetRun();
            for (int s = 0; s < 10; s++)
            {
                sampler.AddSample(s, (s + 1) * 10, surrounded: s >= 5);
                sampler.AddSample(s, 9999, surrounded: false); // same second: ignored
            }

            sampler.GetSegmentStats(out int p50, out int p90, out int max, out float surroundedPct);
            Assert.AreEqual(10, sampler.SegmentSampleCount);
            Assert.AreEqual(50, p50);
            Assert.AreEqual(90, p90);
            Assert.AreEqual(100, max);
            Assert.AreEqual(50f, surroundedPct, 0.01f);

            sampler.ResetSegment();
            sampler.GetSegmentStats(out p50, out _, out _, out surroundedPct);
            Assert.AreEqual(-1, p50, "empty segment window");
            Assert.AreEqual(-1f, surroundedPct);
        }

        [Test]
        public void DensitySampler_RunTimeline_ReportsPerMinuteMediansAndSurroundShare()
        {
            var sampler = new HordeDensitySampler();
            sampler.ResetRun();
            for (int s = 0; s < 200; s++)
            {
                int alive = s < 60 ? 5 : (s < 120 ? 40 : 80);
                sampler.AddSample(s, alive, surrounded: s >= 150);
            }

            Assert.AreEqual(5, sampler.GetRunAlivePercentile(0, 60, 0.5f));
            Assert.AreEqual(80, sampler.GetRunAlivePercentile(120, 180, 0.5f));
            Assert.AreEqual(-1, sampler.GetRunAlivePercentile(300, HordeDensitySampler.MAX_RUN_SECONDS, 0.5f), "minute 6 not reached");
            Assert.AreEqual(50f / 80f * 100f, sampler.GetRunSurroundedPct(120), 0.01f);
        }

        [Test]
        public void DensitySampler_AddSample_DoesNotAllocate()
        {
            var sampler = new HordeDensitySampler();
            sampler.ResetRun();
            sampler.AddSample(0, 1, false);
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int s = 1; s < 600; s++) sampler.AddSample(s, s % 300, (s & 1) == 0);
            int allocated = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocated, $"HordeDensitySampler.AddSample allocated {allocated} times");
        }

        [Test]
        public void LandscapeFovOverride_ReplacesConfigFovOnlyInLandscape()
        {
            var config = CameraConfig.CreateRuntimeDefault();
            try
            {
                config.landscapeShortSideFov = 50f;
                Assert.AreEqual(50f, CameraController.CalculateVerticalFov(16f / 9f, config), 0.01f);
                Assert.AreEqual(40f, CameraController.CalculateVerticalFov(16f / 9f, config, 40f), 0.01f);
                Assert.AreEqual(50f, CameraController.CalculateVerticalFov(16f / 9f, config, 0f), 0.01f, "0 = config value");
                Assert.AreEqual(
                    CameraController.CalculateVerticalFov(9f / 16f, config),
                    CameraController.CalculateVerticalFov(9f / 16f, config, 40f),
                    0.01f,
                    "portrait framing is untouched");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void BenchmarkOptions_ParseFovList_AndBuildOneVariantPerFov()
        {
            var options = new VisualBenchmarkOptions { landscapeFovs = "50, 44;40 cfg bad" };
            CollectionAssert.AreEqual(new List<float> { 50f, 44f, 40f, 0f }, options.ParseFovs());

            var settings = new VisualBenchmarkSettings { LandscapeFovVariants = options.ParseFovs() };
            List<VisualBenchmarkPass> passes = settings.BuildPasses();
            Assert.AreEqual(2, passes.Count);
            Assert.IsTrue(passes[0].IsLandscape);
            Assert.AreEqual(4, passes[0].Fovs.Length);
            Assert.AreEqual("landscape_fov44", VisualBenchmarkSettings.VariantFolder(passes[0], 44f));
            Assert.AreEqual("landscape_fovcfg", VisualBenchmarkSettings.VariantFolder(passes[0], 0f));
            Assert.AreEqual("portrait", VisualBenchmarkSettings.VariantFolder(passes[1], 0f));
            Assert.AreEqual(new Vector2Int(1080, 1920), passes[1].Resolution);
        }
    }
}
