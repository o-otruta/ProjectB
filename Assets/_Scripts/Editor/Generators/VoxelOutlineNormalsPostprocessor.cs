using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Sprint 19.7.3: voxel meshes have one normal per cube face, so an inverted hull pushed along them splits
    /// at every edge. On import, bake the position-averaged ("smooth") normal of each vertex into UV3 for
    /// Hidden/ProjectB/VoxelOutline. Only the import cache changes; source OBJ files stay untouched.
    /// </summary>
    public sealed class VoxelOutlineNormalsPostprocessor : AssetPostprocessor
    {
        private const string Root = "Assets/_VoxelModels/";
        private const float WeldPrecision = 1000f;

        public override uint GetVersion() => 1;

        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Root)) return;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null) BakeSmoothNormals(filter.sharedMesh);
        }

        public static void BakeSmoothNormals(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            if (vertices.Length == 0 || normals.Length != vertices.Length) return;

            var sums = new Dictionary<Vector3Int, Vector3>(vertices.Length / 2);
            var keys = new Vector3Int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i] * WeldPrecision;
                var key = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
                keys[i] = key;
                sums.TryGetValue(key, out Vector3 sum);
                sums[key] = sum + normals[i];
            }

            var smooth = new List<Vector3>(vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 n = sums[keys[i]];
                smooth.Add(n.sqrMagnitude > 1e-8f ? n.normalized : normals[i]);
            }
            mesh.SetUVs(3, smooth);
        }
    }
}
