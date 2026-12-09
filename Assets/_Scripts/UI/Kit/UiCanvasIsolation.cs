using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Gives a HUD widget that changes every frame (a pulsing glow, a timer bar, a bar with a ghost trail, a moving
    /// arrow) its own nested canvas. A change inside a canvas re-batches every graphic of that canvas; on a weak Web
    /// device re-batching the whole HUD each frame costs 2–4 ms of CPU, re-batching a few graphics almost nothing. Each
    /// nested canvas draws separately, so isolate only small widgets that animate often and leave static ones in the HUD.
    /// Play mode only: scene and prefab assets are never touched.
    /// </summary>
    public static class UiCanvasIsolation
    {
        /// <summary>
        /// Adds a nested canvas to <paramref name="widget"/> (no-op outside play mode, outside a canvas or when it
        /// already has one). A raycaster comes along when the widget has raycast targets or <paramref name="interactive"/>.
        /// </summary>
        public static Canvas Isolate(GameObject widget, bool interactive = false)
        {
            return Application.isPlaying ? IsolateNow(widget, interactive) : null;
        }

        /// <summary>
        /// Isolates the layout row holding <paramref name="widget"/> (its parent, when that parent is a layout group),
        /// so small widgets that update side by side share one nested canvas and one extra draw; otherwise the widget.
        /// </summary>
        public static Canvas IsolateRow(GameObject widget, bool interactive = false)
        {
            return Application.isPlaying ? IsolateNow(RowOf(widget), interactive) : null;
        }

        /// <summary>The object <see cref="IsolateRow"/> isolates: the parent layout group, or the widget itself.</summary>
        public static GameObject RowOf(GameObject widget)
        {
            if (widget == null) return null;
            Transform parent = widget.transform.parent;
            if (parent == null || !parent.TryGetComponent(out ILayoutGroup _)) return widget;
            // A row that already is a nested canvas stays as it is; a root canvas laid out as a group is a whole screen.
            return parent.TryGetComponent(out Canvas canvas) && canvas.isRootCanvas ? widget : parent.gameObject;
        }

        /// <summary><see cref="Isolate"/> without the play mode check (EditMode tests; runtime code calls Isolate).</summary>
        public static Canvas IsolateNow(GameObject widget, bool interactive)
        {
            if (widget == null) return null;
            if (widget.TryGetComponent(out Canvas own)) return own;
            Transform parent = widget.transform.parent;
            Canvas parentCanvas = parent != null ? parent.GetComponentInParent<Canvas>(true) : null;
            if (parentCanvas == null) return null;

            Canvas canvas = widget.AddComponent<Canvas>();
            // TMP and the UI kit shaders read extra vertex streams: the nested canvas must export the same ones.
            canvas.additionalShaderChannels = parentCanvas.additionalShaderChannels | parentCanvas.rootCanvas.additionalShaderChannels;
            canvas.vertexColorAlwaysGammaSpace = parentCanvas.vertexColorAlwaysGammaSpace;

            if (interactive || HasRaycastTarget(widget))
            {
                var raycaster = widget.AddComponent<GraphicRaycaster>();
                GraphicRaycaster source = parentCanvas.GetComponentInParent<GraphicRaycaster>(true);
                if (source != null)
                {
                    raycaster.ignoreReversedGraphics = source.ignoreReversedGraphics;
                    raycaster.blockingObjects = source.blockingObjects;
                    raycaster.blockingMask = source.blockingMask;
                }
            }
            return canvas;
        }

        private static bool HasRaycastTarget(GameObject widget)
        {
            Graphic[] graphics = widget.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i].raycastTarget) return true;
            }
            return false;
        }
    }
}
