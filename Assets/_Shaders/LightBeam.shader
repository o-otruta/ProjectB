// Soft additive light beam on a cylinder (Challenge Shrine beacon): bright at the base, fading to nothing at the top,
// soft silhouette edges from the view angle and slow bands rising up the column. No textures, one pass, ZWrite off.
// _Color is HDR and set per renderer (MaterialPropertyBlock) so the beam follows the shrine state.
Shader "ProjectB/LightBeam"
{
    Properties
    {
        [HDR] _Color("Color", Color) = (0.62, 0.36, 1.0, 0.5)
        _TopFade("Top Fade Power", Range(0.5, 4.0)) = 1.7
        _BaseFade("Base Fade Height (0-1)", Range(0.0, 0.3)) = 0.05
        _EdgePower("Edge Softness Power", Range(0.5, 6.0)) = 2.2
        _BandScale("Bands Along Height", Range(0.0, 12.0)) = 4.0
        _BandSpeed("Band Rise Speed", Range(0.0, 3.0)) = 0.45
        _BandStrength("Band Strength", Range(0.0, 1.0)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "Beam"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _TopFade;
                half _BaseFade;
                half _EdgePower;
                half _BandScale;
                half _BandSpeed;
                half _BandStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float height01 : TEXCOORD2;
                half fog : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // Built-in cylinder spans y = -1..1 in object space.
                output.height01 = saturate(input.positionOS.y * 0.5 + 0.5);
                output.fog = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float h = input.height01;
                float3 viewDir = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                float3 n = SafeNormalize(input.normalWS);
                // Ignore the vertical part so the edge softness does not change with the camera pitch.
                float3 nH = SafeNormalize(float3(n.x, 0.0, n.z));
                float3 vH = SafeNormalize(float3(viewDir.x, 0.0, viewDir.z));
                half core = pow(saturate(dot(nH, vH)), _EdgePower);
                half vertical = pow(1.0 - h, _TopFade) * smoothstep(0.0, max(0.001, _BaseFade), h);
                half bands = 1.0 - _BandStrength + _BandStrength * (0.5 + 0.5 * sin((h * _BandScale - _Time.y * _BandSpeed) * 6.2831853));
                half3 color = _Color.rgb * (_Color.a * core * vertical * bands);
                color = MixFogColor(color, half3(0, 0, 0), input.fog);
                return half4(color, 0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
