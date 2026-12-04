using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Sprint 20.9e: staggered cobblestone tile grid shared with <c>Assets/_Shaders/ArenaGround.shader</c>
    /// (<c>RowOffset</c>, <c>CellOrigin</c>, <c>GridCell</c>) so seam grass wisps snap into real stone grooves.
    /// </summary>
    public static class CobblestoneGrid
    {
        /// <summary>
        /// Half-tile horizontal offset on odd rows. Matches <c>RowOffset(float row)</c> in
        /// <c>Assets/_Shaders/ArenaGround.shader</c>: <c>frac(row * 0.5)</c>.
        /// </summary>
        public static float RowOffset(float row)
        {
            float half = row * 0.5f;
            return half - Mathf.Floor(half);
        }

        public static Vector2Int WorldToCell(float worldX, float worldZ, float tileSize)
        {
            float tile = Mathf.Max(0.05f, tileSize);
            float gx = worldX / tile;
            float gz = worldZ / tile;
            float row = Mathf.Floor(gz);
            int rowInt = Mathf.FloorToInt(row);
            int colInt = Mathf.FloorToInt(gx - RowOffset(row));
            return new Vector2Int(colInt, rowInt);
        }

        public static Vector2 CellOrigin(int col, int row) => new Vector2(col + RowOffset(row), row);

        /// <summary>
        /// Snaps a world XZ coordinate onto the nearest horizontal row seam or staggered vertical stone seam,
        /// clamped away from T-junction corners so a narrow wisp stays inside the groove.
        /// </summary>
        public static void SnapToSeam(float worldX, float worldZ, float tileSize, bool horizontal, out float snappedX, out float snappedZ)
        {
            float tile = Mathf.Max(0.05f, tileSize);
            float gx = worldX / tile;
            float gz = worldZ / tile;
            float row = Mathf.Floor(gz);
            float rowOffset = RowOffset(row);
            float col = Mathf.Floor(gx - rowOffset);
            float localX = gx - (col + rowOffset);
            float localZ = gz - row;

            if (horizontal)
            {
                float seamRow = localZ >= 0.5f ? row + 1f : row;
                snappedX = (col + rowOffset + Mathf.Clamp(localX, 0.16f, 0.84f)) * tile;
                snappedZ = seamRow * tile;
            }
            else
            {
                float seamCol = localX >= 0.5f ? col + 1f : col;
                snappedX = (seamCol + rowOffset) * tile;
                snappedZ = (row + Mathf.Clamp(localZ, 0.16f, 0.84f)) * tile;
            }
        }

        /// <summary>Minimum world-space distance (m) from (worldX, worldZ) to the cell's staggered stone boundaries.</summary>
        public static float DistanceToNearestSeam(float worldX, float worldZ, float tileSize)
        {
            float tile = Mathf.Max(0.05f, tileSize);
            float gx = worldX / tile;
            float gz = worldZ / tile;
            float row = Mathf.Floor(gz);
            float rowOffset = RowOffset(row);
            float col = Mathf.Floor(gx - rowOffset);
            float localX = gx - (col + rowOffset);
            float localZ = gz - row;
            float dx = Mathf.Min(Mathf.Abs(localX), Mathf.Abs(1f - localX));
            float dz = Mathf.Min(Mathf.Abs(localZ), Mathf.Abs(1f - localZ));
            return Mathf.Min(dx, dz) * tile;
        }
    }
}
