using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Visuals
{
    /// <summary>
    /// One draw per voxel model instead of two (backlog task 59). A voxel model has a body material and a "_Glow"
    /// twin: the same <c>VoxelLit</c> material with <c>_EMISSION</c> on, drawn over a small glow submesh. Each enemy
    /// therefore cost two forward and two shadow draws: on the Lenovo tablet in the dense fight, dropping the glow
    /// draws saved ~0.9 ms of the main thread's ~22 ms render.
    /// <para>
    /// The import puts every face into submesh 0 (<c>VoxelGlowSubmeshPostprocessor</c>), and the glow material's
    /// emission map is the palette with every non-glow colour black (<c>GlowMaskBaker</c>). The body material plus
    /// that masked emission therefore looks exactly like the pair, and a renderer given only it draws submesh 0, the
    /// whole model, once. Emission is added after lighting in <c>VoxelLit</c>, so the glow faces get the same colour.
    /// </para>
    /// Anything that does not match this layout keeps its two materials. Allocates: call once per renderer, when the
    /// pool creates the object. The merged materials are shared by every renderer with the same pair.
    /// </summary>
    public static class GlowSubmeshMerge
    {
        public const string EmissionKeyword = "_EMISSION";

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Dictionary<(Material body, Material glow), Material> Merged =
            new Dictionary<(Material body, Material glow), Material>();

        /// <summary>Merges every renderer that can be merged; returns how many were.</summary>
        public static int Apply(Renderer[] renderers)
        {
            if (renderers == null) return 0;
            int merged = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (TryMerge(renderers[i])) merged++;
            }
            return merged;
        }

        /// <summary>Gives the renderer the merged material in place of its body + glow pair.</summary>
        public static bool TryMerge(Renderer renderer)
        {
            if (!(renderer is MeshRenderer) || !renderer.TryGetComponent(out MeshFilter filter)) return false;
            if (!BaseCoversGlow(filter.sharedMesh)) return false;
            Material[] materials = renderer.sharedMaterials;
            if (materials.Length != 2) return false;
            Material merged = GetMerged(materials[0], materials[1]);
            if (merged == null) return false;
            renderer.sharedMaterials = new[] { merged };
            return true;
        }

        /// <summary>
        /// Submesh 0 holds every face, submesh 1 the glow faces again (the import layout of a voxel model with glow).
        /// Every mesh the renderer may show later (animation frames, poses) is imported the same way.
        /// </summary>
        public static bool BaseCoversGlow(Mesh mesh)
        {
            if (mesh == null || mesh.subMeshCount != 2) return false;
            SubMeshDescriptor whole = mesh.GetSubMesh(0);
            SubMeshDescriptor glow = mesh.GetSubMesh(1);
            return whole.topology == MeshTopology.Triangles && glow.topology == MeshTopology.Triangles &&
                   whole.baseVertex == glow.baseVertex && whole.indexStart <= glow.indexStart &&
                   whole.indexStart + whole.indexCount >= glow.indexStart + glow.indexCount;
        }

        /// <summary>
        /// The glow material is the body material's twin: same shader and palette, the same keywords plus
        /// <c>_EMISSION</c>, and an emission map that is a mask (not the palette itself, which would light the body).
        /// </summary>
        public static bool CanMerge(Material body, Material glow)
        {
            if (body == null || glow == null || body == glow || body.shader != glow.shader) return false;
            if (!body.HasProperty(EmissionMapId) || !body.HasProperty(BaseMapId)) return false;
            if (body.IsKeywordEnabled(EmissionKeyword) || !glow.IsKeywordEnabled(EmissionKeyword)) return false;
            Texture palette = body.GetTexture(BaseMapId);
            Texture mask = glow.GetTexture(EmissionMapId);
            if (palette == null || mask == null || mask == palette || glow.GetTexture(BaseMapId) != palette) return false;
            return SameKeywordsBesidesEmission(body, glow);
        }

        /// <summary>The shared merged material for this pair, or null when the pair cannot be merged.</summary>
        public static Material GetMerged(Material body, Material glow)
        {
            if (Merged.TryGetValue((body, glow), out Material cached) && cached != null) return cached;
            if (!CanMerge(body, glow)) return null;

            var merged = new Material(body) { name = body.name + " + Glow" };
            merged.EnableKeyword(EmissionKeyword);
            merged.SetTexture(EmissionMapId, glow.GetTexture(EmissionMapId));
            merged.SetColor(EmissionColorId, glow.GetColor(EmissionColorId));
            merged.globalIlluminationFlags = glow.globalIlluminationFlags;
            Merged[(body, glow)] = merged;
            return merged;
        }

        private static bool SameKeywordsBesidesEmission(Material body, Material glow)
        {
            string[] bodyKeywords = body.shaderKeywords;
            string[] glowKeywords = glow.shaderKeywords;
            int glowOthers = 0;
            for (int i = 0; i < glowKeywords.Length; i++)
            {
                if (glowKeywords[i] == EmissionKeyword) continue;
                glowOthers++;
                if (System.Array.IndexOf(bodyKeywords, glowKeywords[i]) < 0) return false;
            }
            return glowOthers == bodyKeywords.Length;
        }
    }
}
