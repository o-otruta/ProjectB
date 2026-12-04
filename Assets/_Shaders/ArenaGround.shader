// Sprint 19.7.2: voxel arena ground in world space.
// Per-tile shade, low-frequency patches and meandering paths, all quantized to the tile grid so the floor
// reads as voxels at any camera distance. Palette comes from the lighting preset (_Ground* globals);
// prop-base occlusion from a map baked once per arena (_GroundOcclusion, _GroundOcclusionRect).
// Lighting and DepthNormals share the bevels, pebble normals and optional cobblestone trace.
// Scene depth and gameplay still use the floor plane.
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
        _GrooveWidth ("Groove width (tile share)", Range(0, 0.2)) = 0.09
        _GrooveDepth ("Groove depth (m)", Range(0.06, 0.3)) = 0.23
        _GrooveShade ("Groove brightness", Range(0, 1)) = 0.43
        _TopTilt ("Maximum top tilt (degrees)", Range(0, 8)) = 5
        _CornerRadius ("Corner radius (tile share)", Range(0, 0.25)) = 0.13
        _ReliefFade ("Relief fade range (m)", Vector) = (38, 70, 0, 0)
        _LargeScale ("Large value variation scale (m)", Float) = 14
        _LargeAmount ("Large value variation", Range(0, 0.4)) = 0.12
        _DetailChance ("Pebble / crack tile share", Range(0, 0.4)) = 0.1
        _MossNearProps ("Moss tiles near prop bases", Range(0, 1)) = 0.6
        _GrassMossAmount ("Moss tint under grass", Range(0, 1)) = 0.34
        _LawnEdgeStart ("Lawn edge start", Range(0, 1)) = 0.15
        _LawnEdgeEnd ("Lawn edge end", Range(0, 1)) = 0.68
        _LawnSunkenStoneChance ("Rare stone inside lawn", Range(0, 0.25)) = 0.04
        _SoilDepth ("Edge stone sink below turf (m)", Range(0, 0.06)) = 0.045
        _GrooveMoss ("Moss in cobblestone grooves", Range(0, 1)) = 0.55
        _TurfNapNormal ("Turf nap normal strength", Range(0, 1)) = 0.34
        _TurfLipNormal ("Turf overhang lip bevel", Range(0, 1.5)) = 0.75
        _TurfShadow ("Turf overhang shadow on stone", Range(0, 1)) = 0.45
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
            half _LawnSunkenStoneChance;
            float _SoilDepth;
            half _GrooveMoss;
            half _TurfNapNormal;
            half _TurfLipNormal;
            half _TurfShadow;
        CBUFFER_END

        half4 _GroundBase;
        half4 _GroundLight;
        half4 _GroundDark;
        half4 _GroundPatch;
        half4 _GroundPath;
        half4 _GroundSoil;
        float4 _GroundOcclusionRect; // xy = world min XZ, zw = 1 / size; z == 0 → no map
        TEXTURE2D(_GroundOcclusion);
        SAMPLER(sampler_GroundOcclusion);

        float Hash21(float2 p)
        {
            return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
        }

        // Decorrelated per-cell hash (Hoskins hash12): unlike Hash21, offsets give independent values,
        // so detail picks, crack slopes and pebble positions don't line up in diagonal bands.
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
            // Meandering paths along an isoline of a broad noise field.
            float pathNoise = ValueNoise(cellCenter / max(1.0, _PathScale) + 41.7) * 0.8
                            + ValueNoise(cellCenter / max(1.0, _PathScale * 0.31) + 5.1) * 0.2;
            return 1.0h - smoothstep(_PathWidth * 0.55h, _PathWidth, abs(pathNoise - 0.5));
        }

        float RowOffset(float row)
        {
            return frac(row * 0.5);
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
            half soil;
            half occCell;
            half grassCoverage;
            half lawnEdge;
            half turfLip;
            half turfFrontShade;
            half turfShadow;
        };

        half2 SampleCellMask(float2 cellCenter)
        {
            if (_GroundOcclusionRect.z <= 0.0)
                return half2(1.0h, 0.0h);
            float2 uvc = saturate((cellCenter - _GroundOcclusionRect.xy) * _GroundOcclusionRect.zw);
            return SAMPLE_TEXTURE2D_LOD(_GroundOcclusion, sampler_GroundOcclusion, uvc, 0).rg;
        }

        half3 TurfNormal(float2 xz, half2 lipGrad, half relief, half detailLod)
        {
            float2 napCell = floor(xz * 8.0);
            float2 tilt = float2(Hash12(napCell + 31.4), Hash12(napCell + 67.9)) * 2.0 - 1.0;
            half napStr = _TurfNapNormal * relief * detailLod;
            half lipStr = _TurfLipNormal * relief * smoothstep(0.0h, 0.35h, detailLod + 0.30h);
            half2 n = (half2)tilt * napStr + lipGrad * lipStr;
            return normalize(half3(n.x, 1.0h, n.y));
        }

        void EvaluateCellLawn(float2 cell, float2 cellOrigin, float tile, half path,
            out half occCell, out half grassCoverage, out half edgeT, out bool hasStone, out float keepRoll)
        {
            half2 groundMask = SampleCellMask((cellOrigin + 0.5) * tile);
            occCell = groundMask.r;
            grassCoverage = groundMask.g;

            // Paths cut cleanly across lawns so trodden routes remain stone/earth.
            half lawnCov = grassCoverage * (1.0h - saturate(path * 1.5h));
            edgeT = saturate((lawnCov - _LawnEdgeStart) / max(0.001h, _LawnEdgeEnd - _LawnEdgeStart));
            keepRoll = Hash12(cell + 109.7);

            if (edgeT >= 1.0h)
            {
                hasStone = Hash12(cell + 157.3) < _LawnSunkenStoneChance;
            }
            else if (edgeT > 0.0h)
            {
                float dropProb = smoothstep(0.0, 1.0, (float)edgeT);
                hasStone = keepRoll >= dropProb;
            }
            else
            {
                hasStone = true;
            }
        }

        bool IsTurfVoxel(float2 vCell, float tile, float2 cacheCell, half cacheEdgeT, bool cacheHasStone)
        {
            float2 vGrid = (vCell + 0.5) * (0.125 / tile);
            float2 c = GridCell(vGrid);
            float2 cOrigin = CellOrigin(c);
            half edgeT = cacheEdgeT;
            bool hasStone = cacheHasStone;
            if (any(c != cacheCell))
            {
                half occDummy, gcDummy;
                float rollDummy;
                half cPath = TilePath((cOrigin + 0.5) * tile);
                EvaluateCellLawn(c, cOrigin, tile, cPath, occDummy, gcDummy, edgeT, hasStone, rollDummy);
            }
            if (edgeT <= 0.0h) return false;
            if (!hasStone) return true;

            float2 uv = vGrid - cOrigin;
            float inward = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
            float creep = lerp(0.06, 0.34, (float)edgeT);
            float ragged = (Hash12(vCell + 13.1) - 0.5) * 0.24;
            return inward < creep + ragged;
        }

        float2 TopSlope(float2 cell, half path, float maxSlope)
        {
            float2 tilt = float2(Hash12(cell + 23.8), Hash12(cell + 49.2)) * 2.0 - 1.0;
            return tilt * rsqrt(max(1.0, dot(tilt, tilt))) * (maxSlope * lerp(1.0, 0.35, path));
        }

        void EvaluateCellStone(float2 cell, float2 cellOrigin, float tile, half path, float relief, float maxSlope,
            out half occCell, out half grassCoverage, out half edgeT, out bool hasStone,
            out float2 slope, out float topHeight, out float stoneSize, out float stoneRadius, out float cellBottom)
        {
            float keepRoll;
            EvaluateCellLawn(cell, cellOrigin, tile, path, occCell, grassCoverage, edgeT, hasStone, keepRoll);

            slope = TopSlope(cell, path, maxSlope);
            float variation = Hash12(cell + 76.1);
            topHeight = relief * (lerp(-0.028, 0.009, variation) - path * 0.026);
            float width = _GrooveWidth * relief * lerp(0.8, 1.2, variation);
            stoneSize = 0.5 - width * lerp(0.5, 0.12, path);
            stoneRadius = _CornerRadius * relief * lerp(1.0, 0.35, path);

            float grooveBottom = _GrooveDepth * max(0.35, relief);
            float soilDepth = max(_SoilDepth, 0.085) * relief;

            cellBottom = grooveBottom;

            if (edgeT >= 1.0h)
            {
                if (hasStone)
                {
                    slope *= 0.25;
                    stoneSize = lerp(0.32, 0.40, variation);
                    stoneRadius = min(stoneRadius, stoneSize * 0.45);
                    topHeight = relief * lerp(-0.022, -0.014, variation);
                }
                cellBottom = soilDepth;
            }
            else if (edgeT > 0.0h)
            {
                if (hasStone)
                {
                    float shrink = lerp((float)edgeT, saturate((float)edgeT / max(0.08, keepRoll)), 0.5);
                    slope *= lerp(0.45, 0.25, (float)edgeT);
                    stoneSize = max(0.32, stoneSize - shrink * 0.08);
                    stoneRadius = min(stoneRadius, stoneSize * 0.45);
                    topHeight = relief * lerp(lerp(-0.022, 0.004, variation), lerp(-0.024, -0.013, variation), (float)edgeT)
                                - relief * (shrink * 0.008 + path * 0.008);
                }
                cellBottom = soilDepth;
            }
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

        #if defined(_GROUND_RELIEF)
        bool HitStone(float2 origin, float2 travel, float2 inverseTravel, float startHeight, float heightRange,
            float topHeight, float2 slope, float tile, float halfSize, float radius, out float hit, out half wall)
        {
            // Solve the tilted top first. Most rays stop here, inside the first stone.
            float top = (startHeight - topHeight - dot(origin, slope) * tile)
                / max(1e-4, heightRange + dot(travel, slope) * tile);
            hit = top;
            wall = 0.0h;
            float2 localPos = origin + travel * top;
            float2 outward;
            if (top >= 0.0 && top <= 1.0 && StoneEdge(localPos, halfSize, radius, outward) <= 0.0)
                return true;

            // The sides are the inset slab, with the corners replaced by quarter cylinders.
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

        void TraceRelief(float3 planeWS, float tile, float2 grid, float maxSlope,
            float2 firstSlope, float firstTopHeight, float firstStoneSize, float firstStoneRadius,
            float firstCellBottom, bool firstHasStone, half firstEdgeT,
            inout GroundSurface surface, inout float2 topSlope, inout float halfSize, inout float radius)
        {
            if (surface.relief < 0.01h || (_GrooveWidth < 0.001 && firstEdgeT <= 0.0h)) return;

            float3 toView = GetWorldSpaceViewDir(planeWS);
            float2 ray = -toView.xz / max(toView.y, 0.01) / tile;
            float startHeight = surface.relief * 0.014 + maxSlope * tile * 0.71;
            float bottom = _GrooveDepth * max(0.35, surface.relief);
            float heightRange = startHeight + bottom;
            // Cap parallax at grazing angles. Each axis then crosses at most one grid line.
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
            half lastEdgeT = firstEdgeT;

            // A ray can cross one row boundary and at most one column boundary per staggered row.
            [loop] for (int i = 0; i < 4; i++)
            {
                bool planeCell = all(cell == surface.cell);
                half path = planeCell ? surface.path : TilePath((cellOrigin + 0.5) * tile);
                half occCell = surface.occCell;
                half grassCov = surface.grassCoverage;
                half edgeT = firstEdgeT;
                bool hasStone = firstHasStone;
                float2 slope = firstSlope;
                float topHeight = firstTopHeight;
                float stoneSize = firstStoneSize;
                float stoneRadius = firstStoneRadius;
                float cellBottom = firstCellBottom;
                if (!planeCell)
                {
                    EvaluateCellStone(cell, cellOrigin, tile, path, surface.relief, maxSlope,
                        occCell, grassCov, edgeT, hasStone, slope, topHeight, stoneSize, stoneRadius, cellBottom);
                }
                lastEdgeT = edgeT;

                float tSoil = (startHeight + cellBottom) / heightRange;
                float tExit = min(1.0, min(boundary.x, boundary.y));
                half wall = 0.0h;
                if (hasStone && HitStone(firstGrid - cellOrigin - 0.5, travel, inverseTravel, startHeight, heightRange,
                    topHeight, slope, tile, stoneSize, stoneRadius, hit, wall) && hit <= tSoil)
                {
                    surface.positionWS.y += startHeight - hit * heightRange;
                    surface.positionWS.xz = (firstGrid + travel * hit) * tile;
                    surface.cell = cell;
                    surface.path = path;
                    surface.occCell = occCell;
                    surface.grassCoverage = grassCov;
                    surface.lawnEdge = edgeT;
                    surface.tileUV = firstGrid + travel * hit - cellOrigin;
                    half scaledWall = wall > 0.0h
                        ? saturate(wall * (half)((_GrooveDepth * 0.5) / max(0.015, min(cellBottom, _GrooveDepth * 0.5))))
                        : 0.0h;
                    surface.groove = scaledWall > 0.0h ? lerp(0.4h, 1.0h, scaledWall) : 0.0h;
                    surface.soil = 0.0h;
                    topSlope = slope;
                    halfSize = stoneSize;
                    radius = stoneRadius;
                    return;
                }

                if (tSoil <= tExit)
                {
                    float soilHit = max(tEnter, tSoil);
                    surface.positionWS.y += startHeight - soilHit * heightRange;
                    surface.positionWS.xz = (firstGrid + travel * soilHit) * tile;
                    surface.cell = cell;
                    surface.path = path;
                    surface.occCell = occCell;
                    surface.grassCoverage = grassCov;
                    surface.lawnEdge = edgeT;
                    surface.tileUV = firstGrid + travel * soilHit - cellOrigin;
                    surface.soil = edgeT > 0.0h ? 1.0h : 0.0h;
                    surface.groove = edgeT > 0.0h ? (hasStone ? 0.80h : 0.0h) : 1.0h;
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

            // Fallback when the ray exits the 4-step loop without intersecting a stone.
            float fallbackDepth = lastEdgeT > 0.0h ? _SoilDepth * surface.relief : bottom;
            surface.positionWS.y -= fallbackDepth;
            surface.positionWS.xz = (firstGrid + travel) * tile;
            surface.lawnEdge = lastEdgeT;
            surface.soil = lastEdgeT > 0.0h ? 1.0h : 0.0h;
            surface.groove = lastEdgeT > 0.0h ? 0.80h : 1.0h;
            topSlope = 0.0;
            halfSize = 0.0;
        }
        #endif

        void SampleGround(float3 positionWS, out GroundSurface surface)
        {
            float tile = max(0.05, _TileSize);
            float2 grid = positionWS.xz / tile;
            surface = (GroundSurface)0;
            surface.positionWS = positionWS;
            surface.cell = GridCell(grid);
            float2 planeCell = surface.cell;
            float2 cellOrigin = CellOrigin(planeCell);
            surface.tileUV = grid - cellOrigin;
            // Derivatives of the undisplaced plane stay continuous across a cell boundary.
            surface.pixelWidth = max(fwidth(grid), 1e-4);
            surface.path = TilePath((cellOrigin + 0.5) * tile);
            surface.normalWS = half3(0.0h, 1.0h, 0.0h);
            float wMax = max(surface.pixelWidth.x, surface.pixelWidth.y);
            float screenFade = 1.0 - smoothstep(0.035, 0.16, wMax);
            float distanceFade = 1.0 - smoothstep(_ReliefFade.x, max(_ReliefFade.x + 0.01, _ReliefFade.y),
                distance(GetCameraPositionWS(), positionWS));
            surface.relief = screenFade * distanceFade;
            float maxSlope = tan(radians(_TopTilt)) * surface.relief;
            half detailLod = saturate(1.6h - (half)(wMax * 8.0) * 1.6h);

            half occCell;
            half grassCoverage;
            half edgeT;
            bool hasStone;
            float2 topSlope;
            float topHeight;
            float halfSize;
            float radius;
            float cellBottom;
            EvaluateCellStone(surface.cell, cellOrigin, tile, surface.path, surface.relief, maxSlope,
                occCell, grassCoverage, edgeT, hasStone, topSlope, topHeight, halfSize, radius, cellBottom);
            surface.occCell = occCell;
            surface.grassCoverage = grassCoverage;
            surface.lawnEdge = edgeT;

            // Turf sits ON TOP at y = 0 above recessed stones: hit the turf carpet before tracing underlying stone.
            float2 vCell = floor(positionWS.xz * 8.0);
            bool hitTurf = IsTurfVoxel(vCell, tile, surface.cell, edgeT, hasStone);
            if (hitTurf)
            {
                surface.soil = 1.0h;
                half2 lipGrad = 0.0h;
                if (surface.relief >= 0.05h)
                {
                    bool nR = IsTurfVoxel(vCell + float2(1, 0), tile, surface.cell, edgeT, hasStone);
                    bool nL = IsTurfVoxel(vCell + float2(-1, 0), tile, surface.cell, edgeT, hasStone);
                    bool nU = IsTurfVoxel(vCell + float2(0, 1), tile, surface.cell, edgeT, hasStone);
                    bool nD = IsTurfVoxel(vCell + float2(0, -1), tile, surface.cell, edgeT, hasStone);
                    float2 vuv = frac(positionWS.xz * 8.0);
                    half rE = !nR ? (half)smoothstep(0.55, 1.0, vuv.x) : 0.0h;
                    half lE = !nL ? (half)smoothstep(0.55, 1.0, 1.0 - vuv.x) : 0.0h;
                    half uE = !nU ? (half)smoothstep(0.55, 1.0, vuv.y) : 0.0h;
                    half dE = !nD ? (half)smoothstep(0.50, 1.0, 1.0 - vuv.y) : 0.0h;
                    lipGrad = half2(rE - lE, uE - dE);
                    surface.turfLip = max(max(rE, lE), uE);
                    surface.turfFrontShade = !nD ? (half)smoothstep(0.32, 0.0, vuv.y) : 0.0h;
                }
                surface.normalWS = TurfNormal(positionWS.xz, lipGrad, surface.relief, detailLod);
                return;
            }

            #if defined(_GROUND_RELIEF)
            bool reliefTraced = surface.relief >= 0.01h && (_GrooveWidth >= 0.001 || edgeT > 0.0h);
            if (reliefTraced)
            {
                TraceRelief(positionWS, tile, grid, maxSlope, topSlope, topHeight, halfSize, radius,
                    cellBottom, hasStone, edgeT, surface, topSlope, halfSize, radius);
                if (halfSize == 0.0)
                {
                    if (surface.soil > 0.0h)
                        surface.normalWS = TurfNormal(surface.positionWS.xz, 0.0h, surface.relief, detailLod);
                    return;
                }
            }
            else
            #endif
            {
                if (!hasStone)
                {
                    surface.soil = 1.0h;
                    surface.normalWS = TurfNormal(surface.positionWS.xz, 0.0h, surface.relief, detailLod);
                    return;
                }
                if (edgeT > 0.0h)
                {
                    float2 farOutward;
                    float farEdge = -StoneEdge(surface.tileUV - 0.5, halfSize, radius, farOutward);
                    surface.soil = 1.0h - (half)smoothstep(-wMax, wMax, farEdge);
                }
            }

            // Cast contact/overhang shadow from adjacent y=0 turf onto lowered stone below (skip interior pure cobble).
            if (surface.relief >= 0.05h && (edgeT > 0.0h || surface.lawnEdge > 0.0h ||
                surface.tileUV.x < 0.14 || surface.tileUV.x > 0.86 || surface.tileUV.y < 0.14 || surface.tileUV.y > 0.72))
            {
                float2 sCell = floor(surface.positionWS.xz * 8.0);
                float2 suv = frac(surface.positionWS.xz * 8.0);
                bool tU = IsTurfVoxel(sCell + float2(0, 1), tile, planeCell, edgeT, hasStone);
                bool tU2 = !tU && IsTurfVoxel(sCell + float2(0, 2), tile, planeCell, edgeT, hasStone);
                bool tR = IsTurfVoxel(sCell + float2(1, 0), tile, planeCell, edgeT, hasStone);
                bool tL = IsTurfVoxel(sCell + float2(-1, 0), tile, planeCell, edgeT, hasStone);
                bool tD = IsTurfVoxel(sCell + float2(0, -1), tile, planeCell, edgeT, hasStone);
                half sh = 0.0h;
                if (tU) sh = max(sh, (half)smoothstep(0.25, 1.0, suv.y) * 0.95h);
                if (tU2) sh = max(sh, (half)smoothstep(0.45, 1.0, suv.y) * 0.42h);
                if (tR) sh = max(sh, (half)smoothstep(0.45, 1.0, suv.x) * 0.55h);
                if (tL) sh = max(sh, (half)smoothstep(0.45, 1.0, 1.0 - suv.x) * 0.55h);
                if (tD) sh = max(sh, (half)smoothstep(0.55, 1.0, 1.0 - suv.y) * 0.45h);
                surface.turfShadow = sh;
            }

            float2 f = surface.tileUV;
            float2 outward;
            float edge = -StoneEdge(f - 0.5, halfSize, radius, outward);
            if (surface.groove > 0.0h)
            {
                surface.normalWS = normalize(half3(outward.x, 0.15h, outward.y));
                return;
            }
            half bevel = (1.0h - smoothstep(0.0, _BevelWidth, edge)) * _BevelNormal;
            bevel *= saturate(1.0h - (half)(wMax / max(1e-3, _BevelWidth))) * lerp(1.0h, 0.4h, surface.path);

            float detail = Hash12(surface.cell + 13.7);
            half2 pebbleNormal = 0.0h;
            if (detail < _DetailChance && detailLod > 0.0h && edge > _BevelWidth * 0.45 && surface.soil < 0.5h)
            {
                float2 sub = floor(f * 8.0);
                float2 cell = surface.cell;
                if (detail < _DetailChance * 0.6)
                {
                    [unroll] for (int k = 0; k < 3; k++)
                    {
                        float2 pebble = floor(float2(Hash12(cell + k * 7.1 + 1.3),
                            Hash12(cell + k * 3.7 + 9.1)) * 6.0) + 1.0;
                        if (all(sub == pebble))
                        {
                            surface.pebble = detailLod;
                            pebbleNormal = (half2)(frac(f * 8.0) * 2.0 - 1.0) * (_BevelNormal * detailLod);
                        }
                    }
                }
                else
                {
                    float slope = Hash12(cell + 4.4) * 2.0 - 1.0;
                    float y0 = 2.0 + floor(Hash12(cell + 8.8) * 4.0);
                    float len = 2.0 + floor(Hash12(cell + 2.2) * 3.0);
                    float y = floor(y0 + slope * (sub.x - 3.5));
                    if (sub.y == y && abs(sub.x - 3.5) <= len) surface.crack = detailLod;
                }
            }
            half2 tilt = outward * bevel - topSlope + pebbleNormal;
            half3 stoneNormal = normalize(half3(tilt.x, 1.0h, tilt.y));
            if (surface.soil > 0.0h)
            {
                surface.normalWS = normalize(lerp(stoneNormal, TurfNormal(surface.positionWS.xz, 0.0h, surface.relief, detailLod), surface.soil));
            }
            else
            {
                surface.normalWS = stoneNormal;
            }
        }

        half3 GroundAlbedo(GroundSurface surface)
        {
            // Fallback palette until a lighting preset has set the globals (alpha 0 = unset).
            half3 baseCol = _GroundBase.a > 0.5h ? _GroundBase.rgb : half3(0.13h, 0.27h, 0.07h);
            half3 lightCol = _GroundLight.a > 0.5h ? _GroundLight.rgb : half3(0.19h, 0.35h, 0.09h);
            half3 darkCol = _GroundDark.a > 0.5h ? _GroundDark.rgb : half3(0.08h, 0.19h, 0.05h);
            half3 patchCol = _GroundPatch.a > 0.5h ? _GroundPatch.rgb : half3(0.06h, 0.15h, 0.05h);
            half3 pathCol = _GroundPath.a > 0.5h ? _GroundPath.rgb : half3(0.30h, 0.21h, 0.10h);
            half3 soilCol = _GroundSoil.a > 0.5h ? _GroundSoil.rgb : half3(0.025h, 0.055h, 0.032h);

            float tile = max(0.05, _TileSize);
            float2 cell = surface.cell;
            float2 cellCenter = (CellOrigin(cell) + 0.5) * tile;
            float2 xz = surface.positionWS.xz;

            // Low-frequency patches (moss / dry grass), quantized per tile.
            float patchNoise = ValueNoise(cellCenter / max(0.5, _PatchScale)) * 0.65
                             + ValueNoise(cellCenter / max(0.5, _PatchScale * 0.43) + 17.3) * 0.35;
            half patch = smoothstep(1.0 - _PatchAmount, 1.0 - _PatchAmount + 0.08, patchNoise);

            half shade = Hash21(cell + 91.0);
            float2 f = surface.tileUV;
            float2 w = surface.pixelWidth;
            half path = surface.path;
            half3 tileCol = shade < 0.5h ? lerp(darkCol, baseCol, shade * 2.0h) : lerp(baseCol, lightCol, shade * 2.0h - 1.0h);
            half3 col = lerp(baseCol, tileCol, _TileJitter);
            col = lerp(col, patchCol * lerp(0.9h, 1.1h, shade), patch);
            col = lerp(col, pathCol * lerp(0.88h, 1.08h, shade), path);

            // Large-scale value variation (8-20 m blotches), quantized per tile: the frame gets light and dark areas.
            float large = ValueNoise(cellCenter / max(1.0, _LargeScale) + 73.1) * 0.7
                        + ValueNoise(cellCenter / max(1.0, _LargeScale * 0.37) + 11.9) * 0.3;
            col *= 1.0h + (half)(large - 0.5) * 2.0h * _LargeAmount;

            // Moss tiles around prop bases (using mask sampled in SampleGround).
            half nearProp = saturate((1.0h - surface.occCell) * 3.0h);
            half moss = step(Hash12(cell + 5.3), nearProp * _MossNearProps) * (1.0h - path);
            col = lerp(col, patchCol * lerp(1.0h, 1.18h, shade), moss);
            half edgeMossTint = smoothstep(0.05h, max(0.06h, _LawnEdgeEnd), surface.grassCoverage);
            col = lerp(col, soilCol * lerp(0.88h, 1.08h, shade), edgeMossTint * _GrassMossAmount * (1.0h - path));

            col *= (1.0h + surface.pebble * 0.2h) * (1.0h - surface.crack * 0.44h);

            // Groove shading + mossy grooves near lawns, near prop bases and in patchy crevices.
            half groove = surface.groove * surface.relief;
            half lawnProx = smoothstep(0.0h, max(0.01h, _LawnEdgeStart), surface.grassCoverage);
            half mossField = (half)(ValueNoise(xz * 0.22 + 61.3) * 0.65 + Hash12(cell + 88.1) * 0.35);
            half grooveMoss = saturate((mossField - 0.42h) * 2.1h + lawnProx * 0.65h + nearProp * 0.75h) * _GrooveMoss * (1.0h - path);
            half3 darkGroove = lerp(col, patchCol, 0.25h) * _GrooveShade;
            half3 mossyGroove = lerp(soilCol * 0.68h, soilCol * 0.96h, 1.0h - groove * 0.35h);
            col = lerp(col, lerp(darkGroove, mossyGroove, grooveMoss), groove);

            // Tile seams fade out where they would alias (far away / grazing angles) and never appear on turf.
            float2 seam = min(f, 1.0 - f) / w;
            half seamMask = 1.0h - saturate(min(seam.x, seam.y) - 0.5h);
            half seamFade = saturate(1.0h - max(w.x, w.y) * 6.0h);
            col *= 1.0h - _EdgeDarken * seamMask * seamFade * (1.0h - surface.soil) * (1.0h - saturate(surface.lawnEdge * 2.0h) * 0.5h);
            col *= 1.0h - _TurfShadow * surface.turfShadow * surface.relief * (1.0h - surface.soil);

            // Fuzzy mossy turf carpet on top of stones (0.5 m dappled patches + 0.125 m nap voxels + sparse 2-voxel blades).
            if (surface.soil > 0.0h)
            {
                float2 clumpCell = floor(xz * 2.0);
                float2 midCell = floor(xz * 4.0);
                float2 napCell = floor(xz * 8.0);
                half clumpNoise = (half)(ValueNoise(clumpCell * 0.24 + 19.4) * 0.65 + ValueNoise(clumpCell * 0.55 + 53.1) * 0.35);
                half turfLarge = (half)(ValueNoise(clumpCell * (0.5 / max(1.0, _LargeScale)) + 73.1) * 0.7
                                      + ValueNoise(clumpCell * (0.5 / max(1.0, _LargeScale * 0.37)) + 11.9) * 0.3);
                half midJitter = (half)Hash12(midCell + 39.5);
                half napHash = (half)Hash12(napCell + 77.6);
                half fleckHash = (half)Hash12(napCell + 41.2);
                half midLod = saturate(1.4h - max(w.x, w.y) * 5.6h);
                half detailLod = saturate(1.6h - max(w.x, w.y) * 12.8h);

                half3 earthCol = lerp(soilCol * 0.72h, pathCol * 0.74h, 0.34h);
                half3 lightMossCol = soilCol * half3(1.18h, 1.20h, 1.00h);
                half3 dryStrawCol = lerp(soilCol, pathCol * 1.24h + half3(0.09h, 0.08h, 0.02h), 0.65h);

                half3 turfCol = lerp(earthCol, soilCol, smoothstep(0.24h, 0.58h, clumpNoise));
                half lightIsland = smoothstep(0.56h, 0.88h, clumpNoise) * saturate(0.50h + surface.grassCoverage * 0.70h);
                turfCol = lerp(turfCol, lightMossCol, lightIsland);

                // Subtle macro earth/straw patches at 0.25 m so texture reads on W34 too.
                half midWarm = step(0.86h, midJitter) * 0.35h * midLod;
                turfCol = lerp(turfCol, earthCol * 0.94h, midWarm);

                // Per-0.125 m voxel warm earth & dry-straw flecks.
                half earthFleck = (1.0h - step(0.11h, fleckHash)) * lerp(0.35h, 0.80h, detailLod);
                half strawFleck = step(0.92h, fleckHash) * lerp(0.35h, 0.85h, detailLod);
                turfCol = lerp(turfCol, earthCol * 0.88h, earthFleck);
                turfCol = lerp(turfCol, dryStrawCol, strawFleck);

                turfCol *= 1.0h + (turfLarge - 0.5h) * (2.0h * _LargeAmount * 0.85h);
                turfCol *= lerp(1.0h, lerp(0.89h, 1.11h, napHash), detailLod);

                // Sparse 2-voxel vertical grass blades baked in texture (dark root + light tip above).
                if (detailLod > 0.02h)
                {
                    half bladeSelf = Hash12(napCell + 193.7) < 0.16 ? 1.0h : 0.0h;
                    half bladeTip = Hash12(napCell - float2(0.0, 1.0) + 193.7) < 0.16 ? 1.0h : 0.0h;
                    turfCol *= 1.0h - bladeSelf * 0.22h * detailLod;
                    turfCol = lerp(turfCol, lightMossCol * 1.24h + half3(0.03h, 0.04h, 0.01h), bladeTip * 0.56h * detailLod);
                }

                // Overhanging turf edge bevel highlight + front root thickness shade + deep crevice shade.
                turfCol = lerp(turfCol, lightMossCol * 1.10h, surface.turfLip * 0.35h * (1.0h - surface.turfFrontShade));
                turfCol *= 1.0h - surface.turfFrontShade * 0.34h;
                turfCol *= 1.0h - surface.groove * 0.48h;
                col = lerp(col, turfCol, surface.soil);
            }

            if (_GroundOcclusionRect.z > 0.0)
            {
                float2 uv = (xz - _GroundOcclusionRect.xy) * _GroundOcclusionRect.zw;
                half inBounds = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                half occ = lerp(1.0h, SAMPLE_TEXTURE2D(_GroundOcclusion, sampler_GroundOcclusion, saturate(uv)).r, inBounds);
                col *= lerp(1.0h, occ, _OcclusionStrength);
            }
            return col;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex GroundVertex
            #pragma fragment GroundFragment
            #pragma multi_compile_local_fragment _ _GROUND_RELIEF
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
                SampleGround(input.positionWS, surface);
                half3 albedo = GroundAlbedo(surface);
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
            #pragma target 2.0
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
            #pragma target 2.0
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_local_fragment _ _GROUND_RELIEF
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
    }
    Fallback Off
}
