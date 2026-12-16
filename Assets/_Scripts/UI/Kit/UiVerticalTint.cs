using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Tints a UI <see cref="Graphic"/> from a top colour to a bottom colour by each vertex's height in the rect. The
    /// colours are set by code from <see cref="UiTheme"/> (the gradient button's face and rim,
    /// <see cref="GradientButtonSkin"/>), so the theme stays their only source. Exact on a sliced image, whose vertices
    /// lie on its edges. No allocations in <see cref="ModifyMesh"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Graphic))]
    public sealed class UiVerticalTint : BaseMeshEffect
    {
        [SerializeField] private Color top = Color.white;
        [SerializeField] private Color bottom = Color.white;

        public Color Top => top;
        public Color Bottom => bottom;

        public void Configure(Color topColor, Color bottomColor)
        {
            if (top == topColor && bottom == bottomColor) return;
            top = topColor;
            bottom = bottomColor;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            Rect rect = graphic.rectTransform.rect;
            float height = Mathf.Max(rect.height, 0.001f);

            UIVertex v = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                float t = Mathf.Clamp01((v.position.y - rect.yMin) / height);
                v.color = (Color32)((Color)v.color * Color.Lerp(bottom, top, t));
                vh.SetUIVertex(v, i);
            }
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            if (graphic != null) graphic.SetVerticesDirty();
        }
#endif
    }
}
