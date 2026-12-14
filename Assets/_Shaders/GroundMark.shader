Shader "ProjectB/GroundMark"
{
    // Explosion and death marks on the floor (GroundMarkSystem): soot and slime. The mark multiplies the floor already
    // drawn (2 x multiply: 0.5 keeps it, below darkens), so it is lit, shaded and fogged exactly like the floor under
    // it. An unlit colour glowed on the dark night floor like a patch of light in cubes (author 14.12.2026).
    // The stain is even, with a soft wavy edge: no cells and no voxel edge, which read as a checkerboard.
    Properties
    {
        _MarkColor("Factor (0.5 keeps the floor), Strength", Color) = (0.22, 0.2, 0.19, 0.8)
        _MarkData("Expiry, Fade", Vector) = (0, 4, 0, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-30" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor SrcColor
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
                // xy = position on the mark (-1..1), zw = offset of this mark's edge noise
                float4 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS);
                output.positionCS = p.positionCS;
                output.fogFactor = (half)ComputeFogFactor(p.positionCS.z);
                // The mark's place on the floor picks its outline, so neighbouring stains differ.
                float3 centre = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                output.uv = float4(input.uv * 2.0 - 1.0, frac(centre.xz * 0.137) * 37.0);
                return output;
            }

            float Hash21(float2 p)
            {
                return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715))));
            }

            // Smooth value noise: continuous, so the edge waves instead of stepping in cells.
            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 data = UNITY_ACCESS_INSTANCED_PROP(Marks, _MarkData);
                half4 color = UNITY_ACCESS_INSTANCED_PROP(Marks, _MarkColor);
                float fade = saturate((data.x - _Time.y) / max(0.01, data.y));

                // An even stain whose soft edge waves between 0.6 and 0.9 of the radius.
                float2 uv = input.uv.xy;
                float r = length(uv);
                float wave = ValueNoise(uv * 1.8 + input.uv.zw) * 0.65 + ValueNoise(uv * 3.6 + input.uv.zw * 1.7 + 11.3) * 0.35;
                float edge = 0.6 + wave * 0.3;
                half amount = (half)(1.0 - smoothstep(edge - 0.32, edge, r));

                // Fog hides the mark as it hides the floor under it.
                half keepThroughFog = MixFogColor(half3(1.0h, 1.0h, 1.0h), half3(0.0h, 0.0h, 0.0h), input.fogFactor).r;
                return half4(lerp(half3(0.5h, 0.5h, 0.5h), color.rgb, amount * color.a * (half)fade * keepThroughFog), 1.0h);
            }
            ENDHLSL
        }
    }
}
