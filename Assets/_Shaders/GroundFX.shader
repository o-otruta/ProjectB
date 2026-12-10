Shader "ProjectB/GroundFX"
{
    Properties
    {
        _FillColor ("Fill", Color) = (0, 0, 0, 0)
        _RimColor ("Rim", Color) = (0, 0, 0, 0)
        _Geometry ("Radius, Inner Radius, Length, Half Angle", Vector) = (1, 0, 0, 1.57)
        _State ("Progress, Alpha, Phase, Shape", Vector) = (1, 1, 0, 0)
        _Style ("Voxel Size, Rim Width, Wave Width, Motion", Vector) = (0.25, 0.13, 0.28, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-20" }
        Blend One OneMinusSrcAlpha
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
            #pragma multi_compile_instancing
            // Cheap graphics levels (GraphicsQualityService): soft puddles and clouds take one noise layer, not two.
            #pragma multi_compile _ PROJECTB_FX_LITE
            #include "ProjectBInstancing.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            #if !defined(UNITY_INSTANCING_ENABLED)
                float4 _FillColor;
                float4 _RimColor;
                float4 _Geometry;
                float4 _State;
                float4 _Style;
            #endif
            CBUFFER_END

            #if defined(UNITY_INSTANCING_ENABLED)
                UNITY_INSTANCING_BUFFER_START(Props)
                    UNITY_DEFINE_INSTANCED_PROP(float4, _FillColor)
                    UNITY_DEFINE_INSTANCED_PROP(float4, _RimColor)
                    UNITY_DEFINE_INSTANCED_PROP(float4, _Geometry)
                    UNITY_DEFINE_INSTANCED_PROP(float4, _State)
                    UNITY_DEFINE_INSTANCED_PROP(float4, _Style)
                UNITY_INSTANCING_BUFFER_END(Props)
                #define PROP(name) UNITY_ACCESS_INSTANCED_PROP(Props, name)
            #else
                #define PROP(name) name
            #endif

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
                float2 worldXZ : TEXCOORD1;
                half fog : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS);
                output.positionCS = pos.positionCS;
                output.worldXZ = pos.positionWS.xz;
                output.uv = input.uv;
                output.fog = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            float CellNoise(float2 cell)
            {
                return frac(52.9829189 * frac(dot(cell, float2(0.06711056, 0.00583715))));
            }

            // Smooth value noise: soft puddles (steam clouds, the Ice Aura fallback) must not show square cells (21.7g).
            float ValueNoise(float2 x)
            {
                float2 i = floor(x);
                float2 f = frac(x);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = CellNoise(i);
                float b = CellNoise(i + float2(1.0, 0.0));
                float c = CellNoise(i + float2(0.0, 1.0));
                float d = CellNoise(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float4 geometry = PROP(_Geometry);
                float4 state = PROP(_State);
                float4 style = PROP(_Style);
                float radius = max(0.01, geometry.x);
                float inner = geometry.y;
                float halfLength = geometry.z * 0.5;
                float2 p = (input.uv * 2.0 - 1.0) * float2(radius, radius + halfLength);
                float r = length(p);
                float sdf = r - radius;
                float fillDistance = r / radius;
                float2 cellXZ = floor(input.worldXZ / max(0.01, style.x)) + state.z;
                float motion = style.w;
                float progress = state.x;
                bool crackRing = state.w == 4.0;

                if (motion == 5.0)
                {
                    float eased = progress * (2.0 - progress);
                    radius = lerp(min(radius, style.z), radius, eased);
                    inner = max(0.0, radius - style.z);
                    sdf = r - radius;
                }

                if (crackRing)
                {
                    float angle = atan2(p.y, p.x + 0.00001);
                    float jagged = abs(frac(angle * (11.0 / 6.2831853)) * 2.0 - 1.0);
                    float branch = 1.0 - abs(frac(angle * (7.0 / 6.2831853)) * 2.0 - 1.0);
                    float envelope = geometry.x * lerp(0.59, 0.93, progress);
                    float outerCrack = abs(r - envelope * lerp(0.91, 1.0, jagged)) - style.z * 0.45;
                    float innerCrack = abs(r - envelope * lerp(0.79, 0.96, branch)) - style.z * 0.22;
                    sdf = min(outerCrack, innerCrack);
                }
                else if (state.w == 1.0)
                {
                    sdf = max(sdf, inner - r);
                    fillDistance = saturate((r - inner) / max(0.01, radius - inner));
                }
                else if (state.w == 2.0)
                {
                    float2 direction = float2(sin(geometry.w), cos(geometry.w));
                    float2 q = float2(abs(p.x), p.y);
                    float side = length(q - direction * clamp(dot(q, direction), 0.0, radius));
                    sdf = max(sdf, side * sign(direction.y * q.x - direction.x * q.y));
                }
                else if (state.w == 3.0)
                {
                    float2 q = float2(p.x, p.y - clamp(p.y, -halfLength, halfLength));
                    sdf = length(q) - radius;
                    fillDistance = saturate(input.uv.y);
                }

                bool electric = motion == 8.0;
                bool softPuddle = motion == 7.0 || electric;
                float puddleNoise = 0.0;
                float fine = 0.0;
                if (softPuddle)
                {
                    puddleNoise = ValueNoise(input.worldXZ / max(0.01, style.x * 3.0) + state.z * 0.37);
                #if defined(PROJECTB_FX_LITE)
                    fine = puddleNoise;
                #else
                    fine = ValueNoise(input.worldXZ / max(0.01, style.x * 1.2) + 7.3 + state.z);
                #endif
                    sdf += puddleNoise * min(style.x * 1.3, radius * 0.25);
                }
                else if (motion == 1.0)
                {
                    sdf += CellNoise(cellXZ) * min(style.x * 0.7, radius * 0.25);
                }

                float softness = max(0.008, min(0.08, fwidth(sdf)));
                clip(-sdf);
                float feather = softPuddle ? min(style.x * 1.45, radius * 0.38) : softness;
                float mask = 1.0 - smoothstep(-feather, 0.0, sdf);
                float rimWidth = motion == 3.0 ? style.y * (1.0 + 0.45 * progress) : style.y;
                float edge = 1.0 - smoothstep(rimWidth, rimWidth + softness, abs(sdf));
                // Fields and telegraphs keep the voxel grain of 19.4; soft puddles use smooth noise instead.
                float cell = softPuddle ? fine : CellNoise(cellXZ);
                float4 fill = PROP(_FillColor);
                float4 rim = PROP(_RimColor);
                float fillPattern = 0.60 + 0.40 * cell;

                if (motion == 2.0)
                {
                    float angle = atan2(p.y, p.x + 0.00001);
                    float twist = 10.0 * log(1.0 + r / 0.65);
                    float armPhase = 5.0 * angle + twist + _Time.y * 2.9 + state.z;
                    float arms = smoothstep(0.42, 0.97, cos(armPhase + (cell - 0.5) * 0.28));
                    float outerFade = 1.0 - smoothstep(0.64, 1.0, fillDistance);
                    float eyeFade = smoothstep(0.065, 0.22, fillDistance);
                    // Both the spiral ridges and the accents on them travel towards the eye.
                    float inflow = 0.5 + 0.5 * cos(r * 3.8 + _Time.y * 5.5 + angle * 2.0);
                    edge = arms * eyeFade * outerFade * lerp(0.20, 0.46, inflow);
                    fill.rgb = lerp(fill.rgb * 0.25, rim.rgb, arms * eyeFade * 0.65);
                    fillPattern = outerFade * (0.42 + 0.53 * arms * eyeFade);
                }
                else if (softPuddle)
                {
                    // Mottled pigment makes the surface readable against grass.
                    float pigment = lerp(puddleNoise, fine, 0.4);
                    edge = (1.0 - smoothstep(0.0, feather * 2.2, abs(sdf))) * lerp(0.25, 0.74, pigment);
                    fill.rgb *= lerp(0.45, 1.0, pigment);
                    fillPattern = lerp(0.66, 1.0, pigment);
                    if (electric)
                    {
                        // Electrified steam: only the rim flickers. The lightning flashes in the air as particles
                        // (CloudSystem, 21.7g); contour veins on the ground read as a maze, not as current.
                        float t = _Time.y;
                        float flicker = saturate(0.6 + 0.4 * sin(t * 23.0 + fine * 6.2831853) * sin(t * 7.3 + state.z));
                        edge *= lerp(0.55, 1.35, flicker);
                    }
                }
                else if (motion == 4.0)
                {
                    float front = 1.0 - smoothstep(progress - 0.035, progress + 0.035, fillDistance);
                    fillPattern *= front * smoothstep(0.0, 0.06, progress);
                }

                float dissolve = 1.0;
                if (motion == 5.0)
                    dissolve = smoothstep(0.0, 0.24, 1.0 - progress - cell * 0.45);
                else if (motion <= 2.0 || softPuddle)
                    dissolve = smoothstep(0.0, 0.55, state.y - cell * 0.45);
                float fillAlpha = fill.a * fillPattern * (1.0 - edge);
                float rimAlpha = rim.a * edge * (0.88 + 0.12 * cell);
                float alpha = fillAlpha + rimAlpha;
                half3 color = (fill.rgb * fillAlpha + rim.rgb * rimAlpha) / max(0.001, alpha);
                float coverage = mask * dissolve * state.y;
                return half4(MixFog(color, input.fog) * (alpha * coverage), alpha * coverage);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
