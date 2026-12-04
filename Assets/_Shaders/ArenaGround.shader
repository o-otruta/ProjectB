// Sprint 19.7.2: voxel arena ground in world space.
// Per-tile shade, low-frequency patches and meandering paths, all quantized to the tile grid so the floor
// reads as voxels at any camera distance. Palette comes from the lighting preset (_Ground* globals);
// prop-base occlusion from a map baked once per arena (_GroundOcclusion, _GroundOcclusionRect).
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

        half3 GroundAlbedo(float2 xz)
        {
            // Fallback palette until a lighting preset has set the globals (alpha 0 = unset).
            half3 baseCol = _GroundBase.a > 0.5h ? _GroundBase.rgb : half3(0.13h, 0.27h, 0.07h);
            half3 lightCol = _GroundLight.a > 0.5h ? _GroundLight.rgb : half3(0.19h, 0.35h, 0.09h);
            half3 darkCol = _GroundDark.a > 0.5h ? _GroundDark.rgb : half3(0.08h, 0.19h, 0.05h);
            half3 patchCol = _GroundPatch.a > 0.5h ? _GroundPatch.rgb : half3(0.06h, 0.15h, 0.05h);
            half3 pathCol = _GroundPath.a > 0.5h ? _GroundPath.rgb : half3(0.30h, 0.21h, 0.10h);

            float tile = max(0.05, _TileSize);
            float2 cell = floor(xz / tile);
            float2 cellCenter = (cell + 0.5) * tile;

            // Low-frequency patches (moss / dry grass), quantized per tile.
            float patchNoise = ValueNoise(cellCenter / max(0.5, _PatchScale)) * 0.65
                             + ValueNoise(cellCenter / max(0.5, _PatchScale * 0.43) + 17.3) * 0.35;
            half patch = smoothstep(1.0 - _PatchAmount, 1.0 - _PatchAmount + 0.08, patchNoise);

            // Meandering paths along an isoline of a broad noise field.
            float pathNoise = ValueNoise(cellCenter / max(1.0, _PathScale) + 41.7) * 0.8
                            + ValueNoise(cellCenter / max(1.0, _PathScale * 0.31) + 5.1) * 0.2;
            half path = 1.0h - smoothstep(_PathWidth * 0.55h, _PathWidth, abs(pathNoise - 0.5));

            half shade = Hash21(cell + 91.0);
            half3 tileCol = shade < 0.5h ? lerp(darkCol, baseCol, shade * 2.0h) : lerp(baseCol, lightCol, shade * 2.0h - 1.0h);
            half3 col = lerp(baseCol, tileCol, _TileJitter);
            col = lerp(col, patchCol * lerp(0.9h, 1.1h, shade), patch);
            col = lerp(col, pathCol * lerp(0.88h, 1.08h, shade), path);

            // Tile seams fade out where they would alias (far away / grazing angles).
            float2 g = xz / tile;
            float2 f = frac(g);
            float2 w = max(fwidth(g), 1e-4);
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
                half3 albedo = GroundAlbedo(input.positionWS.xz);
                half3 normalWS = half3(0.0h, 1.0h, 0.0h);

                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                float4 shadowCoord = float4(0, 0, 0, 0);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half3 direct = mainLight.color * (ndotl * mainLight.distanceAttenuation * mainLight.shadowAttenuation);
                half3 localHaze;
                direct += PBLocalLightsWithHaze(input.positionWS, normalWS, localHaze);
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

            float4 DepthNormalsVertex(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 DepthNormalsFragment(float4 positionCS : SV_POSITION) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(half3(0.0h, 1.0h, 0.0h)), 0.0h);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
