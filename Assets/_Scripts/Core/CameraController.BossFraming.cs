using ProjectB.Data;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.Core
{
    public partial class CameraController
    {
        private BossEncounterConfig encounterConfig;
        private BossBase framedBoss;
        private bool reserveBossSpawnBounds;
        private bool introPullback;
        private float currentPullback;
        private float pullbackVelocity;

        private float MaxBossPullback => encounterConfig != null ? Mathf.Clamp(encounterConfig.maxPullback, 0f, BossEncounterConfig.PullbackCap) : 0f;

        internal void SetFramedBoss(BossBase boss)
        {
            framedBoss = boss;
            if (boss == null || reserveBossSpawnBounds || MaxBossPullback <= 0f) return;
            reserveBossSpawnBounds = true;
            RefreshForAspect(CachedAspect, force: true);
        }

        internal void SetIntroPullback(bool active) => introPullback = active;

        private void UpdateBossFraming(float deltaTime)
        {
            if (!reserveBossSpawnBounds) return;

            float desired = 0f;
            if (framedBoss != null && !framedBoss.IsDead && cam != null)
            {
                Bounds bounds = GetFramingBounds(framedBoss);
                // Pullback multiplies the run framing's distance: the fight backs out from the run height.
                desired = RequiredPullback(cam, target.position, EffectiveOffset.magnitude * runZoomScale, CachedAspect, bounds,
                    CalculateOrthoSize(CachedAspect, ResolveConfig()) * runZoomScale, encounterConfig.viewportPadding, CachedFrameShift);
                desired = Mathf.Max(desired, encounterConfig.fightPullback);
                if (introPullback) desired = Mathf.Max(desired, encounterConfig.introPullback);
            }

            float limit = MaxBossPullback;
            currentPullback = Mathf.SmoothDamp(currentPullback, Mathf.Clamp(desired, 0f, limit),
                ref pullbackVelocity, encounterConfig.framingSmoothTime, Mathf.Infinity, deltaTime);
            currentPullback = Mathf.Clamp(currentPullback, 0f, limit);
            if (framedBoss == null && currentPullback < 0.0001f)
            {
                currentPullback = pullbackVelocity = 0f;
                reserveBossSpawnBounds = false;
                RefreshForAspect(CachedAspect, force: true);
            }

            if (cam != null && cam.orthographic) ApplyOrthoSize();
        }

        internal Bounds GetFramingBounds(BossBase boss)
        {
            Bounds bounds = boss.EncounterBounds;
            if (encounterConfig != null) bounds.Expand(encounterConfig.framingPadding * 2f);
            return bounds;
        }

        internal static float RequiredPullback(Camera camera, Vector3 hero, float distance, float aspect,
            Bounds bounds, float orthoSize, float padding, float frameShift = 0f)
        {
            if (distance <= 0f) return 0f;
            Transform view = camera.transform;
            Vector3 center = bounds.center - hero;
            Vector3 extents = bounds.extents;
            float usable = 1f - 2f * padding;
            if (camera.orthographic)
            {
                float xScale = (Mathf.Abs(Vector3.Dot(view.right, center)) + Extent(view.right, extents)) /
                    (orthoSize * aspect * usable);
                // Off-axis frame: the hero sits frameShift half-heights below center, so the top edge is closer.
                float yUp = Vector3.Dot(view.up, center);
                float yExtent = Extent(view.up, extents);
                float yScale = Mathf.Max((yUp + yExtent) / (orthoSize * usable * (1f + frameShift)),
                    (yExtent - yUp) / (orthoSize * usable * (1f - frameShift)));
                return Mathf.Max(xScale, yScale) - 1f;
            }

            float slopeY = usable * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float slopeX = slopeY * aspect;
            float slopeTop = slopeY * (1f + frameShift);
            float slopeBottom = slopeY * (1f - frameShift);
            Vector3 towardCamera = -view.forward;
            float horizontal = Mathf.Max(
                PlaneExtent(towardCamera + view.right / slopeX, center, extents),
                PlaneExtent(towardCamera - view.right / slopeX, center, extents));
            float vertical = Mathf.Max(
                PlaneExtent(towardCamera + view.up / slopeTop, center, extents),
                PlaneExtent(towardCamera - view.up / slopeBottom, center, extents));
            return Mathf.Max(horizontal, vertical) / distance - 1f;
        }

        private static float PlaneExtent(Vector3 plane, Vector3 center, Vector3 extents) =>
            Vector3.Dot(plane, center) + Extent(plane, extents);

        private static float Extent(Vector3 plane, Vector3 extents) =>
            Mathf.Abs(plane.x) * extents.x + Mathf.Abs(plane.y) * extents.y + Mathf.Abs(plane.z) * extents.z;

        internal static bool TryGetBossViewport(Camera camera, Bounds bounds, out Rect rect)
        {
            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new(float.NegativeInfinity, float.NegativeInfinity);
            Vector3 extents = bounds.extents;
            rect = default;
            for (int i = 0; i < 8; i++)
            {
                Vector3 point = bounds.center + new Vector3((i & 1) == 0 ? -extents.x : extents.x,
                    (i & 2) == 0 ? -extents.y : extents.y, (i & 4) == 0 ? -extents.z : extents.z);
                Vector3 viewport = camera.WorldToViewportPoint(point);
                if (viewport.z <= camera.nearClipPlane) continue;
                min = Vector2.Min(min, viewport);
                max = Vector2.Max(max, viewport);
            }
            if (min.x > max.x) return false;
            rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return max.x > 0f && min.x < 1f && max.y > 0f && min.y < 1f;
        }
    }
}
