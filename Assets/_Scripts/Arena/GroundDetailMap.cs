using ProjectB.Data;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>Bakes the coloured footprint of small debris into the ground once per arena.</summary>
    internal sealed class GroundDetailMap
    {
        private static readonly int MapId = Shader.PropertyToID("_GroundDetails");
        private static readonly int RectId = Shader.PropertyToID("_GroundDetailRect");
        private static readonly int CellsId = Shader.PropertyToID("_GroundDetailCells");

        private readonly GroundDetailConfig config;
        private readonly int resolution;
        private readonly float halfSize;
        private readonly float metresPerPixel;
        private readonly GroundRootMap roots;
        private byte[] pixels;
        private Texture2D texture;

        public GroundDetailMap(GroundDetailConfig config, float arenaSize, int seed)
        {
            this.config = config;
            halfSize = arenaSize * 0.5f;
            int maxSize = Mathf.Min(2048, SystemInfo.maxTextureSize);
            resolution = Mathf.Clamp(Mathf.CeilToInt(arenaSize * config.PixelsPerMetre), 1, maxSize);
            metresPerPixel = arenaSize / resolution;
            if (config.HasRootInk) roots = new GroundRootMap(config, arenaSize, seed);
        }

        public void Add(GameObject prefab, Transform placement)
        {
            roots?.Add(prefab, placement.position);
            AddDecoration(prefab, placement.localToWorldMatrix);
            if (config.Stamps == null) return;

            foreach (GroundDetailConfig.Stamp stamp in config.Stamps)
            {
                if (stamp?.Prefabs == null || System.Array.IndexOf(stamp.Prefabs, prefab) < 0) continue;
                Paint(stamp, placement);
            }
        }

        public void AddDecoration(GameObject prefab, Matrix4x4 placement)
        {
            roots?.Add(prefab, placement.GetColumn(3));
            if (config.MushroomHalos == null) return;

            foreach (GroundDetailConfig.MushroomHalo halo in config.MushroomHalos)
            {
                if (halo == null || halo.Prefab != prefab || halo.Radius <= 0f || halo.Strength <= 0f) continue;

                Vector3 centre = placement.MultiplyPoint3x4(new Vector3(halo.LocalCenter.x, 0f, halo.LocalCenter.y));
                Vector3 scale = placement.lossyScale;
                float radius = halo.Radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                if (radius > 0f) PaintHalo(centre, radius, halo.Strength);
            }
        }

        private void PaintHalo(Vector3 centre, float radius, float strength)
        {
            pixels ??= new byte[resolution * resolution];
            int minX = Mathf.Max(0, ToPixel(centre.x - radius));
            int maxX = Mathf.Min(resolution - 1, ToPixel(centre.x + radius));
            int minZ = Mathf.Max(0, ToPixel(centre.z - radius));
            int maxZ = Mathf.Min(resolution - 1, ToPixel(centre.z + radius));
            float inverseRadiusSquared = 1f / (radius * radius);
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = ToWorld(x) - centre.x;
                    float dz = ToWorld(z) - centre.z;
                    float falloff = Mathf.Clamp01(1f - (dx * dx + dz * dz) * inverseRadiusSquared);
                    int energy = Mathf.RoundToInt(falloff * falloff * strength * 247f);
                    if (energy == 0) continue;
                    int index = z * resolution + x;
                    // The first few indices are reserved for opaque bone and stone stamps.
                    byte existing = pixels[index];
                    if (existing == 0 || existing > 8) pixels[index] = (byte)Mathf.Max(existing, 8 + energy);
                }
            }
        }

        private void Paint(GroundDetailConfig.Stamp stamp, Transform placement)
        {
            if (stamp.Rows == null || stamp.Rows.Length == 0 || stamp.Size.x <= 0f || stamp.Size.y <= 0f) return;
            pixels ??= new byte[resolution * resolution];

            Vector3 centre = placement.TransformPoint(stamp.LocalCenter.x, 0f, stamp.LocalCenter.y);
            Vector3 right = placement.TransformVector(Vector3.right * (stamp.Size.x * 0.5f));
            Vector3 forward = placement.TransformVector(Vector3.forward * (stamp.Size.y * 0.5f));
            float extentX = Mathf.Abs(right.x) + Mathf.Abs(forward.x);
            float extentZ = Mathf.Abs(right.z) + Mathf.Abs(forward.z);
            int minX = Mathf.Max(0, ToPixel(centre.x - extentX));
            int maxX = Mathf.Min(resolution - 1, ToPixel(centre.x + extentX));
            int minZ = Mathf.Max(0, ToPixel(centre.z - extentZ));
            int maxZ = Mathf.Min(resolution - 1, ToPixel(centre.z + extentZ));
            Vector2 inverseSize = new(1f / stamp.Size.x, 1f / stamp.Size.y);
            Matrix4x4 inverse = placement.worldToLocalMatrix;

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector3 point = inverse.MultiplyPoint3x4(new Vector3(ToWorld(x), centre.y, ToWorld(z)));
                    float u = (point.x - stamp.LocalCenter.x) * inverseSize.x + 0.5f;
                    float v = (point.z - stamp.LocalCenter.y) * inverseSize.y + 0.5f;
                    if (u < 0f || u >= 1f || v < 0f || v >= 1f) continue;

                    string row = stamp.Rows[(int)(v * stamp.Rows.Length)];
                    if (string.IsNullOrEmpty(row)) continue;
                    int shade = row[(int)(u * row.Length)] - '0';
                    if (shade >= 1 && shade <= 4) pixels[z * resolution + x] = (byte)shade;
                }
            }
        }

        public void Bind()
        {
            roots?.Bind();
            if (pixels == null) return;

            texture = new Texture2D(resolution, resolution, TextureFormat.R8, false, true)
            {
                name = "Arena Ground Details",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(false, true);
            pixels = null;

            float inverseSize = 0.5f / halfSize;
            Shader.SetGlobalTexture(MapId, texture);
            Shader.SetGlobalVector(RectId, new Vector4(-halfSize, -halfSize, inverseSize, inverseSize));
            Shader.SetGlobalFloat(CellsId, resolution);
        }

        public void Release()
        {
            roots?.Release();
            if (texture == null) return;
            if (Shader.GetGlobalTexture(MapId) == texture)
            {
                Shader.SetGlobalVector(RectId, Vector4.zero);
                Shader.SetGlobalTexture(MapId, null);
            }
            if (Application.isPlaying) Object.Destroy(texture);
            else Object.DestroyImmediate(texture);
            texture = null;
        }

        private int ToPixel(float metres) => Mathf.FloorToInt((metres + halfSize) / metresPerPixel);
        private float ToWorld(int pixel) => (pixel + 0.5f) * metresPerPixel - halfSize;
    }
}
