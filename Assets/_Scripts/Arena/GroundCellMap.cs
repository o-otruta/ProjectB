using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// Mobile Web perf: bakes everything ProjectB/ArenaGround derives from the tile alone (path, lawn moss, prop occlusion,
    /// grass coverage, stone tilt and variation, patches, the 8x8 moss cap mask and, on the grass mosaic, the 8x8 grass
    /// voxel mask) into one texel per tile, once per arena.
    /// The bake runs the shader's own BakeCells / BakeMoss passes on the GPU, so the values match the procedural code;
    /// the floor pass and each relief-trace step then read them with texel fetches instead of recomputing noise.
    /// Needs <see cref="GroundOcclusionMap"/> bound first (moss and occlusion come from it).
    /// </summary>
    public sealed class GroundCellMap
    {
        private const string CellsPassName = "BakeCells";
        private const string MossPassName = "BakeMoss";
        private const int MaxTexels = 2048; // WebGL2 guaranteed texture size
        private const int Margin = 3;       // brick row offset + relief parallax neighbours
        private const string MosaicKeyword = "_GROUND_MOSAIC";
        private const int GrassLo = 5;      // TextureIds of the grass voxel mask, only with the grass mosaic

        private static readonly int RectId = Shader.PropertyToID("_GroundCellRect");
        private static readonly int[] TextureIds =
        {
            Shader.PropertyToID("_GroundCells0"),
            Shader.PropertyToID("_GroundCells1"),
            Shader.PropertyToID("_GroundCells2"),
            Shader.PropertyToID("_GroundMossLo"),
            Shader.PropertyToID("_GroundMossHi"),
            Shader.PropertyToID("_GroundGrassLo"),
            Shader.PropertyToID("_GroundGrassHi"),
        };

        private readonly RenderTexture[] textures = new RenderTexture[TextureIds.Length];
        private Vector4 rect;

        public int TexelsPerSide => (int)rect.z;

        /// <summary>Bakes the map for a square floor of <paramref name="floorSize"/> metres centred on the origin.</summary>
        public static GroundCellMap Bake(Material floorMaterial, float floorSize)
        {
            if (floorMaterial == null || floorMaterial.shader == null) return null;
            int cellsPass = floorMaterial.FindPass(CellsPassName);
            int mossPass = floorMaterial.FindPass(MossPassName);
            if (cellsPass < 0 || mossPass < 0) return null;

            float tile = Mathf.Max(0.05f, floorMaterial.HasFloat("_TileSize") ? floorMaterial.GetFloat("_TileSize") : 1f);
            float half = floorSize * 0.5f;
            int first = Mathf.FloorToInt(-half / tile) - Margin;
            int size = Mathf.CeilToInt(floorSize / tile) + Margin * 2 + 1;
            if (size > MaxTexels)
            {
                Debug.LogError($"[GroundCellMap] Floor needs {size} texels per side (max {MaxTexels}); increase _TileSize.");
                return null;
            }

            var map = new GroundCellMap { rect = new Vector4(first, first, size, 1f) };
            bool mosaic = floorMaterial.IsKeywordEnabled(MosaicKeyword);
            int count = mosaic ? map.textures.Length : GrassLo;
            for (int i = 0; i < count; i++)
            {
                var texture = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = "GroundCellMap_" + i,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                texture.Create();
                map.textures[i] = texture;
            }

            // The bake passes read the cell origin from the global rect.
            Shader.SetGlobalVector(RectId, map.rect);

            RenderTexture previous = RenderTexture.active;
            // Moss first: on the grass mosaic it also bakes the grass voxel mask, from which BakeCells reads whether a
            // tile is all, partly or not grass.
            Graphics.SetRenderTarget(
                mosaic
                    ? new[]
                    {
                        map.textures[3].colorBuffer, map.textures[4].colorBuffer,
                        map.textures[GrassLo].colorBuffer, map.textures[GrassLo + 1].colorBuffer
                    }
                    : new[] { map.textures[3].colorBuffer, map.textures[4].colorBuffer },
                map.textures[3].depthBuffer);
            if (floorMaterial.SetPass(mossPass)) Graphics.DrawProceduralNow(MeshTopology.Triangles, 3);
            if (mosaic)
            {
                Shader.SetGlobalTexture(TextureIds[GrassLo], map.textures[GrassLo]);
                Shader.SetGlobalTexture(TextureIds[GrassLo + 1], map.textures[GrassLo + 1]);
            }

            Graphics.SetRenderTarget(
                new[] { map.textures[0].colorBuffer, map.textures[1].colorBuffer, map.textures[2].colorBuffer },
                map.textures[0].depthBuffer);
            if (floorMaterial.SetPass(cellsPass)) Graphics.DrawProceduralNow(MeshTopology.Triangles, 3);
            RenderTexture.active = previous;

            map.Bind();
            return map;
        }

        public void Bind()
        {
            Shader.SetGlobalVector(RectId, rect);
            // Maps without the grass mosaic have no grass mask: their floor never reads it.
            for (int i = 0; i < textures.Length; i++) Shader.SetGlobalTexture(TextureIds[i], textures[i]);
        }

        /// <summary>Unbinds and destroys the render textures.</summary>
        public void Release()
        {
            Shader.SetGlobalVector(RectId, Vector4.zero);
            for (int i = 0; i < textures.Length; i++)
            {
                if (textures[i] == null) continue;
                textures[i].Release();
                if (Application.isPlaying) Object.Destroy(textures[i]);
                else Object.DestroyImmediate(textures[i]);
                textures[i] = null;
            }
        }
    }
}
