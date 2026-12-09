using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data.Platform;
using ProjectB.Visuals;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// The baked floor of the weak-GPU levels: the window layout, its snapping around the view, the ring wrap, and on
    /// the GPU that a window kept up by strips as the camera moves holds exactly what a fresh full bake there would.
    /// </summary>
    public sealed class GroundSurfaceBakeTests
    {
        [Test]
        public void Layout_FitsTheWindowWithSlack_WithinTheTextureLimit()
        {
            var windows = new[]
            {
                new Vector2(69.5f, 38.5f), new Vector2(30f, 60f), new Vector2(3f, 3f), new Vector2(200f, 120f),
                new Vector2(47f, 26f), new Vector2(0.5f, 90f),
            };
            for (int mips = 1; mips <= 4; mips++)
            {
                foreach (Vector2 window in windows)
                {
                    GroundSurfaceBake.ComputeLayout(window, 32f, 2048, mips, 16, out int width, out int height,
                        out float texel, out int step);
                    string where = $"window {window}, mips {mips}";
                    Assert.AreEqual(0, step % (1 << (mips - 1)), where + ": step in whole texels of every mip");
                    Assert.AreEqual(0, width % step, where);
                    Assert.AreEqual(0, height % step, where);
                    Assert.LessOrEqual(width, 2048, where);
                    Assert.LessOrEqual(height, 2048, where);
                    Assert.GreaterOrEqual(texel, 1f / 32f - 1e-6f, where + ": never finer than asked");
                    Assert.GreaterOrEqual((width - 2 * step) * texel, window.x - 1e-3f, where + ": width with slack");
                    Assert.GreaterOrEqual((height - 2 * step) * texel, window.y - 1e-3f, where + ": height with slack");
                }
            }
            GroundSurfaceBake.ComputeLayout(new Vector2(47f, 26f), 32f, 2048, 3, 16, out _, out _, out float fine, out _);
            Assert.AreEqual(1f / 32f, fine, 1e-6f, "a landscape view fits at the full texel density");
            GroundSurfaceBake.ComputeLayout(new Vector2(200f, 120f), 32f, 2048, 3, 16, out int w, out _, out float coarse, out _);
            Assert.Greater(coarse, 1f / 32f, "a window too wide for the texture gets coarser texels");
            Assert.That(w, Is.InRange(2048 - 2 * 16, 2048), "the widest side uses the texture");
        }

        [Test]
        public void SnapOrigin_KeepsAViewThatFits_InsideTheWindow()
        {
            var random = new System.Random(5);
            for (int i = 0; i < 2000; i++)
            {
                var window = new Vector2(10f + (float)random.NextDouble() * 80f, 10f + (float)random.NextDouble() * 80f);
                GroundSurfaceBake.ComputeLayout(window, 32f, 2048, 3, 16, out int width, out int height,
                    out float texel, out int step);
                var centre = new Vector2((float)(random.NextDouble() - 0.5) * 500f, (float)(random.NextDouble() - 0.5) * 500f);
                Vector2 view = window * (float)(0.3 + random.NextDouble() * 0.7);
                Vector2Int origin = GroundSurfaceBake.SnapOrigin(centre, texel, width, height, step);
                Assert.AreEqual(0, origin.x % step);
                Assert.AreEqual(0, origin.y % step);
                // Half a step of slack is left on every side (bilinear reads stay inside).
                float slack = step * 0.5f * texel - 1e-3f;
                Assert.GreaterOrEqual(centre.x - view.x * 0.5f, origin.x * texel + slack);
                Assert.LessOrEqual(centre.x + view.x * 0.5f, (origin.x + width) * texel - slack);
                Assert.GreaterOrEqual(centre.y - view.y * 0.5f, origin.y * texel + slack);
                Assert.LessOrEqual(centre.y + view.y * 0.5f, (origin.y + height) * texel - slack);
            }
        }

        [Test]
        public void WrapRange_SplitsAtTheRingEdge()
        {
            GroundSurfaceBake.WrapRange(10, 20, 128, out int a, out int al, out int b, out int bl);
            Assert.AreEqual((10, 20, 0), (a, al, bl));
            GroundSurfaceBake.WrapRange(120, 20, 128, out a, out al, out b, out bl);
            Assert.AreEqual((120, 8, 0, 12), (a, al, b, bl));
            GroundSurfaceBake.WrapRange(-16, 16, 128, out a, out al, out b, out bl);
            Assert.AreEqual((112, 16, 0), (a, al, bl), "negative world texels wrap from the end");
            GroundSurfaceBake.WrapRange(-300, 128, 128, out a, out al, out b, out bl);
            Assert.AreEqual(128, al + bl, "a whole ring");
            Assert.AreEqual((84, 44, 0, 84), (a, al, b, bl));
        }

        [Test]
        public void PixelFootprint_IsTheGroundUnderOneCentrePixel()
        {
            var go = new GameObject("BakeFootprintCamera");
            try
            {
                Camera camera = go.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 10f;
                camera.aspect = 16f / 9f;
                go.transform.SetPositionAndRotation(new Vector3(3f, 30f, -4f), Quaternion.Euler(90f, 0f, 0f));
                // Straight down, orthographic: the view is 2 * size * aspect metres across.
                float across = 2f * camera.orthographicSize * camera.aspect;
                Assert.IsTrue(GroundSurfaceBakeDriver.TryPixelFootprint(camera, 1000f, out float pixel));
                Assert.AreEqual(across / 1000f, pixel, 1e-4f);
                Assert.IsTrue(GroundSurfaceBakeDriver.TryGroundView(camera, out Rect view));
                Assert.AreEqual(across, view.width, 1e-3f);
                Assert.AreEqual(new Vector2(3f, -4f).x, view.center.x, 1e-3f);

                // Tilted perspective, like the game camera: a centre pixel is finer than the view's widest edge suggests.
                camera.orthographic = false;
                camera.fieldOfView = 32f;
                go.transform.SetPositionAndRotation(new Vector3(0f, 20f, -12f), Quaternion.LookRotation(new Vector3(0f, -20f, 12f)));
                Assert.IsTrue(GroundSurfaceBakeDriver.TryGroundView(camera, out view));
                Assert.IsTrue(GroundSurfaceBakeDriver.TryPixelFootprint(camera, 960f, out pixel));
                Assert.Less(pixel, view.width / 960f);
                Assert.IsTrue(GroundSurfaceBakeDriver.TryPixelFootprint(camera, 1920f, out float half));
                Assert.AreEqual(pixel * 0.5f, half, pixel * 0.01f, "twice the pixels, half the footprint");

                go.transform.rotation = Quaternion.Euler(-10f, 0f, 0f);
                Assert.IsFalse(GroundSurfaceBakeDriver.TryPixelFootprint(camera, 960f, out _), "looking above the ground");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void StripUpdates_MatchAFullBakeAtTheSamePlace()
        {
            Shader shader = Shader.Find("ProjectB/ArenaGround");
            Assert.IsNotNull(shader);
            var source = new Material(shader);
            source.SetFloat("_GroundRelief", 1f);
            source.EnableKeyword("_GROUND_RELIEF");
            bool async = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            GroundSurfaceBake moved = null;
            GroundSurfaceBake fresh = null;
            try
            {
                var window = new Vector2(3f, 2f);
                var toCamera = new Vector3(0f, 20f, -12f);
                moved = GroundSurfaceBake.Create(source, window, 32f, 2048, 3, 16, 1);
                Assert.IsNotNull(moved, "the floor shader has a BakeSurface pass");
                float stepMetres = moved.Step * moved.TexelMetres;
                var centre = new Vector2(1.3f, -2.1f);
                moved.Track(centre, toCamera);
                Assert.IsTrue(moved.Ready, "one band per frame: ready after the first frame");
                Assert.AreEqual(1, moved.FullBakes);

                // Moves of one to three steps in every direction: strips on both axes, wrapping round the ring.
                var moves = new[]
                {
                    new Vector2(1, 0), new Vector2(0, 2), new Vector2(-3, 1), new Vector2(2, -2), new Vector2(1, 1),
                    new Vector2(-1, -3), new Vector2(3, 0), new Vector2(0, -1), new Vector2(2, 3),
                };
                foreach (Vector2 move in moves)
                {
                    centre += move * stepMetres;
                    moved.Track(centre, toCamera);
                    Assert.IsTrue(moved.Ready);
                }
                Assert.AreEqual(1, moved.FullBakes, "moves within the window only bake strips");

                fresh = GroundSurfaceBake.Create(source, window, 32f, 2048, 3, 16, 1);
                fresh.Track(centre, toCamera);
                Assert.AreEqual(moved.Origin, fresh.Origin);
                for (int mip = 0; mip < moved.MipCount; mip++)
                {
                    AssertSame(moved.AlbedoTexture, fresh.AlbedoTexture, mip, "albedo");
                    AssertSame(moved.NormalTexture, fresh.NormalTexture, mip, "normal");
                }
                AssertVaried(fresh.AlbedoTexture);

                // A jump past the window bakes it all again.
                moved.Track(centre + new Vector2(moved.Width * moved.TexelMetres * 2f, 0f), toCamera);
                Assert.AreEqual(2, moved.FullBakes);
                Assert.IsTrue(moved.Ready);
                Assert.IsNull(GroundSurfaceBake.Bound, "tracking never binds: the driver binds a bake once it is ready");

                // A full bake spread over frames (a rebuild runs behind the bound bake over more of them).
                moved.SetBakeFrames(3);
                moved.Invalidate();
                for (int frame = 1; frame <= 3; frame++)
                {
                    Assert.IsFalse(moved.Ready, $"frame {frame} of 3");
                    moved.Track(centre, toCamera);
                }
                Assert.IsTrue(moved.Ready, "ready after the last band");
                moved.Bind();
                Assert.AreSame(moved, GroundSurfaceBake.Bound);
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = async;
                moved?.Release();
                fresh?.Release();
                Object.DestroyImmediate(source);
            }
            Assert.IsNull(GroundSurfaceBake.Bound, "released bakes unbind");
        }

        [Test]
        public void Driver_RebuildsBehindTheBoundBake_WhenTheCameraBacksOut()
        {
            Shader shader = Shader.Find("ProjectB/ArenaGround");
            Assert.IsNotNull(shader);
            var source = new Material(shader);
            source.SetFloat("_GroundRelief", 1f);
            source.EnableKeyword("_GROUND_RELIEF");
            GraphicsQualityConfig config = GraphicsQualityConfig.CreateRuntimeDefault();
            config.bakedFloorMaxTexels = 4096;
            config.bakedFloorBakeFrames = 2;
            config.bakedFloorRebuildFrames = 4;
            var service = new GraphicsQualityService(config);
            var target = new RenderTexture(480, 270, 16);
            var cameraObject = new GameObject("BakeDriverCamera") { tag = "MainCamera" };
            var floor = new GameObject("BakeDriverFloor");
            bool async = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.targetTexture = target;
                camera.fieldOfView = 32f;
                var offset = new Vector3(0f, 20f, -12f);
                cameraObject.transform.SetPositionAndRotation(offset, Quaternion.LookRotation(-offset));

                int baked = 0;
                while (config.GetLevel(baked).floor != FloorDetail.Baked) baked++;
                service.SetLevel(baked, persist: false);
                var renderer = floor.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = service.GetFloorMaterial(source);
                var driver = floor.AddComponent<GroundSurfaceBakeDriver>();
                driver.Init(source, renderer, service, camera);

                for (int i = 0; i < config.bakedFloorBakeFrames; i++) driver.Tick();
                GroundSurfaceBake first = driver.Bake;
                Assert.IsNotNull(first);
                Assert.IsTrue(service.FloorBakeReady, "ready after the first full bake");
                Assert.AreSame(first, GroundSurfaceBake.Bound);
                Assert.AreEqual(driver.WantedTexel, first.TexelMetres, first.TexelMetres * 0.02f, "a texel per 3D pixel");

                // Backing out 15 %: the wanted texel drifts past the rebuild ratio, the view still fits the window.
                cameraObject.transform.position = offset * 1.15f;
                driver.Tick();
                Assert.IsNotNull(driver.NextBake, "a rebuild at the new texel starts");
                Assert.AreSame(first, driver.Bake);
                Assert.AreSame(first, GroundSurfaceBake.Bound, "the current bake keeps drawing meanwhile");
                Assert.IsTrue(service.FloorBakeReady);
                for (int i = 1; i < config.bakedFloorRebuildFrames; i++) driver.Tick();
                Assert.IsNull(driver.NextBake);
                Assert.AreEqual(1, driver.Rebuilds);
                Assert.AreNotSame(first, driver.Bake);
                Assert.AreSame(driver.Bake, GroundSurfaceBake.Bound);
                Assert.Greater(driver.Bake.TexelMetres, first.TexelMetres * 1.1f);
                Assert.IsTrue(service.FloorBakeReady);

                // Steady: no more rebuilds.
                for (int i = 0; i < 5; i++) driver.Tick();
                Assert.AreEqual(1, driver.Rebuilds);
                Assert.IsNull(driver.NextBake);

                // A level that draws the floor per pixel releases the bake.
                service.SetLevel(0, persist: false);
                driver.Tick();
                Assert.IsNull(driver.Bake);
                Assert.IsNull(GroundSurfaceBake.Bound);
                Assert.IsFalse(service.FloorBakeReady);
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = async;
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(cameraObject);
                service.Dispose();
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(source);
            }
            Assert.IsNull(GroundSurfaceBake.Bound);
        }

        private static byte[] Read(RenderTexture texture, int mip)
        {
            AsyncGPUReadbackRequest request = AsyncGPUReadback.Request(texture, mip);
            request.WaitForCompletion();
            Assert.IsFalse(request.hasError, $"readback of {texture.name} mip {mip}");
            NativeArray<byte> data = request.GetData<byte>();
            return data.ToArray();
        }

        private static void AssertSame(RenderTexture a, RenderTexture b, int mip, string what)
        {
            byte[] x = Read(a, mip);
            byte[] y = Read(b, mip);
            Assert.AreEqual(x.Length, y.Length);
            int differing = 0;
            int first = -1;
            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] == y[i]) continue;
                differing++;
                if (first < 0) first = i;
            }
            Assert.AreEqual(0, differing, $"{what} mip {mip}: {differing} bytes differ, first at byte {first}");
        }

        private static void AssertVaried(RenderTexture albedo)
        {
            byte[] data = Read(albedo, 0);
            var colours = new HashSet<int>();
            for (int i = 0; i + 3 < data.Length; i += 4) colours.Add(data[i] | data[i + 1] << 8 | data[i + 2] << 16);
            Assert.Greater(colours.Count, 50, "the bake drew the procedural floor, not a flat colour");
        }
    }
}
