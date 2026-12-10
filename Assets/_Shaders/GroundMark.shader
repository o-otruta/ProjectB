Shader "ProjectB/GroundMark"
{
    Properties
    {
        _MarkColor("Color", Color) = (0.2, 0.16, 0.11, 0.5)
        _MarkData("Expiry, Fade, Voxel Size, Kind", Vector) = (0, 4, 0.25, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-30" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "ProjectBInstancing.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            UNITY_INSTANCING_BUFFER_START(Marks)
                UNITY_DEFINE_INSTANCED_PROP(float4, _MarkColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _MarkData)
            UNITY_INSTANCING_BUFFER_END(Marks)

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldFog : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS);
                output.positionCS = p.positionCS;
                output.worldFog = float3(p.positionWS.xz, ComputeFogFactor(p.positionCS.z));
                output.uv = input.uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 data = UNITY_ACCESS_INSTANCED_PROP(Marks, _MarkData);
                half4 color = UNITY_ACCESS_INSTANCED_PROP(Marks, _MarkColor);
                float2 cell = floor(input.worldFog.xy / max(0.01, data.z));
                float noise = frac(52.9829189 * frac(dot(cell, float2(0.06711056, 0.00583715))));
                float dist = length(input.uv);
                float mask = 1.0 - smoothstep(0.52, 1.0, dist + noise * 0.17);
                if (data.w >= 2.5)
                    mask *= smoothstep(0.47, 0.72, noise);
                else if (data.w >= 1.5)
                    mask *= lerp(0.65, 1.0, noise);
                else
                    mask *= lerp(0.42, 1.0, noise);

                float fade = saturate((data.x - _Time.y) / max(0.01, data.y));
                return half4(MixFog(color.rgb, input.worldFog.z), color.a * mask * fade);
            }
            ENDHLSL
        }
    }
}
