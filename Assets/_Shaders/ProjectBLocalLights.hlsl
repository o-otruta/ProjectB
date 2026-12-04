#ifndef PROJECTB_LOCAL_LIGHTS_INCLUDED
#define PROJECTB_LOCAL_LIGHTS_INCLUDED

// Sprint 20.2: authored local light pools (hero light now, lanterns in 20.6).
// Filled by LocalLightService as globals; independent of URP additional lights, so the look is the same
// on Forward (Web / mobile) and Forward+ (PC) and there is no per-object light limit.
// _PBLocalLightPos[i]   : xyz = world position, w = 1 / radius^2
// _PBLocalLightColor[i] : rgb = linear colour x intensity (multiplies albedo)
#define PB_MAX_LOCAL_LIGHTS 8

float4 _PBLocalLightPos[PB_MAX_LOCAL_LIGHTS];
float4 _PBLocalLightColor[PB_MAX_LOCAL_LIGHTS];
float _PBLocalLightCount;

// Smooth (1 - d^2/r^2)^2 pool with a wrapped N.L, so tops and sides of voxels both catch the light.
half3 PBLocalLights(float3 positionWS, half3 normalWS)
{
    half3 sum = half3(0.0h, 0.0h, 0.0h);
    int count = (int)_PBLocalLightCount;
    [loop] for (int i = 0; i < PB_MAX_LOCAL_LIGHTS; i++)
    {
        if (i >= count) break;
        float3 toLight = _PBLocalLightPos[i].xyz - positionWS;
        float d2 = dot(toLight, toLight);
        half falloff = (half)saturate(1.0 - d2 * _PBLocalLightPos[i].w);
        falloff *= falloff;
        half ndotl = saturate(dot(normalWS, (half3)(toLight * rsqrt(max(d2, 1e-4)))));
        sum += (half3)_PBLocalLightColor[i].rgb * (falloff * (0.35h + 0.65h * ndotl));
    }
    return sum;
}

#endif
