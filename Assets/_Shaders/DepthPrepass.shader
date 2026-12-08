Shader "ProjectB/DepthPrepass"
{
    // Sprint 21.7g: depth only, right before a translucent voxel body (Rain Cloud). The body is drawn after it with
    // ZTest LEqual, so only its outermost faces blend in: one even translucent shell instead of every lump showing
    // through the ones in front (stacked translucent cubes read as a glitch from the top-down camera).
    // Drawn after the other transparent effects (queue Transparent+49, the body at +50), so rain, steam and sparks
    // under the cloud are already on screen and show through it.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+49" "IgnoreProjector" = "True" }

        Pass
        {
            Name "DepthPrepass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            // Stored a hair behind the true surface: the body's own front faces always pass LEqual, lumps behind
            // them (a voxel away or more) never do.
            Offset 1, 1

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // Same transform as URP Lit, so both passes rasterise the same depth.
                output.positionCS = GetVertexPositionInputs(input.positionOS).positionCS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
