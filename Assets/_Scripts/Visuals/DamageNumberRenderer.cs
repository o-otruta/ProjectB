using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Sprint 19.1b: draws <see cref="DamageNumberDisplayModel"/> entries without TextMeshPro. Glyph quads for
    /// 0-9, '!', 'k', 'M' come from the theme font's SDF atlas; every number is a camera-facing billboard sized to a
    /// constant on-screen height, and all of them go into one dynamic mesh rebuilt once per frame from
    /// preallocated arrays and submitted with <see cref="Graphics.RenderMesh"/>. No strings, no allocations.
    /// </summary>
    public sealed class DamageNumberRenderer : IDisposable
    {
        public const int MAX_GLYPHS_PER_NUMBER = 8;
        private const int MAX_QUADS = DamageNumberConfig.HARD_MAX_ACTIVE * MAX_GLYPHS_PER_NUMBER;
        private const string GLYPH_SET = "0123456789!kM";

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private struct GlyphQuad
        {
            public bool Valid;
            public float X0, Y0, X1, Y1; // em units, relative to the pen position on the baseline
            public float U0, V0, U1, V1;
            public float Advance;        // em units
        }

        private readonly GlyphQuad[] glyphs = new GlyphQuad[GLYPH_SET.Length];
        private readonly Vector3[] vertices = new Vector3[MAX_QUADS * 4];
        private readonly Vector2[] uvs = new Vector2[MAX_QUADS * 4];
        private readonly Color32[] colors = new Color32[MAX_QUADS * 4];
        // Sprint 21.11: per-number outline colour in UV1 (alpha 0 = the material's dark outline).
        private readonly Vector4[] outlines = new Vector4[MAX_QUADS * 4];
        private readonly int[] indices = new int[MAX_QUADS * 6];
        private readonly int[] glyphBuffer = new int[MAX_GLYPHS_PER_NUMBER];

        private Mesh mesh;
        private Material material;
        // One hidden renderer draws the dynamic mesh (Graphics.RenderMesh submissions were not drawn by the URP camera here).
        private GameObject drawObject;
        private MeshRenderer drawRenderer;
        private float digitMidY; // em units: vertical centre of the digits relative to the baseline
        private int quadCount;
        private bool isReady;

        public int QuadCount => quadCount;
        public bool IsReady => isReady;
        public Material Material => material;
        public Mesh Mesh => mesh;

        public DamageNumberRenderer(DamageNumberConfig config)
        {
            for (int q = 0; q < MAX_QUADS; q++)
            {
                int v = q * 4;
                int i = q * 6;
                indices[i] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = v + 2;
                indices[i + 3] = v;
                indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }

            mesh = new Mesh { name = "DamageNumbers" };
            mesh.MarkDynamic();
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);

            isReady = BuildGlyphTable(config != null ? config.font : null);
            if (config != null && config.material != null && isReady)
            {
                material = new Material(config.material) { name = "DamageNumbers (Instance)" };
                material.SetTexture(MainTexId, config.font.atlasTexture);
            }
            else
            {
                isReady = false;
            }
        }

        private bool BuildGlyphTable(TMP_FontAsset font)
        {
            if (font == null || font.atlasTexture == null || font.characterLookupTable == null) return false;

            float pointSize = Mathf.Max(1f, font.faceInfo.pointSize);
            float padding = font.atlasPadding;
            float atlasW = Mathf.Max(1, font.atlasWidth);
            float atlasH = Mathf.Max(1, font.atlasHeight);
            bool anyDigit = false;

            for (int i = 0; i < GLYPH_SET.Length; i++)
            {
                glyphs[i] = default;
                if (!font.characterLookupTable.TryGetValue(GLYPH_SET[i], out TMP_Character character) || character?.glyph == null)
                {
                    continue;
                }

                var metrics = character.glyph.metrics;
                var rect = character.glyph.glyphRect;
                ref GlyphQuad g = ref glyphs[i];
                g.Valid = true;
                g.X0 = (metrics.horizontalBearingX - padding) / pointSize;
                g.X1 = (metrics.horizontalBearingX + metrics.width + padding) / pointSize;
                g.Y0 = (metrics.horizontalBearingY - metrics.height - padding) / pointSize;
                g.Y1 = (metrics.horizontalBearingY + padding) / pointSize;
                g.U0 = (rect.x - padding) / atlasW;
                g.U1 = (rect.x + rect.width + padding) / atlasW;
                g.V0 = (rect.y - padding) / atlasH;
                g.V1 = (rect.y + rect.height + padding) / atlasH;
                g.Advance = metrics.horizontalAdvance / pointSize;
                if (i < 10) anyDigit = true;
                if (i == 0) digitMidY = (metrics.horizontalBearingY - metrics.height * 0.5f) / pointSize;
            }

            return anyDigit;
        }

        /// <summary>Writes the glyph indices of <paramref name="value"/> (with k / M abbreviation and crit '!').</summary>
        public int FormatGlyphs(int value, bool isCrit, int[] output)
        {
            int suffix = -1;
            if (value >= 10_000_000) { value /= 1_000_000; suffix = 12; }   // 'M'
            else if (value >= 100_000) { value /= 1_000; suffix = 11; }     // 'k'
            if (value < 0) value = 0;

            int digits = 0;
            int tmp = value;
            do { digits++; tmp /= 10; } while (tmp > 0);

            int extra = (suffix >= 0 ? 1 : 0) + (isCrit ? 1 : 0);
            if (digits + extra > output.Length) digits = output.Length - extra;

            int n = digits;
            tmp = value;
            for (int i = digits - 1; i >= 0; i--)
            {
                output[i] = tmp % 10;
                tmp /= 10;
            }
            if (suffix >= 0) output[n++] = suffix;
            if (isCrit) output[n++] = 10; // '!'
            return n;
        }

        /// <summary>Rebuilds the mesh from the model for a camera. Safe to call without a GPU (EditMode tests).</summary>
        public void Build(
            DamageNumberDisplayModel model,
            Vector3 cameraPosition,
            Quaternion cameraRotation,
            float verticalFovDegrees,
            bool orthographic,
            float orthographicSize,
            float screenHeightPixels,
            float screenShortSidePixels)
        {
            quadCount = 0;
            if (!isReady || model == null || model.Count == 0 || screenHeightPixels <= 0f)
            {
                return;
            }

            DamageNumberConfig c = model.Config;
            Vector3 right = cameraRotation * Vector3.right;
            Vector3 up = cameraRotation * Vector3.up;
            Vector3 forward = cameraRotation * Vector3.forward;
            float tanHalf = Mathf.Tan(verticalFovDegrees * 0.5f * Mathf.Deg2Rad);
            float uiScale = screenShortSidePixels / Mathf.Max(1f, c.referenceShortSide);
            float emPixels = c.fontPixelSize * uiScale;

            for (int n = 0; n < model.Count; n++)
            {
                ref readonly DamageNumberEntry e = ref model.Get(n);
                model.Evaluate(in e, out float scale, out float alpha);
                if (alpha <= 0.004f) continue;

                float worldPerPixel;
                if (orthographic)
                {
                    worldPerPixel = 2f * orthographicSize / screenHeightPixels;
                }
                else
                {
                    float depth = Vector3.Dot(e.Position - cameraPosition, forward);
                    if (depth <= 0.05f) continue;
                    worldPerPixel = 2f * depth * tanHalf / screenHeightPixels;
                }

                float em = emPixels * scale * worldPerPixel;
                int glyphCount = FormatGlyphs(e.Value, e.IsCrit, glyphBuffer);

                float width = 0f;
                for (int g = 0; g < glyphCount; g++)
                {
                    if (glyphs[glyphBuffer[g]].Valid) width += glyphs[glyphBuffer[g]].Advance;
                }

                float pen = -width * 0.5f;
                Color32 col = e.Color;
                col.a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                Color32 o = e.OutlineColor;
                var outline = new Vector4(o.r / 255f, o.g / 255f, o.b / 255f, o.a / 255f);

                for (int g = 0; g < glyphCount; g++)
                {
                    ref readonly GlyphQuad q = ref glyphs[glyphBuffer[g]];
                    if (!q.Valid) continue;
                    if (quadCount >= MAX_QUADS) return;

                    float x0 = (pen + q.X0) * em;
                    float x1 = (pen + q.X1) * em;
                    float y0 = (q.Y0 - digitMidY) * em;
                    float y1 = (q.Y1 - digitMidY) * em;

                    int v = quadCount * 4;
                    vertices[v] = e.Position + right * x0 + up * y0;
                    vertices[v + 1] = e.Position + right * x0 + up * y1;
                    vertices[v + 2] = e.Position + right * x1 + up * y1;
                    vertices[v + 3] = e.Position + right * x1 + up * y0;
                    uvs[v] = new Vector2(q.U0, q.V0);
                    uvs[v + 1] = new Vector2(q.U0, q.V1);
                    uvs[v + 2] = new Vector2(q.U1, q.V1);
                    uvs[v + 3] = new Vector2(q.U1, q.V0);
                    colors[v] = col;
                    colors[v + 1] = col;
                    colors[v + 2] = col;
                    colors[v + 3] = col;
                    outlines[v] = outline;
                    outlines[v + 1] = outline;
                    outlines[v + 2] = outline;
                    outlines[v + 3] = outline;
                    quadCount++;
                    pen += q.Advance;
                }
            }
        }

        /// <summary>Uploads the built quads; the hidden mesh renderer draws them for every camera this frame.</summary>
        public void Render(Camera camera)
        {
            if (!isReady || material == null || camera == null) return;
            EnsureDrawObject();

            const MeshUpdateFlags flags = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
            int vertexCount = quadCount * 4;
            mesh.SetIndices(indices, 0, 0, MeshTopology.Triangles, 0, false);
            if (quadCount > 0)
            {
                mesh.SetVertices(vertices, 0, vertexCount, flags);
                mesh.SetUVs(0, uvs, 0, vertexCount, flags);
                mesh.SetColors(colors, 0, vertexCount, flags);
                mesh.SetUVs(1, outlines, 0, vertexCount, flags);
                mesh.SetIndices(indices, 0, quadCount * 6, MeshTopology.Triangles, 0, false);
            }

            bool visible = quadCount > 0;
            if (drawRenderer.enabled != visible) drawRenderer.enabled = visible;
        }

        /// <summary>Stops drawing (pause, LevelUp, Game Over) without touching the model.</summary>
        public void Hide()
        {
            if (drawRenderer != null && drawRenderer.enabled) drawRenderer.enabled = false;
        }

        public bool IsDrawing => drawRenderer != null && drawRenderer.enabled;

        private void EnsureDrawObject()
        {
            if (drawRenderer != null) return;
            drawObject = new GameObject("DamageNumbersMesh") { hideFlags = HideFlags.DontSave | HideFlags.NotEditable };
            drawObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            drawObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            drawRenderer = drawObject.AddComponent<MeshRenderer>();
            drawRenderer.sharedMaterial = material;
            drawRenderer.shadowCastingMode = ShadowCastingMode.Off;
            drawRenderer.receiveShadows = false;
            drawRenderer.lightProbeUsage = LightProbeUsage.Off;
            drawRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            drawRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            drawRenderer.allowOcclusionWhenDynamic = false;
            drawRenderer.enabled = false;
        }

        public void Dispose()
        {
            if (drawObject != null) DestroyObject(drawObject);
            drawObject = null;
            drawRenderer = null;
            if (mesh != null) DestroyObject(mesh);
            if (material != null) DestroyObject(material);
            mesh = null;
            material = null;
            isReady = false;
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
