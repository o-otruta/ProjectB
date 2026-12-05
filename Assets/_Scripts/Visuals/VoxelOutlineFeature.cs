using System;
using System.Collections.Generic;
using ProjectB.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 19.7.3: inverted-hull outline for the hero (layer "Hero"), elites and bosses (rendering-layer
    /// bits from <see cref="OutlineLayers"/>). One RenderGraph pass, one override material per group.
    /// </summary>
    public sealed class VoxelOutlineFeature : ScriptableRendererFeature
    {
        [Serializable]
        public struct Group
        {
            public bool enabled;
            public Color color;
            [Tooltip("Width in pixels at 1080p; scales with the render height.")]
            [Min(0f)] public float width;
        }

        private static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int WidthId = Shader.PropertyToID("_OutlineWidth");

        [SerializeField] private Shader outlineShader;
        [SerializeField] private Group hero = new() { enabled = true, color = new Color(1f, 0.95f, 0.82f), width = 3f };
        [SerializeField] private Group elite = new() { enabled = true, color = new Color(1f, 0.78f, 0.25f), width = 2.5f };
        [SerializeField] private Group boss = new() { enabled = true, color = new Color(0.03f, 0.03f, 0.06f), width = 3.5f };

        private Material heroMaterial;
        private Material eliteMaterial;
        private Material bossMaterial;
        private OutlinePass pass;

        public override void Create()
        {
            DestroyMaterials();
            pass = null;
            int heroLayer = LayerMask.NameToLayer("Hero");
            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (outlineShader == null || heroLayer < 0 || enemyLayer < 0) return;

            heroMaterial = MakeMaterial(hero);
            eliteMaterial = MakeMaterial(elite);
            bossMaterial = MakeMaterial(boss);
            pass = new OutlinePass(
                hero.enabled ? heroMaterial : null, new FilteringSettings(RenderQueueRange.opaque, 1 << heroLayer),
                elite.enabled ? eliteMaterial : null, new FilteringSettings(RenderQueueRange.opaque, 1 << enemyLayer, OutlineLayers.EliteBit),
                boss.enabled ? bossMaterial : null, new FilteringSettings(RenderQueueRange.opaque, 1 << enemyLayer, OutlineLayers.BossBit));
        }

        private Material MakeMaterial(Group group)
        {
            Material material = CoreUtils.CreateEngineMaterial(outlineShader);
            material.enableInstancing = true;
            material.SetColor(ColorId, group.color);
            material.SetFloat(WidthId, group.width);
            return material;
        }

        /// <summary>DEV graphics toggle (GraphicsDebugToggles): skip the pass to measure its GPU cost.</summary>
        public static bool DebugDisabled;

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            Camera camera = renderingData.cameraData.camera;
            if (pass != null && !DebugDisabled && camera.cameraType == CameraType.Game && camera.TryGetComponent<CameraController>(out _))
                renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            DestroyMaterials();
            pass = null;
        }

        private void DestroyMaterials()
        {
            CoreUtils.Destroy(heroMaterial);
            CoreUtils.Destroy(eliteMaterial);
            CoreUtils.Destroy(bossMaterial);
            heroMaterial = eliteMaterial = bossMaterial = null;
        }

        private sealed class OutlinePass : ScriptableRenderPass
        {
            private static readonly List<ShaderTagId> ShaderTags = new()
            {
                new ShaderTagId("UniversalForward"),
                new ShaderTagId("UniversalForwardOnly"),
                new ShaderTagId("SRPDefaultUnlit")
            };

            private readonly Material[] materials;
            private readonly FilteringSettings[] filters;
            private readonly ProfilingSampler sampler = new("Voxel Outline");

            private sealed class PassData
            {
                public readonly RendererListHandle[] Lists = new RendererListHandle[3];
                public int Count;
            }

            public OutlinePass(Material heroMat, FilteringSettings heroFilter, Material eliteMat, FilteringSettings eliteFilter,
                Material bossMat, FilteringSettings bossFilter)
            {
                materials = new[] { heroMat, eliteMat, bossMat };
                filters = new[] { heroFilter, eliteFilter, bossFilter };
                // Before the hero silhouette, so an occluded hero is drawn as a clean silhouette on top.
                renderPassEvent = RenderPassEvent.AfterRenderingOpaques - 1;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var rendering = frameData.Get<UniversalRenderingData>();
                var camera = frameData.Get<UniversalCameraData>();
                var lights = frameData.Get<UniversalLightData>();

                using var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out var data, sampler);
                data.Count = 0;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(ShaderTags, rendering, camera,
                        lights, camera.defaultOpaqueSortFlags);
                    drawing.perObjectData = PerObjectData.None;
                    drawing.overrideMaterial = materials[i];
                    drawing.overrideMaterialPassIndex = 0;
                    RendererListHandle list = graph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filters[i]));
                    builder.UseRendererList(list);
                    data.Lists[data.Count++] = list;
                }

                builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) =>
                {
                    for (int i = 0; i < pass.Count; i++) context.cmd.DrawRendererList(pass.Lists[i]);
                });
            }
        }
    }
}
