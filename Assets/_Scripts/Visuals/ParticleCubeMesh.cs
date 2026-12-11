using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// The cube mesh for voxel-style mesh particles: death debris, status sparks, puddle embers and drops, ground
    /// bubbles, hit bursts. WebGL 2 has no compute buffers, so Unity cannot instance mesh particles there and
    /// transforms every vertex of every live particle on the CPU each frame. The built-in cube has 24 vertices
    /// (four per face, for flat normals and per-face UVs). An unlit material without a texture draws each cube as a
    /// flat silhouette, so for it a cube with 8 shared corners gives the same pixels at a third of the vertex work.
    /// </summary>
    public static class ParticleCubeMesh
    {
        private const string UnlitParticleShader = "Universal Render Pipeline/Particles/Unlit";
        private const string GlowParticleShader = "ProjectB/ElementGlowParticle";
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private static Mesh lightCube;

        /// <summary>The cube for particles drawn with <paramref name="material"/>.</summary>
        public static Mesh For(Material material) => DrawsFlatSilhouette(material) ? LightCube : BuiltinCube;

        /// <summary>Unity's cube: 24 vertices with flat normals and per-face UVs.</summary>
        public static Mesh BuiltinCube => Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        /// <summary>The same unit cube with 8 shared corners and the same 12 triangles.</summary>
        public static Mesh LightCube
        {
            get
            {
                if (lightCube == null) lightCube = Build();
                return lightCube;
            }
        }

        /// <summary>
        /// True when the material's pixels depend on neither normals nor UVs: an unlit particle shader of the project
        /// with no texture (the default white texture samples the same everywhere). Lit or textured materials keep
        /// the built-in cube.
        /// </summary>
        public static bool DrawsFlatSilhouette(Material material)
        {
            if (material == null || material.shader == null) return false;
            string shader = material.shader.name;
            if (shader != UnlitParticleShader && shader != GlowParticleShader) return false;
            return !HasTexture(material, BaseMapId) && !HasTexture(material, MainTexId);
        }

        private static bool HasTexture(Material material, int id) => material.HasTexture(id) && material.GetTexture(id) != null;

        private static Mesh Build()
        {
            var vertices = new Vector3[8];
            var normals = new Vector3[8];
            var uvs = new Vector2[8];
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                vertices[i] = corner;
                // Only the PC renderer's SSAO reads particle normals (its depth-normals pass); corners point outwards.
                normals[i] = corner.normalized;
                uvs[i] = new Vector2(0.5f, 0.5f);
            }

            // Corners of each face (bits: x = 1, y = 2, z = 4), wound so that the face looks outwards.
            int[][] faces =
            {
                new[] { 1, 3, 7, 5 }, // +X
                new[] { 0, 4, 6, 2 }, // -X
                new[] { 2, 6, 7, 3 }, // +Y
                new[] { 0, 1, 5, 4 }, // -Y
                new[] { 4, 5, 7, 6 }, // +Z
                new[] { 0, 2, 3, 1 }, // -Z
            };
            var triangles = new int[36];
            int t = 0;
            for (int f = 0; f < faces.Length; f++)
            {
                int[] q = faces[f];
                AddOutward(triangles, ref t, vertices, q[0], q[1], q[2]);
                AddOutward(triangles, ref t, vertices, q[0], q[2], q[3]);
            }

            var mesh = new Mesh { name = "ParticleCube8", hideFlags = HideFlags.DontSave };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            // Stays readable: the particle system reads the vertices on the CPU every frame.
            return mesh;
        }

        /// <summary>Unity draws the clockwise side: the cross product of the edges must point away from the centre.</summary>
        private static void AddOutward(int[] triangles, ref int t, Vector3[] v, int a, int b, int c)
        {
            Vector3 normal = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            Vector3 centre = (v[a] + v[b] + v[c]) / 3f;
            if (Vector3.Dot(normal, centre) < 0f) (b, c) = (c, b);
            triangles[t++] = a;
            triangles[t++] = b;
            triangles[t++] = c;
        }
    }
}
