using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Fades a graphic through its <see cref="CanvasRenderer"/> alpha instead of <see cref="Graphic.color"/>. Setting the
    /// colour dirties the vertices: an Image rebuilds its mesh and a TextMeshPro text lays itself out again, on every
    /// frame of a fade or a pulse. The renderer alpha multiplies the vertex colours when the canvas batches, so the
    /// result on screen is the same at almost no CPU cost. Keep the graphic's own colour opaque and fade here.
    /// </summary>
    public static class UiAlpha
    {
        /// <summary>Sets the renderer alpha of <paramref name="graphic"/>.</summary>
        public static void Set(Graphic graphic, float alpha)
        {
            if (graphic != null) graphic.canvasRenderer.SetAlpha(alpha);
        }

        /// <summary>
        /// Sets the renderer alpha of <paramref name="text"/> and of its sub-meshes: TextMeshPro draws fallback-font
        /// glyphs and inline sprites through child objects with their own renderers.
        /// </summary>
        public static void SetText(TMP_Text text, float alpha)
        {
            if (text == null) return;
            text.canvasRenderer.SetAlpha(alpha);
            Transform t = text.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                if (t.GetChild(i).TryGetComponent(out TMP_SubMeshUI sub)) sub.canvasRenderer.SetAlpha(alpha);
            }
        }

        /// <summary>
        /// Makes the colour of <paramref name="graphic"/> opaque (once: a rebuild only when it was not) so the renderer
        /// alpha alone decides how visible it is.
        /// </summary>
        public static void MakeColorOpaque(Graphic graphic)
        {
            if (graphic == null) return;
            Color c = graphic.color;
            if (c.a == 1f) return;
            c.a = 1f;
            graphic.color = c;
        }
    }
}
