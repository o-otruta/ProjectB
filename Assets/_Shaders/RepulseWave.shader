Shader "ProjectB/RepulseWave"
{
    Properties
    {
        [HDR] _WaveColor ("Wave Color", Color) = (0.51, 0.84, 1.4, 1)
        _FillOpacity ("Dome Opacity", Range(0, 1)) = 0.085
        _FrontOpacity ("Front Opacity", Range(0, 1)) = 0.48
        _Fade ("Fade", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent-16" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _WaveColor;
                half _FillOpacity;
                half _FrontOpacity;
                half _Fade;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half height : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.height = (half)positionOS.y;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half front = 1.0h - smoothstep(0.04h, 0.25h, input.height);
                half fill = _FillOpacity * (1.0h - input.height * input.height);
                half opacity = (fill + _FrontOpacity * front) * _Fade;
                return half4(MixFog(_WaveColor.rgb, input.fog), opacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
