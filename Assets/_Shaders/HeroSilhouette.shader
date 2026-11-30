Shader "Hidden/ProjectB/HeroSilhouette"
{
    Properties
    {
        [MainColor] _BaseColor ("Silhouette", Color) = (0.52, 0.94, 1, 0.78)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Back
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        CBUFFER_END

        float4 Vert(float4 positionOS : POSITION) : SV_POSITION
        {
            return GetVertexPositionInputs(positionOS.xyz).positionCS;
        }

        half4 Frag() : SV_Target
        {
            return _BaseColor;
        }
        ENDHLSL

        Pass
        {
            Name "MarkVisibleHero"
            ZTest LEqual
            ColorMask 0
            Stencil
            {
                Ref 1
                WriteMask 1
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "DrawHiddenHero"
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil
            {
                Ref 1
                ReadMask 1
                WriteMask 1
                Comp NotEqual
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
