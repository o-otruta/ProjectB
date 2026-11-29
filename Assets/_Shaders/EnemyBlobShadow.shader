Shader "ProjectB/EnemyBlobShadow"
{
    Properties
    {
        _Color ("Color", Color) = (0.055, 0.06, 0.08, 0.52)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 radialUV : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.radialUV = input.uv * 2.0h - 1.0h;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half falloff = 1.0h - smoothstep(0.10h, 1.0h, dot(input.radialUV, input.radialUV));
                return half4(_Color.rgb, _Color.a * falloff);
            }
            ENDHLSL
        }
    }
}
