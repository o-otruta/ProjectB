using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Tints a UI <see cref="Graphic"/> with a four-corner gradient: each vertex takes the bilinear mix of the corner
    /// colours at its place in the rect. Colours are <see cref="UiTheme"/> tokens, so the theme stays their only source.
    /// A sliced image's vertices lie on its edges, so each edge runs straight from one corner colour to the next. Left to
    /// right only: give both left corners one colour and both right corners another. No allocations in
    /// <see cref="ModifyMesh"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Graphic))]
    public sealed class UiCornerGradient : BaseMeshEffect
    {
        [SerializeField] private UiColor topLeft = UiColor.White;
        [SerializeField] private UiColor topRight = UiColor.White;
        [SerializeField] private UiColor bottomRight = UiColor.White;
        [SerializeField] private UiColor bottomLeft = UiColor.White;

        public UiColor TopLeft => topLeft;
        public UiColor TopRight => topRight;
        public UiColor BottomRight => bottomRight;
        public UiColor BottomLeft => bottomLeft;

        public void Configure(UiColor tl, UiColor tr, UiColor br, UiColor bl)
        {
            topLeft = tl;
            topRight = tr;
            bottomRight = br;
            bottomLeft = bl;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        /// <summary>Left colour to right colour.</summary>
        public void ConfigureHorizontal(UiColor left, UiColor right) => Configure(left, right, right, left);

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            UiTheme theme = UiTheme.Current;
            if (theme == null) return;

            Color tl = theme.GetColor(topLeft), tr = theme.GetColor(topRight);
            Color br = theme.GetColor(bottomRight), bl = theme.GetColor(bottomLeft);
            Rect rect = graphic.rectTransform.rect;
            float width = Mathf.Max(rect.width, 0.001f), height = Mathf.Max(rect.height, 0.001f);

            UIVertex v = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                float u = Mathf.Clamp01((v.position.x - rect.xMin) / width);
                float t = Mathf.Clamp01((v.position.y - rect.yMin) / height);
                Color c = Color.Lerp(Color.Lerp(bl, br, u), Color.Lerp(tl, tr, u), t);
                v.color = (Color32)((Color)v.color * c);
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
