#ifndef PROJECTB_INSTANCING_INCLUDED
#define PROJECTB_INSTANCING_INCLUDED

// Include before URP's Core.hlsl in every instanced project shader.
// WebGL: SRP declares the per-instance arrays with 2 elements and the player rebuilds each instanced program at its
// batch size of 32, so every one compiled twice, the first copy also in the Boot shader warmup (21.8). A fixed size of
// 32 compiles it once. Other platforms keep their flexible batch size.
#if defined(SHADER_API_GLES3) && !defined(UNITY_FORCE_MAX_INSTANCE_COUNT)
    #define UNITY_FORCE_MAX_INSTANCE_COUNT 32
#endif

#endif
