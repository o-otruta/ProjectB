using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>Stores the authored visual size across pooled spawns.</summary>
    internal struct AbilityVisualScale
    {
        private Transform visual;
        private Vector3 baseScale;

        public void Apply(Transform root, float multiplier)
        {
            if (visual == null)
            {
                visual = root.Find("Visuals");
                if (visual == null) return;
                baseScale = visual.localScale;
            }
            visual.localScale = baseScale * multiplier;
        }

        public static GameObject CreatePlaceholder(string name, Transform parent, PrimitiveType shape,
            Vector3 size, Material material = null, bool receiveShadows = true)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var visual = GameObject.CreatePrimitive(shape);
            visual.name = "Visuals";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = size;
            var collider = visual.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider);
            }

            var renderer = visual.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = receiveShadows;
            if (material != null) renderer.sharedMaterial = material;
            return root;
        }
    }
}
