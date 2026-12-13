using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// An invisible, always-enabled graphic that keeps its canvas in uGUI's <see cref="GraphicRegistry"/>. When the last
    /// graphic of a canvas is disabled, the registry drops that canvas's set, and the next graphic enabled there
    /// allocates a new one: six managed allocations, and two more when the fourth graphic joins and the set's dictionary
    /// grows. A canvas whose pooled labels all switch off between bursts (reaction labels, text popups) paid that on
    /// every burst in combat. With this graphic the set lives as long as the canvas and keeps its capacity.
    /// It draws nothing and catches no rays.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GraphicRegistryAnchor : Graphic
    {
        public const string OBJECT_NAME = "GraphicRegistryAnchor";

        /// <summary>Adds the anchor to <paramref name="canvas"/> as an empty child, once.</summary>
        public static GraphicRegistryAnchor AddTo(Transform canvas)
        {
            if (canvas == null) return null;
            var existing = canvas.GetComponentInChildren<GraphicRegistryAnchor>(true);
            if (existing != null) return existing;

            var go = new GameObject(OBJECT_NAME, typeof(RectTransform));
            go.layer = canvas.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(canvas, false);
            rect.sizeDelta = Vector2.zero;
            return go.AddComponent<GraphicRegistryAnchor>();
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }
}
