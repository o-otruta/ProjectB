using ProjectB.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 20.10g: screen-space radial shockwave distortion pass.
    /// Enqueued into URP RenderGraph ONLY while <see cref="ShockwaveService"/> has active waves;
    /// idle frames pay zero copy/blit cost and never request global Opaque Texture.
    /// Runs before PostProcessing so UI (Screen Space - Overlay) and Vignette stay clean.
    /// </summary>
    public sealed class ExplosionShockwaveFeature : ScriptableRendererFeature
    {
        private const string ShaderName = "Hidden/ProjectB/ExplosionShockwave";

        public static int ExecutedPassCount { get; private set; }

        public static void ResetExecutedPassCount() => ExecutedPassCount = 0;

        [SerializeField] private Shader shockwaveShader;

        private Material material;
        private ShockwavePass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            pass = null;

            Shader shader = shockwaveShader != null ? shockwaveShader : Shader.Find(ShaderName);
            if (shader == null) return;

            material = CoreUtils.CreateEngineMaterial(shader);
            pass = new ShockwavePass(material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null) return;

            ShockwaveService service = ShockwaveService.Active;
            if (service == null || !service.HasRenderableWaves) return;

            Camera camera = renderingData.cameraData.camera;
            if (camera == null || camera.cameraType != CameraType.Game || !camera.TryGetComponent<CameraController>(out _))
                return;

            if (service.PrepareAndUpload(camera) <= 0) return;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
        }

        private sealed class ShockwavePass : ScriptableRenderPass
        {
            private readonly Material material;
            private readonly ProfilingSampler sampler = new("Explosion Shockwave");

            private sealed class PassData
            {
                public TextureHandle Source;
                public TextureHandle Destination;
                public Material Material;
            }

            public ShockwavePass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.cameraColor.IsValid()) return;

                TextureHandle source = resources.cameraColor;
                TextureDesc desc = graph.GetTextureDesc(source);
                desc.name = "_CameraColorShockwave";
                desc.clearBuffer = false;
                desc.msaaSamples = MSAASamples.None;
                desc.depthBufferBits = DepthBits.None;
                TextureHandle destination = graph.CreateTexture(desc);

                using (var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out var data, sampler))
                {
                    data.Source = source;
                    data.Destination = destination;
                    data.Material = material;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);
                    builder.SetRenderFunc(static (PassData passData, RasterGraphContext context) =>
                    {
                        RTHandle src = passData.Source;
                        Vector2 scale = src is { useScaling: true }
                            ? new Vector2(src.rtHandleProperties.rtHandleScale.x, src.rtHandleProperties.rtHandleScale.y)
                            : Vector2.one;
                        bool yflip = context.GetTextureUVOrigin(in passData.Source) != context.GetTextureUVOrigin(in passData.Destination);
                        Vector4 scaleBias = yflip
                            ? new Vector4(scale.x, -scale.y, 0f, scale.y)
                            : new Vector4(scale.x, scale.y, 0f, 0f);
                        Blitter.BlitTexture(context.cmd, src, scaleBias, passData.Material, 0);
                        ExecutedPassCount++;
                    });
                }

                resources.cameraColor = destination;
            }
        }
    }
}
