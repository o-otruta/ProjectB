// Sprint 19.7.2: voxel arena ground in world space.
// Per-tile shade, low-frequency patches and meandering paths, all quantized to the tile grid so the floor
// reads as voxels at any camera distance. Palette comes from the lighting preset (_Ground* globals);
// prop-base occlusion from a map baked once per arena (_GroundOcclusion, _GroundOcclusionRect).
// Tile bevel and pebble normals are shared by the lighting and DepthNormals passes. Optional box parallax
// traces tile tops and risers below the floor plane. Depth and gameplay still use the plane.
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
        [Toggle(_GROUND_RELIEF)] _GroundRelief ("Stepped relief", Float) = 0
        _ReliefHeight ("Max relief depth (m)", Range(0, 0.15)) = 0.12
        _ReliefFade ("Relief fade range (m)", Vector) = (30, 55, 0, 0)
        _ReliefPlateauScale ("Relief plateau scale (m)", Float) = 5
        _ReliefWallShade ("Relief wall darkening", Range(0, 1)) = 0.35
        _LargeScale ("Large value variation scale (m)", Float) = 14
        _LargeAmount ("Large value variation", Range(0, 0.4)) = 0.12
        _DetailChance ("Pebble / crack tile share", Range(0, 0.4)) = 0.1
        _MossNearProps ("Moss tiles near prop bases", Range(0, 1)) = 0.6
        _GrassMossAmount ("Moss tint under grass", Range(0, 1)) = 0.34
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
            float _ReliefHeight;
            float4 _ReliefFade;
            float _ReliefPlateauScale;
            half _ReliefWallShade;
            float _LargeScale;
            half _LargeAmount;
            half _DetailChance;
            half _MossNearProps;
            half _GrassMossAmount;
        CBUFFER_END

        half4 _GroundBase;
        half4 _GroundLight;
        half4 _GroundDark;
        half4 _GroundPatch;
        half4 _GroundPath;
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
            half wall;
        };

        #if defined(_GROUND_RELIEF)
        float TileDepth(float2 cell, float tile, half path)
        {
            float plateau = ValueNoise((cell + 0.5) * tile / max(tile, _ReliefPlateauScale) + 7.3);
            float variation = Hash12(cell + 23.8);
            float depth = 0.14 + plateau * 0.52 + variation * 0.17;
            // An occasional raised stone breaks up the broader plateaus.
            depth *= lerp(1.0, 0.15, step(0.94, variation));
            return lerp(depth, 1.0, path * 0.9);
        }

        void TraceRelief(float3 planeWS, float tile, float2 grid, inout GroundSurface surface)
        {
            float3 toView = GetWorldSpaceViewDir(planeWS);
            float distanceToView = distance(GetCameraPositionWS(), planeWS);
            float screenFade = 1.0 - smoothstep(0.025, 0.12, max(surface.pixelWidth.x, surface.pixelWidth.y));
            float distanceFade = 1.0 - smoothstep(_ReliefFade.x, max(_ReliefFade.x + 0.01, _ReliefFade.y), distanceToView);
            float depth = _ReliefHeight * screenFade * distanceFade;
            float2 slope = -toView.xz / max(toView.y, 0.01);
            // At grazing angles, each axis crosses at most one grid line. Limit depth before computing the ray.
            depth = min(depth, tile * 0.9 / max(1.0, max(abs(slope.x), abs(slope.y))));
            if (depth < 0.001) return;

            float2 travel = slope * (depth / tile);
            float2 positive = step(0.0, travel);
            float2 stepCell = positive * 2.0 - 1.0;
            float2 boundary = lerp(surface.tileUV, 1.0 - surface.tileUV, positive) / max(abs(travel), 1e-5);
            float enter = 0.0;
            float2 outward = 0.0;
            float top = TileDepth(surface.cell, tile, surface.path);

            [unroll] for (int i = 0; i < 2; i++)
            {
                if (top <= min(boundary.x, boundary.y)) break;

                float2 axis = boundary.x <= boundary.y ? float2(1.0, 0.0) : float2(0.0, 1.0);
                enter = min(boundary.x, boundary.y);
                boundary += 2.0 * axis;
                surface.cell += axis * stepCell;
                outward = -axis * stepCell;
                surface.path = TilePath((surface.cell + 0.5) * tile);
                top = TileDepth(surface.cell, tile, surface.path);
            }

            float hit = max(enter, top);
            surface.positionWS += float3(travel.x * tile, -depth, travel.y * tile) * hit;
            surface.tileUV = saturate(grid + travel * hit - surface.cell);
            if (enter > top)
            {
                surface.wall = 1.0h;
                surface.normalWS = half3(outward.x, 0.0h, outward.y);
            }
        }
        #endif

        GroundSurface SampleGround(float3 positionWS)
        {
            float tile = max(0.05, _TileSize);
            float2 grid = positionWS.xz / tile;
            GroundSurface surface = (GroundSurface)0;
            surface.positionWS = positionWS;
            surface.cell = floor(grid);
            surface.tileUV = frac(grid);
            // Derivatives of the undisplaced plane stay continuous across a cell boundary.
            surface.pixelWidth = max(fwidth(grid), 1e-4);
            surface.path = TilePath((surface.cell + 0.5) * tile);
            surface.normalWS = half3(0.0h, 1.0h, 0.0h);

            #if defined(_GROUND_RELIEF)
            TraceRelief(positionWS, tile, grid, surface);
            if (surface.wall > 0.0h) return surface;
            #endif

            float2 f = surface.tileUV;
            float2 w = surface.pixelWidth;
            float wMax = max(w.x, w.y);
            float2 edge = min(f, 1.0 - f);
            half2 bevel = (half2)(1.0 - smoothstep(_BevelWidth * 0.18, _BevelWidth, edge));
            bevel *= (half2)(step(0.5, f) * 2.0 - 1.0);
            bevel *= _BevelNormal * saturate(1.0h - (half)(wMax / max(1e-3, _BevelWidth)));

            half detailLod = saturate(1.6h - (half)(wMax * 8.0) * 1.6h);
            float detail = Hash12(surface.cell + 13.7);
            half2 pebbleNormal = 0.0h;
            if (detail < _DetailChance && detailLod > 0.0h)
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
            half2 tilt = bevel + pebbleNormal;
            surface.normalWS = normalize(half3(tilt.x, 1.0h, tilt.y));
            return surface;
        }

        half3 GroundAlbedo(GroundSurface surface)
        {
            // Fallback palette until a lighting preset has set the globals (alpha 0 = unset).
            half3 baseCol = _GroundBase.a > 0.5h ? _GroundBase.rgb : half3(0.13h, 0.27h, 0.07h);
            half3 lightCol = _GroundLight.a > 0.5h ? _GroundLight.rgb : half3(0.19h, 0.35h, 0.09h);
            half3 darkCol = _GroundDark.a > 0.5h ? _GroundDark.rgb : half3(0.08h, 0.19h, 0.05h);
            half3 patchCol = _GroundPatch.a > 0.5h ? _GroundPatch.rgb : half3(0.06h, 0.15h, 0.05h);
            half3 pathCol = _GroundPath.a > 0.5h ? _GroundPath.rgb : half3(0.30h, 0.21h, 0.10h);

            float tile = max(0.05, _TileSize);
            float2 cell = surface.cell;
            float2 cellCenter = (cell + 0.5) * tile;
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

            // Moss tiles around prop bases (occlusion map sampled at the tile centre, scattered by tile hash).
            half occCell = 1.0h;
            half grassCoverage = 0.0h;
            if (_GroundOcclusionRect.z > 0.0)
            {
                float2 uvc = saturate((cellCenter - _GroundOcclusionRect.xy) * _GroundOcclusionRect.zw);
                half2 groundMask = SAMPLE_TEXTURE2D_LOD(_GroundOcclusion, sampler_GroundOcclusion, uvc, 0).rg;
                occCell = groundMask.r;
                grassCoverage = groundMask.g;
            }
            half nearProp = saturate((1.0h - occCell) * 3.0h);
            half moss = step(Hash12(cell + 5.3), nearProp * _MossNearProps) * (1.0h - path);
            col = lerp(col, patchCol * lerp(1.0h, 1.18h, shade), moss);
            col = lerp(col, patchCol * lerp(0.84h, 1.02h, shade), grassCoverage * _GrassMossAmount * (1.0h - path));

            col *= (1.0h + surface.pebble * 0.12h) * (1.0h - surface.crack * 0.38h);
            col *= 1.0h - surface.wall * _ReliefWallShade;

            // Tile seams fade out where they would alias (far away / grazing angles).
            float2 seam = min(f, 1.0 - f) / w;
            half seamMask = 1.0h - saturate(min(seam.x, seam.y) - 0.5h);
            half seamFade = saturate(1.0h - max(w.x, w.y) * 6.0h);
            col *= 1.0h - _EdgeDarken * seamMask * seamFade;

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
                GroundSurface surface = SampleGround(input.positionWS);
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
                half3 normalWS = SampleGround(input.positionWS).normalWS;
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
