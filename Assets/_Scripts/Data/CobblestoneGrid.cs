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

        public static Vector2 CellCenter(int col, int row, float tileSize)
        {
            float tile = Mathf.Max(0.05f, tileSize);
            return new Vector2((col + RowOffset(row) + 0.5f) * tile, (row + 0.5f) * tile);
        }

        /// <summary>Matches Hoskins <c>Hash12</c> in <c>Assets/_Shaders/ArenaGround.shader</c>.</summary>
        public static float Hash12(float x, float y)
        {
            float px = x * 0.1031f;
            px -= Mathf.Floor(px);
            float py = y * 0.1031f;
            py -= Mathf.Floor(py);
            float pz = px;
            float dot = px * (py + 33.33f) + py * (pz + 33.33f) + pz * (px + 33.33f);
            px += dot;
            py += dot;
            pz += dot;
            float f = (px + py) * pz;
            return f - Mathf.Floor(f);
        }

        /// <summary>Matches <c>isCushion</c> in <c>ArenaGround.shader</c> (interior stone completely enveloped in moss).</summary>
        public static bool IsMossCushion(int col, int row, float lawnCoverage, float lawnEdgeStart, float lawnEdgeEnd, float cushionChance = 0.16f)
        {
            if (cushionChance <= 0f) return false;
            float lawnT = Mathf.Clamp01((lawnCoverage - lawnEdgeStart) / Mathf.Max(0.001f, lawnEdgeEnd - lawnEdgeStart));
            return lawnT >= 0.65f && Hash12(col + 157.3f, row + 157.3f) < cushionChance;
        }

        /// <summary>Snaps a world XZ coordinate to the nearest staggered stone T-junction corner.</summary>
        public static void SnapToJunction(float worldX, float worldZ, float tileSize, out float snappedX, out float snappedZ)
        {
            float tile = Mathf.Max(0.05f, tileSize);
            float gx = worldX / tile;
            float gz = worldZ / tile;
            float jRow = Mathf.Round(gz);
            float offset = RowOffset(jRow);
            float jCol = Mathf.Round(gx - offset);
            snappedX = (jCol + offset) * tile;
            snappedZ = jRow * tile;
        }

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
