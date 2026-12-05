using System.Collections.Generic;
using ProjectB.Core;
using ProjectB.Data;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Visuals
{
    public sealed class HeroSilhouetteFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader silhouetteShader;
        [SerializeField] private BossEncounterConfig encounterConfig;

        private Material material;
        private SilhouettePass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            int heroLayer = LayerMask.NameToLayer("Hero");
            pass = null;
            if (silhouetteShader == null || encounterConfig == null || heroLayer < 0) return;

            material = CoreUtils.CreateEngineMaterial(silhouetteShader);
            material.color = encounterConfig.silhouetteColor;
            pass = new SilhouettePass(material, 1 << heroLayer);
        }

        /// <summary>DEV graphics toggle (GraphicsDebugToggles): skip the pass to measure its GPU cost.</summary>
        public static bool DebugDisabled;

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            if (pass != null && !DebugDisabled && encounterConfig.silhouetteColor.a > 0f &&
                camera.cameraType == CameraType.Game && camera.TryGetComponent<CameraController>(out _))
                renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            pass = null;
        }

        private sealed class SilhouettePass : ScriptableRenderPass
        {
            private static readonly List<ShaderTagId> ShaderTags = new()
            {
                new ShaderTagId("UniversalForward"),
                new ShaderTagId("UniversalForwardOnly"),
                new ShaderTagId("SRPDefaultUnlit")
            };

            private readonly Material material;
            private readonly FilteringSettings filtering;
            private readonly ProfilingSampler sampler = new("Hero Silhouette");

            private sealed class PassData
            {
                public RendererListHandle Visible;
                public RendererListHandle Occluded;
            }

            public SilhouettePass(Material material, int layerMask)
            {
                this.material = material;
                filtering = new FilteringSettings(RenderQueueRange.opaque, layerMask);
                renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var camera = frameData.Get<UniversalCameraData>();
                var lights = frameData.Get<UniversalLightData>();
                DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(ShaderTags, rendering, camera,
                    lights, camera.defaultOpaqueSortFlags);
                drawing.perObjectData = PerObjectData.None;
                drawing.overrideMaterial = material;

                using var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out var data, sampler);
                drawing.overrideMaterialPassIndex = 0;
                data.Visible = graph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));
                drawing.overrideMaterialPassIndex = 1;
                data.Occluded = graph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filtering));

                builder.UseRendererList(data.Visible);
                builder.UseRendererList(data.Occluded);
                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                {
                    context.cmd.DrawRendererList(pass.Visible);
                    context.cmd.DrawRendererList(pass.Occluded);
                });
            }
        }
    }
}
