using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Screen dim with a soft rounded hole around one focus rect, drawn as a uGUI mesh (no sprite, no material).
    /// <see cref="Progress"/> closes the hole: at 0 the whole graphic is clear, at 1 the dim reaches the focus rect
    /// (plus <see cref="margin"/>) with a soft band of <see cref="softness"/> units, so animating it makes the dim fill in
    /// from the screen edges towards the focus. Before the first <see cref="SetFocus"/> the hole closes to the centre
    /// and the whole screen ends up dimmed. Colour (and the dim strength as its alpha) comes from
    /// <see cref="Graphic.color"/>. Raycasts hit the whole rect, hole included. Mesh rebuilds only when something changes.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FocusSpotlightGraphic : MaskableGraphic
    {
        private const int CORNER_SEGMENTS = 8;
        private const int RING_POINTS = 4 * (CORNER_SEGMENTS + 1);
        // Offsets of the rings outside the hole (share of softness) and their alpha (share of the dim): an eased edge.
        private static readonly float[] RingOffset = { 0f, 0.35f, 0.7f, 1f };
        private static readonly float[] RingAlpha = { 0f, 0.18f, 0.62f, 1f };

        // A narrow soft band: a wide one spilled light over the neighbouring button and led the eye there too.
        [SerializeField, Min(0f)] private float softness = 48f;
        [SerializeField, Min(0f)] private float margin = 10f;
        // Corner radius of the focused element: the closed hole follows its shape instead of bulging out as a pill.
        [SerializeField, Min(0f)] private float cornerRadius = 18f;

        private Rect focus;
        private bool hasFocus;
        private float focusCornerRadius = -1f;
        private float progress = 1f;

        /// <summary>0 = no dim at all, 1 = dim closed onto the focus rect.</summary>
        public float Progress
        {
            get => progress;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(clamped, progress)) return;
                progress = clamped;
                SetVerticesDirty();
            }
        }

        public Rect Focus => focus;
        public bool HasFocus => hasFocus;
        public float Softness => softness;
        public float Margin => margin;
        public float CornerRadius => focusCornerRadius >= 0f ? focusCornerRadius : cornerRadius;
        /// <summary>The closed hole (focus plus margin) the dim settles on; the screen centre without a focus.</summary>
        public Rect FinalHole => hasFocus ? Expand(focus, margin) : new Rect(GetPixelAdjustedRect().center, Vector2.zero);

        /// <summary>
        /// Focus rect in this graphic's local space (pivot origin). <paramref name="elementCornerRadius"/> is the focused
        /// element's own rounding (negative = the serialized default; half the short side makes a circle).
        /// </summary>
        public void SetFocus(Rect localRect, float elementCornerRadius = -1f)
        {
            if (hasFocus && localRect == focus && Mathf.Approximately(elementCornerRadius, focusCornerRadius)) return;
            focus = localRect;
            focusCornerRadius = elementCornerRadius;
            hasFocus = true;
            SetVerticesDirty();
        }

        /// <summary>Hole rect and corner radius for the current progress (ease-out: fast from the edges, settling softly).</summary>
        public void GetHole(out Rect hole, out float radius)
        {
            Rect screen = GetPixelAdjustedRect();
            Rect end = FinalHole;
            float endRadius = Mathf.Min(CornerRadius + margin, Mathf.Min(end.width, end.height) * 0.5f);
            float startRadius = Mathf.Min(screen.width, screen.height) * 0.25f;
            // The start hole holds the whole screen, its rounded corners and the soft band included.
            Rect start = Expand(screen, softness + startRadius * 0.3f + 2f);

            float t = 1f - Mathf.Pow(1f - progress, 3f);
            hole = new Rect(
                Mathf.Lerp(start.xMin, end.xMin, t), Mathf.Lerp(start.yMin, end.yMin, t),
                Mathf.Lerp(start.width, end.width, t), Mathf.Lerp(start.height, end.height, t));
            radius = Mathf.Min(Mathf.Lerp(startRadius, endRadius, t), Mathf.Min(hole.width, hole.height) * 0.5f);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Color32 tint = color;
            if (tint.a == 0 || progress <= 0f) return;

            GetHole(out Rect hole, out float radius);
            Rect screen = GetPixelAdjustedRect();
            float far = screen.width + screen.height;
            // Without a focus the soft band fades out with the fill, so no bright spot is left in the centre.
            float band = hasFocus ? softness : softness * (1f - progress);

            // Rings around the hole (same corner centres, growing radius) plus one far ring past the screen edges.
            int rings = RingOffset.Length + 1;
            for (int ring = 0; ring < rings; ring++)
            {
                bool farRing = ring == RingOffset.Length;
                float offset = farRing ? band + far : RingOffset[ring] * band;
                float alpha = farRing ? 1f : RingAlpha[ring];
                var c = new Color32(tint.r, tint.g, tint.b, (byte)Mathf.RoundToInt(tint.a * alpha));
                AddRing(vh, hole, radius, offset, c);
            }

            for (int ring = 0; ring + 1 < rings; ring++)
            {
                int inner = ring * RING_POINTS, outer = inner + RING_POINTS;
                for (int i = 0; i < RING_POINTS; i++)
                {
                    int next = (i + 1) % RING_POINTS;
                    vh.AddTriangle(inner + i, outer + i, outer + next);
                    vh.AddTriangle(inner + i, outer + next, inner + next);
                }
            }
        }

        /// <summary>Perimeter of the hole grown by <paramref name="offset"/>, counter-clockwise from the right edge.</summary>
        private static void AddRing(VertexHelper vh, Rect hole, float radius, float offset, Color32 c)
        {
            float r = radius + offset;
            for (int corner = 0; corner < 4; corner++)
            {
                float cx = corner == 0 || corner == 3 ? hole.xMax - radius : hole.xMin + radius;
                float cy = corner < 2 ? hole.yMax - radius : hole.yMin + radius;
                float a0 = corner * Mathf.PI * 0.5f;
                for (int s = 0; s <= CORNER_SEGMENTS; s++)
                {
                    float a = a0 + s / (float)CORNER_SEGMENTS * Mathf.PI * 0.5f;
                    vh.AddVert(new Vector3(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r, 0f), c, Vector4.zero);
                }
            }
        }

        private static Rect Expand(Rect r, float by)
        {
            return new Rect(r.xMin - by, r.yMin - by, r.width + by * 2f, r.height + by * 2f);
        }
    }
}
