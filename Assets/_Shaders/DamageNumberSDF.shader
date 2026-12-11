// Sprint 19.1b: floating damage numbers drawn from a TextMeshPro SDF atlas without TextMeshPro.
// Vertex colour = face colour and alpha; outline and dilate match the theme "Number" TMP preset
// (FaceDilate 0.14, OutlineWidth 0.32, ScaleRatioA 0.923 -> 0.065 / 0.148 in SDF units).
// Sprint 21.11: UV1 carries a per-number outline colour; alpha 0 keeps _OutlineColor.
Shader "ProjectB/DamageNumberSDF"
{
    Properties
    {
        _MainTex ("SDF Atlas (alpha)", 2D) = "white" {}
        _OutlineColor ("Outline Color", Color) = (0.047, 0.039, 0.11, 1)
        _FaceDilate ("Face Dilate (SDF units)", Range(-0.25, 0.25)) = 0.065
        _OutlineHalfWidth ("Outline Half Width (SDF units)", Range(0, 0.25)) = 0.148
        _ShadowColor ("Drop Shadow Color", Color) = (0.03, 0.02, 0.09, 0.6)
        _ShadowOffset ("Drop Shadow Offset (atlas UV)", Vector) = (0, -0.0035, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+100"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "DamageNumbers"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DamageNumberVert
            #pragma fragment DamageNumberFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _OutlineColor;
                float _FaceDilate;
                float _OutlineHalfWidth;
                half4 _ShadowColor;
                float4 _ShadowOffset;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half4 outline : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half4 outline : TEXCOORD1;
            };

            Varyings DamageNumberVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color;
                output.uv = input.uv;
                output.outline = input.outline;
                return output;
            }

            half4 DamageNumberFrag(Varyings input) : SV_Target
            {
                float sdf = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a;
                float aa = max(fwidth(sdf), 1e-4);
                float d = sdf - 0.5 + _FaceDilate;

                float outer = saturate((d + _OutlineHalfWidth) / aa + 0.5);
                float inner = saturate((d - _OutlineHalfWidth) / aa + 0.5);

                half4 outlineColor = lerp(_OutlineColor, input.outline, step(0.5h, input.outline.a));
                half3 rgb = lerp(outlineColor.rgb, input.color.rgb, inner);
                half alpha = outer * lerp(outlineColor.a, 1.0, inner);

                // Soft drop shadow under the outline (same glyph, shifted down in the atlas).
                float shadowSdf = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - _ShadowOffset.xy).a;
                float shadow = saturate((shadowSdf - 0.5 + _FaceDilate + _OutlineHalfWidth) / aa + 0.5) * _ShadowColor.a;
                half outA = alpha + shadow * (1.0 - alpha);
                half3 outRgb = outA > 1e-4 ? (rgb * alpha + _ShadowColor.rgb * shadow * (1.0 - alpha)) / outA : rgb;

                return half4(outRgb, outA * input.color.a);
            }
            ENDHLSL
        }
    }
}
