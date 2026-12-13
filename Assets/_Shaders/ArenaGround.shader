// Sprint 19.7.2 / 20.9d / 20.9g: voxel arena cobblestone ground with moss-overgrown lawns.
// Per-tile shade, low-frequency patches, meandering paths, and moss caps quantized to 1/8 tile grid
// so both bare cobblestone and mossy lawns share one unified voxel block language at every zoom.
// Mobile Web perf: everything that depends only on the tile (path, lawn moss, stone tilt, patches, the 8x8 moss
// cap mask) is baked once per arena by the BakeCells / BakeMoss passes (GroundCellMap.cs) into one texel per tile,
// so the per-pixel pass and every relief-trace step read it with a texel fetch instead of recomputing noise.
// The lowest graphics levels go further: the whole surface (BakeSurface pass, GroundSurfaceBake.cs) is baked into a
// world-space ring texture around the camera, and the floor pass only samples and lights it (_GROUND_BAKED).
// Sprint 22.5a4: the _GROUND_PEAT material keyword turns the same machinery into the peat bog of map 2 - square
// 0.5 m blocks on four terraces (the relief trace draws their walls), moss carpets, wet hollows and grave slabs.
Shader "ProjectB/ArenaGround"
{
    Properties
    {
        _TileSize ("Tile size (m)", Float) = 1
        _TileJitter ("Tile shade jitter", Range(0, 1)) = 0.4
        _EdgeDarken ("Tile seam darkening", Range(0, 0.5)) = 0.10
        _PatchScale ("Patch scale (m)", Float) = 18
        _PatchAmount ("Patch coverage", Range(0, 1)) = 0.42
        _PathScale ("Path scale (m)", Float) = 46
        _PathWidth ("Path width", Range(0, 0.2)) = 0.03
        _OcclusionStrength ("Prop base occlusion", Range(0, 1)) = 0.65
        _BevelNormal ("Tile bevel normal strength", Range(0, 2)) = 0.68
        _BevelWidth ("Tile bevel width (tile share)", Range(0.01, 0.25)) = 0.08
        [Toggle(_GROUND_RELIEF)] _GroundRelief ("Cobblestone relief", Float) = 0
        _GrooveWidth ("Groove width (tile share)", Range(0, 0.2)) = 0.095
        _GrooveDepth ("Groove depth (m)", Range(0.06, 0.3)) = 0.23
        _GrooveShade ("Groove brightness", Range(0, 1)) = 0.43
        _TopTilt ("Maximum top tilt (degrees)", Range(0, 8)) = 5
        _CornerRadius ("Corner radius (tile share)", Range(0, 0.25)) = 0.13
        _ReliefFade ("Relief fade range (m)", Vector) = (38, 70, 0, 0)
        _LargeScale ("Large value variation scale (m)", Float) = 14
        _LargeAmount ("Large value variation", Range(0, 0.4)) = 0.12
        _DetailChance ("Pebble / crack tile share", Range(0, 0.4)) = 0.15
        _MossNearProps ("Moss tiles near prop bases", Range(0, 1)) = 0.6
        _GrassMossAmount ("Moss tint under grass", Range(0, 1)) = 0.34
        _LawnEdgeStart ("Lawn edge start", Range(0, 1)) = 0.15
        _LawnEdgeEnd ("Lawn edge end", Range(0, 1)) = 0.68
        _GrooveMoss ("Moss in cobblestone grooves", Range(0, 1)) = 0.55
        _MossCushionChance ("Full moss cushion stone share", Range(0, 0.35)) = 0.16
        _MossCapBevel ("Moss cap step bevel normal", Range(0, 1.5)) = 0.65
        _MossCapShadow ("Moss cap shadow on stone", Range(0, 1)) = 0.38
        [Header(Peat bog (map 2))]
        [Toggle(_GROUND_PEAT)] _GroundPeat ("Peat blocks instead of cobblestone", Float) = 0
        _PeatStep ("Terrace step (m)", Range(0, 0.08)) = 0.045
        _PeatLevelScale ("Terrace noise scale (m)", Float) = 9
        _PeatHollows ("Hollow share", Range(0, 1)) = 0.5
        _PeatToneScale ("Peat tone noise scale (m)", Float) = 2.2
        _PeatMoss ("Moss carpet share outside lawns", Range(0, 1)) = 0.45
        _PeatHummocks ("Moss hummock share", Range(0, 1)) = 0.3
        _PeatPathSlabs ("Stepping stone share on paths", Range(0, 1)) = 0.5
        _PeatSlabChance ("Loose grave slab share", Range(0, 0.2)) = 0.02
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _TileSize;
            half _TileJitter;
            half _EdgeDarken;
            float _PatchScale;
            half _PatchAmount;
            float _PathScale;
            half _PathWidth;
            half _OcclusionStrength;
            half _BevelNormal;
            half _BevelWidth;
            float _GroundRelief;
            float _GrooveWidth;
            float _GrooveDepth;
            half _GrooveShade;
            float _TopTilt;
            float _CornerRadius;
            float4 _ReliefFade;
            float _LargeScale;
            half _LargeAmount;
            half _DetailChance;
            half _MossNearProps;
            half _GrassMossAmount;
            half _LawnEdgeStart;
            half _LawnEdgeEnd;
            half _GrooveMoss;
            half _MossCushionChance;
            half _MossCapBevel;
            half _MossCapShadow;
            float _GroundPeat;
            float _PeatStep;
            float _PeatLevelScale;
            half _PeatHollows;
            float _PeatToneScale;
            half _PeatMoss;
            half _PeatHummocks;
            half _PeatPathSlabs;
            half _PeatSlabChance;
        CBUFFER_END

        half4 _GroundBase;
        half4 _GroundLight;
        half4 _GroundDark;
        half4 _GroundPatch;
        half4 _GroundPath;
        half4 _GroundMoss;
        float4 _GroundOcclusionRect; // xy = world min XZ, zw = 1 / size; z == 0 → no map
        TEXTURE2D(_GroundOcclusion);
        SAMPLER(sampler_GroundOcclusion);

        // Per-tile bake (GroundCellMap): texel (cell.x, row) - xy; z = texels per side.
        float4 _GroundCellRect;
        TEXTURE2D(_GroundCells0); // r path, g lawn moss amount, b prop occlusion, a grass coverage
        TEXTURE2D(_GroundCells1); // rg normalised top tilt * 0.5 + 0.5, b stone variation, a full moss cushion
        TEXTURE2D(_GroundCells2); // r patch mask, g large-scale value
        TEXTURE2D(_GroundMossLo); // 8x8 moss cap mask rows 0-3, one byte (bit x = sub-voxel x) per channel
        TEXTURE2D(_GroundMossHi); // rows 4-7

        // Baked floor (GroundSurfaceBake, weak-GPU graphics levels): the surface below worked out once per texel of a
        // world-space ring texture around the camera. xy = 1 / window size (m): uv = positionWS.xz * xy wraps with it.
        float4 _GroundBakeUV;
        TEXTURE2D(_GroundBakeAlbedo); // rgb albedo (sRGB texture), a = height, GROUND_BAKE_MIN_Y + a * GROUND_BAKE_RANGE_Y
        SAMPLER(sampler_GroundBakeAlbedo);
        TEXTURE2D(_GroundBakeNormal); // rg = normal xz * 0.5 + 0.5
        #define GROUND_BAKE_MIN_Y (-0.32)
        #define GROUND_BAKE_RANGE_Y 0.36

        float Hash21(float2 p)
        {
            return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
        }

        // Decorrelated per-cell hash (Hoskins hash12): offsets give independent values cleanly.
        float Hash12(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        float ValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1, 0));
            float c = Hash21(i + float2(0, 1));
            float d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
        }

        half TilePath(float2 cellCenter)
        {
            float pathNoise = ValueNoise(cellCenter / max(1.0, _PathScale) + 41.7) * 0.8
                            + ValueNoise(cellCenter / max(1.0, _PathScale * 0.31) + 5.1) * 0.2;
            return 1.0h - smoothstep(_PathWidth * 0.55h, _PathWidth, abs(pathNoise - 0.5));
        }

        float RowOffset(float row)
        {
            #if defined(_GROUND_PEAT)
            return 0.0; // peat blocks sit on a square grid
            #else
            return frac(row * 0.5);
            #endif
        }

        float2 CellOrigin(float2 cell)
        {
            return cell + float2(RowOffset(cell.y), 0.0);
        }

        float2 GridCell(float2 grid)
        {
            float row = floor(grid.y);
            return float2(floor(grid.x - RowOffset(row)), row);
        }

        struct GroundSurface
        {
            float3 positionWS;
            float2 cell;
            float2 tileUV;
            float2 pixelWidth;
            half3 normalWS;
            half path;
            half pebble;
            half crack;
            half relief;
            half groove;
            half occCell;
            half grassCoverage;
            half mossAmount;
            half isCushion;
            half mossCap;
            half mossTone;
            half mossRim;
            half mossFront;
            half mossShadow;
            half capLod;
            half grooveMoss; // _GROUND_GROOVES only: worked out with the groove
        };

        half2 SampleCellMask(float2 cellCenter)
        {
            if (_GroundOcclusionRect.z <= 0.0)
                return half2(1.0h, 0.0h);
            float2 uvc = saturate((cellCenter - _GroundOcclusionRect.xy) * _GroundOcclusionRect.zw);
            return SAMPLE_TEXTURE2D_LOD(_GroundOcclusion, sampler_GroundOcclusion, uvc, 0).rg;
        }

        void EvaluateCellMoss(float2 cell, float2 cellOrigin, float tile, half path,
            out half occCell, out half grassCoverage, out half mossAmount, out bool isCushion)
        {
            half2 groundMask = SampleCellMask((cellOrigin + 0.5) * tile);
            occCell = groundMask.r;
            grassCoverage = groundMask.g;

            // Paths cut cleanly across lawns so trodden routes stay earth-toned cobblestone.
            half lawnCov = grassCoverage * (1.0h - saturate(path * 1.5h));
            half lawnT = saturate((lawnCov - _LawnEdgeStart) / max(0.001h, _LawnEdgeEnd - _LawnEdgeStart));
            if (lawnT > 0.0h)
            {
                float cellJitter = (Hash12(cell + 109.7) - 0.5) * 0.42;
                mossAmount = saturate(lawnT + (half)(cellJitter * (1.0 - 0.45 * (float)lawnT)));
                isCushion = lawnT >= 0.65h && Hash12(cell + 157.3) < _MossCushionChance;
            }
            else
            {
                mossAmount = 0.0h;
                isCushion = false;
            }
        }

        // Unit-capped random top tilt of a stone; scaled per pixel by the relief slope.
        float2 CellTilt(float2 cell)
        {
            float2 tilt = float2(Hash12(cell + 23.8), Hash12(cell + 49.2)) * 2.0 - 1.0;
            return tilt * rsqrt(max(1.0, dot(tilt, tilt)));
        }

        struct CellData
        {
            half path;
            half mossAmount;
            half occCell;
            half grassCoverage;
            float2 tilt;
            float variation;
            bool isCushion;
        };

        int2 CellTexel(float2 cell)
        {
            int last = max(0, (int)_GroundCellRect.z - 1);
            return clamp((int2)(cell - _GroundCellRect.xy), int2(0, 0), int2(last, last));
        }

        CellData LoadCell(float2 cell)
        {
            int2 texel = CellTexel(cell);
            half4 a = LOAD_TEXTURE2D(_GroundCells0, texel);
            float4 b = LOAD_TEXTURE2D(_GroundCells1, texel);
            CellData data;
            data.path = a.r;
            data.mossAmount = a.g;
            data.occCell = a.b;
            data.grassCoverage = a.a;
            data.tilt = b.rg * 2.0 - 1.0;
            data.variation = b.b;
            data.isCushion = b.a > 0.5;
            return data;
        }

        // Row y of the 8x8 cap mask as an integer byte (bit x = sub-voxel x). Rows -1 and 8 match no channel and read 0.
        uint MossMaskRow(float4 lo, float4 hi, float y)
        {
            float4 rows = y < 4.0 ? lo : hi;
            float r = y < 4.0 ? y : y - 4.0;
            return (uint)(dot(rows, float4(r == 0.0, r == 1.0, r == 2.0, r == 3.0)) * 255.0 + 0.5);
        }

        // How mossy a groove is: lawns, prop bases and a slow noise fill it, paths stay bare.
        half GrooveMossAmount(float2 xz, float2 cell, half grassCoverage, half nearProp, half mossAmount, half path)
        {
            half lawnProx = smoothstep(0.0h, max(0.01h, _LawnEdgeStart), grassCoverage);
            half mossField = (half)(ValueNoise(xz * 0.22 + 61.3) * 0.65 + Hash12(cell + 88.1) * 0.35);
            return saturate((mossField - 0.42h) * 2.1h + lawnProx * 0.70h + nearProp * 0.75h + mossAmount * 0.95h)
                * _GrooveMoss * (1.0h - path);
        }

        // Grooves darken under stone tops; mossy ones turn moss green.
        half3 GrooveColour(half3 col, half groove, half grooveMoss, half3 patchCol, half3 mossCol)
        {
            half3 darkGroove = lerp(col, patchCol, 0.25h) * _GrooveShade;
            half3 mossyGroove = lerp(mossCol * 0.46h, mossCol * 0.74h, 1.0h - groove * 0.55h);
            return lerp(col, lerp(darkGroove, mossyGroove, grooveMoss), groove);
        }

        void EvaluateCellStone(CellData data, float relief, float maxSlope,
            out float2 slope, out float topHeight, out float stoneSize, out float stoneRadius, out float cellBottom)
        {
            #if defined(_GROUND_PEAT)
            // A peat block fills its cell: no groove, no rounding. Its top sits on one of four terraces (variation holds
            // level / 3, the highest at the floor plane), so neighbours of different levels show voxel walls.
            slope = data.tilt * maxSlope;
            topHeight = relief * (data.variation * 3.0 - 3.0) * _PeatStep;
            stoneSize = 0.5;
            stoneRadius = 0.0;
            cellBottom = _GrooveDepth * max(0.35, relief);
            #else
            half path = data.path;
            slope = data.tilt * (maxSlope * lerp(1.0, 0.35, path));
            float variation = data.variation;
            topHeight = relief * (lerp(-0.028, 0.009, variation) - path * 0.026);
            float width = _GrooveWidth * relief * lerp(0.8, 1.2, variation);
            stoneSize = 0.5 - width * lerp(0.5, 0.12, path);
            stoneRadius = _CornerRadius * relief * lerp(1.0, 0.35, path);
            float grooveBottom = _GrooveDepth * max(0.35, relief);

            // Grooves fill with moss inside lawns (~38% of bare cobblestone depth at m = 1).
            cellBottom = grooveBottom * lerp(1.0, 0.38, (float)data.mossAmount);

            if (data.isCushion)
            {
                slope *= 0.25;
                topHeight = relief * lerp(0.012, 0.024, variation);
                stoneSize = min(0.492, stoneSize + 0.018 * relief);
                stoneRadius = min(stoneSize * 0.65, stoneRadius * 1.45);
            }
            #endif
        }

        // Coherent 1/8-tile moss cap creeping inward from groove anchor lobes toward center.
        bool HasMossVoxel(float2 cell, float2 sub, half m, bool isCushion)
        {
            if (isCushion) return true;
            if (m <= 0.04h || sub.x < 0.0 || sub.x > 7.0 || sub.y < 0.0 || sub.y > 7.0) return false;

            float2 sv = (sub + 0.5) / 8.0;
            float ang1 = Hash12(cell + 17.3) * 6.28318;
            float2 a1 = 0.5 + 0.45 * float2(cos(ang1), sin(ang1));
            float ang2 = ang1 + 1.8 + Hash12(cell + 43.9) * 2.4;
            float2 a2 = 0.5 + 0.45 * float2(cos(ang2), sin(ang2));
            float dEdge = min(min(sv.x, 1.0 - sv.x), min(sv.y, 1.0 - sv.y)) * 2.0;
            float dLobe = min(length(sv - a1), length(sv - a2) * 1.15);
            float n = ValueNoise(cell * 3.1 + sub * 0.48 + 7.2) * 0.18;
            float field = lerp(dLobe * 0.88, dEdge * 1.12, 0.42) + n;
            float reach = lerp(0.14, 0.88, (float)m);
            return field < reach;
        }

        // The signed distance and outward direction of an inset rounded square.
        float StoneEdge(float2 localPos, float halfSize, float radius, out float2 outward)
        {
            float2 q = abs(localPos) - (halfSize - radius);
            float2 corner = max(q, 0.0);
            float len = length(corner);
            float useX = step(q.y, q.x);
            float2 axis = float2(useX, 1.0 - useX);
            outward = (len > 1e-5 ? corner / max(len, 1e-5) : axis) * sign(localPos);
            return len + min(max(q.x, q.y), 0.0) - radius;
        }

        // Groove shade of a stone wall: wall = depth below the stone top / half the groove depth (0 at the top edge).
        half GrooveFromWall(half wall, float cellBottom)
        {
            half scaledWall = wall > 0.0h
                ? saturate(wall * (half)((_GrooveDepth * 0.5) / max(0.015, min(cellBottom, _GrooveDepth * 0.5))))
                : 0.0h;
            return scaledWall > 0.0h ? lerp(0.4h, 1.0h, scaledWall) : 0.0h;
        }

        half GrooveFromWallDepth(float depth, float cellBottom)
        {
            return GrooveFromWall((half)saturate(depth / max(0.001, _GrooveDepth * 0.5)), cellBottom);
        }

        #if defined(_GROUND_RELIEF)
        bool HitStone(float2 origin, float2 travel, float2 inverseTravel, float startHeight, float heightRange,
            float topHeight, float2 slope, float tile, float halfSize, float radius, out float hit, out half wall)
        {
            float top = (startHeight - topHeight - dot(origin, slope) * tile)
                / max(1e-4, heightRange + dot(travel, slope) * tile);
            hit = top;
            wall = 0.0h;
            float2 localPos = origin + travel * top;
            float2 outward;
            if (top >= 0.0 && top <= 1.0 && StoneEdge(localPos, halfSize, radius, outward) <= 0.0)
                return true;

            float2 near = (-sign(inverseTravel) * halfSize - origin) * inverseTravel;
            float2 far = (sign(inverseTravel) * halfSize - origin) * inverseTravel;
            float enter = max(0.0, max(near.x, near.y));
            float exit = min(1.0, min(far.x, far.y));
            if (enter > exit || exit < top) return false;

            hit = max(enter, top);
            localPos = origin + travel * hit;
            float2 corner = sign(localPos) * (halfSize - radius);
            float2 delta = localPos - corner;
            if (all(abs(localPos) > halfSize - radius) && dot(delta, delta) > radius * radius)
            {
                float a = max(dot(travel, travel), 1e-10);
                float b = dot(delta, travel);
                float c = dot(delta, delta) - radius * radius;
                float discriminant = b * b - a * c;
                if (b >= 0.0 || discriminant < 0.0) return false;
                hit += (-b - sqrt(discriminant)) / a;
                if (hit > exit) return false;
            }

            wall = saturate((hit - top) * heightRange / max(0.001, _GrooveDepth * 0.5));
            return true;
        }

        void TraceRelief(float3 toView, float tile, float2 grid, float maxSlope,
            float2 firstSlope, float firstTopHeight, float firstStoneSize, float firstStoneRadius,
            float firstCellBottom, CellData firstData,
            inout GroundSurface surface, inout float2 topSlope, inout float halfSize, inout float radius)
        {
            if (surface.relief < 0.01h || _GrooveWidth < 0.001) return;

            float2 ray = -toView.xz / max(toView.y, 0.01) / tile;
            float startHeight = surface.relief * 0.028 + maxSlope * tile * 0.71;
            float bottom = _GrooveDepth * max(0.35, surface.relief);
            float heightRange = startHeight + bottom;
            // Cap parallax at grazing angles so each axis crosses at most one grid line.
            ray *= min(1.0, 0.85 / max(1e-4, heightRange * max(abs(ray.x), abs(ray.y))));
            float2 firstGrid = grid - ray * startHeight;
            float2 travel = ray * heightRange;
            float2 forward = step(0.0, travel);
            float2 stepCell = forward * 2.0 - 1.0;
            float2 inverseTravel = stepCell / max(abs(travel), 1e-5);
            float2 cell = GridCell(firstGrid);
            float2 cellOrigin = CellOrigin(cell);
            float2 boundary = (cellOrigin + forward - firstGrid) * inverseTravel;
            float hit = 1.0;
            float tEnter = 0.0;

            [loop] for (int i = 0; i < 4; i++)
            {
                bool planeCell = all(cell == surface.cell);
                CellData data = firstData;
                float2 slope = firstSlope;
                float topHeight = firstTopHeight;
                float stoneSize = firstStoneSize;
                float stoneRadius = firstStoneRadius;
                float cellBottom = firstCellBottom;
                if (!planeCell)
                {
                    data = LoadCell(cell);
                    EvaluateCellStone(data, surface.relief, maxSlope, slope, topHeight, stoneSize, stoneRadius, cellBottom);
                }
                half path = data.path;
                half occCell = data.occCell;
                half grassCov = data.grassCoverage;
                half mossAmount = data.mossAmount;
                bool isCushion = data.isCushion;

                float tGroove = (startHeight + cellBottom) / heightRange;
                float tExit = min(1.0, min(boundary.x, boundary.y));
                half wall = 0.0h;
                if (HitStone(firstGrid - cellOrigin - 0.5, travel, inverseTravel, startHeight, heightRange,
                    topHeight, slope, tile, stoneSize, stoneRadius, hit, wall) && hit <= tGroove)
                {
                    surface.positionWS.y += startHeight - hit * heightRange;
                    surface.positionWS.xz = (firstGrid + travel * hit) * tile;
                    surface.cell = cell;
                    surface.path = path;
                    surface.occCell = occCell;
                    surface.grassCoverage = grassCov;
                    surface.mossAmount = mossAmount;
                    surface.isCushion = isCushion ? 1.0h : 0.0h;
                    surface.tileUV = firstGrid + travel * hit - cellOrigin;
                    #if defined(_GROUND_PEAT)
                    // Only a real step is a block face: a ray grazing the border of two blocks of one height enters
                    // the next one a hair below its top, which would draw a dotted line along every border.
                    surface.groove = wall * (_GrooveDepth * 0.5) > 0.006 ? GrooveFromWall(wall, cellBottom) : 0.0h;
                    #else
                    surface.groove = GrooveFromWall(wall, cellBottom);
                    #endif
                    topSlope = slope;
                    halfSize = stoneSize;
                    radius = stoneRadius;
                    return;
                }

                if (tGroove <= tExit)
                {
                    float grooveHit = max(tEnter, tGroove);
                    surface.positionWS.y += startHeight - grooveHit * heightRange;
                    surface.positionWS.xz = (firstGrid + travel * grooveHit) * tile;
                    surface.cell = cell;
                    surface.path = path;
                    surface.occCell = occCell;
                    surface.grassCoverage = grassCov;
                    surface.mossAmount = mossAmount;
                    surface.isCushion = isCushion ? 1.0h : 0.0h;
                    surface.tileUV = firstGrid + travel * grooveHit - cellOrigin;
                    surface.groove = 1.0h;
                    topSlope = 0.0;
                    halfSize = 0.0;
                    return;
                }

                if (tExit >= 1.0) break;
                tEnter = tExit;
                if (boundary.y < boundary.x)
                {
                    cell.y += stepCell.y;
                    float nextX = firstGrid.x + travel.x * boundary.y;
                    cell.x = floor(nextX - RowOffset(cell.y) + stepCell.x * 1e-5);
                    cellOrigin = CellOrigin(cell);
                    boundary.x = (cellOrigin.x + forward.x - firstGrid.x) * inverseTravel.x;
                    boundary.y = 2.0;
                }
                else
                {
                    cell.x += stepCell.x;
                    cellOrigin.x += stepCell.x;
                    boundary.x = 2.0;
                }
            }

            surface.positionWS.y -= bottom;
            surface.positionWS.xz = (firstGrid + travel) * tile;
            surface.groove = 1.0h;
            topSlope = 0.0;
            halfSize = 0.0;
        }
        #endif

        // The surface at a point of the floor plane. pixelWidth: the footprint of one sample in tiles (detail fades as it
        // grows); distanceFade: relief left at this distance from the camera; toView: from the point towards the camera
        // (any length). The floor pass gets these from the screen (SampleGround), the bake from its texel and the camera.
        void SampleGroundAt(float3 positionWS, float2 pixelWidth, float distanceFade, float3 toView,
            out GroundSurface surface)
        {
            float tile = max(0.05, _TileSize);
            float2 grid = positionWS.xz / tile;
            surface = (GroundSurface)0;
            surface.positionWS = positionWS;
            surface.cell = GridCell(grid);
            float2 cellOrigin = CellOrigin(surface.cell);
            surface.tileUV = grid - cellOrigin;
            surface.pixelWidth = pixelWidth;
            CellData cellData = LoadCell(surface.cell);
            surface.path = cellData.path;
            surface.normalWS = half3(0.0h, 1.0h, 0.0h);
            float wMax = max(surface.pixelWidth.x, surface.pixelWidth.y);
            float screenFade = 1.0 - smoothstep(0.035, 0.16, wMax);
            surface.relief = screenFade * distanceFade;
            float maxSlope = tan(radians(_TopTilt)) * surface.relief;
            half detailLod = saturate(1.6h - (half)(wMax * 8.0) * 1.6h);
            surface.capLod = saturate(1.35h - (half)(wMax * 14.0));

            float2 topSlope;
            float topHeight;
            float halfSize;
            float radius;
            float cellBottom;
            EvaluateCellStone(cellData, surface.relief, maxSlope, topSlope, topHeight, halfSize, radius, cellBottom);
            surface.occCell = cellData.occCell;
            surface.grassCoverage = cellData.grassCoverage;
            surface.mossAmount = cellData.mossAmount;
            surface.isCushion = cellData.isCushion ? 1.0h : 0.0h;

            #if defined(_GROUND_RELIEF)
            if (surface.relief >= 0.01h && _GrooveWidth >= 0.001)
            {
                TraceRelief(toView, tile, grid, maxSlope, topSlope, topHeight, halfSize, radius,
                    cellBottom, cellData, surface, topSlope, halfSize, radius);
                if (halfSize == 0.0) return;
            }
            #endif

            float2 f = surface.tileUV;
            float2 outward;
            float edge = -StoneEdge(f - 0.5, halfSize, radius, outward);

            #if defined(_GROUND_GROOVES)
            // Grooves without parallax (weak GPUs): outside the stone outline, the groove side facing the camera shows
            // the wall of the stone behind it along the view (this cell's stone, or the next one past the groove), the
            // rest is the groove bottom. Same groove colours and wall normals as the traced relief, for one edge test.
            if (surface.relief >= 0.01h && _GrooveWidth >= 0.001 && edge < 0.0)
            {
                float2 viewH = -toView.xz * rsqrt(max(dot(toView.xz, toView.xz), 1e-6));
                float travelPerDepth = length(toView.xz) / max(toView.y, 0.01);
                float facing = dot(outward, viewH);
                float gap = -edge;
                float behind = facing < 0.0 ? gap : max(0.0, (0.5 - halfSize) * 2.0 - gap);
                float depth = behind * tile / max(1e-3, abs(facing) * travelPerDepth);
                surface.groove = 1.0h;
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                if (depth < cellBottom)
                {
                    half2 wallNormal = (half2)(facing < 0.0 ? outward : -outward);
                    surface.groove = GrooveFromWallDepth(depth, cellBottom);
                    surface.normalWS = normalize(half3(wallNormal.x, 0.15h, wallNormal.y));
                }
                surface.positionWS.y -= min(depth, cellBottom);
                // Worked out here, while the groove is known, and only applied in GroundAlbedo: worked out there, it
                // kept enough values alive to cost the Adreno 610 a third of the floor's time.
                surface.grooveMoss = GrooveMossAmount(positionWS.xz, surface.cell, surface.grassCoverage,
                    saturate((1.0h - surface.occCell) * 3.0h), surface.mossAmount, surface.path);
                return;
            }
            #endif

            if (surface.groove > 0.0h)
            {
                surface.normalWS = normalize(half3(outward.x, 0.15h, outward.y));
                return;
            }

            half bevel = (1.0h - smoothstep(0.0, _BevelWidth, edge)) * _BevelNormal;
            bevel *= saturate(1.0h - (half)(wMax / max(1e-3, _BevelWidth))) * lerp(1.0h, 0.4h, surface.path);

            float2 sub = clamp(floor(f * 8.0), 0.0, 7.0);
            #if defined(_GROUND_PEAT)
            half capMoss = 0.0h; // peat moss covers whole blocks (PeatAlbedo): no 8x8 caps, no mask fetches
            #else
            half capMoss = surface.mossAmount;
            #endif
            bool hitCushion = surface.isCushion > 0.5h;
            bool inCap = false;
            // The cap bit and its four neighbours come out of the mask right after the fetch, so the two texels die at
            // once instead of staying alive (8 values) through the bevel code below.
            bool bitR = false, bitL = false, bitU = false, bitD = false;
            if (capMoss > 0.04h)
            {
                int2 mossTexel = CellTexel(surface.cell);
                float4 mossLo = LOAD_TEXTURE2D(_GroundMossLo, mossTexel);
                float4 mossHi = LOAD_TEXTURE2D(_GroundMossHi, mossTexel);
                uint sx = (uint)sub.x;
                uint rowC = MossMaskRow(mossLo, mossHi, sub.y);
                uint rowU = MossMaskRow(mossLo, mossHi, sub.y + 1.0);
                uint rowD = MossMaskRow(mossLo, mossHi, sub.y - 1.0);
                inCap = hitCushion || ((rowC >> sx) & 1u) != 0u;
                bitR = ((rowC >> (sx + 1u)) & 1u) != 0u;
                bitL = sx > 0u && ((rowC >> (sx - 1u)) & 1u) != 0u;
                bitU = ((rowU >> sx) & 1u) != 0u;
                bitD = ((rowD >> sx) & 1u) != 0u;
            }

            // Coherent 4-shade discrete moss step across 1/8 cells (zero salt-and-pepper noise).
            if (inCap)
            {
                surface.mossCap = 1.0h;
                float edgeProx = 1.0 - min(min((sub.x + 0.5) / 8.0, 1.0 - (sub.x + 0.5) / 8.0),
                                           min((sub.y + 0.5) / 8.0, 1.0 - (sub.y + 0.5) / 8.0)) * 2.0;
                float shadeField = ValueNoise(surface.cell * 1.9 + sub * 0.28 + 3.7) * 0.72 + edgeProx * 0.28;
                surface.mossTone = floor(saturate(shadeField) * 3.99) / 3.0h;
            }

            half2 mossGrad = 0.0h;
            if (capMoss > 0.04h && !hitCushion && surface.capLod > 0.02h)
            {
                float2 suv = frac(f * 8.0);
                if (inCap)
                {
                    // Cap lifts slightly and bevels along its blocky edge facing bare stone inside the tile.
                    surface.positionWS.y += 0.015 * surface.relief * surface.capLod;
                    bool nR = sub.x >= 7.0 || bitR;
                    bool nL = sub.x <= 0.0 || bitL;
                    bool nU = sub.y >= 7.0 || bitU;
                    bool nD = sub.y <= 0.0 || bitD;
                    half rE = !nR ? (half)smoothstep(0.55, 1.0, suv.x) : 0.0h;
                    half lE = !nL ? (half)smoothstep(0.55, 1.0, 1.0 - suv.x) : 0.0h;
                    half uE = !nU ? (half)smoothstep(0.55, 1.0, suv.y) : 0.0h;
                    half dE = !nD ? (half)smoothstep(0.50, 1.0, 1.0 - suv.y) : 0.0h;
                    mossGrad = half2(rE - lE, uE - dE) * (_MossCapBevel * surface.relief * surface.capLod);
                    surface.mossRim = max(max(rE, lE), uE);
                    surface.mossFront = !nD ? (half)smoothstep(0.32, 0.0, suv.y) : 0.0h;
                }
                else
                {
                    // Bare stone next to a cap takes its shadow (bits past the tile edge read 0).
                    half sh = 0.0h;
                    if (bitU) sh = max(sh, (half)smoothstep(0.25, 1.0, suv.y));
                    if (bitR) sh = max(sh, (half)smoothstep(0.45, 1.0, suv.x) * 0.55h);
                    if (bitL) sh = max(sh, (half)smoothstep(0.45, 1.0, 1.0 - suv.x) * 0.55h);
                    if (bitD) sh = max(sh, (half)smoothstep(0.55, 1.0, 1.0 - suv.y) * 0.45h);
                    surface.mossShadow = sh;
                }
            }

            float detail = Hash12(surface.cell + 13.7);
            half2 pebbleNormal = 0.0h;
            if (!inCap && !hitCushion && detail < _DetailChance && detailLod > 0.0h && edge > _BevelWidth * 0.45)
            {
                float2 cell = surface.cell;
                if (detail < _DetailChance * 0.6)
                {
                    // Pebbles: one hash per inner sub-voxel (6x6), about 3 a tile like the three hashed positions
                    // before, without a loop that kept its hashes alive.
                    if (all(sub >= 1.0) && all(sub <= 6.0) && Hash12(cell * 8.0 + sub + 1.3) < 0.0833)
                    {
                        surface.pebble = detailLod;
                        pebbleNormal = (half2)(frac(f * 8.0) * 2.0 - 1.0) * (_BevelNormal * detailLod);
                    }
                }
                else
                {
                    float crackSlope = Hash12(cell + 4.4) * 2.0 - 1.0;
                    float y0 = 2.0 + floor(Hash12(cell + 8.8) * 4.0);
                    float len = 2.0 + floor(Hash12(cell + 2.2) * 3.0);
                    float y = floor(y0 + crackSlope * (sub.x - 3.5));
                    if (sub.y == y && abs(sub.x - 3.5) <= len) surface.crack = detailLod;
                }
            }

            half2 tilt = outward * bevel - topSlope + pebbleNormal + mossGrad;
            surface.normalWS = normalize(half3(tilt.x, 1.0h, tilt.y));
        }

        void SampleGround(float3 positionWS, out GroundSurface surface)
        {
            // Derivatives of the undisplaced plane stay continuous across a cell boundary.
            float2 pixelWidth = max(fwidth(positionWS.xz / max(0.05, _TileSize)), 1e-4);
            float distanceFade = 1.0 - smoothstep(_ReliefFade.x, max(_ReliefFade.x + 0.01, _ReliefFade.y),
                distance(GetCameraPositionWS(), positionWS));
            SampleGroundAt(positionWS, pixelWidth, distanceFade, GetWorldSpaceViewDir(positionWS), surface);
        }

        // Prop-base darkening from the occlusion map (1 = open ground).
        half GroundOcclusion(float2 xz)
        {
            if (_GroundOcclusionRect.z <= 0.0) return 1.0h;
            float2 uv = (xz - _GroundOcclusionRect.xy) * _GroundOcclusionRect.zw;
            half inBounds = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
            // The map has no mips: LOD 0 reads the same texels without implicit derivatives (cheaper on weak GPUs).
            half occ = lerp(1.0h, SAMPLE_TEXTURE2D_LOD(_GroundOcclusion, sampler_GroundOcclusion, saturate(uv), 0).r, inBounds);
            return lerp(1.0h, occ, _OcclusionStrength);
        }

        #if defined(_GROUND_PEAT)
        // Peat bog (map 2): each block is one flat colour picked in the bake - peat in four tones from a smooth field
        // (coherent patches, not per-block noise), wet peat in the hollows, olive moss carpets where the grass grows,
        // pale lichen flecks on moss, and grave slabs. The preset's ground colours: dark / base / light = peat,
        // patch = wet peat, moss = moss, path = slab stone. Block walls darken by _GrooveShade.
        half3 PeatAlbedo(GroundSurface surface)
        {
            half3 baseCol = _GroundBase.rgb;
            half3 lightCol = _GroundLight.rgb;
            half3 darkCol = _GroundDark.rgb;
            half3 patchCol = _GroundPatch.rgb;
            half3 pathCol = _GroundPath.rgb;
            half3 mossCol = _GroundMoss.rgb;

            float2 cell = surface.cell;
            half4 cells2 = LOAD_TEXTURE2D(_GroundCells2, CellTexel(cell)); // r wet, g large-scale value, b tone, a lichen
            half tone = cells2.b;
            half3 col = tone < 0.17h ? darkCol
                : (tone < 0.5h ? lerp(darkCol, baseCol, 0.5h) : (tone < 0.83h ? baseCol : lightCol));
            col = lerp(col, patchCol * lerp(0.92h, 1.08h, tone), cells2.r);
            half3 mossTone = mossCol * lerp(0.8h, 1.2h, tone);
            col = lerp(col, mossTone, surface.mossAmount);
            col = lerp(col, lerp(mossCol, pathCol, 0.55h) * 1.25h, cells2.a * surface.mossAmount);
            col = lerp(col, pathCol * (0.85h + tone * 0.45h), surface.path); // slab blocks: bands 0-2 = x0.85 / x1 / x1.15
            col *= 1.0h + (cells2.g - 0.5h) * 2.0h * _LargeAmount;

            half nearProp = saturate((1.0h - surface.occCell) * 3.0h);
            half nearMoss = step(Hash12(cell + 5.3), nearProp * _MossNearProps) * (1.0h - surface.path);
            col = lerp(col, mossTone, nearMoss);
            col *= (1.0h + surface.pebble * 0.2h) * (1.0h - surface.crack * 0.44h);
            col *= 1.0h - surface.groove * surface.relief * (1.0h - _GrooveShade);
            return col * GroundOcclusion(surface.positionWS.xz);
        }
        #endif

        half3 GroundAlbedo(GroundSurface surface)
        {
            #if defined(_GROUND_PEAT)
            return PeatAlbedo(surface);
            #else
            // Fallback palette until a lighting preset has set the globals (alpha 0 = unset).
            half3 baseCol = _GroundBase.a > 0.5h ? _GroundBase.rgb : half3(0.13h, 0.27h, 0.07h);
            half3 lightCol = _GroundLight.a > 0.5h ? _GroundLight.rgb : half3(0.19h, 0.35h, 0.09h);
            half3 darkCol = _GroundDark.a > 0.5h ? _GroundDark.rgb : half3(0.08h, 0.19h, 0.05h);
            half3 patchCol = _GroundPatch.a > 0.5h ? _GroundPatch.rgb : half3(0.06h, 0.15h, 0.05h);
            half3 pathCol = _GroundPath.a > 0.5h ? _GroundPath.rgb : half3(0.30h, 0.21h, 0.10h);
            half3 mossCol = _GroundMoss.a > 0.5h ? _GroundMoss.rgb : half3(0.06h, 0.09h, 0.025h);

            float2 cell = surface.cell;
            float2 xz = surface.positionWS.xz;

            half2 patchLarge = LOAD_TEXTURE2D(_GroundCells2, CellTexel(cell)).rg;
            half patch = patchLarge.x;

            half shade = Hash21(cell + 91.0);
            float2 f = surface.tileUV;
            float2 w = surface.pixelWidth;
            half path = surface.path;
            half3 tileCol = shade < 0.5h ? lerp(darkCol, baseCol, shade * 2.0h) : lerp(baseCol, lightCol, shade * 2.0h - 1.0h);
            half3 col = lerp(baseCol, tileCol, _TileJitter);
            col = lerp(col, patchCol * lerp(0.9h, 1.1h, shade), patch);
            col = lerp(col, pathCol * lerp(0.88h, 1.08h, shade), path);

            col *= 1.0h + (patchLarge.y - 0.5h) * 2.0h * _LargeAmount;

            // Subtle prop-base moss & light lawn tint before discrete voxel moss caps.
            half nearProp = saturate((1.0h - surface.occCell) * 3.0h);
            half nearMoss = step(Hash12(cell + 5.3), nearProp * _MossNearProps) * (1.0h - path);
            col = lerp(col, patchCol * lerp(1.0h, 1.18h, shade), nearMoss);
            half edgeTint = smoothstep(0.05h, max(0.06h, _LawnEdgeStart + 0.15h), surface.grassCoverage) * (1.0h - path);
            col = lerp(col, mossCol * lerp(0.86h, 1.04h, shade), edgeTint * _GrassMossAmount);

            col *= (1.0h + surface.pebble * 0.2h) * (1.0h - surface.crack * 0.44h);

            // Discrete 4-step voxel moss caps (close) + whole-tile green cobblestone tint (far).
            half3 capColor = mossCol * lerp(0.80h, 1.20h, surface.mossTone) * lerp(0.92h, 1.08h, shade);
            capColor *= 1.0h + surface.mossRim * 0.14h * (1.0h - surface.mossFront);
            capColor *= 1.0h - surface.mossFront * 0.22h;

            half3 farTileCol = lerp(col, mossCol * lerp(0.88h, 1.10h, shade),
                surface.isCushion > 0.5h ? 0.96h : saturate(surface.mossAmount * 0.88h));
            half3 topped = lerp(col, capColor, surface.mossCap);
            topped *= 1.0h - _MossCapShadow * surface.mossShadow * surface.relief * surface.capLod * (1.0h - surface.mossCap);
            col = lerp(farTileCol, topped, surface.capLod);

            // Moss-filled grooves darken clearly underneath stone tops & cushion edges.
            half groove = surface.groove * surface.relief;
            #if defined(_GROUND_GROOVES)
            col = GrooveColour(col, groove, surface.grooveMoss, patchCol, mossCol);
            #else
            if (groove > 0.0h)
            {
                col = GrooveColour(col, groove,
                    GrooveMossAmount(xz, cell, surface.grassCoverage, nearProp, surface.mossAmount, path), patchCol, mossCol);
            }
            #endif

            // Tile seams fade out at distance / grazing angles.
            float2 seam = min(f, 1.0 - f) / w;
            half seamMask = 1.0h - saturate(min(seam.x, seam.y) - 0.5h);
            half seamFade = saturate(1.0h - max(w.x, w.y) * 6.0h);
            col *= 1.0h - _EdgeDarken * seamMask * seamFade * (1.0h - surface.isCushion * 0.65h);
            return col * GroundOcclusion(xz);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GroundVertex
            #pragma fragment GroundFragment
            // Relief: _GROUND_RELIEF full trace; _GROUND_GROOVES grooves and stone walls without parallax (weak GPUs,
            // chosen at runtime by the graphics tier); none = flat stones with bevels only.
            // _GROUND_FLAT: DEV-menu measurement variant (GraphicsDebugToggles) — same lighting, no procedural surface.
            // _GROUND_BAKED: the surface comes from the GroundSurfaceBake ring texture (lowest graphics levels).
            #pragma multi_compile_local_fragment _ _GROUND_RELIEF _GROUND_GROOVES _GROUND_FLAT _GROUND_BAKED
            // Peat bog floor of map 2 (material keyword: only its material carries these variants).
            #pragma shader_feature_local_fragment _ _GROUND_PEAT
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ProjectBLocalLights.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings GroundVertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 GroundFragment(Varyings input) : SV_Target
            {
                GroundSurface surface;
                #if defined(_GROUND_FLAT)
                surface = (GroundSurface)0;
                surface.positionWS = input.positionWS;
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                half3 albedo = _GroundBase.a > 0.5h ? _GroundBase.rgb : half3(0.13h, 0.27h, 0.07h);
                #elif defined(_GROUND_BAKED)
                surface = (GroundSurface)0;
                float2 bakeUV = input.positionWS.xz * _GroundBakeUV.xy;
                half4 baked = SAMPLE_TEXTURE2D(_GroundBakeAlbedo, sampler_GroundBakeAlbedo, bakeUV);
                half2 bakedNormal = SAMPLE_TEXTURE2D(_GroundBakeNormal, sampler_GroundBakeAlbedo, bakeUV).rg * 2.0h - 1.0h;
                surface.positionWS = input.positionWS;
                surface.positionWS.y += GROUND_BAKE_MIN_Y + baked.a * GROUND_BAKE_RANGE_Y;
                surface.normalWS = half3(bakedNormal.x, sqrt(saturate(1.0h - dot(bakedNormal, bakedNormal))), bakedNormal.y);
                half3 albedo = baked.rgb;
                #else
                SampleGround(input.positionWS, surface);
                half3 albedo = GroundAlbedo(surface);
                #endif
                half3 normalWS = surface.normalWS;

                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(surface.positionWS);
                #else
                float4 shadowCoord = float4(0, 0, 0, 0);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half3 direct = mainLight.color * (ndotl * mainLight.distanceAttenuation * mainLight.shadowAttenuation);
                half3 localHaze;
                direct += PBLocalLightsWithHaze(surface.positionWS, normalWS, localHaze);
                half3 ambient = SampleSH(normalWS);

                #if defined(_SCREEN_SPACE_OCCLUSION)
                AmbientOcclusionFactor ssao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS));
                ambient *= ssao.indirectAmbientOcclusion;
                direct *= ssao.directAmbientOcclusion;
                #endif

                half3 color = albedo * (ambient + direct) + localHaze;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment

            float4 DepthVertex(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half DepthFragment(float4 positionCS : SV_POSITION) : SV_Target
            {
                return positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_local_fragment _ _GROUND_RELIEF
            #pragma shader_feature_local_fragment _ _GROUND_PEAT
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            DepthNormalsVaryings DepthNormalsVertex(float4 positionOS : POSITION)
            {
                DepthNormalsVaryings output;
                VertexPositionInputs pos = GetVertexPositionInputs(positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                return output;
            }

            half4 DepthNormalsFragment(DepthNormalsVaryings input) : SV_Target
            {
                GroundSurface surface;
                SampleGround(input.positionWS, surface);
                half3 normalWS = surface.normalWS;
                #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normalWS);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0h);
                #else
                return half4(normalWS, 0.0h);
                #endif
            }
            ENDHLSL
        }

        // One-time per-arena bakes (GroundCellMap.Bake via DrawProceduralNow). The custom LightMode keeps URP from
        // ever drawing these passes with the floor mesh.
        Pass
        {
            Name "BakeCells"
            Tags { "LightMode" = "ProjectBGroundBake" }
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex BakeVertex
            #pragma fragment BakeCellsFragment
            #pragma shader_feature_local_fragment _ _GROUND_PEAT

            float4 BakeVertex(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            struct CellTargets
            {
                float4 cells0 : SV_Target0;
                float4 cells1 : SV_Target1;
                float4 cells2 : SV_Target2;
            };

            #if defined(_GROUND_PEAT)
            // One peat block: its terrace level, moss, wet hollow, tone and grave slabs (see PeatAlbedo).
            CellTargets BakePeatCell(float2 cell, float tile)
            {
                float2 center = (cell + 0.5) * tile;
                half2 mask = SampleCellMask(center);
                half occ = mask.r;
                half grassCoverage = mask.g;

                // Bare ground on three terraces: the top one at -_PeatStep, hollows one and two steps lower. Level 3 (the
                // floor plane) is kept for moss hummocks, prop mounds and slabs, so characters stand at most a few
                // centimetres above the ground and puddles drawn just above the plane are never covered.
                float scale = max(0.5, _PeatLevelScale);
                float terrain = ValueNoise(center / scale + 3.1) * 0.7 + ValueNoise(center / (scale * 0.39) + 7.7) * 0.3;
                float hollowEdge = lerp(0.2, 0.55, _PeatHollows);
                float level = terrain < hollowEdge ? 0.0 : (terrain < hollowEdge + 0.24 ? 1.0 : 2.0);

                // Moss carpets on any terrace: a coarse field of their own plus the lawns where the grass grows, with
                // ragged block edges. Hummocks rise a step in clumps inside the carpets.
                float mossField = ValueNoise(center / 11.0 + 13.3) * 0.75 + ValueNoise(center / 2.6 + 5.2) * 0.25;
                half lawn = saturate((grassCoverage - _LawnEdgeStart) / max(0.001h, _LawnEdgeEnd - _LawnEdgeStart));
                bool inMoss = mossField > lerp(0.75, 0.35, _PeatMoss) || lawn > Hash12(cell + 109.7) * 0.8 + 0.1;
                half moss = inMoss ? 1.0h : 0.0h;
                if (inMoss && ValueNoise(center / 1.3 + 2.9) > 1.0 - _PeatHummocks * 0.5) level += 1.0;
                if (occ < 0.8h) level = 3.0; // props stand on low mounds instead of floating over hollows

                float tone = ValueNoise(center / max(0.2, _PeatToneScale) + 21.4) + (Hash12(cell + 5.1) - 0.5) * 0.18;
                float band = tone < 0.36 ? 0.0 : (tone < 0.5 ? 1.0 : (tone < 0.64 ? 2.0 : 3.0));
                half wet = !inMoss && level < 0.5 && tone < 0.42 ? 1.0h : 0.0h;

                // Grave slabs: one 1-1.5 m stone per 2 m unit, at a random place inside it - stepping stones on part of
                // the path units, a few loose ones elsewhere. A slab is one height; its blocks differ a little in tone.
                // The rest of a path unit is bare ground a step or two lower, so the stones stand out of a trodden trail.
                float2 unit = floor(cell / 4.0);
                float2 local = cell - unit * 4.0;
                float2 unitCenter = (unit * 4.0 + 2.0) * tile;
                bool pathUnit = TilePath(unitCenter) > 0.5h;
                float slabRoll = Hash12(unit + 61.7);
                bool slabUnit = pathUnit ? slabRoll < _PeatPathSlabs : slabRoll < _PeatSlabChance;
                float2 slabSize = 2.0 + floor(float2(Hash12(unit + 7.9), Hash12(unit + 8.3)) * 1.99);
                float2 slabOffset = floor(float2(Hash12(unit + 4.4), Hash12(unit + 9.6)) * (4.999 - slabSize));
                float2 slabLocal = local - slabOffset;
                half slab = 0.0h;
                float2 tilt = CellTilt(cell);
                if (slabUnit && occ >= 0.8h && all(slabLocal >= 0.0) && all(slabLocal < slabSize))
                {
                    slab = 1.0h;
                    moss = 0.0h;
                    wet = 0.0h;
                    level = 3.0;
                    tilt = 0.0;
                    float shade = Hash12(cell + 3.3);
                    band = shade < 0.3 ? 0.0 : (shade < 0.85 ? 1.0 : 2.0);
                }
                else if (pathUnit && occ >= 0.8h)
                {
                    moss = 0.0h;
                    level = min(level, 1.0);
                }

                CellTargets o;
                o.cells0 = float4(slab, moss, occ, grassCoverage);
                o.cells1 = float4(tilt * 0.5 + 0.5, level / 3.0, 0.0);
                float large = ValueNoise(center / max(1.0, _LargeScale) + 73.1) * 0.7
                            + ValueNoise(center / max(1.0, _LargeScale * 0.37) + 11.9) * 0.3;
                half lichen = moss > 0.5h && Hash12(cell + 33.3) < 0.015 ? 1.0h : 0.0h;
                o.cells2 = float4(wet, large, band / 3.0, lichen);
                return o;
            }
            #endif

            CellTargets BakeCellsFragment(float4 positionCS : SV_POSITION)
            {
                float tile = max(0.05, _TileSize);
                float2 cell = _GroundCellRect.xy + floor(positionCS.xy);
                #if defined(_GROUND_PEAT)
                return BakePeatCell(cell, tile);
                #else
                float2 cellOrigin = CellOrigin(cell);
                float2 cellCenter = (cellOrigin + 0.5) * tile;
                half path = TilePath(cellCenter);
                half occCell;
                half grassCoverage;
                half mossAmount;
                bool isCushion;
                EvaluateCellMoss(cell, cellOrigin, tile, path, occCell, grassCoverage, mossAmount, isCushion);

                float patchNoise = ValueNoise(cellCenter / max(0.5, _PatchScale)) * 0.65
                                 + ValueNoise(cellCenter / max(0.5, _PatchScale * 0.43) + 17.3) * 0.35;
                float large = ValueNoise(cellCenter / max(1.0, _LargeScale) + 73.1) * 0.7
                            + ValueNoise(cellCenter / max(1.0, _LargeScale * 0.37) + 11.9) * 0.3;

                CellTargets o;
                o.cells0 = float4(path, mossAmount, occCell, grassCoverage);
                o.cells1 = float4(CellTilt(cell) * 0.5 + 0.5, Hash12(cell + 76.1), isCushion ? 1.0 : 0.0);
                o.cells2 = float4(smoothstep(1.0 - _PatchAmount, 1.0 - _PatchAmount + 0.08, patchNoise), large, 0.0, 0.0);
                return o;
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "BakeMoss"
            Tags { "LightMode" = "ProjectBGroundBake" }
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex BakeVertex
            #pragma fragment BakeMossFragment
            #pragma shader_feature_local_fragment _ _GROUND_PEAT

            float4 BakeVertex(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            struct MossTargets
            {
                float4 lo : SV_Target0;
                float4 hi : SV_Target1;
            };

            float MossRow(float2 cell, float y, half mossAmount)
            {
                float rowByte = 0.0;
                [loop] for (int x = 0; x < 8; x++)
                {
                    if (HasMossVoxel(cell, float2(x, y), mossAmount, false)) rowByte += exp2((float)x);
                }
                return rowByte / 255.0;
            }

            MossTargets BakeMossFragment(float4 positionCS : SV_POSITION)
            {
                float tile = max(0.05, _TileSize);
                float2 cell = _GroundCellRect.xy + floor(positionCS.xy);
                float2 cellOrigin = CellOrigin(cell);
                half path = TilePath((cellOrigin + 0.5) * tile);
                half occCell;
                half grassCoverage;
                half mossAmount;
                bool isCushion;
                EvaluateCellMoss(cell, cellOrigin, tile, path, occCell, grassCoverage, mossAmount, isCushion);

                MossTargets o;
                o.lo = 0.0;
                o.hi = 0.0;
                #if !defined(_GROUND_PEAT) // peat moss covers whole blocks: no caps
                if (mossAmount > 0.04h)
                {
                    o.lo = float4(MossRow(cell, 0.0, mossAmount), MossRow(cell, 1.0, mossAmount),
                                  MossRow(cell, 2.0, mossAmount), MossRow(cell, 3.0, mossAmount));
                    o.hi = float4(MossRow(cell, 4.0, mossAmount), MossRow(cell, 5.0, mossAmount),
                                  MossRow(cell, 6.0, mossAmount), MossRow(cell, 7.0, mossAmount));
                }
                #endif
                return o;
            }
            ENDHLSL
        }

        // Weak-GPU levels (GroundSurfaceBake): the surface as the floor pass works it out, baked into the world-space
        // ring texture one mip level and one rect per draw (strips entering the window as the camera moves). Each mip
        // samples at its own texel size, so the procedural detail fades with it as it does with pixel size on screen.
        Pass
        {
            Name "BakeSurface"
            Tags { "LightMode" = "ProjectBGroundBake" }
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex BakeRectVertex
            #pragma fragment BakeSurfaceFragment
            #pragma multi_compile_local_fragment _ _GROUND_GROOVES
            #pragma shader_feature_local_fragment _ _GROUND_PEAT

            float4 _GroundBakeRect;   // texels of the target mip: xy min corner, zw max corner
            float4 _GroundBakeTarget; // xy target mip size in texels, zw its inverse
            float4 _GroundBakeWindow; // xy world texel at the window's min corner (this mip), z texel size (m), w in tiles
            float4 _GroundBakeView;   // xyz from the ground towards the camera

            float4 BakeRectVertex(uint vertexID : SV_VertexID) : SV_POSITION
            {
                // Two triangles over the rect: (0,0) (1,0) (0,1), (0,1) (1,0) (1,1).
                float2 corner = float2(vertexID == 1 || vertexID == 4 || vertexID == 5,
                                       vertexID == 2 || vertexID == 3 || vertexID == 5);
                float2 texel = lerp(_GroundBakeRect.xy, _GroundBakeRect.zw, corner);
                // Row 0 is the target's first row on every API, as for positionCS.xy below and for uv.y = 0.
                return ComputeClipSpacePosition(texel * _GroundBakeTarget.zw, UNITY_NEAR_CLIP_VALUE);
            }

            struct SurfaceTargets
            {
                half4 albedo : SV_Target0;
                half4 normal : SV_Target1;
            };

            SurfaceTargets BakeSurfaceFragment(float4 positionCS : SV_POSITION)
            {
                // The world texel this ring texel holds: the one inside the window [origin, origin + size).
                float2 rel = floor(positionCS.xy) - _GroundBakeWindow.xy;
                float2 world = _GroundBakeWindow.xy + rel - _GroundBakeTarget.xy * floor((rel + 0.5) * _GroundBakeTarget.zw);
                float3 positionWS = float3((world.x + 0.5) * _GroundBakeWindow.z, 0.0, (world.y + 0.5) * _GroundBakeWindow.z);
                GroundSurface surface;
                SampleGroundAt(positionWS, _GroundBakeWindow.ww, 1.0, _GroundBakeView.xyz, surface);
                SurfaceTargets o;
                o.albedo = half4(GroundAlbedo(surface),
                    (half)saturate((surface.positionWS.y - GROUND_BAKE_MIN_Y) / GROUND_BAKE_RANGE_Y));
                o.normal = half4(surface.normalWS.xz * 0.5h + 0.5h, 0.0h, 1.0h);
                return o;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
