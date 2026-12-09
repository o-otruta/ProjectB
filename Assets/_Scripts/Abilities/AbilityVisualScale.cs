using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>Stores the authored visual size across pooled spawns.</summary>
    internal struct AbilityVisualScale
    {
        private Transform visual;
        private Vector3 baseScale;

        /// <summary>
        /// Resolves the visual child once. Call it from <c>Awake</c>: the first managed access to a Transform allocates its
        /// wrapper, and a pooled instance should pay that while its pool is built, not on its first spawn in a fight.
        /// </summary>
        public void Bind(Transform root)
        {
            if (visual != null || root == null) return;
            visual = root.Find("Visuals");
            if (visual != null) baseScale = visual.localScale;
        }

        public void Apply(Transform root, float multiplier)
        {
            if (visual == null)
            {
                Bind(root);
                if (visual == null) return;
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
