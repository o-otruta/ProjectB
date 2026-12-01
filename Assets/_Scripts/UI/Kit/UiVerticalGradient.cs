using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Modulates per-vertex alpha from top to bottom on a UI <see cref="Graphic"/>, subdividing a quad into
    /// horizontal strips for a smooth ease-out falloff with zero extra textures, materials, or draw calls.
    /// Zero GC allocations inside <see cref="ModifyMesh"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Graphic))]
    public sealed class UiVerticalGradient : BaseMeshEffect
    {
        [SerializeField, Range(0f, 1f)] private float topAlpha = 1f;
        [SerializeField, Range(0f, 1f)] private float bottomAlpha = 0f;
        [SerializeField, Range(0.25f, 4f)] private float falloffExponent = 1.5f;
        [SerializeField, Min(0f)] private float solidTopPadding = 0f;
        [SerializeField, Range(1, 8)] private int segments = 4;

        public float TopAlpha => topAlpha;
        public float BottomAlpha => bottomAlpha;
        public float FalloffExponent => falloffExponent;
        public float SolidTopPadding => solidTopPadding;
        public int Segments => segments;

        public void Configure(float top, float bottom, float exponent = 1.5f, float solidTop = 0f, int stripCount = 4)
        {
            topAlpha = Mathf.Clamp01(top);
            bottomAlpha = Mathf.Clamp01(bottom);
            falloffExponent = Mathf.Clamp(exponent, 0.25f, 4f);
            solidTopPadding = Mathf.Max(0f, solidTop);
            segments = Mathf.Clamp(stripCount, 1, 8);
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }

        public void SetSolidTopPadding(float solidTop)
        {
            float clamped = Mathf.Max(0f, solidTop);
            if (Mathf.Abs(solidTopPadding - clamped) <= 0.01f) return;

            solidTopPadding = clamped;
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }

        public float EvaluateAlphaFactor(float y, float yMin, float yMax)
        {
            float fadeTopY = Mathf.Max(yMin, yMax - solidTopPadding);
            if (y >= fadeTopY)
            {
                return topAlpha;
            }

            float span = Mathf.Max(0.001f, fadeTopY - yMin);
            float u = Mathf.Clamp01((y - yMin) / span);
            return Mathf.Lerp(bottomAlpha, topAlpha, Mathf.Pow(u, falloffExponent));
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;

            if (vh.currentVertCount == 4)
            {
                UIVertex v0 = default;
                UIVertex v1 = default;
                UIVertex v2 = default;
                UIVertex v3 = default;
                vh.PopulateUIVertex(ref v0, 0);
                vh.PopulateUIVertex(ref v1, 1);
                vh.PopulateUIVertex(ref v2, 2);
                vh.PopulateUIVertex(ref v3, 3);

                // Standard UI Image quad winding: 0=BL, 1=TL, 2=TR, 3=BR.
                if (v1.position.y > v0.position.y && v2.position.y > v3.position.y)
                {
                    SubdivideQuad(vh, v0, v1, v2, v3);
                    return;
                }
            }

            ApplyPerVertexFallback(vh);
        }

        private void SubdivideQuad(VertexHelper vh, UIVertex vBL, UIVertex vTL, UIVertex vTR, UIVertex vBR)
        {
            float yMin = vBL.position.y;
            float yMax = vTL.position.y;
            float height = yMax - yMin;
            if (height <= 0.001f) return;

            if (graphic is Image img && img.overrideSprite != null && img.overrideSprite.border.sqrMagnitude > 0f)
            {
                Vector4 inner = UnityEngine.Sprites.DataUtility.GetInnerUV(img.overrideSprite);
                vBL.uv0 = new Vector4(inner.x, inner.y, vBL.uv0.z, vBL.uv0.w);
                vTL.uv0 = new Vector4(inner.x, inner.w, vTL.uv0.z, vTL.uv0.w);
                vTR.uv0 = new Vector4(inner.z, inner.w, vTR.uv0.z, vTR.uv0.w);
                vBR.uv0 = new Vector4(inner.z, inner.y, vBR.uv0.z, vBR.uv0.w);
            }

            float fadeTopY = Mathf.Max(yMin, yMax - solidTopPadding);
            bool hasSolidBand = solidTopPadding > 0.01f && fadeTopY > yMin + 0.01f && fadeTopY < yMax - 0.01f;
            int stripCount = Mathf.Clamp(segments, 1, 8);

            vh.Clear();

            int rowCount = 0;
            if (hasSolidBand)
            {
                AddRow(vh, vBL, vTL, vBR, vTR, yMin, yMax, height, yMax);
                rowCount++;
            }

            for (int i = 0; i <= stripCount; i++)
            {
                float rowY = Mathf.Lerp(hasSolidBand ? fadeTopY : yMax, yMin, (float)i / stripCount);
                AddRow(vh, vBL, vTL, vBR, vTR, yMin, yMax, height, rowY);
                rowCount++;
            }

            for (int r = 0; r < rowCount - 1; r++)
            {
                int tl = r * 2;
                int tr = tl + 1;
                int bl = (r + 1) * 2;
                int br = bl + 1;
                vh.AddTriangle(bl, tl, tr);
                vh.AddTriangle(tr, br, bl);
            }
        }

        private void AddRow(
            VertexHelper vh,
            UIVertex vBL,
            UIVertex vTL,
            UIVertex vBR,
            UIVertex vTR,
            float yMin,
            float yMax,
            float height,
            float rowY)
        {
            float t = Mathf.Clamp01((rowY - yMin) / height);
            float factor = EvaluateAlphaFactor(rowY, yMin, yMax);

            UIVertex vl = LerpVertex(vBL, vTL, t);
            UIVertex vr = LerpVertex(vBR, vTR, t);
            vl.color.a = (byte)Mathf.RoundToInt(vl.color.a * factor);
            vr.color.a = (byte)Mathf.RoundToInt(vr.color.a * factor);

            vh.AddVert(vl);
            vh.AddVert(vr);
        }

        private static UIVertex LerpVertex(in UIVertex a, in UIVertex b, float t)
        {
            UIVertex v = a;
            v.position = Vector3.LerpUnclamped(a.position, b.position, t);
            v.uv0 = Vector4.LerpUnclamped(a.uv0, b.uv0, t);
            v.uv1 = Vector4.LerpUnclamped(a.uv1, b.uv1, t);
            v.color = Color32.LerpUnclamped(a.color, b.color, t);
            return v;
        }

        private void ApplyPerVertexFallback(VertexHelper vh)
        {
            int count = vh.currentVertCount;
            float yMin = float.MaxValue;
            float yMax = float.MinValue;
            UIVertex v = default;

            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                if (v.position.y < yMin) yMin = v.position.y;
                if (v.position.y > yMax) yMax = v.position.y;
            }

            if (yMax - yMin <= 0.001f) return;

            for (int i = 0; i < count; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                float factor = EvaluateAlphaFactor(v.position.y, yMin, yMax);
                v.color.a = (byte)Mathf.RoundToInt(v.color.a * factor);
                vh.SetUIVertex(v, i);
            }
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            if (graphic != null)
            {
                graphic.SetVerticesDirty();
            }
        }
#endif
    }
}
