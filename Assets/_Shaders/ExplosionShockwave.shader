Shader "Hidden/ProjectB/ExplosionShockwave"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "ExplosionShockwave"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

            TEXTURE2D_X(_BlitTexture);
            float4 _BlitScaleBias;

            #define PB_MAX_SHOCKWAVES 8

            float4 _PBShockwaveCenterRadius[PB_MAX_SHOCKWAVES];
            float4 _PBShockwaveParams[PB_MAX_SHOCKWAVES];
            float _PBShockwaveCount;
            float _PBShockwaveMaxOffset;
            // xy = hero viewport centre, z = inner radius (no distortion), w = outer radius (full distortion).
            float4 _PBShockwaveHeroMask;

            struct Attributes
            {
                uint vertexID : SV_VertexID;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
                output.uv = GetFullScreenTriangleTexCoord(input.vertexID);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                float aspect = _ScreenParams.x / max(1.0, _ScreenParams.y);
                float invAspect = 1.0 / aspect;

                float2 totalOffset = float2(0.0, 0.0);
                float crestGlow = 0.0;
                int count = (int)_PBShockwaveCount;

                [loop] for (int i = 0; i < PB_MAX_SHOCKWAVES; i++)
                {
                    if (i >= count) break;

                    float4 cr = _PBShockwaveCenterRadius[i];
                    float2 delta = uv - cr.xy;
                    float2 deltaAspect = float2(delta.x * aspect, delta.y);
                    float distSq = dot(deltaAspect, deltaAspect);
                    float outer = cr.z + cr.w;
                    float inner = max(0.0, cr.z - cr.w);

                    if (distSq > outer * outer || distSq < inner * inner) continue;

                    float dist = sqrt(max(distSq, 1e-6));
                    float signedD = (dist - cr.z) / max(1e-4, cr.w);
                    float env = 1.0 - signedD * signedD;
                    env *= env;

                    // Asymmetric ripple profile: sharp outer shock front, softer trailing wake.
                    float profile = env * (1.0 - 0.30 * signedD);
                    // While the radius is smaller than the band the "ring" is a filled disc:
                    // fade it in as it forms so the centre neither swirls nor turns milky.
                    float formed = saturate(cr.z / max(1e-4, 1.5 * cr.w));
                    formed *= formed;
                    profile *= formed;
                    float2 dirAspect = deltaAspect / dist;
                    float4 wp = _PBShockwaveParams[i];
                    float2 offAspect = -dirAspect * (wp.x * profile);

                    totalOffset += float2(offAspect.x * invAspect, offAspect.y);
                    crestGlow += wp.y * (env * env) * formed;
                }

                // Hero stays readable: no distortion or glow on and around the hero.
                float2 heroDelta = uv - _PBShockwaveHeroMask.xy;
                float heroDist = length(float2(heroDelta.x * aspect, heroDelta.y));
                float heroMask = _PBShockwaveHeroMask.w > 0.0
                    ? smoothstep(_PBShockwaveHeroMask.z, _PBShockwaveHeroMask.w, heroDist)
                    : 1.0;
                totalOffset *= heroMask;
                crestGlow *= heroMask;

                float offLenSq = dot(totalOffset, totalOffset);
                float maxOff = max(0.0001, _PBShockwaveMaxOffset);
                if (offLenSq > maxOff * maxOff)
                {
                    totalOffset *= maxOff * rsqrt(offLenSq);
                }

                float2 finalUv = saturate(uv + totalOffset);
                float2 sampleUv = finalUv * _BlitScaleBias.xy + _BlitScaleBias.zw;
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, sampleUv);
                half glow = (half)saturate(crestGlow);
                // Brighten what is already there (warm fire stays warm, dark night stays dark) - no grey lift.
                col.rgb *= 1.0h + glow;
                return col;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
