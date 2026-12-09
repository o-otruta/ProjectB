using ProjectB.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Post-processing at the 3D resolution instead of the screen's. With the Linear upscaling filter URP folds the
    /// upscale into the uber post pass and writes it straight into the backbuffer, so below render scale 1 the bloom
    /// composite, colour grading, tonemapping and vignette run once per screen pixel (at pixel ratio 1.5 on the weak
    /// tablet that was about 5 ms of a busy frame). When any pass is queued after post-processing, URP writes the uber
    /// pass into a texture the size of the 3D image instead and adds its final blit, a bilinear copy, to the screen: the
    /// same upscale, done after the grading rather than before it. This queues an empty pass there for the game camera
    /// while the render scale is below 1 (at 1 the extra copy would only cost). The UI is drawn after the blit, at the
    /// screen's resolution either way.
    /// </summary>
    public static class PostAtSceneResolution
    {
        private static readonly AfterPostMarkerPass Marker = new AfterPostMarkerPass();
        private static bool enabled;

        public static bool Enabled
        {
            get => enabled;
            set
            {
                if (enabled == value) return;
                enabled = value;
                if (value) RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
                else RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            }
        }

        /// <summary>Frames in which the marker pass was queued (DEV probe: shows the path is really taken).</summary>
        public static int QueuedFrames { get; private set; }

        private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game || camera.targetTexture != null) return;
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset) || asset.renderScale > 0.99f)
                return;
            if (!camera.TryGetComponent<CameraController>(out _)) return;
            if (!camera.TryGetComponent(out UniversalAdditionalCameraData data) || !data.renderPostProcessing ||
                data.renderType != CameraRenderType.Base || data.scriptableRenderer == null)
                return;
            data.scriptableRenderer.EnqueuePass(Marker);
            QueuedFrames++;
        }

        /// <summary>Records nothing: its place in the queue is what moves the uber pass off the backbuffer.</summary>
        private sealed class AfterPostMarkerPass : ScriptableRenderPass
        {
            public AfterPostMarkerPass()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
            }
        }
    }
}
