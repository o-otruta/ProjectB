Shader "ProjectB/IceAuraGround"
{
    Properties
    {
        _InnerColor ("Inner Color", Color) = (0.55, 0.88, 1.0, 0.035)
        _MidColor   ("Mid Color", Color)   = (0.38, 0.80, 1.0, 0.10)
        _FrostColor   ("Frost Color", Color)   = (0.76, 0.96, 1.0, 0.20)
        _PulseColor ("Pulse Color", Color) = (0.92, 0.99, 1.0, 0.38)
        _Pulse      ("Tick Pulse", Range(0.0, 1.0)) = 0.0
        _RotationSpeed ("Rotation Speed", Float) = 0.45
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-19"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex IceAuraVert
            #pragma fragment IceAuraFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "ProjectBInstancing.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _InnerColor;
                half4 _MidColor;
                half4 _FrostColor;
                half4 _PulseColor;
                half _RotationSpeed;
            #if !defined(UNITY_INSTANCING_ENABLED)
                half _Pulse;
            #endif
            CBUFFER_END

            #if defined(UNITY_INSTANCING_ENABLED)
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half, _Pulse)
            UNITY_INSTANCING_BUFFER_END(Props)
            #define ICE_PULSE UNITY_ACCESS_INSTANCED_PROP(Props, _Pulse)
            #else
            #define ICE_PULSE _Pulse
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half   fogFactor  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings IceAuraVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 IceAuraFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0)
                {
                    discard;
                }

                float time = _Time.y * (float)_RotationSpeed;
                half extent = (half)(1.0 - smoothstep(0.48, 1.0, r));
                half mist = (half)(0.5 + 0.5 * sin(p.x * 12.0 + p.y * 8.0 + time) *
                                                     sin(p.y * 13.0 - p.x * 6.0 - time));
                half4 fill = lerp(_InnerColor, _MidColor, (half)smoothstep(0.05, 0.64, r));
                half frost = mist * extent * (half)smoothstep(0.1, 0.55, r);
                half pulse = saturate(ICE_PULSE);
                half tick = pulse * (half)(1.0 - smoothstep(0.1, 0.63, abs(r - lerp(0.7, 0.25, pulse))));
                half3 col = lerp(fill.rgb, _FrostColor.rgb, frost * 0.38h);
                col = lerp(col, _PulseColor.rgb, tick * 0.24h);
                float diameter = length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false));
                half alpha = (fill.a + _FrostColor.a * frost + _PulseColor.a * tick) * extent *
                             (half)min(1.0, 12.0 / max(0.01, diameter));

                col = MixFog(col, input.fogFactor);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
