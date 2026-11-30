using UnityEngine;

namespace ProjectB.Visuals
{
    internal static class HitFeelVisibility
    {
        internal static bool Contains(Camera camera, Vector3 position, float padding)
        {
            if (camera == null) return false;
            Vector3 point = camera.WorldToViewportPoint(position);
            return point.z > 0f && point.x >= -padding && point.x <= 1f + padding &&
                   point.y >= -padding && point.y <= 1f + padding;
        }
    }
}
