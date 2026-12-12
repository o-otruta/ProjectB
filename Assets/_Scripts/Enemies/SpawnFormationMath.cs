using System;
using ProjectB.Data.Enemies;
using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Pure Zero-GC geometry calculator for Sprint 19.2 spawn formations (Ring, ArcWall, Pincer, Stampede, Cluster;
    /// a Corridor batch is placed as an arc wall).
    /// Guarantees all generated positions sit strictly off-screen outside any camera aspect ratio (9:16, 9:21, 16:9, 21:9).
    /// </summary>
    public static class SpawnFormationMath
    {
        public static int ComputePositions(
            SpawnFormationType type,
            Vector3 heroPos,
            Vector3 forwardDirXZ,
            int count,
            float arcAngleDeg,
            float spreadRadius,
            float extraMargin,
            float minRadiusOverride,
            float baseAngleRad,
            Func<Vector3, float, float> getOffscreenDistance,
            Vector3[] outBuffer,
            out Vector3 outStampedeDir)
        {
            outStampedeDir = Vector3.zero;
            if (outBuffer == null || outBuffer.Length == 0 || count <= 0)
            {
                return 0;
            }

            int safeCount = Mathf.Min(count, outBuffer.Length);
            Vector3 fwd = new Vector3(forwardDirXZ.x, 0f, forwardDirXZ.z);
            if (fwd.sqrMagnitude <= 1e-5f)
            {
                fwd = new Vector3(Mathf.Cos(baseAngleRad), 0f, Mathf.Sin(baseAngleRad));
            }
            else
            {
                fwd.Normalize();
            }

            float fwdAngle = Mathf.Atan2(fwd.z, fwd.x);
            float margin = Mathf.Max(0f, extraMargin);
            float spread = Mathf.Max(0f, spreadRadius);

            switch (type)
            {
                case SpawnFormationType.Ring:
                    ComputeRing(heroPos, safeCount, spread, margin, minRadiusOverride, baseAngleRad, getOffscreenDistance, outBuffer);
                    return safeCount;

                case SpawnFormationType.ArcWall:
                // A batch of a stream (22.3b) is a narrow arc wall on the corridor's side.
                case SpawnFormationType.Corridor:
                    ComputeArc(heroPos, fwdAngle, Mathf.Clamp(arcAngleDeg, 10f, 350f), safeCount, spread, margin, minRadiusOverride, baseAngleRad, getOffscreenDistance, outBuffer, 0, safeCount);
                    return safeCount;

                case SpawnFormationType.Pincer:
                {
                    int leftCount = safeCount / 2;
                    int rightCount = safeCount - leftCount;
                    float wingArc = Mathf.Clamp(arcAngleDeg, 15f, 140f);
                    if (leftCount > 0)
                    {
                        ComputeArc(heroPos, fwdAngle + Mathf.PI * 0.5f, wingArc, leftCount, spread, margin, minRadiusOverride, baseAngleRad, getOffscreenDistance, outBuffer, 0, leftCount);
                    }
                    if (rightCount > 0)
                    {
                        ComputeArc(heroPos, fwdAngle - Mathf.PI * 0.5f, wingArc, rightCount, spread, margin, minRadiusOverride, baseAngleRad + 1.37f, getOffscreenDistance, outBuffer, leftCount, rightCount);
                    }
                    return safeCount;
                }

                case SpawnFormationType.Stampede:
                    ComputeStampede(heroPos, fwd, safeCount, spread, margin, minRadiusOverride, getOffscreenDistance, outBuffer, out outStampedeDir);
                    return safeCount;

                case SpawnFormationType.Cluster:
                    ComputeCluster(heroPos, fwd, safeCount, spread, margin, minRadiusOverride, baseAngleRad, getOffscreenDistance, outBuffer);
                    return safeCount;

                default:
                    ComputeRing(heroPos, safeCount, spread, margin, minRadiusOverride, baseAngleRad, getOffscreenDistance, outBuffer);
                    return safeCount;
            }
        }

        private static void ComputeRing(
            Vector3 heroPos,
            int count,
            float spread,
            float margin,
            float minRadiusOverride,
            float baseAngleRad,
            Func<Vector3, float, float> getOffscreenDistance,
            Vector3[] outBuffer)
        {
            float step = (Mathf.PI * 2f) / count;
            for (int i = 0; i < count; i++)
            {
                float angle = baseAngleRad + step * i;
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float r = ResolveDist(dir, margin, minRadiusOverride, getOffscreenDistance) + DeterministicHash01(i, baseAngleRad) * spread;
                outBuffer[i] = new Vector3(heroPos.x + dir.x * r, 0f, heroPos.z + dir.z * r);
            }
        }

        private static void ComputeArc(
            Vector3 heroPos,
            float centerAngleRad,
            float arcAngleDeg,
            int count,
            float spread,
            float margin,
            float minRadiusOverride,
            float seedAngleRad,
            Func<Vector3, float, float> getOffscreenDistance,
            Vector3[] outBuffer,
            int offsetIndex,
            int segCount)
        {
            float halfArcRad = arcAngleDeg * 0.5f * Mathf.Deg2Rad;
            for (int i = 0; i < segCount; i++)
            {
                float t = segCount > 1 ? (i / (float)(segCount - 1)) - 0.5f : 0f;
                float angle = centerAngleRad + t * 2f * halfArcRad;
                Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float r = ResolveDist(dir, margin, minRadiusOverride, getOffscreenDistance) + DeterministicHash01(offsetIndex + i, seedAngleRad) * spread;
                outBuffer[offsetIndex + i] = new Vector3(heroPos.x + dir.x * r, 0f, heroPos.z + dir.z * r);
            }
        }

        private static void ComputeStampede(
            Vector3 heroPos,
            Vector3 runDir,
            int count,
            float spread,
            float margin,
            float minRadiusOverride,
            Func<Vector3, float, float> getOffscreenDistance,
            Vector3[] outBuffer,
            out Vector3 outStampedeDir)
        {
            outStampedeDir = runDir;
            Vector3 backDir = -runDir;
            Vector3 perp = new Vector3(-runDir.z, 0f, runDir.x);

            float spacing = Mathf.Max(0.85f, spread);
            float lineWidth = Mathf.Clamp((count - 1) * spacing, 4f, 24f);
            float backDist = ResolveDist(backDir, margin + 0.5f, minRadiusOverride, getOffscreenDistance);

            // Two passes push the entire line outward so even extreme lateral endpoints remain off-screen on 9:21 / 21:9.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < count; i++)
                {
                    float u = count > 1 ? (i / (float)(count - 1)) - 0.5f : 0f;
                    float lateral = u * lineWidth;
                    Vector3 off = backDir * backDist + perp * lateral;
                    float mag = off.magnitude;
                    if (mag > 0.001f)
                    {
                        float req = ResolveDist(off / mag, margin + 0.35f, minRadiusOverride, getOffscreenDistance);
                        if (mag < req)
                        {
                            float neededBack = Mathf.Sqrt(Mathf.Max(0f, req * req - lateral * lateral)) + 0.35f;
                            if (neededBack > backDist) backDist = neededBack;
                        }
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                float u = count > 1 ? (i / (float)(count - 1)) - 0.5f : 0f;
                float lateral = u * lineWidth;
                Vector3 pos = heroPos + backDir * backDist + perp * lateral;
                pos.y = 0f;
                outBuffer[i] = pos;
            }
        }

        private static void ComputeCluster(
            Vector3 heroPos,
            Vector3 clusterDir,
            int count,
            float spread,
            float margin,
            float minRadiusOverride,
            float baseAngleRad,
            Func<Vector3, float, float> getOffscreenDistance,
            Vector3[] outBuffer)
        {
            float effectiveSpread = Mathf.Max(0.8f, spread);
            float anchorDist = ResolveDist(clusterDir, margin + effectiveSpread, minRadiusOverride, getOffscreenDistance);
            Vector3 anchor = heroPos + clusterDir * anchorDist;

            for (int i = 0; i < count; i++)
            {
                float a = baseAngleRad + i * 2.39996323f; // golden angle spiral for even zero-GC scatter
                float r = Mathf.Sqrt((i + 0.5f) / count) * effectiveSpread;
                Vector3 candidate = new Vector3(anchor.x + Mathf.Cos(a) * r, 0f, anchor.z + Mathf.Sin(a) * r);
                Vector3 offset = new Vector3(candidate.x - heroPos.x, 0f, candidate.z - heroPos.z);
                float mag = offset.magnitude;
                Vector3 dir = mag > 0.001f ? offset / mag : clusterDir;
                float minRequired = ResolveDist(dir, margin, minRadiusOverride, getOffscreenDistance);
                if (mag < minRequired)
                {
                    candidate = new Vector3(heroPos.x + dir.x * minRequired, 0f, heroPos.z + dir.z * minRequired);
                }
                outBuffer[i] = candidate;
            }
        }

        private static float ResolveDist(
            Vector3 dirXZ,
            float margin,
            float minRadiusOverride,
            Func<Vector3, float, float> getOffscreenDistance)
        {
            float offscreen = getOffscreenDistance != null
                ? getOffscreenDistance(dirXZ, margin)
                : 10f + margin;
            return Mathf.Max(minRadiusOverride, offscreen);
        }

        private static float DeterministicHash01(int index, float seed)
        {
            float s = Mathf.Sin((index + 1) * 12.9898f + seed * 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }
    }
}
