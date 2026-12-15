using System.Collections.Generic;
using System.IO;
using UnityEditor;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// 22.3g4 follow-up (backlog 59): a voxel OBJ exported as "palette" + "palette_glow" imports as two submeshes, one
    /// draw each. On import, submesh 0 is widened to the whole index buffer (base faces, then glow faces); submesh 1
    /// keeps the glow faces. A renderer with the usual two materials draws the glow faces twice with identical depth,
    /// which looks the same; a renderer given one merged material (<see cref="GlowSubmeshMerge"/>:
    /// the base material with the glow material's masked emission) draws the whole model in one call. Only the import
    /// cache changes; the OBJ files stay untouched, and no vertex or index data is copied.
    /// <para>
    /// Only models marked by <see cref="GlowMaskBaker"/> (importer user data <see cref="Marker"/>): the meshes of
    /// non-boss enemies. Elsewhere a renderer may draw the model with one material of its own (a transparent cloud
    /// body, a tinted copy), and submesh 0 would then cover the glow faces with it.
    /// </para>
    /// </summary>
    public sealed class VoxelGlowSubmeshPostprocessor : AssetPostprocessor
    {
        public const string Marker = "glow-merge";
        private const string Root = "Assets/_VoxelModels/";

        public override uint GetVersion() => 3;

        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Root) || !assetPath.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase)) return;
            if (assetImporter.userData != Marker || !HasBaseThenGlow(assetPath)) return;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh != null) CoverGlowWithBase(filter.sharedMesh);
            }
        }

        /// <summary>
        /// Widens submesh 0 over submesh 1 when they lie back to back in the index buffer (how the OBJ importer lays
        /// them out). Returns false and changes nothing for any other layout.
        /// </summary>
        public static bool CoverGlowWithBase(Mesh mesh)
        {
            if (mesh == null || mesh.subMeshCount != 2) return false;
            if (GlowSubmeshMerge.BaseCoversGlow(mesh)) return true;
            SubMeshDescriptor body = mesh.GetSubMesh(0);
            SubMeshDescriptor glow = mesh.GetSubMesh(1);
            if (body.topology != MeshTopology.Triangles || glow.topology != MeshTopology.Triangles ||
                body.baseVertex != glow.baseVertex || body.indexStart + body.indexCount != glow.indexStart)
            {
                return false;
            }

            var whole = new SubMeshDescriptor(body.indexStart, body.indexCount + glow.indexCount, MeshTopology.Triangles)
            {
                baseVertex = body.baseVertex
            };
            mesh.SetSubMesh(0, whole);
            return true;
        }

        /// <summary>The OBJ uses exactly two materials, the second one a glow material ("palette_glow", "palette_glow_X").</summary>
        private static bool HasBaseThenGlow(string path)
        {
            var order = new List<string>(2);
            foreach (string line in File.ReadLines(path))
            {
                if (!line.StartsWith("usemtl ")) continue;
                string name = line.Substring(7).Trim();
                if (!order.Contains(name)) order.Add(name);
                if (order.Count > 2) return false;
            }
            return order.Count == 2 && !order[0].Contains("_glow") && order[1].Contains("_glow");
        }
    }
}
