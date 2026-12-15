// Sprint 19.7.2 / 20.9d / 20.9g: voxel arena cobblestone ground with moss-overgrown lawns.
// Per-tile shade, low-frequency patches, meandering paths, and moss caps quantized to 1/8 tile grid
// so both bare cobblestone and mossy lawns share one unified voxel block language at every zoom.
// Mobile Web perf: everything that depends only on the tile (path, lawn moss, stone tilt, patches, the 8x8 moss
// cap mask) is baked once per arena by the BakeCells / BakeMoss passes (GroundCellMap.cs) into one texel per tile,
// so the per-pixel pass and every relief-trace step read it with a texel fetch instead of recomputing noise.
// The lowest graphics levels go further: the whole surface (BakeSurface pass, GroundSurfaceBake.cs) is baked into a
// world-space ring texture around the camera, and the floor pass only samples and lights it (_GROUND_BAKED).
// Sprint 22.5a4: the _GROUND_SOIL material keyword (map 2) turns the lawns into flat soil instead of overgrown stones:
// stones thin out at the lawn edge, the lawn ground sits a step below the stone tops in coherent blotches quantized to
// the same 1/8 tile grid, with patches of mud. Stones, paths, grooves and moss caps stay the forest's.
// Sprint 22.3g1: with _SoilMosaic on (map 1, after the Gemini mockup) a soil lawn is a mosaic of grass voxels on the
// 1/8 tile grid instead, and its edge crosses the stones in steps of one voxel: a grass voxel lies on the floor plane
// over the stone and groove below it.
// Sprint 22.3g4: the mosaic is the _GROUND_MOSAIC keyword (set with _SoilMosaic), not a run-time branch, so each map
// compiles only its own lawn, and which voxels of an edge tile are grass is baked per tile (BakeMoss, _GroundGrassLo/Hi):
// worked out per pixel, the test cost the forest's full relief floor on the S10 (Adreno 640) and the tablet more than
// the whole floor of the stone-lawn forest.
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
        [Header(Soil lawns (map 2))]
        [Toggle(_GROUND_SOIL)] _GroundSoil ("Lawns are flat soil instead of mossy stones", Float) = 0
        [Toggle(_GROUND_ICE)] _GroundIce ("Ice Waste snow and frozen lakes", Float) = 0
        _IceShade ("Shadow between ice plates", Color) = (0.25, 0.47, 0.63, 1)
        _IceTop ("Ice plate colour", Color) = (0.45, 0.69, 0.81, 1)
        _IceCrack ("Frost in cracks", Color) = (0.77, 0.91, 0.97, 1)
        _IcePlateScale ("Ice plate spacing (m)", Float) = 2.15
        _IceCrackWidth ("Ice crack half-width (m)", Float) = 0.031
        _IceMerge ("Share of plate edges without a crack", Range(0, 1)) = 0.35
        _IceHairline ("Share of plates with a hairline fracture", Range(0, 1)) = 0.45
        _IceSnowCapShare ("Share of pavement caps that are snow", Range(0, 1)) = 0.5
        _SoilDepth ("Soil level below the stone tops (m)", Range(0, 0.1)) = 0.035
        _SoilEdge ("Stones scattered into the lawn edge", Range(0, 1)) = 0.5
        _SoilWallShade ("Groove shade on the side of a stone standing out of the soil", Range(0, 1)) = 0.45
        _MudScale ("Mud patch scale (m)", Float) = 7
        _MudAmount ("Mud share of the soil", Range(0, 1)) = 0.3
        _SoilGrassSpeck ("Lawn grass speck colour", Color) = (0.17, 0.27, 0.24, 1)
        _SoilSpeckGroups ("Chance of a small grass speck cluster", Range(0, 1)) = 0.24
        [NoScaleOffset] _SoilSpeckMask ("Grass speck patterns", 2D) = "black" {}
        _SoilPebbleLight ("Light soil flecks", Color) = (0.27, 0.30, 0.30, 1)
        _SoilPebbleDark ("Dark soil flecks", Color) = (0.15, 0.17, 0.16, 1)
        _SoilBone ("Painted bone", Color) = (0.63, 0.62, 0.49, 1)
        _SoilRubble ("Painted masonry", Color) = (0.34, 0.38, 0.39, 1)
        _SoilRoot ("Painted roots", Color) = (0.26, 0.23, 0.20, 1)
        _SoilRootLight ("Painted roots, lit edge (added)", Color) = (0.10, 0.07, 0.05, 1)
        _MushroomHalo ("Painted mushroom glow", Color) = (0.22, 0.43, 0.16, 1)
        _MushroomHaloAlt ("Painted glow, second colour (forest crystals)", Color) = (0.1, 0.25, 0.45, 1)
        _HaloPaint ("Painted glow added to the ground colour", Range(0, 2)) = 1
        _HaloLight ("Painted glow lighting the ground, as a light that needs no slot", Range(0, 8)) = 0
        [Header(Grass mosaic lawns (map 1, with soil lawns on))]
        [Toggle(_GROUND_MOSAIC)] _SoilMosaic ("Lawns are a grass mosaic whose stepped edge crosses the stones", Float) = 0
        _MosaicStart ("Lawn amount where the grass covers the stones", Range(0, 1)) = 0.5
        _MosaicEdgeJitter ("Raggedness of the grass edge, per voxel", Range(0, 0.6)) = 0.2
        _MosaicEdgeWarp ("Bend of the grass edge (m)", Range(0, 1.5)) = 0.6
        _MosaicEdgeScale ("Size of the bends of the grass edge (m)", Float) = 1.5
        _MosaicMoss ("Moss on the stones near the grass: x, y lawn amount read z and w tiles away", Vector) = (0.55, 0.4, 1.5, 2.6)
        _MosaicMossBlend ("Moss takes the grass tones: x closeness where it is all grass, y where it is all moss", Vector) = (0.8, 0.1, 0, 0)
        _MosaicLight ("Grass voxel: rare light", Color) = (0.38, 0.42, 0.25, 1)
        _MosaicMidLight ("Grass voxel: mid-light", Color) = (0.31, 0.34, 0.19, 1)
        _MosaicMid ("Grass voxel: mid", Color) = (0.27, 0.30, 0.18, 1)
        _MosaicDark ("Grass voxel: dark green", Color) = (0.22, 0.29, 0.15, 1)
        _MosaicDarkCool ("Grass voxel: dark cool", Color) = (0.25, 0.28, 0.18, 1)
        _MosaicShares ("Voxel shares: x light, y mid-light, z mid (the rest dark)", Vector) = (0.05, 0.26, 0.31, 0)
        _MosaicCoolShare ("Cool share of the dark voxels", Range(0, 1)) = 0.45
        _MosaicCluster ("How much neighbouring voxels share a tone", Range(0, 1)) = 0.5
        _MosaicClusterScale ("Tone cluster size (m)", Float) = 0.35
        [Header(Poison canals (map 2))]
        [Toggle(_GROUND_CANALS)] _GroundCanals ("Sunken canals from the arena's canal layout (bridges are models)", Float) = 0
        _CanalDepth ("Liquid level below the floor (m)", Range(0.05, 0.45)) = 0.45
        _CanalWallShade ("Darkness of the canal side of a curb stone", Range(0, 1)) = 1
        _CanalCurbMoss ("Moss cap amount on curb stones", Range(0, 1)) = 0.2
        _CanalDeep ("Liquid base colour (lit)", Color) = (0.05, 0.16, 0.04, 1)
        [HDR] _CanalGlow ("Liquid glow colour", Color) = (0.42, 1.0, 0.12, 1)
        _CanalGlowMin ("Glow of the darker swirl", Range(0, 1)) = 0.8
        _CanalSpecks ("Light speck share of liquid voxel pairs", Range(0, 0.2)) = 0.05
        _CanalRim ("Glow added where the liquid meets its bank", Range(0, 1)) = 0.35
        _CanalWallGlow ("Liquid glow on the bottom of the canal walls", Range(0, 1)) = 0.15
        _CanalSwirlScale ("Swirl scale (m)", Float) = 1.4
        _CanalFlow ("Swirl speed (m/s)", Float) = 0.12
        _CanalBubbles ("Bubble share of liquid voxels", Range(0, 0.1)) = 0.02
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
            float _GroundSoil;
            float _GroundIce;
            half4 _IceShade;
            half4 _IceTop;
            half4 _IceCrack;
            float _IcePlateScale;
            float _IceCrackWidth;
            half _IceMerge;
            half _IceHairline;
            half _IceSnowCapShare;
            float _SoilDepth;
            half _SoilEdge;
            half _SoilWallShade;
            float _MudScale;
            half _MudAmount;
            half4 _SoilGrassSpeck;
            float _SoilSpeckGroups;
            half4 _SoilPebbleLight;
            half4 _SoilPebbleDark;
            half4 _SoilBone;
            half4 _SoilRubble;
            half4 _SoilRoot;
            half4 _SoilRootLight;
            half4 _MushroomHalo;
            half4 _MushroomHaloAlt;
            half _HaloPaint;
            half _HaloLight;
            float _SoilMosaic;
            half _MosaicStart;
            half _MosaicEdgeJitter;
            float _MosaicEdgeWarp;
            float _MosaicEdgeScale;
            half4 _MosaicMoss;
            half4 _MosaicMossBlend;
            half4 _MosaicLight;
            half4 _MosaicMidLight;
            half4 _MosaicMid;
            half4 _MosaicDark;
            half4 _MosaicDarkCool;
            half4 _MosaicShares;
            half _MosaicCoolShare;
            half _MosaicCluster;
            float _MosaicClusterScale;
            float _GroundCanals;
            float _CanalDepth;
            half _CanalWallShade;
            half _CanalCurbMoss;
            half4 _CanalDeep;
            half4 _CanalGlow;
            half _CanalGlowMin;
            float _CanalSwirlScale;
            float _CanalFlow;
            half _CanalBubbles;
            half _CanalSpecks;
            half _CanalRim;
            half _CanalWallGlow;
        CBUFFER_END

        half4 _GroundBase;
        half4 _GroundLight;
        half4 _GroundDark;
        half4 _GroundPatch;
        half4 _GroundPath;
        half4 _GroundMoss;
        half4 _GroundLawn; // soil lawns (_GROUND_SOIL): the lawn ground
        float4 _GroundOcclusionRect; // xy = world min XZ, zw = 1 / size; z == 0 → no map
        TEXTURE2D(_GroundOcclusion);
        SAMPLER(sampler_GroundOcclusion);
        TEXTURE2D(_GroundDetails);
        TEXTURE2D(_FrozenLakes);
        SAMPLER(sampler_FrozenLakes);
        float4 _FrozenLakeRect;
        SAMPLER(sampler_GroundDetails);
        float4 _GroundDetailRect;
        float _GroundDetailCells; // texels per side of _GroundDetails
        TEXTURE2D(_GroundRootCells);
        TEXTURE2D(_SoilSpeckMask);
        TEXTURE2D(_GroundRootAtlas);
        SAMPLER(sampler_GroundRootAtlas);
        float4 _GroundRootLayout; // half arena, lookup width, inverse atlas dimensions

        // Per-tile bake (GroundCellMap): texel (cell.x, row) - xy; z = texels per side.
        float4 _GroundCellRect;
        TEXTURE2D(_GroundCells0); // r path, g lawn moss amount, b prop occlusion, a grass coverage
        TEXTURE2D(_GroundCells1); // rg normalised top tilt * 0.5 + 0.5, b stone variation, a full moss cushion
                                  // (_GROUND_SOIL: a = soil lawn cell without a stone)
        TEXTURE2D(_GroundCells2); // r patch mask, g large-scale value
                                  // (_GROUND_CANALS: b = 1 water, 0.66 bridge, 0.33 curb stone; a = 1 planks along x)
        TEXTURE2D(_GroundMossLo); // 8x8 moss cap mask rows 0-3, one byte (bit x = sub-voxel x) per channel
        TEXTURE2D(_GroundMossHi); // rows 4-7
        TEXTURE2D(_GroundGrassLo); // _GROUND_MOSAIC: 8x8 grass voxel mask of the tile (IsGrassVoxel), rows 0-3 as above
        TEXTURE2D(_GroundGrassHi); // rows 4-7

        // Baked floor (GroundSurfaceBake, weak-GPU graphics levels): the surface below worked out once per texel of a
        // world-space ring texture around the camera. xy = 1 / window size (m): uv = positionWS.xz * xy wraps with it.
        float4 _GroundBakeUV;
        TEXTURE2D(_GroundBakeAlbedo); // rgb albedo (sRGB texture), a = height, GROUND_BAKE_MIN_Y + a * GROUND_BAKE_RANGE_Y
        SAMPLER(sampler_GroundBakeAlbedo);
        TEXTURE2D(_GroundBakeNormal); // rg = normal xz * 0.5 + 0.5
        #define GROUND_BAKE_MIN_Y (-0.46)
        #define GROUND_BAKE_RANGE_Y 0.5

        // Canal layout (GroundCanalMap, 22.5a4): one byte per 1 m world square, 1 = water, 0.5 = bridge (liquid under a
        // bridge model).
        // xy = world min corner, z = squares per side (0 = no canals).
        float4 _GroundCanalRect;
        TEXTURE2D(_GroundCanalMap);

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

        // Canal kind of the 1 m world square under a point (22.5a4): 1 water, 0.5 bridge, 0 none or no canals. The floor
        // draws both as liquid: a bridge is a model over it.
        half CanalSquareAt(float2 world)
        {
            if (_GroundCanalRect.z <= 0.0) return 0.0h;
            int2 t = (int2)floor(world - _GroundCanalRect.xy);
            int last = (int)_GroundCanalRect.z - 1;
            if (t.x < 0 || t.y < 0 || t.x > last || t.y > last) return 0.0h;
            return LOAD_TEXTURE2D(_GroundCanalMap, t).r;
        }

        // The canal kind of a floor tile: the square under the tile centre (CanalLayout.AtTile, 1 m tiles).
        half CanalTileKind(float2 cell, float tile)
        {
            return CanalSquareAt((CellOrigin(cell) + 0.5) * tile);
        }

        // A tile touches canal liquid: one of its six running-bond neighbours (two in its row, two above, two below).
        bool TouchesWater(float2 cell, float tile)
        {
            float2 o = CellOrigin(cell);
            return CanalTileKind(cell + float2(-1.0, 0.0), tile) > 0.25h || CanalTileKind(cell + float2(1.0, 0.0), tile) > 0.25h
                || CanalTileKind(GridCell(o + float2(0.25, 1.5)), tile) > 0.25h
                || CanalTileKind(GridCell(o + float2(0.75, 1.5)), tile) > 0.25h
                || CanalTileKind(GridCell(o + float2(0.25, -0.5)), tile) > 0.25h
                || CanalTileKind(GridCell(o + float2(0.75, -0.5)), tile) > 0.25h;
        }

        // Distance (tiles) from a liquid point to the nearest bank edge of its own tile; 1 when no bank borders it.
        half CanalBankDistance(float2 positionXZ)
        {
            float tile = max(0.05, _TileSize);
            float2 grid = positionXZ / tile;
            float2 cell = GridCell(grid);
            float2 o = CellOrigin(cell);
            float2 f = grid - o;
            half d = 1.0h;
            if (CanalTileKind(cell + float2(-1.0, 0.0), tile) < 0.25h) d = min(d, (half)f.x);
            if (CanalTileKind(cell + float2(1.0, 0.0), tile) < 0.25h) d = min(d, (half)(1.0 - f.x));
            if (CanalTileKind(GridCell(float2(grid.x, o.y + 1.5)), tile) < 0.25h) d = min(d, (half)(1.0 - f.y));
            if (CanalTileKind(GridCell(float2(grid.x, o.y - 0.5)), tile) < 0.25h) d = min(d, (half)f.y);
            return d;
        }

        // Tiles travelled along viewH (XZ, normalized) from tile UV f to the edge of its tile.
        float TileExit(float2 f, float2 viewH)
        {
            float tx = viewH.x > 1e-4 ? (1.0 - f.x) / viewH.x : (viewH.x < -1e-4 ? f.x / -viewH.x : 1e4);
            float tz = viewH.y > 1e-4 ? (1.0 - f.y) / viewH.y : (viewH.y < -1e-4 ? f.y / -viewH.y : 1e4);
            return min(tx, tz);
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
            half soil;      // _GROUND_SOIL: the visible point is lawn soil, not stone
            half ice;       // _GROUND_ICE: frost at the shore (near zero) to clear ice (one)
            half liquid;    // _GROUND_CANALS: the visible point is canal liquid
            half canalWall; // _GROUND_CANALS: on a curb wall, 0 at the floor .. 1 at the liquid (its glow)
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
            half lawnCov = grassCoverage;
            #if defined(_GROUND_MOSAIC)
            {
                // Grass mosaic: the stones around the grass are mossy for a couple of tiles, more so the closer they
                // are, as on the mockup (the lawn itself is grass and needs no moss).
                float2 c = (cellOrigin + 0.5) * tile;
                float d1 = _MosaicMoss.z * tile;
                float d2 = _MosaicMoss.w * tile * 0.7071;
                half near1 = max(max(SampleCellMask(c + float2(d1, 0.0)).g, SampleCellMask(c - float2(d1, 0.0)).g),
                    max(SampleCellMask(c + float2(0.0, d1)).g, SampleCellMask(c - float2(0.0, d1)).g));
                half near2 = max(max(SampleCellMask(c + float2(d2, d2)).g, SampleCellMask(c - float2(d2, d2)).g),
                    max(SampleCellMask(c + float2(d2, -d2)).g, SampleCellMask(c + float2(-d2, d2)).g));
                lawnCov = max(lawnCov, max(near1 * _MosaicMoss.x, near2 * _MosaicMoss.y));
            }
            #endif
            lawnCov *= 1.0h - saturate(path * 1.5h);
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
            #if defined(_GROUND_CANALS)
            // Canal liquid and bridges carry no moss; curb stones keep only a few caps, so the bank reads as stone.
            if (CanalTileKind(cell, tile) > 0.25h) { mossAmount = 0.0h; isCushion = false; }
            else if (TouchesWater(cell, tile)) { mossAmount = min(mossAmount, _CanalCurbMoss); isCushion = false; }
            #endif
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
            bool isSoil;
            bool nearSoil;  // _GROUND_SOIL: a stone cell touching soil, its groove is filled with soil to soil level
            bool soilEdge;  // _GROUND_SOIL with _GROUND_MOSAIC: some voxels of this stone cell are grass
            bool isCanal;   // _GROUND_CANALS: liquid tile (also under bridge models)
            bool nearCanal; // _GROUND_CANALS: curb stone touching the liquid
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
            #if defined(_GROUND_SOIL)
            data.isCushion = false;
            data.isSoil = b.a > 0.75;
            bool partSoil = b.a > 0.25 && !data.isSoil;
            #if defined(_GROUND_MOSAIC)
            data.nearSoil = false;
            data.soilEdge = partSoil;
            #else
            data.nearSoil = partSoil;
            data.soilEdge = false;
            #endif
            #else
            data.isCushion = b.a > 0.5;
            data.isSoil = false;
            data.nearSoil = false;
            data.soilEdge = false;
            #endif
            #if defined(_GROUND_CANALS)
            half canal = LOAD_TEXTURE2D(_GroundCells2, texel).b;
            data.isCanal = canal > 0.66h;
            data.nearCanal = canal > 0.17h && canal <= 0.66h;
            #else
            data.isCanal = false;
            data.nearCanal = false;
            #endif
            return data;
        }

        #if defined(_GROUND_SOIL)
        // Grass mosaic (_SoilMosaic): the lawn amount at any point, worked out as EvaluateCellMoss does per tile, so the
        // grass edge can follow the lawn inside a tile.
        half MosaicLawnAt(float2 xz)
        {
            half lawnCov = SampleCellMask(xz).g * (1.0h - saturate(TilePath(xz) * 1.5h));
            return saturate((lawnCov - _LawnEdgeStart) / max(0.001h, _LawnEdgeEnd - _LawnEdgeStart));
        }

        // A voxel (world index id on the 1/8 tile grid) is grass when the lawn, read up to _MosaicEdgeWarp metres away
        // along a slow warp and raised or lowered by up to half _MosaicEdgeJitter per voxel, passes _MosaicStart. The
        // warp bends the edge by a distance whatever the slope of the lawn (on a steep one a change of the threshold
        // barely moves it); the steps of the edge are the voxels themselves.
        bool IsGrassVoxel(float2 id, float voxel)
        {
            float2 pc = (id + 0.5) * voxel;
            float2 w = pc / max(0.1, _MosaicEdgeScale);
            float2 warp = float2(ValueNoise(w + 63.1), ValueNoise(w + float2(17.9, 41.3))) * 2.0 - 1.0;
            return (float)MosaicLawnAt(pc + warp * _MosaicEdgeWarp) + (Hash12(id + 301.7) - 0.5) * _MosaicEdgeJitter
                > _MosaicStart;
        }
        #endif

        // Row y of the 8x8 cap mask as an integer byte (bit x = sub-voxel x). Rows -1 and 8 match no channel and read 0.
        uint MossMaskRow(float4 lo, float4 hi, float y)
        {
            float4 rows = y < 4.0 ? lo : hi;
            float r = y < 4.0 ? y : y - 4.0;
            return (uint)(dot(rows, float4(r == 0.0, r == 1.0, r == 2.0, r == 3.0)) * 255.0 + 0.5);
        }

        #if defined(_GROUND_SOIL) && defined(_GROUND_MOSAIC)
        // IsGrassVoxel of sub-voxel sub (0..7) of a tile, as BakeMoss baked it: one texel instead of two noises and a lawn
        // read per pixel.
        bool BakedGrassVoxel(float2 cell, float2 sub)
        {
            int2 texel = CellTexel(cell);
            uint row = MossMaskRow(LOAD_TEXTURE2D(_GroundGrassLo, texel), LOAD_TEXTURE2D(_GroundGrassHi, texel), sub.y);
            return ((row >> (uint)sub.x) & 1u) != 0u;
        }

        // Far from a lawn no voxel of a tile can be grass: the grass coverage (paths only lower the lawn) on a 4 x 4 grid
        // over the tile grown by the widest warp, raised by the widest jitter and a margin for a peak between the
        // samples, stays below the start. Canals and their curbs stay stone.
        bool MosaicMayHaveGrass(float2 cell, float tile)
        {
            #if defined(_GROUND_CANALS)
            if (CanalTileKind(cell, tile) > 0.25h || TouchesWater(cell, tile)) return false;
            #endif
            float2 o = CellOrigin(cell);
            float reach = _MosaicEdgeWarp * 1.42 + 0.1;
            half nearCov = 0.0h;
            [unroll] for (int j = 0; j < 4; j++)
            {
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float2 f = float2(i, j) / 3.0;
                    nearCov = max(nearCov, SampleCellMask((o + f) * tile + (f * 2.0 - 1.0) * reach).g);
                }
            }
            float near = saturate((nearCov - _LawnEdgeStart) / max(0.001h, _LawnEdgeEnd - _LawnEdgeStart));
            return near + 0.5 * _MosaicEdgeJitter + 0.25 >= _MosaicStart;
        }
        #endif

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

            // Soil lawn (_GROUND_SOIL): the whole cell is flat ground a step below the stone tops, so the stones
            // around a lawn show their walls and soil cells meet each other without a seam. A stone touching soil has
            // its groove filled with soil up to soil level: it stands out of the ground instead of being ringed by a
            // sunken channel.
            if (data.isSoil)
            {
                slope = 0.0;
                topHeight = -_SoilDepth * relief;
                stoneSize = 0.5;
                stoneRadius = 0.0;
                cellBottom = max(cellBottom, _SoilDepth * relief + 0.005);
            }
            else if (data.nearSoil)
            {
                cellBottom = min(cellBottom, _SoilDepth * relief);
            }

            #if defined(_GROUND_CANALS)
            // Canal (22.5a4): the liquid fills its tile a step below the floor. A curb stone along it is one block
            // over its whole tile (no groove ring) whose side goes down to the liquid.
            if (data.isCanal)
            {
                slope = 0.0;
                topHeight = -_CanalDepth * relief;
                stoneSize = 0.5;
                stoneRadius = 0.0;
                cellBottom = _CanalDepth * relief + 0.01;
            }
            else if (data.nearCanal)
            {
                slope *= 0.4;
                stoneSize = 0.5;
                stoneRadius = min(stoneRadius, 0.02);
                cellBottom = _CanalDepth * relief;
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
            // Grass mosaic (22.3g1): moss creeps from one or two sides, as on the mockup, rather than first ringing the
            // whole stone.
            #if defined(_GROUND_MOSAIC)
            float field = lerp(dLobe * 0.88, dEdge * 1.12, 0.22) + n;
            #else
            float field = lerp(dLobe * 0.88, dEdge * 1.12, 0.42) + n;
            #endif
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

        #if defined(_GROUND_RELIEF) || defined(_GROUND_GROOVES)
        // Enter the rounded footprint along the ray, starting at the first point below the stone top.
        bool EnterStoneFootprint(float2 origin, float2 travel, float2 inverseTravel, float top,
            float halfSize, float radius, out float hit)
        {
            hit = top;
            float2 near = (-sign(inverseTravel) * halfSize - origin) * inverseTravel;
            float2 far = (sign(inverseTravel) * halfSize - origin) * inverseTravel;
            float enter = max(0.0, max(near.x, near.y));
            float exit = min(1.0, min(far.x, far.y));
            if (enter > exit || exit < top) return false;

            hit = max(enter, top);
            float2 localPos = origin + travel * hit;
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

            return true;
        }
        #endif

        #if defined(_GROUND_RELIEF)
        bool HitStone(float2 origin, float2 travel, float2 inverseTravel, float startHeight, float heightRange,
            float topHeight, float2 slope, float tile, float halfSize, float radius, out float hit, out half wall)
        {
            float top = (startHeight - topHeight - dot(origin, slope) * tile)
                / max(1e-4, heightRange + dot(travel, slope) * tile);
            hit = top;
            wall = 0.0h;
            float2 outward;
            if (top >= 0.0 && top <= 1.0 && StoneEdge(origin + travel * top, halfSize, radius, outward) <= 0.0)
                return true;
            if (!EnterStoneFootprint(origin, travel, inverseTravel, top, halfSize, radius, hit)) return false;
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
            #if defined(_GROUND_CANALS)
            bottom = max(_GrooveDepth, _CanalDepth + 0.02) * max(0.35, surface.relief);
            #endif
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
                    surface.groove = GrooveFromWall(wall, cellBottom);
                    surface.soil = data.isSoil ? 1.0h : 0.0h;
                    // A ray grazing the border of two soil cells enters the next one a hair below its top: that is
                    // no wall, or every soil border would draw a dotted line.
                    if (data.isSoil && wall * (_GrooveDepth * 0.5) < 0.006) surface.groove = 0.0h;
                    // The side of a stone standing out of the soil reads as stone in shade, not as a dark groove.
                    if (data.nearSoil) surface.groove *= _SoilWallShade;
                    surface.liquid = data.isCanal ? 1.0h : 0.0h;
                    // Liquid has no walls: a ray grazing two liquid tiles only meets their shared level.
                    if (data.isCanal) surface.groove = 0.0h;
                    if (data.nearCanal)
                    {
                        surface.groove *= _CanalWallShade;
                        surface.canalWall = (half)saturate((hit * heightRange - startHeight) / max(1e-3, _CanalDepth * surface.relief));
                    }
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
                    surface.groove = data.nearSoil ? 0.0h : 1.0h;
                    surface.soil = data.nearSoil ? 1.0h : 0.0h;
                    surface.liquid = 0.0h;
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
            surface.soil = 0.0h;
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
            #if defined(_GROUND_ICE)
            float2 lakeUV = (positionWS.xz - _FrozenLakeRect.xy) * _FrozenLakeRect.zw;
            [branch] if (_FrozenLakeRect.z > 0.0 && all(lakeUV >= 0.0) && all(lakeUV < 1.0))
                surface.ice = SAMPLE_TEXTURE2D_LOD(_FrozenLakes, sampler_FrozenLakes, lakeUV, 0).r;
            if (surface.ice > 0.0h)
            {
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                return;
            }
            #endif
            CellData cellData = LoadCell(surface.cell);
            surface.path = cellData.path;
            surface.normalWS = half3(0.0h, 1.0h, 0.0h);
            float wMax = max(surface.pixelWidth.x, surface.pixelWidth.y);
            float screenFade = 1.0 - smoothstep(0.035, 0.16, wMax);
            surface.relief = screenFade * distanceFade;
            float maxSlope = tan(radians(_TopTilt)) * surface.relief;
            half detailLod = saturate(1.6h - (half)(wMax * 8.0) * 1.6h);
            surface.capLod = saturate(1.35h - (half)(wMax * 14.0));

            #if defined(_GROUND_SOIL) && defined(_GROUND_MOSAIC)
            // Grass mosaic: the grass lies on the floor plane, so a grass voxel hides the stone and groove below it and
            // needs no relief trace.
            if (cellData.isSoil || (cellData.soilEdge && BakedGrassVoxel(surface.cell, floor(grid * 8.0) - cellOrigin * 8.0)))
            {
                surface.occCell = cellData.occCell;
                surface.grassCoverage = cellData.grassCoverage;
                surface.mossAmount = cellData.mossAmount;
                surface.soil = 1.0h;
                return;
            }
            #endif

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
            surface.soil = cellData.isSoil ? 1.0h : 0.0h;
            surface.liquid = cellData.isCanal ? 1.0h : 0.0h;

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

            #if defined(_GROUND_GROOVES) && defined(_GROUND_CANALS)
            // Grooves without parallax over a canal: the curb beyond the tile edge along the view shows its side down to
            // the liquid, like the groove walls below; the rest is the liquid.
            if (cellData.isCanal)
            {
                float2 viewH = -toView.xz * rsqrt(max(dot(toView.xz, toView.xz), 1e-6));
                float travelPerDepth = length(toView.xz) / max(toView.y, 0.01);
                float exitT = TileExit(f, viewH);
                float2 past = grid + viewH * (exitT + 1e-3);
                CellData beyond = LoadCell(GridCell(past));
                if (beyond.isCanal)
                {
                    // Near a tile corner the view passes into the next canal tile first: the curb may stand one edge
                    // further (without this the far wall shows a lime notch at every tile corner).
                    exitT += 1e-3 + TileExit(past - CellOrigin(GridCell(past)), viewH);
                    beyond = LoadCell(GridCell(grid + viewH * (exitT + 1e-3)));
                }
                float wallDepth = exitT * tile / max(1e-3, travelPerDepth);
                float canalBottom = _CanalDepth * surface.relief;
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                if (!beyond.isCanal && wallDepth < canalBottom)
                {
                    surface.liquid = 0.0h;
                    surface.groove = GrooveFromWallDepth(wallDepth, canalBottom) * _CanalWallShade;
                    surface.canalWall = (half)saturate(wallDepth / max(1e-3, canalBottom));
                    surface.normalWS = normalize(half3(-viewH.x, 0.15h, -viewH.y));
                    surface.positionWS.y -= wallDepth;
                    return;
                }
                surface.positionWS.y -= canalBottom;
                return;
            }
            #endif

            #if defined(_GROUND_GROOVES)
            // Keep the tops fixed on the floor plane. Inside the groove, check the actual rounded footprints
            // along the view. Mirroring the current edge creates wedges at corners and staggered row joints.
            if (surface.relief >= 0.01h && _GrooveWidth >= 0.001 && edge < 0.0)
            {
                float2 travel = -toView.xz * (cellBottom / (tile * max(toView.y, 0.01)));
                float2 invTravel = (step(0.0, travel) * 2.0 - 1.0) / max(abs(travel), 1e-5);
                float2 stoneOrigin = cellOrigin;
                float hit;
                bool wall = EnterStoneFootprint(f - 0.5, travel, invTravel, 0.0, halfSize, radius, hit);
                if (!wall && any(GridCell(grid + travel) != surface.cell))
                {
                    float exitT = TileExit(f, travel);
                    float2 nextCell = GridCell(grid + travel * exitT + sign(travel) * 1e-4);
                    CellData nextStone = LoadCell(nextCell);
                    if (!nextStone.isSoil && !nextStone.isCanal)
                    {
                        float2 nextSlope;
                        float nextHeight, nextBottom;
                        EvaluateCellStone(nextStone, surface.relief, maxSlope, nextSlope, nextHeight,
                            halfSize, radius, nextBottom);
                        stoneOrigin = CellOrigin(nextCell);
                        wall = EnterStoneFootprint(grid - stoneOrigin - 0.5, travel, invTravel, exitT,
                            halfSize, radius, hit);
                    }
                }
                surface.groove = 1.0h;
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                #if defined(_GROUND_SOIL)
                if (cellData.nearSoil)
                {
                    surface.groove = 0.0h;
                    surface.soil = 1.0h;
                }
                #endif
                if (wall)
                {
                    StoneEdge(grid + travel * hit - stoneOrigin - 0.5, halfSize, radius, outward);
                    surface.groove = GrooveFromWallDepth(hit * cellBottom, cellBottom)
                        * (cellData.nearSoil ? _SoilWallShade : 1.0h);
                    surface.soil = 0.0h;
                    surface.normalWS = normalize(half3(outward.x, 0.15h, outward.y));
                }
                surface.positionWS.y -= (wall ? hit : 1.0) * cellBottom;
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

            // Canal liquid: flat, its look is colour and glow only.
            if (surface.liquid > 0.5h)
            {
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                return;
            }

            // Soil lawn: flat, no bevel, caps or pebbles (its blotches are colour only, see SoilAlbedo).
            if (surface.soil > 0.5h)
            {
                surface.normalWS = half3(0.0h, 1.0h, 0.0h);
                return;
            }

            half bevel = (1.0h - smoothstep(0.0, _BevelWidth, edge)) * _BevelNormal;
            bevel *= saturate(1.0h - (half)(wMax / max(1e-3, _BevelWidth))) * lerp(1.0h, 0.4h, surface.path);

            float2 sub = clamp(floor(f * 8.0), 0.0, 7.0);
            bool hitCushion = surface.isCushion > 0.5h;
            bool inCap = false;
            // The cap bit and its four neighbours come out of the mask right after the fetch, so the two texels die at
            // once instead of staying alive (8 values) through the bevel code below.
            bool bitR = false, bitL = false, bitU = false, bitD = false;
            if (surface.mossAmount > 0.04h)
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
            if (surface.mossAmount > 0.04h && !hitCushion && surface.capLod > 0.02h)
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

        #if defined(_GROUND_SOIL)
        half GrassSpeck(float2 xz, float grain, float pixel)
        {
            // A grain cell is 1/16 of a tile. A pattern is 32 cells (two metres) square, drawn into some 40-cell
            // (2.5 m) groups, so between the clumps the grass stays plain.
            float2 cells = xz / grain;
            float2 id = floor(cells);
            float2 group = floor(id / 40.0);
            if (Hash12(group + 7.3) >= _SoilSpeckGroups) return 0.0h;
            uint bits = (uint)(Hash12(group + 51.9) * 4096.0);
            int2 local = (int2)(id - group * 40.0) - int2((int)(bits & 7u), (int)((bits >> 3u) & 7u));
            if (any(local < 0) || any(local >= 32)) return 0.0h;

            // Each mask is a clump of curled sprigs or a small patch of 2-3 clumps (grass_speck_clusters.py); flip
            // and transpose vary its orientation.
            // f follows the cell through the same flips, for the XL grains that span two cells of the pattern.
            float2 f = frac(cells);
            if ((bits & 64u) != 0u) { local = local.yx; f = f.yx; }
            if ((bits & 128u) != 0u) { local.x = 31 - local.x; f.x = 1.0 - f.x; }
            if ((bits & 256u) != 0u) { local.y = 31 - local.y; f.y = 1.0 - f.y; }
            local.y += (int)(Hash12(group + 32.17) * 32.0) * 32;
            half mark = (half)LOAD_TEXTURE2D(_SoilSpeckMask, local).r;
            if (mark <= 0.0h) return 0.0h;

            // The texel is the grain size (author 14.12.2026: grains of different sizes), all of one brightness, each
            // grain with a gap to its neighbours and an edge smoothed over one pixel.
            float scale = grain / max(pixel, 1e-4);
            if (mark < 0.25h)
            {
                // XL: one square of 1.6 cells (10 cm) over a 2 x 2 block aligned to even cells of the pattern.
                float2 q = abs((float2(local & 1) + f) * 0.5 - 0.5);
                return (half)saturate((0.4 - max(q.x, q.y)) * 2.0 * scale + 0.5);
            }
            // A square of 0.46, 0.67 or 0.9 of the cell. A smaller grain shifts inside its cell by a hash, so the
            // grains do not line up in a lattice.
            float extent = 0.1 + 0.35 * (float)mark;
            float2 jitter = (float2(Hash12(id + 3.7), Hash12(id + 9.1)) - 0.5) * (0.92 - 2.0 * extent);
            float2 d = abs(frac(cells) - 0.5 - jitter);
            return (half)saturate((extent - max(d.x, d.y)) * scale + 0.5);
        }

        half3 PebbledSoil(float2 id, half detail)
        {
            // A single mark per 7 by 7 cells: one pebble per 0.77 square metres on unbroken soil.
            float2 block = floor(id / 7.0);
            uint2 local = (uint2)(id - block * 7.0);
            uint pick = (uint)(Hash12(block + 143.7) * 98.0);
            half3 pebble = pick < 49u ? _SoilPebbleDark.rgb : _SoilPebbleLight.rgb;
            return lerp(_GroundPatch.rgb, pebble, local.x + local.y * 7u == pick % 49u ? detail : 0.0h);
        }

        // Grass and bare soil each have one base colour. The small marks fade at a distance and also go through
        // the world-space surface bake.
        half3 SoilAlbedo(GroundSurface surface)
        {
            float voxel = max(0.05, _TileSize) * 0.125;
            float2 id = floor(surface.positionWS.xz / voxel);
            float2 pc = (id + 0.5) * voxel;
            half detail = saturate(1.6h - (half)(max(surface.pixelWidth.x, surface.pixelWidth.y) * 8.0) * 1.6h);
            half nearProp = saturate((1.0h - surface.occCell) * 3.0h);
            float mud = ValueNoise(pc / max(0.5, _MudScale) + 19.1) * 0.75
                + ValueNoise(pc / max(0.2, _MudScale * 0.3) + 4.4) * 0.25 + nearProp * 0.3;
            bool grass = mud <= 1.0 - _MudAmount * 0.55;
            // Grass specks are half a soil voxel (6 cm) and fade once a grain gets smaller than a pixel.
            float grain = voxel * 0.5;
            float pixel = max(surface.pixelWidth.x, surface.pixelWidth.y);
            half grainDetail = saturate(2.0h - (half)(pixel / grain));
            half3 col = grass
                ? lerp(_GroundLawn.rgb, _SoilGrassSpeck.rgb, grainDetail > 0.0h ? GrassSpeck(surface.positionWS.xz, grain, pixel) * grainDetail : 0.0h)
                : PebbledSoil(id, detail);
            return col * GroundOcclusion(surface.positionWS.xz);
        }

        #if defined(_GROUND_ICE)
        half3 SnowAlbedo(GroundSurface surface)
        {
            float2 xz = surface.positionWS.xz;
            float pixel = max(surface.pixelWidth.x, surface.pixelWidth.y) * max(0.05, _TileSize);
            half drift = smoothstep(0.24h, 0.80h, ValueNoise(xz / max(0.5, _MudScale) + 19.1));
            half3 snow = lerp(_GroundPatch.rgb, _GroundLawn.rgb, drift);
            float grain = max(0.05, _TileSize) * 0.0625;
            half grainFade = saturate(2.0h - (half)(pixel / grain));
            if (grainFade > 0.0h)
                snow = lerp(snow, _SoilGrassSpeck.rgb, GrassSpeck(xz, grain, pixel) * grainFade * 0.64h);
            return snow * GroundOcclusion(xz);
        }

        half3 FrozenLakeAlbedo(GroundSurface surface)
        {
            float scale = max(0.2, _IcePlateScale);
            float2 xz = surface.positionWS.xz;
            float pixel = max(surface.pixelWidth.x, surface.pixelWidth.y) * max(0.05, _TileSize);
            // A light warp keeps the slabs polygonal but bends their edges a little, like real fractures.
            float2 warp = float2(ValueNoise(xz * 2.2 + 3.7), ValueNoise(xz * 2.2 - 11.3)) - 0.5;
            float2 q = xz + warp * (0.035 * scale);
            // A rotated, jittered Voronoi field gives slabs of unequal size. The two nearest sites give the distance
            // to their shared edge. No arrays or dynamic indexing (S10 shader rules).
            float2 pv = float2(dot(q, float2(0.8944, 0.4472)), dot(q, float2(-0.4472, 0.8944))) / scale;
            float2 cell = floor(pv);
            float2 local = frac(pv);
            float nearest = 8.0, second = 8.0;
            float2 firstSite = 0.0, secondSite = 0.0, firstId = 0.0, secondId = 0.0;
            [unroll] for (int y = -1; y <= 1; y++)
            [unroll] for (int x = -1; x <= 1; x++)
            {
                float2 offset = float2(x, y);
                float2 id = cell + offset;
                float2 site = offset + 0.5 + (float2(Hash12(id + 21.0), Hash12(id - 9.0)) - 0.5) * 0.92;
                float2 delta = site - local;
                float d = dot(delta, delta);
                if (d < nearest)
                {
                    second = nearest;
                    secondSite = firstSite;
                    secondId = firstId;
                    nearest = d;
                    firstSite = site;
                    firstId = id;
                }
                else if (d < second)
                {
                    second = d;
                    secondSite = site;
                    secondId = id;
                }
            }
            float2 across = secondSite - firstSite;
            float edge = (second - nearest) * 0.5 * scale / max(0.1, length(across)); // metres to the shared edge
            half cloud = ValueNoise(xz * 0.45 + 31.0);

            // Each slab has its own shade of blue and is lighter towards one side, like a tilted plate.
            float2 inPlate = (local - firstSite) * scale;
            half tilt = saturate(0.5h + (half)dot(inPlate, float2(0.55, 0.83)) * 0.30h);
            half tone = saturate((half)Hash12(firstId + 36.9) * 0.70h + cloud * 0.35h - 0.12h + (tilt - 0.5h) * 0.40h);
            half3 ice = lerp(_IceShade.rgb, _IceTop.rgb, tone);

            // Not every edge is a crack: some neighbours merge into one larger irregular plate, and cracks break up
            // along their length.
            half isCrack = step(_IceMerge, (half)Hash12(firstId + secondId + 5.1))
                         * smoothstep(0.16h, 0.30h, (half)ValueNoise(xz * 0.9 - 4.0));
            float width = max(0.005, _IceCrackWidth) * lerp(0.45, 1.35, ValueNoise(xz * 1.3 + 7.0));
            half crackFade = 1.0h - smoothstep(width, width * 5.0, pixel);
            half crack = (1.0h - smoothstep(max(0.0, width - pixel * 0.5), width + pixel * 0.6, edge)) * isCrack;
            // The slab on the far side from the light sits lower: a thin shadow along its edge gives the crack depth,
            // and frost brightens the near side.
            half lowSide = step(0.0, dot(across, float2(0.55, 0.83)));
            half lip = (1.0h - smoothstep(width, width * 4.0 + pixel, edge)) * isCrack * crackFade;
            ice *= 1.0h - lip * lowSide * 0.30h;
            ice = lerp(ice, _IceCrack.rgb, lip * (1.0h - lowSide) * 0.25h);

            // A short hairline fracture through some slabs, thinner and fainter than the cracks.
            float angle = Hash12(firstId - 41.0) * 3.14159;
            float2 dir = float2(cos(angle), sin(angle));
            float hairWidth = width * 0.5;
            float hairLength = scale * lerp(0.30, 0.60, Hash12(firstId + 3.3));
            half hair = (1.0h - smoothstep(max(0.0, hairWidth - pixel * 0.5), hairWidth + pixel * 0.6,
                                           abs(dot(inPlate, float2(-dir.y, dir.x)))))
                      * (1.0h - smoothstep(hairLength * 0.55, hairLength, abs(dot(inPlate, dir))))
                      * step(1.0h - _IceHairline, (half)Hash12(firstId + 77.3))
                      * (1.0h - smoothstep(hairWidth, hairWidth * 5.0, pixel)) * 0.65h;

            // Wind-blown snow dust in a few patches and frost along the shore.
            half dust = smoothstep(0.62h, 0.88h, (half)ValueNoise(xz * 0.28 + 57.0)) * 0.40h;
            half frost = max(max(crack * crackFade * 0.92h, hair), max(dust, (1.0h - surface.ice) * 0.60h));
            ice = lerp(ice, _IceCrack.rgb, frost);
            return ice * GroundOcclusion(xz);
        }
        #endif

        // Grass mosaic lawn (_SoilMosaic, 22.3g1): one flat tone per 1/8 tile voxel out of five, sorted dark to light
        // so that neighbours, which share a slow noise, form small clusters of close tones. The shares hold whatever
        // the clustering. A voxel smaller than two pixels fades to the mean of the tones.
        // id: the voxel's index (any grid, it only seeds the hash); pc: its centre for the slow cluster noise.
        half3 MosaicMean()
        {
            half3 shares = _MosaicShares.xyz;
            half dark = saturate(1.0h - shares.x - shares.y - shares.z);
            return dark * lerp(_MosaicDark.rgb, _MosaicDarkCool.rgb, _MosaicCoolShare)
                + shares.z * _MosaicMid.rgb + shares.y * _MosaicMidLight.rgb + shares.x * _MosaicLight.rgb;
        }

        half3 MosaicTone(float2 id, float2 pc, float2 pixelWidth)
        {
            float c = _MosaicCluster;
            float n = saturate(0.5 + (ValueNoise(pc / max(0.05, _MosaicClusterScale) + 37.3) - 0.5) * 1.5);
            float t = lerp(Hash12(id + 17.9), n, c);
            // The CDF of (1 - c) u + c n, both taken as uniform: q is uniform again.
            float a = max(1.0 - c, c);
            float b = max(1e-3, min(1.0 - c, c));
            float q = t < b ? t * t / (2.0 * a * b)
                : (t <= a ? (t - 0.5 * b) / a : 1.0 - (1.0 - t) * (1.0 - t) / (2.0 * a * b));

            half3 shares = _MosaicShares.xyz;
            half dark = saturate(1.0h - shares.x - shares.y - shares.z);
            half3 darkCol = lerp(_MosaicDark.rgb, _MosaicDarkCool.rgb, Hash12(id + 5.7) < _MosaicCoolShare ? 1.0h : 0.0h);
            half3 col = q < dark ? darkCol
                : (q < dark + shares.z ? _MosaicMid.rgb : (q < 1.0 - shares.x ? _MosaicMidLight.rgb : _MosaicLight.rgb));
            half3 mean = MosaicMean();
            half detail = saturate(2.0h - (half)(max(pixelWidth.x, pixelWidth.y) * 16.0));
            return lerp(mean, col, detail);
        }

        half3 MosaicAlbedo(GroundSurface surface)
        {
            float voxel = max(0.05, _TileSize) * 0.125;
            float2 id = floor(surface.positionWS.xz / voxel);
            return MosaicTone(id, (id + 0.5) * voxel, surface.pixelWidth) * GroundOcclusion(surface.positionWS.xz);
        }

        half RootInk(float2 worldXZ)
        {
            // Each one-metre cell points to a 24-texel interior with a one-texel gutter on either side.
            float2 grid = worldXZ + _GroundRootLayout.x;
            if (_GroundRootLayout.y <= 0.0 || any(grid < 0.0) || any(grid >= _GroundRootLayout.y))
                return 0.0h;
            float2 page = round(LOAD_TEXTURE2D(_GroundRootCells, (int2)grid).rg * 255.0);
            if (page.x < 1.0) return 0.0h;
            float2 atlasUV = ((page - float2(1.0, 0.0)) * 26.0 + 1.0 + frac(grid) * 24.0)
                * _GroundRootLayout.zw;
            return SAMPLE_TEXTURE2D_LOD(_GroundRootAtlas, sampler_GroundRootAtlas, atlasUV, 0).r;
        }

        // Coverage of the box lo..hi at p, its edge smoothed over aa (box units per pixel).
        half BoxCover(float2 p, float2 lo, float2 hi, float aa)
        {
            float2 d = max(lo - p, p - hi);
            return (half)saturate(0.5 - max(d.x, d.y) / aa);
        }

        // A bone in an 8 x 8 grid of 3 cm units: a shaft with a knob at each end, along x or z (h.y).
        half BonePiece(float2 p, float4 h, float len, float aa)
        {
            if (h.y < 0.5) p = p.yx;
            float x0 = floor(h.z * (9.0 - len));
            float yc = 2.0 + floor(h.w * 4.99);
            half shaft = BoxCover(p, float2(x0 + 0.5, yc - 0.6), float2(x0 + len - 0.5, yc + 0.6), aa);
            half knobs = max(BoxCover(p, float2(x0, yc - 1.3), float2(x0 + 1.6, yc + 1.3), aa),
                BoxCover(p, float2(x0 + len - 1.6, yc - 1.3), float2(x0 + len, yc + 1.3), aa));
            return max(shaft, knobs);
        }

        // A small stone block in the same grid; its south face (toward the camera) is a darker band.
        half StonePiece(float2 p, float4 h, float aa, out half side)
        {
            float2 size = 3.0 + floor(h.xy * 2.99);
            float2 lo = float2(0.25 + floor(h.z * (7.5 - size.x)), 0.75 + floor(h.w * (7.0 - size.y)));
            side = p.y < lo.y + 0.9 ? 0.55h : 1.0h;
            return BoxCover(p, lo, lo + size, aa);
        }

        // A painted bone or rubble cell (ink 1-4) is drawn as small pieces placed at random inside the cell, one bone
        // or 1-2 stones, so a cluster of cells reads as scattered debris and not as big squares (author 14.12.2026).
        // rgb = colour, a = coverage; shadow = a short shadow on the ground to the south.
        half4 DebrisPieces(float2 uv, half ink, float pixel, out half shadow)
        {
            float2 texel = uv * _GroundDetailCells;
            float2 cell = floor(texel);
            float2 p = frac(texel) * 8.0;
            float aa = max(pixel * _GroundDetailCells * _GroundDetailRect.z * 8.0, 0.05);
            float2 drop = p + float2(0.0, 0.6);
            half4 piece = 0.0h;
            shadow = 0.0h;
            [branch] if (ink <= 2.0h)
            {
                float4 h = float4(Hash12(cell + 3.1), Hash12(cell + 17.9), Hash12(cell + 41.3), Hash12(cell + 66.7));
                float len = ink <= 1.0h ? 5.0 : 7.0;
                // Not every bone cell keeps a bone, so a cluster does not read as a pattern.
                half keep = h.x < 0.4 ? 0.0h : 1.0h;
                half bone = BonePiece(p, h, len, aa) * keep;
                shadow = BonePiece(drop, h, len, aa) * keep * (1.0h - bone);
                piece = half4(_SoilBone.rgb * (0.75h + 0.3h * (half)h.x), bone);
            }
            else
            {
                float4 a = float4(Hash12(cell + 5.3), Hash12(cell + 23.1), Hash12(cell + 47.9), Hash12(cell + 71.5));
                float4 b = float4(Hash12(cell + 91.7), Hash12(cell + 13.3), Hash12(cell + 37.1), Hash12(cell + 59.9));
                // Ink 4 keeps two stones, ink 3 one.
                half second = ink >= 4.0h ? 1.0h : 0.0h;
                half sideA = 1.0h, sideB = 1.0h, unused = 1.0h;
                half stoneA = StonePiece(p, a, aa, sideA);
                half stoneB = StonePiece(p, b, aa, sideB) * second;
                half cover = max(stoneA, stoneB);
                half shadowA = StonePiece(drop, a, aa, unused);
                half shadowB = StonePiece(drop, b, aa, unused) * second;
                shadow = max(shadowA, shadowB) * (1.0h - cover);
                // Small stones need more contrast than the old flat squares: lighter tops, a dark south face.
                half tone = stoneB > stoneA ? (1.0h + 0.35h * (half)b.x) * sideB : (1.0h + 0.35h * (half)a.x) * sideA;
                piece = half4(_SoilRubble.rgb * tone, cover);
            }
            return piece;
        }

        // Glow around a prop (mushrooms, crystals, a brazier), filtered between the 25 cm cells by hand. WebGL samples a
        // texture with its own filter whatever sampler the shader names, and the map is point-filtered, so the halo
        // showed its cells on the tablet (author 14.12.2026). Ink 9-131 is the main colour, 132-254 the second
        // (GroundHaloInk); 8 or less holds no glow. x = main glow, y = second.
        half2 GroundHalo(float2 uv)
        {
            float2 t = uv * _GroundDetailCells - 0.5;
            float2 base = floor(t);
            float2 f = t - base;
            int2 last = (int2)(_GroundDetailCells - 1.0);
            int2 c0 = clamp((int2)base, 0, last);
            int2 c1 = clamp((int2)base + 1, 0, last);
            half4 ink = half4(LOAD_TEXTURE2D(_GroundDetails, c0).r, LOAD_TEXTURE2D(_GroundDetails, int2(c1.x, c0.y)).r,
                LOAD_TEXTURE2D(_GroundDetails, int2(c0.x, c1.y)).r, LOAD_TEXTURE2D(_GroundDetails, c1).r);
            ink *= 255.0h;
            half4 second = step(131.5h, ink);
            half4 mainGlow = (1.0h - second) * saturate((ink - 8.0h) / 123.0h);
            half4 secondGlow = second * saturate((ink - 131.0h) / 123.0h);
            half2 a = lerp(half2(mainGlow.x, secondGlow.x), half2(mainGlow.y, secondGlow.y), (half)f.x);
            half2 b = lerp(half2(mainGlow.z, secondGlow.z), half2(mainGlow.w, secondGlow.w), (half)f.x);
            return lerp(a, b, (half)f.y);
        }

        half3 PaintGroundDetails(GroundSurface surface, half3 albedo)
        {
            float2 uv = (surface.positionWS.xz - _GroundDetailRect.xy) * _GroundDetailRect.zw;
            if (_GroundDetailRect.z > 0.0 && surface.canalWall == 0.0h && all(uv >= 0.0) && all(uv < 1.0))
            {
                half ink = round(SAMPLE_TEXTURE2D_LOD(_GroundDetails, sampler_GroundDetails, uv, 0).r * 255.0h);
                if (ink > 0.0h && ink <= 4.0h)
                {
                    float pixel = max(surface.pixelWidth.x, surface.pixelWidth.y);
                    half fade = saturate(1.5h - (half)(pixel * 6.0));
                    half shadow;
                    half4 piece = DebrisPieces(uv, ink, pixel, shadow);
                    albedo *= 1.0h - shadow * fade * 0.35h;
                    albedo = lerp(albedo, piece.rgb * GroundOcclusion(surface.positionWS.xz), piece.a * fade);
                }
                else
                {
                    // Roots and sticks as a low relief: the edge facing the main light is lit, the far edge is
                    // darker and a short shadow falls on the ground beside it.
                    float2 xz = surface.positionWS.xz;
                    float2 toLight = _MainLightPosition.xz;
                    toLight = dot(toLight, toLight) > 1e-4 ? normalize(toLight) : float2(0.6, -0.8);
                    float2 step = toLight * 0.06;
                    half roots = RootInk(xz);
                    half towardLight = RootInk(xz + step);
                    half awayFromLight = RootInk(xz - step);
                    half lit = saturate(roots - towardLight);
                    half far = saturate(roots - awayFromLight);
                    albedo *= 1.0h - saturate(towardLight - roots) * 0.5h;
                    half3 rootCol = _SoilRoot.rgb * (1.0h - far * 0.35h) + _SoilRootLight.rgb * lit;
                    // Roots lie on top of the soil, so the prop's ground shade darkens them only half as much.
                    albedo = lerp(albedo, rootCol * lerp(1.0h, GroundOcclusion(xz), 0.5h), roots);
                    if (ink > 8.0h)
                    {
                        half2 halo = GroundHalo(uv);
                        albedo += (_MushroomHalo.rgb * halo.x + _MushroomHaloAlt.rgb * halo.y) * _HaloPaint;
                    }
                }
            }
            return albedo;
        }

        // 22.3g3: the halos as light on the ground (the forest's braziers, mushrooms and crystals), multiplied by the
        // ground colour in the lit pass, so a brazier without a free light slot still lights its feet. Read here and
        // not baked: the baked surface keeps only the colour. One load per pixel outside the halos.
        half3 GroundHaloLight(float3 positionWS)
        {
            half3 light = half3(0.0h, 0.0h, 0.0h);
            float2 uv = (positionWS.xz - _GroundDetailRect.xy) * _GroundDetailRect.zw;
            [branch] if (_HaloLight > 0.0h && _GroundDetailRect.z > 0.0 && all(uv >= 0.0) && all(uv < 1.0))
            {
                half ink = round(SAMPLE_TEXTURE2D_LOD(_GroundDetails, sampler_GroundDetails, uv, 0).r * 255.0h);
                [branch] if (ink > 8.0h)
                {
                    half2 halo = GroundHalo(uv);
                    light = (_MushroomHalo.rgb * halo.x + _MushroomHaloAlt.rgb * halo.y) * _HaloLight;
                }
            }
            return light;
        }
        #endif

        half3 StoneAlbedo(GroundSurface surface)
        {
            // Fallback palette until a lighting preset has set the globals (alpha 0 = unset).
            half3 baseCol = _GroundBase.a > 0.5h ? _GroundBase.rgb : half3(0.13h, 0.27h, 0.07h);
            half3 lightCol = _GroundLight.a > 0.5h ? _GroundLight.rgb : half3(0.19h, 0.35h, 0.09h);
            half3 darkCol = _GroundDark.a > 0.5h ? _GroundDark.rgb : half3(0.08h, 0.19h, 0.05h);
            half3 patchCol = _GroundPatch.a > 0.5h ? _GroundPatch.rgb : half3(0.06h, 0.15h, 0.05h);
            half3 pathCol = _GroundPath.a > 0.5h ? _GroundPath.rgb : half3(0.30h, 0.21h, 0.10h);
            half3 mossCol = _GroundMoss.a > 0.5h ? _GroundMoss.rgb : half3(0.06h, 0.09h, 0.025h);

            float2 cell = surface.cell;
            float2 xz = surface.positionWS.xz;

            half4 cells2 = LOAD_TEXTURE2D(_GroundCells2, CellTexel(cell));
            half2 patchLarge = cells2.rg;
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

            half3 farMossCol = mossCol;
            #if defined(_GROUND_ICE)
            // Part of the pavement caps are snow instead of frost moss (author 15.12.2026): one hash per tile.
            half snowCap = step((half)Hash12(cell + 47.1), _IceSnowCapShare);
            capColor = lerp(capColor, _GroundLawn.rgb * lerp(0.94h, 1.04h, surface.mossTone), snowCap);
            farMossCol = lerp(farMossCol, _GroundLawn.rgb, snowCap);
            #endif
            #if defined(_GROUND_SOIL) && defined(_GROUND_MOSAIC) && !defined(_GROUND_ICE)
            // Grass mosaic: the moss close to the grass takes the grass tones voxel by voxel and turns into the moss
            // colour a couple of tiles out, so the lawn fades into the moss instead of ending at a light olive cap
            // (author 14.12.2026). Closeness is baked per tile (BakeCells, cells2.a).
            [branch] if (surface.mossAmount > 0.04h)
            {
                half toGrass = saturate((cells2.a - _MosaicMossBlend.y) / max(0.01h, _MosaicMossBlend.x - _MosaicMossBlend.y));
                float2 sub = clamp(floor(f * 8.0), 0.0, 7.0);
                half3 grassTone = MosaicTone(cell * 8.0 + sub, xz, w);
                capColor = lerp(capColor, grassTone * lerp(0.94h, 1.06h, surface.mossTone), toGrass);
                // A tone at a pixel width of a tile is the mean of the tones (MosaicTone fades its detail to it).
                farMossCol = lerp(mossCol, MosaicMean(), toGrass);
            }
            #endif
            half3 farTileCol = lerp(col, farMossCol * lerp(0.88h, 1.10h, shade),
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
                // The side of a canal curb is bare dark stone: no moss grows on it.
                half grooveMoss = surface.canalWall > 0.0h
                    ? 0.0h : GrooveMossAmount(xz, cell, surface.grassCoverage, nearProp, surface.mossAmount, path);
                col = GrooveColour(col, groove, grooveMoss, patchCol, mossCol);
            }
            #endif
            #if defined(_GROUND_CANALS)
            // Canal walls go deeper than grooves and stay in the dark, above the glow of the liquid.
            col *= surface.canalWall > 0.0h ? 1.0h - _CanalWallShade * 0.6h * groove : 1.0h;
            #endif

            // Tile seams fade out at distance / grazing angles.
            float2 seam = min(f, 1.0 - f) / w;
            half seamMask = 1.0h - saturate(min(seam.x, seam.y) - 0.5h);
            half seamFade = saturate(1.0h - max(w.x, w.y) * 6.0h);
            col *= 1.0h - _EdgeDarken * seamMask * seamFade * (1.0h - surface.isCushion * 0.65h);

            return col * GroundOcclusion(xz);
        }

        #if defined(_GROUND_CANALS)
        // Glowing poison, after the author's mockup: a bright even glow with two close tones of slow swirls on the 1/8-tile
        // voxel grid, sparse light specks in voxel pairs that come and go, a brighter rim where the liquid meets its bank
        // and a few voxels flashing as bubbles.
        half3 CanalEmission(float3 positionWS)
        {
            float voxel = max(0.05, _TileSize) * 0.125;
            float2 voxelId = floor(positionWS.xz / voxel);
            float2 pc = (voxelId + 0.5) * voxel;
            float t = _Time.y * _CanalFlow;
            float scale = max(0.2, _CanalSwirlScale);
            float n = ValueNoise(pc / scale + float2(t, t * 0.6)) * 0.6
                    + ValueNoise(pc / (scale * 0.43) - float2(t * 0.7, t * 1.1) + 9.1) * 0.4;
            half glow = n > 0.56 ? 1.0h : _CanalGlowMin;
            // Hash12, not Hash21: the interleaved-gradient hash picks voxels along diagonal lines.
            float2 speckId = floor(voxelId * 0.5);
            glow += Hash12(speckId + floor(_Time.y * 0.35 + Hash12(speckId + 5.1) * 9.0) * 7.3) < _CanalSpecks ? 0.3h : 0.0h;
            half bank = floor(CanalBankDistance(positionWS.xz) * 8.0) / 8.0;
            glow += bank < 0.1h ? _CanalRim : (bank < 0.2h ? _CanalRim * 0.4h : 0.0h);
            glow += Hash12(voxelId + floor(_Time.y * 1.7 + Hash12(voxelId + 3.7) * 7.0) * 13.1) < _CanalBubbles ? 0.6h : 0.0h;
            return _CanalGlow.rgb * glow;
        }
        #endif

        // One exit, no early return: FXC flags the result of an early return in an inlined function as possibly
        // uninitialized.
        half3 GroundAlbedo(GroundSurface surface)
        {
            half3 albedo = half3(0.0h, 0.0h, 0.0h);
            bool done = false;
            #if defined(_GROUND_CANALS)
            [branch] if (surface.liquid > 0.5h)
            {
                albedo = _CanalDeep.rgb;
                done = true;
            }
            #endif
            if (!done)
            {
                #if defined(_GROUND_SOIL)
                #if defined(_GROUND_ICE)
                [branch] if (surface.ice > 0.0h) albedo = FrozenLakeAlbedo(surface);
                else if (surface.soil > 0.5h) albedo = SnowAlbedo(surface);
                else albedo = StoneAlbedo(surface);
                #else
                [branch] if (surface.soil > 0.5h)
                {
                    #if defined(_GROUND_MOSAIC)
                    albedo = MosaicAlbedo(surface);
                    #else
                    albedo = SoilAlbedo(surface);
                    #endif
                }
                else albedo = StoneAlbedo(surface);
                #endif
                albedo = PaintGroundDetails(surface, albedo);
                #else
                albedo = StoneAlbedo(surface);
                #endif
            }
            return albedo;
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
            #pragma shader_feature_local_fragment _ _GROUND_ICE
            #pragma shader_feature_local_fragment _ _GROUND_SOIL
            #pragma shader_feature_local_fragment _ _GROUND_MOSAIC
            #pragma shader_feature_local_fragment _ _GROUND_CANALS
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
                #if defined(_GROUND_CANALS)
                half flatCanal = CanalTileKind(GridCell(input.positionWS.xz / max(0.05, _TileSize)), max(0.05, _TileSize));
                albedo = flatCanal > 0.25h ? _CanalDeep.rgb : albedo;
                #endif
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
                #if defined(_GROUND_SOIL)
                color += albedo * GroundHaloLight(surface.positionWS);
                #endif
                #if defined(_GROUND_CANALS)
                #if defined(_GROUND_BAKED) || defined(_GROUND_FLAT)
                // No surface flags here: the liquid is the water tile below the walls of its banks.
                half liquidHere = CanalTileKind(GridCell(input.positionWS.xz / max(0.05, _TileSize)), max(0.05, _TileSize)) > 0.25h
                    && surface.positionWS.y - input.positionWS.y <= -_CanalDepth * 0.8 + 0.001 ? 1.0h : 0.0h;
                #if defined(_GROUND_FLAT)
                liquidHere = CanalTileKind(GridCell(input.positionWS.xz / max(0.05, _TileSize)), max(0.05, _TileSize)) > 0.25h ? 1.0h : 0.0h;
                #endif
                #else
                half liquidHere = surface.liquid;
                #endif
                [branch] if (liquidHere > 0.5h) color += CanalEmission(surface.positionWS);
                // The liquid lights the bottom of its walls.
                half wallLight = surface.canalWall * surface.canalWall * surface.canalWall;
                color += _CanalGlow.rgb * (_CanalWallGlow * wallLight);
                #endif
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
            #pragma shader_feature_local_fragment _ _GROUND_SOIL
            #pragma shader_feature_local_fragment _ _GROUND_MOSAIC
            #pragma shader_feature_local_fragment _ _GROUND_CANALS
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
            #pragma shader_feature_local_fragment _ _GROUND_SOIL
            #pragma shader_feature_local_fragment _ _GROUND_MOSAIC
            #pragma shader_feature_local_fragment _ _GROUND_CANALS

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

            #if defined(_GROUND_SOIL)
            // Inside a lawn the stones give way to soil; at its edge they thin out at random, so the lawn border is
            // ragged and a few stones stand alone in the soil. Paths stay stone, and so do canals and their curbs.
            bool IsSoilCell(float2 cell, float tile)
            {
                #if defined(_GROUND_CANALS)
                if (CanalTileKind(cell, tile) > 0.25h || TouchesWater(cell, tile)) return false;
                #endif
                float2 cellOrigin = CellOrigin(cell);
                half path = TilePath((cellOrigin + 0.5) * tile);
                half occCell, grassCoverage, mossAmount;
                bool isCushion;
                EvaluateCellMoss(cell, cellOrigin, tile, path, occCell, grassCoverage, mossAmount, isCushion);
                half lawnCov = grassCoverage * (1.0h - saturate(path * 1.5h));
                half lawnT = saturate((lawnCov - _LawnEdgeStart) / max(0.001h, _LawnEdgeEnd - _LawnEdgeStart));
                return lawnT > 0.0h && lawnT > Hash12(cell + 211.3) * _SoilEdge;
            }

            // The six neighbours of a running-bond cell: two in its row, two above and two below.
            bool TouchesSoil(float2 cell, float tile)
            {
                float2 o = CellOrigin(cell);
                return IsSoilCell(cell + float2(-1.0, 0.0), tile) || IsSoilCell(cell + float2(1.0, 0.0), tile)
                    || IsSoilCell(GridCell(o + float2(0.25, 1.5)), tile) || IsSoilCell(GridCell(o + float2(0.75, 1.5)), tile)
                    || IsSoilCell(GridCell(o + float2(0.25, -0.5)), tile) || IsSoilCell(GridCell(o + float2(0.75, -0.5)), tile);
            }

            // Grass mosaic (_GROUND_MOSAIC): 1 = every voxel of the tile is grass (no stone), 0.5 = some are (the lawn edge
            // crosses the stone), 0 = none, read from the voxel mask BakeMoss baked first (GroundCellMap).
            float MosaicCellFlag(float2 cell)
            {
                int2 texel = CellTexel(cell);
                float4 lo = LOAD_TEXTURE2D(_GroundGrassLo, texel);
                float4 hi = LOAD_TEXTURE2D(_GroundGrassHi, texel);
                float4 lowest = min(lo, hi);
                float4 highest = max(lo, hi);
                if (min(min(lowest.x, lowest.y), min(lowest.z, lowest.w)) > 0.998) return 1.0;
                return max(max(highest.x, highest.y), max(highest.z, highest.w)) > 0.002 ? 0.5 : 0.0;
            }

            // Grass mosaic: how close the grass is to a tile. 1 when some of its voxels are grass, then 0.2 less per ring
            // of eight lawn samples three quarters of a tile further out (the first ring passing the grass start wins),
            // 0 beyond three tiles. The moss takes the grass tones by it (StoneAlbedo).
            float MosaicGrassNear(float2 cell, float tile, float cellFlag)
            {
                float2 c = (CellOrigin(cell) + 0.5) * tile;
                float near = cellFlag > 0.25 ? 1.0 : 0.0;
                [unroll] for (int r = 1; r <= 4; r++)
                {
                    float d = r * 0.75 * tile;
                    half lawn = 0.0h;
                    [unroll] for (int k = 0; k < 8; k++)
                    {
                        float a = k * 0.7853982;
                        lawn = max(lawn, MosaicLawnAt(c + float2(cos(a), sin(a)) * d));
                    }
                    near = lawn > _MosaicStart ? max(near, 1.0 - r * 0.2) : near;
                }
                return near;
            }
            #endif

            CellTargets BakeCellsFragment(float4 positionCS : SV_POSITION)
            {
                float tile = max(0.05, _TileSize);
                float2 cell = _GroundCellRect.xy + floor(positionCS.xy);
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

                // Soil lawns (_GROUND_SOIL): 1 = soil, 0.5 = a stone touching soil (its groove fills with soil); with the
                // grass mosaic 0.5 = a stone partly under grass.
                float cellFlag = isCushion ? 1.0 : 0.0;
                #if defined(_GROUND_SOIL) && defined(_GROUND_MOSAIC)
                cellFlag = MosaicCellFlag(cell);
                #elif defined(_GROUND_SOIL)
                cellFlag = IsSoilCell(cell, tile) ? 1.0 : (TouchesSoil(cell, tile) ? 0.5 : 0.0);
                #endif

                CellTargets o;
                o.cells0 = float4(path, mossAmount, occCell, grassCoverage);
                o.cells1 = float4(CellTilt(cell) * 0.5 + 0.5, Hash12(cell + 76.1), cellFlag);
                // Canals (_GROUND_CANALS): b = 1 liquid (under bridges too), 0.33 curb stone touching it.
                float canalFlag = 0.0;
                #if defined(_GROUND_CANALS)
                canalFlag = CanalTileKind(cell, tile) > 0.25h ? 1.0 : (TouchesWater(cell, tile) ? 0.33 : 0.0);
                #endif
                // Grass mosaic: a = how close the grass is (MosaicGrassNear).
                float grassNear = 0.0;
                #if defined(_GROUND_SOIL) && defined(_GROUND_MOSAIC)
                grassNear = MosaicGrassNear(cell, tile, cellFlag);
                #endif
                o.cells2 = float4(smoothstep(1.0 - _PatchAmount, 1.0 - _PatchAmount + 0.08, patchNoise), large,
                    canalFlag, grassNear);
                return o;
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
            #pragma shader_feature_local_fragment _ _GROUND_SOIL
            #pragma shader_feature_local_fragment _ _GROUND_CANALS
            #pragma shader_feature_local_fragment _ _GROUND_MOSAIC

            float4 BakeVertex(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            struct MossTargets
            {
                float4 lo : SV_Target0;
                float4 hi : SV_Target1;
                #if defined(_GROUND_MOSAIC)
                float4 grassLo : SV_Target2; // the grass voxel mask (BakedGrassVoxel), baked before BakeCells reads it
                float4 grassHi : SV_Target3;
                #endif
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

            #if defined(_GROUND_SOIL) && defined(_GROUND_MOSAIC)
            float GrassRow(float2 first, float y, float voxel)
            {
                float rowByte = 0.0;
                [loop] for (int x = 0; x < 8; x++)
                {
                    if (IsGrassVoxel(first + float2(x, y), voxel)) rowByte += exp2((float)x);
                }
                return rowByte / 255.0;
            }
            #endif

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
                if (mossAmount > 0.04h)
                {
                    o.lo = float4(MossRow(cell, 0.0, mossAmount), MossRow(cell, 1.0, mossAmount),
                                  MossRow(cell, 2.0, mossAmount), MossRow(cell, 3.0, mossAmount));
                    o.hi = float4(MossRow(cell, 4.0, mossAmount), MossRow(cell, 5.0, mossAmount),
                                  MossRow(cell, 6.0, mossAmount), MossRow(cell, 7.0, mossAmount));
                }
                #if defined(_GROUND_MOSAIC)
                o.grassLo = 0.0;
                o.grassHi = 0.0;
                #if defined(_GROUND_SOIL)
                if (MosaicMayHaveGrass(cell, tile))
                {
                    float2 first = cellOrigin * 8.0;
                    float voxel = tile * 0.125;
                    o.grassLo = float4(GrassRow(first, 0.0, voxel), GrassRow(first, 1.0, voxel),
                                       GrassRow(first, 2.0, voxel), GrassRow(first, 3.0, voxel));
                    o.grassHi = float4(GrassRow(first, 4.0, voxel), GrassRow(first, 5.0, voxel),
                                       GrassRow(first, 6.0, voxel), GrassRow(first, 7.0, voxel));
                }
                #endif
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
            #pragma shader_feature_local_fragment _ _GROUND_ICE
            #pragma shader_feature_local_fragment _ _GROUND_SOIL
            #pragma shader_feature_local_fragment _ _GROUND_MOSAIC
            #pragma shader_feature_local_fragment _ _GROUND_CANALS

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
