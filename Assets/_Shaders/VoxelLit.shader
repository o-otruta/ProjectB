Shader "ProjectB/VoxelLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)

        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        [NoScaleOffset] _EmissionMap("Emission Map", 2D) = "white" {}

        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.12

        _HitFlash("Hit Flash", Range(0.0, 1.0)) = 0.0
        [HDR] _RimColor("Rim Color", Color) = (0, 0, 0, 0)
        _RimPower("Rim Power", Range(0.5, 8.0)) = 2.6
        [HideInInspector] _StatusTint("Status Tint (element statuses, alpha = strength)", Color) = (0, 0, 0, 0)
        [HideInInspector] _StatusIce("Status Ice (Frozen look, 0..1)", Range(0.0, 1.0)) = 0.0
        _HeightAO("Height AO Strength", Range(0.0, 0.8)) = 0.25
        _HeightAORange("Height AO Range", Range(0.05, 3.0)) = 0.75

        [Header(Pickup Motion (XP Crystals and Coins))]
        [Toggle(_PICKUP_MOTION)] _PickupMotion("Enable Pickup Bob & Spin", Float) = 0
        _BobAmplitude("Bob Amplitude (object units)", Range(0.0, 0.5)) = 0.1
        _BobSpeed("Bob Speed (rad/s)", Range(0.0, 10.0)) = 2.6
        _SpinSpeed("Spin Speed (deg/s)", Range(-360.0, 360.0)) = 90

        [Header(Grass wind)]
        [Toggle(_GRASS_WIND)] _GrassWind("Enable Grass Wind", Float) = 0
        _GrassWindAmplitude("Tip amplitude (m)", Range(0.0, 0.1)) = 0.045
        _GrassWindSpeed("Wind speed (rad/s)", Range(0.0, 6.0)) = 1.8
        _GrassWindScale("Spatial frequency (rad/m)", Range(0.01, 2.0)) = 0.35

        [HideInInspector] _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [HideInInspector] _MainTex("Legacy BaseMap", 2D) = "white" {}
        [HideInInspector] _Color("Legacy Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "SimpleLit"
            "IgnoreProjector" = "True"
        }
        LOD 200

        HLSLINCLUDE
        #include "ProjectBInstancing.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap);    SAMPLER(sampler_EmissionMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _EmissionColor;
            half4 _Color;
            half _Smoothness;
            half _HeightAO;
            half _HeightAORange;
            half _Cutoff;
            float _BobAmplitude;
            float _BobSpeed;
            float _SpinSpeed;
            float _GrassWindAmplitude;
            float _GrassWindSpeed;
            float _GrassWindScale;
            // Look props live in UnityPerMaterial in every pass and variant: one CBUFFER layout keeps VoxelLit on
            // the SRP Batcher (21.9). Per-object looks go through per-object materials (EnemyLookMaterials) or a
            // MaterialPropertyBlock (hero, bosses, barrels); instanced draws use no per-instance look arrays.
            half4 _BaseColor;
            half4 _RimColor;
            half _RimPower;
            half _HitFlash;
            half4 _StatusTint;
            half _StatusIce;
        CBUFFER_END

        #define VOXEL_BASE_COLOR  _BaseColor
        #define VOXEL_RIM_COLOR   _RimColor
        #define VOXEL_RIM_POWER   _RimPower
        #define VOXEL_HIT_FLASH   _HitFlash
        #define VOXEL_STATUS_TINT _StatusTint

        // Cheap 3D hash (no tables, no arrays: Mali / Adreno safe) for the frost patches of the Frozen look.
        half VoxelHash13(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return half(frac((p.x + p.y) * p.z));
        }

        // Pickup motion: zero-CPU vertical bob + spin around the object's Y axis, so collectible
        // XP crystals / coins read as interactive against static background props.
        // Phase is derived from the object's world origin so neighbouring pickups never move in sync.
        void ApplyPickupMotion(inout float3 positionOS, inout float3 normalOS)
        {
        #if defined(_PICKUP_MOTION)
            float3 originWS = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            float phase = originWS.x * 1.37 + originWS.z * 0.91;
            float angle = _Time.y * radians(_SpinSpeed) + phase;
            float s, c;
            sincos(angle, s, c);
            positionOS.xz = float2(positionOS.x * c - positionOS.z * s, positionOS.x * s + positionOS.z * c);
            normalOS.xz = float2(normalOS.x * c - normalOS.z * s, normalOS.x * s + normalOS.z * c);
            positionOS.y += (sin(_Time.y * _BobSpeed + phase) * 0.5 + 0.5) * _BobAmplitude;
        #endif
        }

        void ApplyGrassWind(inout float3 positionOS, float normalizedHeight)
        {
        #if defined(_GRASS_WIND)
            float2 originXZ = float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23);
            float2 phase = float2(dot(originXZ, float2(0.85, 0.53)), dot(originXZ, float2(-0.46, 0.89)))
                * _GrassWindScale + _Time.y * _GrassWindSpeed * float2(1.0, 0.73);
            float2 gust = sin(phase) * float2(0.85, 0.52);
            float bend = normalizedHeight * normalizedHeight * _GrassWindAmplitude;
            float3 offsetWS = float3(gust.x, 0.0, gust.y) * bend;
            positionOS += mul((float3x3)UNITY_MATRIX_I_M, offsetWS);
        #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex VoxelLitVertex
            #pragma fragment VoxelLitFragment

            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_vertex _PICKUP_MOTION
            #pragma shader_feature_local_vertex _GRASS_WIND

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            // No _ADDITIONAL_LIGHTS / _CLUSTER_LIGHT_LOOP on purpose. The game has no URP point or spot lights:
            // local light comes from ProjectBLocalLights (LocalLightService), so the URP light loop was dead code.
            // Its compiled form (a dynamically indexed temp array inside the loop) made the Adreno 640 driver
            // (Galaxy S10, Chrome / ANGLE) link a fragment shader that writes no pixels once the 21.7 status tint
            // was added: every VoxelLit object vanished on the phone with no error. Do not bring the loop back.
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ProjectBLocalLights.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float2 texcoord     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float2 uv           : TEXCOORD0;
                float3 positionWS   : TEXCOORD1;
                half3  normalWS     : TEXCOORD2;
                half3  vertexSH     : TEXCOORD3;
                float  positionOSY  : TEXCOORD4;
                half   fogFactor    : TEXCOORD5;
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord  : TEXCOORD6;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings VoxelLitVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = input.normalOS;
                ApplyPickupMotion(positionOS, normalOS);
                ApplyGrassWind(positionOS, input.texcoord.y);

                VertexPositionInputs posInputs = GetVertexPositionInputs(positionOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                output.uv = TRANSFORM_TEX(input.texcoord, _BaseMap);
                output.vertexSH = SampleSHVertex(output.normalWS);
                output.positionOSY = input.positionOS.y;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                output.shadowCoord = GetShadowCoord(posInputs);
                #endif

                return output;
            }

            half4 VoxelLitFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                half3 viewDirWS = SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS));

                half4 texCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half4 baseColor = VOXEL_BASE_COLOR;
                half3 albedo = texCol.rgb * baseColor.rgb;

                // Element status (Sprint 21.7): recolour the albedo towards the status hue, keeping the voxel
                // shading detail through its luminance. Frozen reads as ice, Tarred darkens, Wet goes dark blue.
                half4 statusTint = VOXEL_STATUS_TINT;
                half albedoLum = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                albedo = lerp(albedo, statusTint.rgb * (0.35h + albedoLum * 1.3h), saturate(statusTint.a));

                // Frozen (21.11): ice instead of a flat pale silhouette. The status colour becomes an ice ramp — deep
                // blue in the voxel's dark shades, pale cyan in its light ones — and the upward faces get patches of
                // white frost on a world grid of 0.16 m (a frozen enemy does not move, so the patches hold still).
                half ice = saturate(_StatusIce);
                half topFace = smoothstep(0.55h, 0.85h, normalWS.y);
                half frost = topFace * step(VoxelHash13(floor(input.positionWS * 6.25)), 0.55h) * ice;
                half3 icePale = lerp(statusTint.rgb, half3(1.0h, 1.0h, 1.0h), 0.4h);
                half3 iceBody = lerp(statusTint.rgb * 0.32h, icePale, saturate(albedoLum * 1.5h));
                albedo = lerp(albedo, iceBody, ice);
                albedo = lerp(albedo, half3(0.92h, 0.96h, 1.0h), frost);
                half iceGloss = ice * (1.0h - frost);

                // Subtle MagicaVoxel-style ground ambient occlusion near model base
                half heightFactor = saturate(half(input.positionOSY) / max(0.05h, _HeightAORange));
                half ao = lerp(1.0h - saturate(_HeightAO), 1.0h, heightFactor);

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                float4 shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                float4 shadowCoord = float4(0, 0, 0, 0);
                #endif

                Light mainLight = GetMainLight(shadowCoord);
                half mainAtten = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                half ndotl = saturate(dot(normalWS, mainLight.direction));
                half3 directDiffuse = mainLight.color * (ndotl * mainAtten);

                // Lightweight Blinn-Phong specular highlight for crisp voxel edges
                half3 halfVec = SafeNormalize(mainLight.direction + viewDirWS);
                half specPow = lerp(8.0h, 64.0h, saturate(_Smoothness));
                half spec = pow(saturate(dot(normalWS, halfVec)), float(specPow)) * _Smoothness * 0.35h * mainAtten;
                // Ice is glossy: a sharp, strong highlight on the bare (unfrosted) faces.
                spec += pow(saturate(dot(normalWS, halfVec)), 40.0) * 1.1h * mainAtten * iceGloss;
                half3 directSpec = mainLight.color * spec;

                // Lanterns, braziers, the hero pool and puddle glow (see the pragma note: no URP light loop here).
                directDiffuse += PBLocalLights(input.positionWS, normalWS);

                half3 ambient = SampleSHPixel(input.vertexSH, normalWS) * ao;
                half3 color = albedo * (ambient + directDiffuse) + directSpec;

                #ifdef _EMISSION
                half3 emissionTex = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb;
                color += emissionTex * _EmissionColor.rgb;
                #endif

                // Fresnel rim glow for Elites and Bosses without ground rings
                half4 rimCol = VOXEL_RIM_COLOR;
                half rim = pow(1.0h - saturate(dot(normalWS, viewDirWS)), max(0.5h, VOXEL_RIM_POWER));
                color += rimCol.rgb * (rim * rimCol.a * 1.45h);
                // The status hue also lights the silhouette, so statuses read at night.
                color += statusTint.rgb * (rim * saturate(statusTint.a) * 0.9h);

                // Ice glint: a thin bright band sweeping slowly across the frozen body. It needs no light, so the ice
                // reads at night; a touch of inner light keeps it from looking chalky.
                float glintPhase = dot(input.positionWS, float3(0.9, 0.6, 0.35)) * 0.8 - _Time.y * 0.45;
                half glint = saturate(1.0h - abs(half(frac(glintPhase)) - 0.5h) * 10.0h);
                color += icePale * (glint * 0.45h * iceGloss) + iceBody * (0.1h * ice);

                // True bright white hit-flash controlled per-instance via MaterialPropertyBlock
                half hitFlash = saturate(VOXEL_HIT_FLASH);
                color = lerp(color, half3(1.25h, 1.25h, 1.25h), hitFlash);

                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex VoxelShadowVertex
            #pragma fragment VoxelShadowFragment

            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma shader_feature_local_vertex _PICKUP_MOTION
            #pragma shader_feature_local_vertex _GRASS_WIND

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float2 texcoord     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings VoxelShadowVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = input.normalOS;
                ApplyPickupMotion(positionOS, normalOS);
                ApplyGrassWind(positionOS, input.texcoord.y);

                float3 positionWS = TransformObjectToWorld(positionOS);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 VoxelShadowFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex VoxelDepthVertex
            #pragma fragment VoxelDepthFragment

            #pragma multi_compile_instancing
            #pragma shader_feature_local_vertex _PICKUP_MOTION
            #pragma shader_feature_local_vertex _GRASS_WIND

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float2 texcoord     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings VoxelDepthVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = float3(0, 1, 0);
                ApplyPickupMotion(positionOS, normalOS);
                ApplyGrassWind(positionOS, input.texcoord.y);
                output.positionCS = TransformObjectToHClip(positionOS);
                return output;
            }

            half VoxelDepthFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // Normals for the PC renderer's SSAO (source: depth normals). VoxelLit has no fallback shader: Simple Lit
        // used to supply this pass and shipped in the Web build only for it (21.8).
        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex VoxelDepthNormalsVertex
            #pragma fragment VoxelDepthNormalsFragment

            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma shader_feature_local_vertex _PICKUP_MOTION
            #pragma shader_feature_local_vertex _GRASS_WIND

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float2 texcoord     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                half3 normalWS      : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings VoxelDepthNormalsVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionOS = input.positionOS.xyz;
                float3 normalOS = input.normalOS;
                ApplyPickupMotion(positionOS, normalOS);
                ApplyGrassWind(positionOS, input.texcoord.y);
                output.positionCS = TransformObjectToHClip(positionOS);
                output.normalWS = (half3)TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 VoxelDepthNormalsFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normalWS);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0.0h);
                #else
                return half4(normalWS, 0.0h);
                #endif
            }
            ENDHLSL
        }
    }

    Fallback Off
}
