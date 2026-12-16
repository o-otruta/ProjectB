using UnityEngine;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// The RESTART icon by the author's mockup (16.12.2026): a smooth clockwise arrow — a ring open on the right, its upper
    /// end under a filled corner arrowhead at the top right. White, tinted with the button's label colour; no outline.
    /// Drawn on a <see cref="Grid"/>-unit grid measured on the mockup (1 unit ≈ 1 px of the 800×450 iframe).
    /// Change here, then run <c>UiKitGenerator.GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
    /// <c>GradientButtonTool.ApplyMenu</c>.
    /// </summary>
    public static class RestartIconSpec
    {
        public const string Name = "kit_icon_restart";
        public const int PixelSize = 96;

        public const float Grid = 20f;
        public static readonly Vector2 Centre = new Vector2(9.5f, 10f);
        /// <summary>Middle radius of the ring and half its stroke (stroke ≈ 2.6 px on the mockup).</summary>
        public const float Radius = 7.2f;
        public const float HalfStroke = 1.3f;
        /// <summary>The ring's gap on the right, degrees counter-clockwise from +x: from its lower end up to the arrowhead.</summary>
        public const float GapFrom = -15f;
        public const float GapTo = 40f;
        /// <summary>Arrowhead: a right triangle with the right angle at its bottom-right corner (y up).</summary>
        public static readonly Vector2 HeadTop = new Vector2(19f, 18.5f);
        public static readonly Vector2 HeadCorner = new Vector2(19f, 11.5f);
        public static readonly Vector2 HeadLeft = new Vector2(11.5f, 11.5f);
    }

    public static class RestartIconArt
    {
        public static void Draw(Color32[] buf, int w, int h)
        {
            float unitsPerPixel = RestartIconSpec.Grid / w;
            float pixelsPerUnit = w / RestartIconSpec.Grid;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2((x + 0.5f) * unitsPerPixel, (y + 0.5f) * unitsPerPixel);
                float d = Mathf.Min(ArcSdf(p), TriangleSdf(p, RestartIconSpec.HeadTop, RestartIconSpec.HeadCorner, RestartIconSpec.HeadLeft));
                buf[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d * pixelsPerUnit));
            }
        }

        /// <summary>The ring with flat ends at the gap.</summary>
        private static float ArcSdf(Vector2 p)
        {
            Vector2 v = p - RestartIconSpec.Centre;
            float len = v.magnitude;
            float ring = Mathf.Abs(len - RestartIconSpec.Radius) - RestartIconSpec.HalfStroke;
            float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
            if (angle <= RestartIconSpec.GapFrom || angle >= RestartIconSpec.GapTo) return ring;
            // Inside the gap: how far past the nearer flat end.
            float past = Mathf.Min(angle - RestartIconSpec.GapFrom, RestartIconSpec.GapTo - angle) * Mathf.Deg2Rad;
            return Mathf.Max(ring, len * Mathf.Sin(Mathf.Min(past, Mathf.PI * 0.5f)));
        }

        /// <summary>Signed distance (outside positive) to a convex triangle given counter-clockwise or clockwise.</summary>
        private static float TriangleSdf(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float sign = Cross(b - a, c - a) >= 0f ? 1f : -1f;
            float d = Mathf.Max(Edge(p, a, b, sign), Mathf.Max(Edge(p, b, c, sign), Edge(p, c, a, sign)));
            return d;
        }

        private static float Edge(Vector2 p, Vector2 a, Vector2 b, float sign)
        {
            Vector2 e = b - a;
            return -sign * Cross(e, p - a) / e.magnitude;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
