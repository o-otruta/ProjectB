using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Data.Platform;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.7.4: narrow-lens framing (hero centered, flatter perspective) and movement look-ahead; 20.7: run zoom.</summary>
    public sealed class CameraFrameTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject heroObject;
        private GameObject cameraObject;
        private Camera camera;
        private CameraController controller;
        private CameraConfig config;

        [SetUp]
        public void SetUp()
        {
            heroObject = new GameObject("Hero");
            cameraObject = new GameObject("Camera");
            camera = cameraObject.AddComponent<Camera>();
            controller = cameraObject.AddComponent<CameraController>();
            controller.target = heroObject.transform;
            config = Resources.Load<CameraConfig>(CameraConfig.RESOURCE_PATH);
            controller.Construct(null, null, config);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(heroObject);
        }

        [Test]
        public void NarrowLensShortensTheFarTopReachAndKeepsTheFraming()
        {
            Assert.That(config.lensFovScale, Is.LessThan(1f));
            Assert.That(config.portraitFrameShift, Is.Zero, "author: the hero stays centered");
            float framing = CameraController.CalculateVerticalFov(9f / 16f, config);
            float lens = framing * config.lensFovScale;
            float scale = Mathf.Tan(framing * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(lens * 0.5f * Mathf.Deg2Rad);
            Reach(framing, 9f / 16f, controller.offset, out float plainUp, out float plainDown, out float plainWidth);
            Reach(lens, 9f / 16f, controller.offset * scale, out float up, out float down, out float width);
            Assert.That(plainUp / plainDown, Is.GreaterThan(1.8f), "a 60-degree lens at 59 degrees sees ~2x further up than down");
            Assert.That(up / down, Is.LessThan(plainUp / plainDown * 0.82f));
            Assert.That(up, Is.LessThan(plainUp - 3f), "the far top tail is several meters shorter");
            Assert.That(width, Is.EqualTo(plainWidth).Within(0.05f), "units around the hero keep their on-screen size");
        }

        [TestCase(9f / 16f)]
        [TestCase(16f / 9f)]
        public void HeroStaysCenteredAndSpawnsStayOffScreen(float aspect)
        {
            Place(aspect);
            Assert.That(controller.DistanceScale, Is.GreaterThan(1.2f));
            Assert.That(camera.nearClipPlane, Is.EqualTo(config.nearClipPlane).Within(0.001f));
            Assert.That(controller.FogDistanceBias, Is.EqualTo((controller.DistanceScale - 1f) * controller.offset.magnitude).Within(0.001f));
            Vector3 hero = camera.WorldToViewportPoint(Vector3.zero);
            Assert.That(hero.x, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(hero.y, Is.EqualTo(0.5f).Within(0.01f));

            // Viewport corners hit the ground inside the cached (lead-widened) quad, but not far inside it.
            foreach (Vector2 corner in new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) })
            {
                Ray ray = camera.ViewportPointToRay(new Vector3(corner.x, corner.y, 0f));
                Vector3 ground = ray.origin + ray.direction * (-ray.origin.y / ray.direction.y);
                Assert.That(controller.IsWorldOffsetInsideFrustum(ground * 0.98f), Is.True, $"corner {corner} inside");
                Assert.That(controller.IsWorldOffsetInsideFrustum(ground + ground.normalized * (config.leadDistance + 3f)), Is.False, $"corner {corner} tight");
            }

            for (int i = 0; i < 72; i++)
            {
                float angle = i * Mathf.PI * 2f / 72f;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 vp = camera.WorldToViewportPoint(dir * controller.GetOffscreenSpawnDistance(dir));
                Assert.That(vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f, Is.True, $"spawn at {i * 5}° is off screen");
            }
        }

        [Test]
        public void LookAheadLeadsMovementAndIgnoresTeleports()
        {
            Place(16f / 9f);
            var step = (System.Action<float>)typeof(CameraController).GetMethod("UpdateLead", Private)
                .CreateDelegate(typeof(System.Action<float>), controller);
            var lead = typeof(CameraController).GetField("leadOffset", Private);

            step(1f / 60f);
            for (int i = 0; i < 120; i++)
            {
                heroObject.transform.position += Vector3.right * (config.leadFullSpeed / 60f);
                step(1f / 60f);
            }
            var offset = (Vector3)lead.GetValue(controller);
            Assert.That(offset.x, Is.EqualTo(config.leadDistance).Within(0.05f));
            Assert.That(Mathf.Abs(offset.z), Is.LessThan(0.01f));

            heroObject.transform.position += Vector3.forward * 80f;
            step(1f / 60f);
            Assert.That(((Vector3)lead.GetValue(controller)).z, Is.LessThan(0.05f), "a teleport does not whip the camera");

            for (int i = 0; i < 180; i++) step(1f / 60f);
            Assert.That(((Vector3)lead.GetValue(controller)).magnitude, Is.LessThan(0.02f), "standing still recenters");
        }

        [Test]
        public void RunZoom_IsOneCloseFramingForEachOrientation()
        {
            Assert.That(config.runZoomEnabled, Is.True);
            float landscape = config.EvaluateRunZoom(true);
            Assert.That(landscape, Is.EqualTo(config.landscapeRunZoom).Within(1e-4f));
            Assert.That(landscape, Is.InRange(0.7f, 0.85f), "hero ~1.2-1.4x larger than in the full framing");
            Assert.That(config.EvaluateRunZoom(false), Is.EqualTo(config.portraitRunZoom).Within(1e-4f));
        }

        [TestCase(9f / 16f)]
        [TestCase(16f / 9f)]
        public void RunZoom_HoldsTheWholeRun_AndSpawnsStayOffScreen(float aspect)
        {
            var clock = new RunClock();
            controller.BindRunProgress(clock);
            Place(aspect);
            var step = RunZoomStep();
            step();
            float zoom = config.EvaluateRunZoom(aspect >= 1f);
            Assert.That(controller.RunZoomScale, Is.EqualTo(zoom), "no dolly in from the full framing on the first frame");
            Assert.That(controller.SpawnRingZoom, Is.EqualTo(zoom), "the ring is sized for the run framing");
            AssertSpawnsOffScreen(zoom, "t=0s");

            for (int minute = 1; minute <= 16; minute++)
            {
                clock.Tick(60f, GameState.Playing);
                step();
                Assert.That(controller.RunZoomScale, Is.EqualTo(zoom), $"same height at {minute} min");
                Assert.That(controller.SpawnRingZoom, Is.EqualTo(zoom));
            }
        }

        [Test]
        public void RunZoom_FogBiasFollowsTheDolly()
        {
            var clock = new RunClock();
            controller.BindRunProgress(clock);
            Place(16f / 9f);
            RunZoomStep()();
            float expected = (controller.DistanceScale * controller.RunZoomScale - 1f) * controller.offset.magnitude;
            Assert.That(controller.FogDistanceBias, Is.EqualTo(expected).Within(1e-3f));
            Assert.That(controller.FogDistanceBias, Is.LessThan((controller.DistanceScale - 1f) * controller.offset.magnitude));
        }

        [Test]
        public void RunZoom_WithoutARun_KeepsTheFullFraming()
        {
            Place(16f / 9f);
            RunZoomStep()();
            Assert.That(controller.RunZoomScale, Is.EqualTo(1f));
            Assert.That(controller.SpawnRingZoom, Is.EqualTo(1f));
        }

        private System.Action RunZoomStep() =>
            (System.Action)typeof(CameraController).GetMethod("UpdateRunZoom", Private)
                .CreateDelegate(typeof(System.Action), controller);

        private void AssertSpawnsOffScreen(float zoom, string label)
        {
            cameraObject.transform.position = controller.EffectiveOffset * zoom;
            for (int i = 0; i < 72; i++)
            {
                float angle = i * Mathf.PI * 2f / 72f;
                var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 vp = camera.WorldToViewportPoint(dir * controller.GetOffscreenSpawnDistance(dir));
                Assert.That(vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f, Is.True, $"{label}: spawn at {i * 5}° is off screen");
            }
            // The ring hugs the frame: no more than a couple of meters beyond the smallest needed radius.
            float needed = controller.GetOffscreenSpawnDistance(Vector3.right);
            Assert.That(needed, Is.LessThan(controller.CachedSpawnRadiusMax + 0.01f));
        }

        private void Place(float aspect)
        {
            camera.aspect = aspect;
            controller.RefreshForAspect(aspect, force: true);
            cameraObject.transform.SetPositionAndRotation(controller.EffectiveOffset, Quaternion.LookRotation(-controller.offset));
        }

        private static void Reach(float fov, float aspect, Vector3 cameraOffset, out float up, out float down, out float heroRowWidth)
        {
            var corners = new Vector2[4];
            var normals = new Vector2[4];
            var dists = new float[4];
            CameraController.ComputeGroundFrustumQuad(cameraOffset, Quaternion.LookRotation(-cameraOffset), fov, aspect,
                false, 5f, corners, normals, dists, out _);
            up = (corners[2].y + corners[3].y) * 0.5f;
            down = -(corners[0].y + corners[1].y) * 0.5f;
            heroRowWidth = 2f * cameraOffset.magnitude * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * aspect;
        }
    }
}
