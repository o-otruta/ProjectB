using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>
    /// The arena's canal layout (22.5a4) as an R8 texture of 1 m squares for ProjectB/ArenaGround (_GroundCanalMap,
    /// _GroundCanalRect = min corner xy, squares per side z). GroundCellMap bakes it into the per-tile floor data; the
    /// floor's forward pass also reads it for the glow of the liquid. An arena without canals binds nothing.
    /// </summary>
    public static class GroundCanalMap
    {
        private static readonly int MapId = Shader.PropertyToID("_GroundCanalMap");
        private static readonly int RectId = Shader.PropertyToID("_GroundCanalRect");

        public static Texture2D Bind(CanalLayout canals)
        {
            if (canals == null || canals.IsEmpty)
            {
                Unbind();
                return null;
            }

            var texture = new Texture2D(canals.Size, canals.Size, TextureFormat.R8, false, true)
            {
                name = "Ground Canals",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixelData(canals.Squares, 0);
            texture.Apply(false, true);
            Shader.SetGlobalTexture(MapId, texture);
            Shader.SetGlobalVector(RectId, new Vector4(canals.Origin, canals.Origin, canals.Size, 0f));
            return texture;
        }

        public static void Unbind()
        {
            Shader.SetGlobalTexture(MapId, Texture2D.blackTexture);
            Shader.SetGlobalVector(RectId, Vector4.zero);
        }

        public static void Release(ref Texture2D texture)
        {
            if (texture == null) return;
            Unbind();
            if (Application.isPlaying) Object.Destroy(texture);
            else Object.DestroyImmediate(texture);
            texture = null;
        }
    }
}
