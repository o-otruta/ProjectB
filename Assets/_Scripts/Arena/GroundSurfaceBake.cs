using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace ProjectB.Arena
{
    /// <summary>
    /// The floor's procedural look (ProjectB/ArenaGround: stone shapes, grooves, moss caps, pebbles, colours) baked into
    /// a world-space ring texture around the camera, for the weak-GPU graphics levels. The shader's BakeSurface pass
    /// works each texel out once; the floor pass then samples albedo, height and normal and only lights them, instead of
    /// working the stones out for every screen pixel every frame (a quarter of a busy frame on the weak tablet).
    /// The textures wrap: texel (x, y) of the world grid lives at (x mod width, y mod height), so as the camera moves
    /// only the strips entering the window are drawn. Each mip level is drawn by the shader at its own texel size, so
    /// the detail fades with it as it does with pixel size on screen. Differences from the floor drawn per pixel: the
    /// groove walls face the camera as seen from the centre of the view, and the relief does not fade with distance.
    /// </summary>
    public sealed class GroundSurfaceBake
    {
        public const string PassName = "BakeSurface";
        private const string GroovesKeyword = "_GROUND_GROOVES";
        private const string ReliefKeyword = "_GROUND_RELIEF";

        private static readonly int AlbedoId = Shader.PropertyToID("_GroundBakeAlbedo");
        private static readonly int NormalId = Shader.PropertyToID("_GroundBakeNormal");
        private static readonly int UvId = Shader.PropertyToID("_GroundBakeUV");
        private static readonly int RectId = Shader.PropertyToID("_GroundBakeRect");
        private static readonly int TargetId = Shader.PropertyToID("_GroundBakeTarget");
        private static readonly int WindowId = Shader.PropertyToID("_GroundBakeWindow");
        private static readonly int ViewId = Shader.PropertyToID("_GroundBakeView");

        /// <summary>The bake whose textures the floor shader samples now (one floor at a time).</summary>
        public static GroundSurfaceBake Bound { get; private set; }

        private readonly Material material;
        private readonly int pass;
        private readonly float tile;
        private readonly RenderTexture albedo;
        private readonly RenderTexture normal;
        private readonly RenderTargetSetup[] targets;
        private int bandRows;
        private Vector3 view = Vector3.up;
        // Next row of a full bake spread over frames (-1: none). Its origin stays put until it is done.
        private int fullBakeRow = -1;
        private RenderTexture previousTarget;

        /// <summary>Size of mip 0 in texels.</summary>
        public int Width { get; }
        public int Height { get; }
        public int MipCount { get; }
        /// <summary>The window moves in steps of this many mip-0 texels (a multiple of every mip's texel).</summary>
        public int Step { get; }
        /// <summary>Size of a mip-0 texel, metres.</summary>
        public float TexelMetres { get; }
        /// <summary>World texel (mip 0) at the window's min corner; the window covers Width x Height texels from it.</summary>
        public Vector2Int Origin { get; private set; }
        /// <summary>The window holds the baked surface everywhere: the floor may draw from it.</summary>
        public bool Ready { get; private set; }
        /// <summary>Full bakes started and texels drawn, all mips (DEV probe).</summary>
        public int FullBakes { get; private set; }
        public long TexelsBaked { get; private set; }
        public long BytesUsed { get; }
        /// <summary>The baked textures (tests and DEV readback).</summary>
        public RenderTexture AlbedoTexture => albedo;
        public RenderTexture NormalTexture => normal;

        private GroundSurfaceBake(Material material, int pass, float tile, int width, int height, int mipCount, int step,
            float texelMetres, int bakeFrames)
        {
            this.material = material;
            this.pass = pass;
            this.tile = tile;
            Width = width;
            Height = height;
            MipCount = mipCount;
            Step = step;
            TexelMetres = texelMetres;
            SetBakeFrames(bakeFrames);

            GraphicsFormat albedoFormat = Renderable(GraphicsFormat.R8G8B8A8_SRGB) ? GraphicsFormat.R8G8B8A8_SRGB
                : GraphicsFormat.R8G8B8A8_UNorm;
            GraphicsFormat normalFormat = Renderable(GraphicsFormat.R8G8_UNorm) ? GraphicsFormat.R8G8_UNorm
                : GraphicsFormat.R8G8B8A8_UNorm;
            albedo = CreateTexture("GroundSurfaceBake_Albedo", albedoFormat);
            normal = CreateTexture("GroundSurfaceBake_Normal", normalFormat);
            long texels = 0;
            for (int mip = 0; mip < mipCount; mip++) texels += (long)(width >> mip) * (height >> mip);
            BytesUsed = texels * (Bytes(albedoFormat) + Bytes(normalFormat));

            var colors = new[] { albedo.colorBuffer, normal.colorBuffer };
            targets = new RenderTargetSetup[mipCount];
            for (int mip = 0; mip < mipCount; mip++)
                targets[mip] = new RenderTargetSetup(colors, albedo.depthBuffer, mip, CubemapFace.Unknown);
        }

        /// <summary>
        /// A bake whose window covers <paramref name="windowMetres"/> wherever its centre goes, at up to
        /// <paramref name="texelsPerMetre"/>. Null when the floor shader or the device cannot bake.
        /// </summary>
        public static GroundSurfaceBake Create(Material floorSource, Vector2 windowMetres, float texelsPerMetre,
            int maxTexels, int mipCount, int stepTexels, int bakeFrames)
        {
            if (floorSource == null || floorSource.shader == null || SystemInfo.supportedRenderTargetCount < 2) return null;
            int pass = floorSource.FindPass(PassName);
            if (pass < 0) return null;
            mipCount = Mathf.Clamp(mipCount, 1, 4);
            ComputeLayout(windowMetres, texelsPerMetre, TexelLimit(maxTexels), mipCount, stepTexels,
                out int width, out int height, out float texel, out int step);

            // The bake draws the grooves path for a floor with relief (the levels that bake draw grooves meanwhile).
            var material = new Material(floorSource) { name = floorSource.name + " (Bake)", hideFlags = HideFlags.DontSave };
            bool relief = floorSource.HasProperty("_GroundRelief")
                ? floorSource.GetFloat("_GroundRelief") > 0.5f
                : floorSource.IsKeywordEnabled(ReliefKeyword);
            material.DisableKeyword(ReliefKeyword);
            if (relief) material.EnableKeyword(GroovesKeyword);
            else material.DisableKeyword(GroovesKeyword);
            float tile = Mathf.Max(0.05f, floorSource.HasFloat("_TileSize") ? floorSource.GetFloat("_TileSize") : 1f);
            return new GroundSurfaceBake(material, pass, tile, width, height, mipCount, step, texel, bakeFrames);
        }

        /// <summary>
        /// Texture size and texel for a window of <paramref name="windowMetres"/>: at most
        /// <paramref name="texelsPerMetre"/>, at most <paramref name="maxTexels"/> a side, plus a step of slack on every
        /// side (the window moves in steps); sides and steps are multiples of the coarsest mip's texel.
        /// </summary>
        public static void ComputeLayout(Vector2 windowMetres, float texelsPerMetre, int maxTexels, int mipCount,
            int stepTexels, out int width, out int height, out float texel, out int step)
        {
            int align = 1 << (Mathf.Clamp(mipCount, 1, 6) - 1);
            step = RoundUp(Mathf.Max(align, stepTexels), align);
            int limit = Mathf.Max(step * 4, maxTexels / step * step);
            // Room for the slack on both sides and the rounding up to a step.
            int usable = limit - 3 * step;
            float longest = Mathf.Max(0.01f, Mathf.Max(windowMetres.x, windowMetres.y));
            texel = Mathf.Max(1f / Mathf.Max(1f, texelsPerMetre), longest / usable);
            width = Mathf.Min(limit, RoundUp(Mathf.CeilToInt(Mathf.Max(0.01f, windowMetres.x) / texel - 1e-4f) + 2 * step, step));
            height = Mathf.Min(limit, RoundUp(Mathf.CeilToInt(Mathf.Max(0.01f, windowMetres.y) / texel - 1e-4f) + 2 * step, step));
        }

        /// <summary>The texture side limit: the configured one, within what the device can create.</summary>
        public static int TexelLimit(int maxTexels) =>
            SystemInfo.maxTextureSize > 0 ? Mathf.Min(maxTexels, SystemInfo.maxTextureSize) : maxTexels;

        /// <summary>The window origin (mip-0 texels, a multiple of <paramref name="step"/>) that centres it on a point.</summary>
        public static Vector2Int SnapOrigin(Vector2 centreMetres, float texel, int width, int height, int step) =>
            new Vector2Int(
                Mathf.RoundToInt((centreMetres.x / texel - width * 0.5f) / step) * step,
                Mathf.RoundToInt((centreMetres.y / texel - height * 0.5f) / step) * step);

        /// <summary>
        /// Splits a range of <paramref name="length"/> world texels from <paramref name="start"/> into at most two ranges
        /// of the ring of <paramref name="size"/> texels (the second is empty unless the range wraps).
        /// </summary>
        public static void WrapRange(int start, int length, int size, out int first, out int firstLength,
            out int second, out int secondLength)
        {
            length = Mathf.Clamp(length, 0, size);
            first = Mod(start, size);
            firstLength = Mathf.Min(length, size - first);
            second = 0;
            secondLength = length - firstLength;
        }

        /// <summary>The window, metres, a view no larger than <paramref name="viewMetres"/> always fits in.</summary>
        public bool Fits(Vector2 viewMetres) =>
            viewMetres.x <= (Width - 2 * Step) * TexelMetres && viewMetres.y <= (Height - 2 * Step) * TexelMetres;

        /// <summary>A full bake (the first one, or after a jump or a palette change) is spread over this many frames.</summary>
        public void SetBakeFrames(int frames)
        {
            int align = 1 << (MipCount - 1);
            bandRows = Mathf.Min(RoundUp(Height, align), RoundUp(Mathf.CeilToInt(Height / (float)Mathf.Max(1, frames)), align));
        }

        /// <summary>Points the floor shader at these textures (once they are <see cref="Ready"/>).</summary>
        public void Bind()
        {
            Bound = this;
            Shader.SetGlobalTexture(AlbedoId, albedo);
            Shader.SetGlobalTexture(NormalId, normal);
            Shader.SetGlobalVector(UvId, new Vector4(1f / (Width * TexelMetres), 1f / (Height * TexelMetres), 0f, 0f));
        }

        /// <summary>Bakes the whole window again (the floor palette changed): not ready until it is done.</summary>
        public void Invalidate()
        {
            Ready = false;
            fullBakeRow = -1;
        }

        /// <summary>
        /// Keeps the window centred on <paramref name="centreMetres"/> (the view's centre on the ground) and draws what
        /// it needs this frame: the next band of a full bake, or the strips that entered the window.
        /// <paramref name="toCamera"/>: from the ground towards the camera (the groove walls face it).
        /// </summary>
        public void Track(Vector2 centreMetres, Vector3 toCamera)
        {
            Vector2Int target = SnapOrigin(centreMetres, TexelMetres, Width, Height, Step);
            if (fullBakeRow < 0 && Ready && target != Origin)
            {
                Vector2Int shift = target - Origin;
                if (Mathf.Abs(shift.x) >= Width || Mathf.Abs(shift.y) >= Height)
                {
                    Ready = false;
                }
                else
                {
                    Vector2Int old = Origin;
                    Origin = target;
                    BeginDraw();
                    if (shift.x != 0)
                        DrawWorldRect(shift.x > 0 ? old.x + Width : target.x, target.y, Mathf.Abs(shift.x), Height);
                    if (shift.y != 0)
                        DrawWorldRect(target.x, shift.y > 0 ? old.y + Height : target.y, Width, Mathf.Abs(shift.y));
                    EndDraw();
                    return;
                }
            }
            if (Ready) return;

            if (fullBakeRow < 0)
            {
                // The view direction only changes between full bakes (it is the camera's fixed angle anyway).
                view = toCamera.sqrMagnitude > 1e-6f ? toCamera.normalized : Vector3.up;
                Origin = target;
                fullBakeRow = 0;
                FullBakes++;
            }
            int end = Mathf.Min(Height, fullBakeRow + bandRows);
            BeginDraw();
            for (int mip = 0; mip < MipCount; mip++)
            {
                BeginMip(mip);
                DrawRect(0, fullBakeRow >> mip, Width >> mip, (end - fullBakeRow) >> mip);
            }
            EndDraw();
            fullBakeRow = end;
            if (fullBakeRow >= Height)
            {
                fullBakeRow = -1;
                Ready = true;
            }
        }

        /// <summary>Unbinds (if still bound) and destroys the textures and the bake material.</summary>
        public void Release()
        {
            if (Bound == this)
            {
                Bound = null;
                Shader.SetGlobalTexture(AlbedoId, Texture2D.blackTexture);
                Shader.SetGlobalTexture(NormalId, Texture2D.blackTexture);
                Shader.SetGlobalVector(UvId, Vector4.zero);
            }
            Ready = false;
            DestroyTexture(albedo);
            DestroyTexture(normal);
            if (material != null) DestroySafe(material);
        }

        // World texels [x, x + w) x [y, y + h) of mip 0 (multiples of the step), drawn into every mip.
        private void DrawWorldRect(int x, int y, int w, int h)
        {
            for (int mip = 0; mip < MipCount; mip++)
            {
                BeginMip(mip);
                WrapRange(x >> mip, w >> mip, Width >> mip, out int x0, out int w0, out int x1, out int w1);
                WrapRange(y >> mip, h >> mip, Height >> mip, out int y0, out int h0, out int y1, out int h1);
                DrawRect(x0, y0, w0, h0);
                DrawRect(x1, y0, w1, h0);
                DrawRect(x0, y1, w0, h1);
                DrawRect(x1, y1, w1, h1);
            }
        }

        private void BeginDraw() => previousTarget = RenderTexture.active;

        private void EndDraw()
        {
            RenderTexture.active = previousTarget;
            previousTarget = null;
        }

        private void BeginMip(int mip)
        {
            Graphics.SetRenderTarget(targets[mip]);
            int w = Width >> mip;
            int h = Height >> mip;
            float texel = TexelMetres * (1 << mip);
            material.SetVector(TargetId, new Vector4(w, h, 1f / w, 1f / h));
            material.SetVector(WindowId, new Vector4(Origin.x >> mip, Origin.y >> mip, texel, texel / tile));
            material.SetVector(ViewId, view);
        }

        private void DrawRect(int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0) return;
            material.SetVector(RectId, new Vector4(x, y, x + w, y + h));
            if (!material.SetPass(pass)) return;
            Graphics.DrawProceduralNow(MeshTopology.Triangles, 6);
            TexelsBaked += (long)w * h;
        }

        private RenderTexture CreateTexture(string name, GraphicsFormat format)
        {
            var desc = new RenderTextureDescriptor(Width, Height, format, 0, MipCount)
            {
                useMipMap = MipCount > 1,
                autoGenerateMips = false,
                msaaSamples = 1,
            };
            var texture = new RenderTexture(desc)
            {
                name = name,
                hideFlags = HideFlags.DontSave,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = MipCount > 1 ? FilterMode.Trilinear : FilterMode.Bilinear,
                anisoLevel = 0,
            };
            texture.Create();
            return texture;
        }

        private static bool Renderable(GraphicsFormat format) =>
            SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Render) &&
            SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample);

        private static int Bytes(GraphicsFormat format) => (int)GraphicsFormatUtility.GetBlockSize(format);

        private static int RoundUp(int value, int multiple) => (value + multiple - 1) / multiple * multiple;

        private static int Mod(int value, int size)
        {
            int m = value % size;
            return m < 0 ? m + size : m;
        }

        private static void DestroyTexture(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            DestroySafe(texture);
        }

        private static void DestroySafe(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
