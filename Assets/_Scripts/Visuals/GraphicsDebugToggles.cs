#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Arena;
using ProjectB.Meta;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Visuals
{
    /// <summary>
    /// DEV-menu graphics switches for bisecting GPU cost on a real device (mobile Web first):
    /// canvas pixel ratio, URP render scale, floor shader mode and draw order, sun shadows, grass + props,
    /// post-processing, HDR, outline and hero silhouette passes. Every change is undone by <see cref="RestoreAll"/>,
    /// so shared URP assets and FloorMat are never left modified (important in the Editor).
    /// </summary>
    public sealed class GraphicsDebugToggles
    {
        public enum FloorMode { Full, NoRelief, Flat }

        private const string ShaderName = "ProjectB/ArenaGround";
        private const string ReliefKeyword = "_GROUND_RELIEF";
        private const string FlatKeyword = "_GROUND_FLAT";
        // Last opaque before AlphaTest (2450): everything already drawn rejects floor pixels by early-Z.
        private const int FloorLastQueue = 2400;

        /// <summary>0 = template default (min(window DPR, 2)).</summary>
        private static readonly float[] PixelRatios = { 0f, 1.5f, 1f, 0.75f };
        private static readonly float[] RenderScales = { 1f, 0.75f, 0.6f, 0.5f };

        private int pixelRatioIndex;
        private int renderScaleIndex;
        private FloorMode floorMode;
        private bool floorLast;
        private bool shadowsOn = true;
        private bool decorOn = true;
        private bool postOn = true;
        private bool hdrOn = true;

        private UniversalRenderPipelineAsset scaledAsset;
        private float originalRenderScale = 1f;

        private Renderer floorRenderer;
        private Material floorOriginal;
        private Material floorClone;

        private Light sun;
        private LightShadows sunOriginalShadows;

        private Camera camera;
        private bool cameraOriginalPost = true;
        private bool cameraOriginalHdr = true;
        private bool cameraCaptured;

        // --- Labels -------------------------------------------------------------------------------------------

        public string PixelRatioLabel
        {
            get
            {
                if (!WebBrowserBridge.SupportsDevicePixelRatio) return "DPR: Web only";
                float r = PixelRatios[pixelRatioIndex];
                return r > 0f ? $"DPR: {r:0.##}" : "DPR: Default";
            }
        }

        public string RenderScaleLabel => $"Scale: {RenderScales[renderScaleIndex]:0.##}";
        public string FloorModeLabel => "Floor: " + floorMode;
        public string FloorQueueLabel => floorLast ? "Floor: Last" : "Floor: Queue def";
        public string ShadowsLabel => shadowsOn ? "Shadows: ON" : "Shadows: OFF";
        public string DecorLabel => decorOn ? "Grass+props: ON" : "Grass+props: OFF";
        public string PostLabel => postOn ? "Post: ON" : "Post: OFF";
        public string HdrLabel => hdrOn ? "HDR: ON" : "HDR: OFF";
        public string OutlineLabel => VoxelOutlineFeature.DebugDisabled ? "Outline: OFF" : "Outline: ON";
        public string SilhouetteLabel => HeroSilhouetteFeature.DebugDisabled ? "Silhouette: OFF" : "Silhouette: ON";

        /// <summary>Backbuffer size and pixel ratios, e.g. "720x1480 | DPR 2 (win 3.5)".</summary>
        public string StatusLine
        {
            get
            {
                string status = $"{Screen.width}x{Screen.height}";
                if (WebBrowserBridge.SupportsDevicePixelRatio)
                {
                    status += $" | DPR {WebBrowserBridge.GetDevicePixelRatio():0.##} (win {WebBrowserBridge.GetWindowDevicePixelRatio():0.##})";
                }
                var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (asset != null) status += $" | RS {asset.renderScale:0.##}";
                return status;
            }
        }

        // --- Switches -----------------------------------------------------------------------------------------

        public void CyclePixelRatio()
        {
            if (!WebBrowserBridge.SupportsDevicePixelRatio) return;
            pixelRatioIndex = (pixelRatioIndex + 1) % PixelRatios.Length;
            WebBrowserBridge.SetDevicePixelRatio(PixelRatios[pixelRatioIndex]);
        }

        public void CycleRenderScale()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null) return;
            if (scaledAsset != asset)
            {
                RestoreRenderScale();
                scaledAsset = asset;
                originalRenderScale = asset.renderScale;
            }
            renderScaleIndex = (renderScaleIndex + 1) % RenderScales.Length;
            asset.renderScale = RenderScales[renderScaleIndex];
        }

        public void CycleFloorMode()
        {
            if (!EnsureFloorClone()) return;
            floorMode = (FloorMode)(((int)floorMode + 1) % 3);
            bool originalRelief = floorOriginal.IsKeywordEnabled(ReliefKeyword);
            SetKeyword(floorClone, ReliefKeyword, floorMode == FloorMode.Full && originalRelief);
            SetKeyword(floorClone, FlatKeyword, floorMode == FloorMode.Flat);
        }

        public void ToggleFloorQueue()
        {
            if (!EnsureFloorClone()) return;
            floorLast = !floorLast;
            floorClone.renderQueue = floorLast ? FloorLastQueue : floorOriginal.renderQueue;
        }

        public void ToggleShadows()
        {
            Light light = ResolveSun();
            if (light == null) return;
            shadowsOn = !shadowsOn;
            light.shadows = shadowsOn ? sunOriginalShadows : LightShadows.None;
        }

        public void ToggleDecor()
        {
            decorOn = !decorOn;
            var decor = Object.FindAnyObjectByType<ArenaDecorationRenderer>();
            if (decor != null) decor.enabled = decorOn;
        }

        public void TogglePost()
        {
            if (!CaptureCamera()) return;
            postOn = !postOn;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = postOn && cameraOriginalPost;
        }

        public void ToggleHdr()
        {
            if (!CaptureCamera()) return;
            hdrOn = !hdrOn;
            camera.allowHDR = hdrOn && cameraOriginalHdr;
        }

        public void ToggleOutline() => VoxelOutlineFeature.DebugDisabled = !VoxelOutlineFeature.DebugDisabled;

        public void ToggleSilhouette() => HeroSilhouetteFeature.DebugDisabled = !HeroSilhouetteFeature.DebugDisabled;

        /// <summary>Undoes every switch: call when the menu goes away (scene unload).</summary>
        public void RestoreAll()
        {
            if (pixelRatioIndex != 0) WebBrowserBridge.SetDevicePixelRatio(0f);
            pixelRatioIndex = 0;

            RestoreRenderScale();
            renderScaleIndex = 0;

            if (floorRenderer != null && floorOriginal != null) floorRenderer.sharedMaterial = floorOriginal;
            if (floorClone != null) Object.Destroy(floorClone);
            floorRenderer = null;
            floorOriginal = null;
            floorClone = null;
            floorMode = FloorMode.Full;
            floorLast = false;

            if (sun != null) sun.shadows = sunOriginalShadows;
            sun = null;
            shadowsOn = true;

            if (!decorOn)
            {
                var decor = Object.FindAnyObjectByType<ArenaDecorationRenderer>();
                if (decor != null) decor.enabled = true;
            }
            decorOn = true;

            if (cameraCaptured && camera != null)
            {
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = cameraOriginalPost;
                camera.allowHDR = cameraOriginalHdr;
            }
            cameraCaptured = false;
            camera = null;
            postOn = true;
            hdrOn = true;

            VoxelOutlineFeature.DebugDisabled = false;
            HeroSilhouetteFeature.DebugDisabled = false;
        }

        // --- Helpers ------------------------------------------------------------------------------------------

        private void RestoreRenderScale()
        {
            if (scaledAsset != null) scaledAsset.renderScale = originalRenderScale;
            scaledAsset = null;
        }

        private bool EnsureFloorClone()
        {
            if (floorClone != null && floorRenderer != null) return true;

            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material material = renderers[i].sharedMaterial;
                if (material == null || material.shader == null || material.shader.name != ShaderName) continue;
                floorRenderer = renderers[i];
                floorOriginal = material;
                floorClone = new Material(material) { name = material.name + "_DebugToggles" };
                floorRenderer.sharedMaterial = floorClone;
                return true;
            }
            return false;
        }

        private Light ResolveSun()
        {
            if (sun != null) return sun;
            sun = RenderSettings.sun;
            if (sun == null)
            {
                var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                    {
                        sun = lights[i];
                        break;
                    }
                }
            }
            if (sun != null) sunOriginalShadows = sun.shadows;
            return sun;
        }

        private bool CaptureCamera()
        {
            if (cameraCaptured && camera != null) return true;
            camera = Camera.main;
            if (camera == null) return false;
            cameraOriginalPost = camera.GetUniversalAdditionalCameraData().renderPostProcessing;
            cameraOriginalHdr = camera.allowHDR;
            cameraCaptured = true;
            return true;
        }

        private static void SetKeyword(Material material, string keyword, bool enabled)
        {
            if (enabled) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }
    }
}
#endif
