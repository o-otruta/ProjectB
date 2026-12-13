using UnityEngine;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7d, "Пропитка" (imbue): a physical hero projectile or orbital flying through a surface or a cloud
    /// takes its element. The newest puddle under the point wins, and a later puddle replaces the element taken from
    /// an earlier one. A projectile that already carries an element keeps it over a puddle it would react with:
    /// a fire arrow crossing poison stays fire and explodes the poison where it lands, instead of turning into a
    /// poison arrow at the edge of the puddle. Pure look-up on the surface grid, no allocations.
    /// </summary>
    public static class ElementImbue
    {
        /// <summary>The element a projectile carrying <paramref name="carried"/> has after this point.</summary>
        public static Element Resolve(ElementalSystem system, Vector3 position, Element carried)
        {
            if (system == null || !system.HasEnvironment) return carried;
            Element found = ElementAt(system, position);
            if (found == Element.None || found == carried) return carried;
            if (carried != Element.None && ElementRules.Reacts(carried, found)) return carried;
            return found;
        }

        /// <summary>Samples the flight path at half-cell intervals so a projectile can cross a puddle in one frame.</summary>
        public static Element ResolveAlongPath(ElementalSystem system, Vector3 from, Vector3 to, Element carried)
        {
            if (system == null || !system.HasEnvironment) return carried;
            Vector3 delta = to - from;
            float distance = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);
            int steps = Mathf.Max(1, Mathf.CeilToInt(distance * (2f * SurfaceCellMap.InvCellSize)));
            for (int i = 0; i <= steps; i++)
            {
                carried = Resolve(system, from + delta * ((float)i / steps), carried);
            }
            return carried;
        }

        /// <summary>Element of the newest surface at the point, else of the newest cloud; None when there is neither.</summary>
        public static Element ElementAt(ElementalSystem system, Vector3 position)
        {
            if (system == null || !system.HasEnvironment) return Element.None;
            if (system.Surfaces.TryGetNewestAt(position, out SurfaceType surface, out _))
            {
                return SurfaceRules.ElementOf(surface);
            }
            return system.Clouds.TryGetNewestAt(position, out CloudType cloud) ? SurfaceRules.ElementOf(cloud) : Element.None;
        }

        /// <summary>
        /// Where a projectile carrying an element lands, it touches the surfaces around that point with it: fire
        /// explodes poison and lights tar under the enemy it hit, lightning electrifies the water there. The imbue
        /// carries only the element: what the reaction deals comes from <see cref="ElementPower"/> (22.4a). An enemy
        /// shot (22.4i) touches as the enemy's; a mix with anything of the hero still belongs to the hero.
        /// </summary>
        public static void TouchAtImpact(ElementalSystem system, Element element, Vector3 position,
            ElementOwner owner = ElementOwner.Hero)
        {
            if (system == null || element == Element.None || !system.HasEnvironment) return;
            system.Surfaces.Touch(element, position, system.ReactionConfig.projectileTouchRadius, owner);
        }
    }

    /// <summary>
    /// Sprint 21.7d: colours a projectile, an orbital, a tornado or a beam totem by the element it carries. Writes a
    /// per-material property block: the element tint (VoxelLit <c>_StatusTint</c> and rim, a base colour multiplier
    /// for other lit materials) and an element-coloured glow on emissive materials. Element None clears the blocks,
    /// so a renderer-wide block (Orbital Sword Overdrive glow) shows again. Built once per pooled object.
    /// The same look as a material copy, for objects that keep one element for life — <see cref="CreateTintedCopy"/>.
    /// </summary>
    public sealed class ElementTint
    {
        private static readonly int StatusTintId = Shader.PropertyToID("_StatusTint");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private struct Slot
        {
            public Renderer Renderer;
            public int Index;
            public bool VoxelLit;
            public bool Emissive;
            public bool HasBaseColor;
            public Color BaseColor;
        }

        private readonly Slot[] slots;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        public Element Shown { get; private set; }
        public int SlotCount => slots.Length;

        public ElementTint(GameObject root)
        {
            Renderer[] renderers = root != null ? root.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();
            int count = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (IsTintable(renderers[i])) count += renderers[i].sharedMaterials.Length;
            }

            slots = new Slot[count];
            int n = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!IsTintable(r)) continue;
                Material[] materials = r.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material mat = materials[m];
                    bool voxel = mat != null && mat.HasProperty(StatusTintId);
                    bool hasBase = mat != null && mat.HasProperty(BaseColorId);
                    slots[n++] = new Slot
                    {
                        Renderer = r,
                        Index = m,
                        VoxelLit = voxel,
                        Emissive = IsEmissive(mat, voxel),
                        HasBaseColor = hasBase,
                        BaseColor = hasBase ? mat.GetColor(BaseColorId) : Color.white
                    };
                }
            }
        }

        /// <summary>Renderers the element look applies to (mesh and skinned mesh, not particles or lines).</summary>
        public static bool IsTintable(Renderer r) => r is MeshRenderer || r is SkinnedMeshRenderer;

        public void Show(Element element, ElementConfig config)
        {
            if (element == Shown) return;
            Shown = element;
            if (config == null) config = ElementConfig.Default;
            Color c = config.GetElementColor(element);
            float strength = config.imbueTintStrength;
            Color multiplier = Color.Lerp(Color.white, c, strength);
            Color glow = Glow(c, config);

            for (int i = 0; i < slots.Length; i++)
            {
                ref Slot s = ref slots[i];
                if (s.Renderer == null) continue;
                if (element == Element.None)
                {
                    s.Renderer.SetPropertyBlock(null, s.Index);
                    continue;
                }

                block.Clear();
                if (s.VoxelLit)
                {
                    block.SetColor(StatusTintId, Tint(c, strength));
                    block.SetColor(RimColorId, Rim(c));
                }
                else if (s.HasBaseColor)
                {
                    block.SetColor(BaseColorId, s.BaseColor * multiplier);
                }
                if (s.Emissive) block.SetColor(EmissionColorId, glow);
                s.Renderer.SetPropertyBlock(block, s.Index);
            }
        }

        /// <summary>
        /// A copy of <paramref name="source"/> in the element's colours: the look <see cref="Show"/> gives with a property
        /// block, baked into a material (22.4i, enemy shots of one element). The renderer that wears it stays on the SRP
        /// Batcher path. Allocates the copy: call when the object is created, not per shot.
        /// </summary>
        public static Material CreateTintedCopy(Material source, Element element, ElementConfig config)
        {
            if (source == null) return null;
            if (config == null) config = ElementConfig.Default;
            var copy = new Material(source) { name = source.name + " (" + element + ")" };
            if (element == Element.None) return copy;

            Color c = config.GetElementColor(element);
            float strength = config.imbueTintStrength;
            bool voxel = copy.HasProperty(StatusTintId);
            if (voxel)
            {
                copy.SetColor(StatusTintId, Tint(c, strength));
                copy.SetColor(RimColorId, Rim(c));
            }
            else if (copy.HasProperty(BaseColorId))
            {
                copy.SetColor(BaseColorId, copy.GetColor(BaseColorId) * Color.Lerp(Color.white, c, strength));
            }
            if (IsEmissive(copy, voxel)) copy.SetColor(EmissionColorId, Glow(c, config));
            return copy;
        }

        private static bool IsEmissive(Material mat, bool voxel) =>
            mat != null && mat.HasProperty(EmissionColorId) &&
            (mat.IsKeywordEnabled("_EMISSION") || (voxel && mat.GetColor(EmissionColorId).maxColorComponent > 0.05f));

        private static Color Tint(Color c, float strength) => new Color(c.r, c.g, c.b, strength);

        private static Color Rim(Color c) => new Color(c.r, c.g, c.b, 0.9f);

        private static Color Glow(Color c, ElementConfig config)
        {
            Color glow = c * config.imbueEmission;
            glow.a = 1f;
            return glow;
        }
    }
}
