// Sprint 19.7.3: inverted-hull outline drawn by VoxelOutlineFeature as an override material.
// Extrudes along smoothed normals baked into UV3 by VoxelOutlineNormalsPostprocessor (falls back to the
// face normal), with a constant width in screen pixels. Back faces only, depth-tested against the scene,
// so only the outer silhouette shows and occluders hide it.
Shader "Hidden/ProjectB/VoxelOutline"
{
    Properties
    {
        _OutlineColor ("Color", Color) = (0.05, 0.06, 0.12, 1)
        _OutlineWidth ("Width (px at 1080p)", Float) = 2.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Outline"
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 smoothNormalOS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings OutlineVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 normalOS = dot(input.smoothNormalOS, input.smoothNormalOS) > 0.01 ? input.smoothNormalOS : input.normalOS;
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);
                float2 normalCS = mul((float3x3)UNITY_MATRIX_VP, normalWS).xy;
                float lengthCS = length(normalCS);
                if (lengthCS > 1e-5)
                {
                    // Constant on-screen width, scaled from a 1080p reference so it reads the same at any resolution.
                    float2 pixel = 2.0 / _ScaledScreenParams.xy;
                    float scale = _ScaledScreenParams.y / 1080.0;
                    positionCS.xy += normalCS / lengthCS * pixel * (_OutlineWidth * scale) * positionCS.w;
                }
                output.positionCS = positionCS;
                return output;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
