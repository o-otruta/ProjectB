using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// 22.4i: shared element-coloured copies of materials for pooled objects that carry one element for life (enemy
    /// shots: one pool per weapon and element). One copy per source material and element, coloured as
    /// <see cref="ElementTint"/> colours an imbued hero shot (<see cref="ElementTint.CreateTintedCopy"/>), put on the
    /// object once, when its pool creates it. Unlike a property block, the renderers stay on the SRP Batcher path (21.9)
    /// and a shot writes no material property. The owner disposes the set, which destroys the copies.
    /// </summary>
    public sealed class ElementMaterialSet : IDisposable
    {
        // Element.None .. Element.Tar.
        private const int ElementSlots = 7;

        private readonly Dictionary<Material, Material[]> copies = new Dictionary<Material, Material[]>();
        private readonly ElementConfig config;

        public ElementMaterialSet(ElementConfig config)
        {
            this.config = config;
        }

        /// <summary>Copies made so far (tests).</summary>
        public int CopyCount { get; private set; }

        /// <summary>The copy of <paramref name="source"/> in <paramref name="element"/>'s colours; the source itself for None.</summary>
        public Material Get(Material source, Element element)
        {
            int slot = (int)element;
            if (source == null || slot <= 0 || slot >= ElementSlots) return source;
            if (!copies.TryGetValue(source, out Material[] row))
            {
                row = new Material[ElementSlots];
                copies.Add(source, row);
            }
            if (row[slot] == null)
            {
                row[slot] = ElementTint.CreateTintedCopy(source, element, config != null ? config : ElementConfig.Default);
                CopyCount++;
            }
            return row[slot];
        }

        /// <summary>
        /// Dresses every mesh renderer under <paramref name="root"/> in <paramref name="element"/>'s copies. Allocates
        /// (the material arrays, new copies): call once, when the object is created.
        /// </summary>
        public void Apply(GameObject root, Element element)
        {
            if (root == null || element == Element.None) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (!ElementTint.IsTintable(renderer)) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++) materials[m] = Get(materials[m], element);
                renderer.sharedMaterials = materials;
            }
        }

        public void Dispose()
        {
            foreach (Material[] row in copies.Values)
            {
                for (int i = 0; i < row.Length; i++)
                {
                    if (row[i] == null) continue;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(row[i]);
                    else UnityEngine.Object.DestroyImmediate(row[i]);
                }
            }
            copies.Clear();
            CopyCount = 0;
        }
    }
}
