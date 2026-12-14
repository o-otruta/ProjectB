Shader "ProjectB/GroundMark"
{
    // Death and explosion marks on the floor (GroundMarkSystem). The mark multiplies the floor already drawn
    // (2 x multiply: 0.5 keeps it, darker soot, brighter bones), so it is lit, shaded and fogged exactly like the floor
    // under it. An unlit colour glowed on the dark night floor like a patch of light in cubes (author 14.12.2026).
    // Scorch and slime are stains in floor voxels; bones are small bone pieces scattered over the mark, as on the swamp
    // floor, not squares.
    Properties
    {
        _MarkColor("Factor (0.5 keeps the floor), Strength", Color) = (0.22, 0.2, 0.19, 0.8)
        _MarkData("Expiry, Fade, Voxel Size, Kind", Vector) = (0, 4, 0.125, 1)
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
                float2 uv : TEXCOORD0;
                float3 worldFog : TEXCOORD1;
                // xy = mark centre on the floor, z = 1 / radius
                float3 centre : TEXCOORD2;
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
                float3 centre = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float radius = length(TransformObjectToWorld(float3(1.0, 0.0, 0.0)) - centre);
                output.centre = float3(centre.xz, 1.0 / max(radius, 1e-3));
                return output;
            }

            float CellHash(float2 cell, float salt)
            {
                return frac(52.9829189 * frac(dot(cell + salt, float2(0.06711056, 0.00583715))));
            }

            // Coverage of the box lo..hi at p, its edge smoothed over aa.
            half BoxCover(float2 p, float2 lo, float2 hi, float aa)
            {
                float2 d = max(lo - p, p - hi);
                return (half)saturate(0.5 - max(d.x, d.y) / aa);
            }

            // A bone in the 8 x 8 grid of its cell: a shaft with a knob at each end, along x or z (h.y).
            half BonePiece(float2 p, float4 h, float len, float aa)
            {
                if (h.y < 0.5) p = p.yx;
                float x0 = floor(h.z * (9.0 - len));
                float yc = 2.0 + floor(h.w * 4.99);
                half shaft = BoxCover(p, float2(x0 + 0.5, yc - 0.6), float2(x0 + len - 0.5, yc + 0.6), aa);
                half knobs = max(BoxCover(p, float2(x0, yc - 1.3), float2(x0 + 1.6, yc + 1.3), aa),
                    BoxCover(p, float2(x0 + len - 1.6, yc - 1.3), float2(x0 + len, yc + 1.3), aa));
                return max(shaft, knobs);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 data = UNITY_ACCESS_INSTANCED_PROP(Marks, _MarkData);
                half4 color = UNITY_ACCESS_INSTANCED_PROP(Marks, _MarkColor);
                float fade = saturate((data.x - _Time.y) / max(0.01, data.y));
                float voxel = max(0.01, data.z);
                float2 xz = input.worldFog.xy;
                half3 factor = color.rgb;
                half amount;

                if (data.w >= 2.5)
                {
                    // Bones: one small bone in some of the 25 cm cells (two floor voxels), denser in the middle.
                    float cellSize = voxel * 2.0;
                    float2 grid = xz / cellSize;
                    float2 cell = floor(grid);
                    float2 p = frac(grid) * 8.0;
                    float2 cellUV = ((cell + 0.5) * cellSize - input.centre.xy) * input.centre.z;
                    float4 h = float4(CellHash(cell, 3.1), CellHash(cell, 17.9), CellHash(cell, 41.3), CellHash(cell, 66.7));
                    half keep = h.x < 0.75 * (1.0 - smoothstep(0.35, 1.0, length(cellUV))) ? 1.0h : 0.0h;
                    float aa = max(max(fwidth(p.x), fwidth(p.y)), 0.05);
                    float len = h.x < 0.35 ? 5.0 : 7.0;
                    half bone = BonePiece(p, h, len, aa) * keep;
                    half shadow = BonePiece(p + float2(0.0, 0.6), h, len, aa) * keep * (1.0h - bone);
                    // The bone brightens the floor, its short shadow to the south darkens it.
                    factor = lerp(factor, half3(0.32h, 0.32h, 0.32h), shadow);
                    amount = max(bone, shadow);
                }
                else
                {
                    // Scorch and slime: an even stain whose edge breaks into floor voxels. Per-voxel shades inside
                    // read as a checkerboard, so the inside stays plain.
                    float2 cell = floor(xz / voxel);
                    float noise = CellHash(cell, 0.0);
                    float2 cellUV = ((cell + 0.5) * voxel - input.centre.xy) * input.centre.z;
                    half inside = length(cellUV) + noise * 0.12 < 0.85 ? 1.0h : 0.0h;
                    amount = inside * (half)lerp(1.0, 0.6, smoothstep(0.25, 0.95, length(input.uv)));
                }

                // Fog hides the mark as it hides the floor under it.
                half keepThroughFog = MixFogColor(half3(1.0h, 1.0h, 1.0h), half3(0.0h, 0.0h, 0.0h), input.worldFog.z).r;
                return half4(lerp(half3(0.5h, 0.5h, 0.5h), factor, amount * color.a * (half)fade * keepThroughFog), 1.0h);
            }
            ENDHLSL
        }
    }
}
