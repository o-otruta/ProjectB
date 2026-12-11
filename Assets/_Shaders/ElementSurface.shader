Shader "ProjectB/ElementSurface"
{
    // Sprint 21.7g, 21.18: puddles of the element system (SurfaceVisuals). The ground is a map of 0.5 m cells
    // (SurfaceSystem); the cells around the camera live in a small global texture (_SurfaceMap: kind, side, signed
    // distance to the edge, splash and cross-fade per cell), and each kind is one mesh of the tiles it reaches. The
    // shader reads the four nearest cells, blends their edge distances and draws a smooth organic border, so a puddle
    // can have any shape and never shows its cells. All patterns come from a smooth tileable noise texture in world
    // space. Fire is scorched ground with flame bands licking up the screen and a burning edge (the flames themselves
    // are particles); poison is glowing toxic goo with domed bubbles; water is dark and glossy with caustics; live
    // current adds crackling arcs; tar is glossy black; ice is cracked and glinting. Liquids catch a stylised moon
    // glint from a fixed direction, so they read as wet under any lighting preset.
    // Enemy surfaces keep their colours and get a pulsing red outline (red = danger, CONTEXT §7).
    // Soft edge (_SurfaceEdge, from SurfaceVisualConfig): instead of a crisp border with a light rim the puddle fades
    // out over a band of that many metres centred on its border, in uneven patches, so it soaks into the ground; 0
    // keeps the crisp edge.
    // PROJECTB_FX_LITE (global, set by GraphicsQualityService on the cheap graphics levels): the same shapes, edges and
    // main patterns at about half the work per pixel. No local light pools, no moon glints (tar keeps a cheap sheen),
    // one noise layer where there were two, no fire embers, no forks on the bolts of live current.
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise (RG: fbm, B: cell point distance, A: cell border distance)", 2D) = "gray" {}
        [HDR] _Deep ("Deep", Color) = (0.004, 0.02, 0.09, 0.88)
        [HDR] _Mid ("Mid", Color) = (0.012, 0.055, 0.19, 0.78)
        [HDR] _Bright ("Bright", Color) = (0.25, 0.5, 0.9, 1)
        [HDR] _Accent ("Accent", Color) = (0.7, 0.85, 1, 1)
        [HDR] _Rim ("Rim", Color) = (0.35, 0.55, 0.85, 0.8)
        [HDR] _Danger ("Danger outline", Color) = (1, 0.07, 0.04, 1)
        _Pattern ("Scale (1/m), Flow speed, Edge wobble (m), Rim width (m)", Vector) = (0.4, 1, 0.28, 0.12)
        _Features ("Feature cell (m), Feature rate (1/s), Feature density, Feature size", Vector) = (0.7, 0.5, 0.45, 0)
        _Shading ("Unused, Depth range (m), Light response, Flash boost", Vector) = (0.7, 1.2, 0.6, 1)
        _Gloss ("Glint strength, Glint power, Normal strength, Halo alpha", Vector) = (1, 64, 2.5, 0.22)
        _Arcs ("Current: bolt cell (m), Zigzag (m), Share of cells with a bolt, Re-rolls per second", Vector) = (0.95, 0.09, 0.32, 9)
        [KeywordEnum(Fire, Poison, Water, Electric, Tar, Ice)] _Kind ("Kind", Float) = 2
    }

    SubShader
    {
        // Above ground marks (-30), below blob shadows and GroundFX telegraphs (-20).
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-25" "IgnoreProjector" = "True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma shader_feature_local _KIND_FIRE _KIND_POISON _KIND_WATER _KIND_ELECTRIC _KIND_TAR _KIND_ICE
            #pragma multi_compile _ PROJECTB_FX_LITE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ProjectBLocalLights.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);
            // The cell map around the camera (SurfaceMapTexture): R kind (bits 0-2), enemy side (3), outside the
            // puddle (4), previous kind (5-7); G signed edge distance (128 = edge); B splash and drying; A cross-fade.
            TEXTURE2D(_SurfaceMap);
            float4 _SurfaceMapInfo;   // window corner X, Z (cells), width, height (cells)
            float4 _SurfaceMapGrid;   // map origin (m), cells per metre, distance range (m), shrink of a drying cell (m)
            float4 _SurfaceEdge;      // soft edge of the hero's puddles (m), of enemy puddles (m), rim kept in a soft edge

            CBUFFER_START(UnityPerMaterial)
                float4 _Deep;
                float4 _Mid;
                float4 _Bright;
                float4 _Accent;
                float4 _Rim;
                float4 _Danger;
                float4 _Pattern;
                float4 _Features;
                float4 _Shading;
                float4 _Gloss;
                float4 _Arcs;
            CBUFFER_END

            #if defined(_KIND_FIRE)
                #define SURFACE_KIND 1.0
            #elif defined(_KIND_WATER)
                #define SURFACE_KIND 2.0
            #elif defined(_KIND_ICE)
                #define SURFACE_KIND 3.0
            #elif defined(_KIND_ELECTRIC)
                #define SURFACE_KIND 4.0
            #elif defined(_KIND_POISON)
                #define SURFACE_KIND 5.0
            #else
                #define SURFACE_KIND 6.0
            #endif

            #define NOISE(uv) SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, (uv))
            // Channel A (distance to a cell border) changes by this much per unit of noise uv: 8 cells per tile, the
            // largest border distance is 0.576 cells. Line widths come from it and the pixel footprint, not from
            // fwidth, which breaks down on the crease along a border (comb-like fringes).
            #define BORDER_GRAD 13.9

            struct Attributes
            {
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fog : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.fog = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            // One cell of the map as this kind sees it. s: signed distance to its edge (positive inside a puddle of
            // this kind, shrunk while the cell splashes out or dries); w: how much of the look is shown (cross-fade
            // into or out of this kind, drying); danger: enemy side; other: inside a puddle of another kind (the edge
            // there is shared, so it must not wobble); flash: the cell just appeared or changed.
            void ReadCell(float2 cell, out float s, out float w, out float danger, out float other, out float flash)
            {
                s = -_SurfaceMapGrid.z;
                w = 1.0;
                danger = 0.0;
                other = 0.0;
                flash = 0.0;
                float2 rel = cell - _SurfaceMapInfo.xy;
                if (rel.x < 0.0 || rel.y < 0.0 || rel.x >= _SurfaceMapInfo.z || rel.y >= _SurfaceMapInfo.w) return;
                float2 t = cell - _SurfaceMapInfo.zw * floor(cell / _SurfaceMapInfo.zw);
                float4 v = LOAD_TEXTURE2D(_SurfaceMap, int2(t));
                float r = floor(v.r * 255.0 + 0.5);
                float g = floor(v.g * 255.0 + 0.5);
                float kind = fmod(r, 8.0);
                float flags = floor(r / 8.0);
                float enemy = fmod(flags, 2.0);
                float outside = fmod(floor(flags * 0.5), 2.0);
                float prev = floor(r / 32.0);
                float d = g < 0.5 ? -_SurfaceMapGrid.z : (g - 128.0) * (_SurfaceMapGrid.z / 127.0);
                float presence = v.b * 1.1;
                float crossFade = v.a;
                bool filled = outside < 0.5 && kind > 0.5;
                bool sameKind = abs(kind - SURFACE_KIND) < 0.5;
                bool mine = filled && sameKind;
                bool was = filled && !sameKind && abs(prev - SURFACE_KIND) < 0.5 && crossFade < 0.999;
                if (mine || was)
                {
                    s = d - (1.0 - presence) * _SurfaceMapGrid.w;
                    bool changed = prev > 0.5 && abs(prev - kind) > 0.5;
                    w = (mine ? (changed ? crossFade : 1.0) : 1.0 - crossFade) * saturate(presence * 2.0);
                    flash = mine ? 1.0 - crossFade : 0.0;
                    danger = enemy;
                }
                else
                {
                    s = -abs(d);
                    other = filled ? 1.0 : 0.0;
                    danger = (kind > 0.5 && sameKind) ? enemy : 0.0;
                }
            }

            // Four hashes of a world cell (Dave Hoskins, no sine). Used only for timing and placing round features,
            // never as a colour per cell, so cells never show.
            float4 Hash4(float2 cell)
            {
                float4 p4 = frac(cell.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099));
                p4 += dot(p4, p4.wzxy + 33.33);
                return frac((p4.xxyz + p4.yzzw) * p4.zywx);
            }

            float Hash1(float n)
            {
            #if defined(PROJECTB_FX_LITE)
                // Sine-free (Dave Hoskins): the bolts call this a few dozen times per pixel, and sin is a slow
                // transcendental on mobile GPUs. Other random numbers, the same kind of bolts.
                n = frac(n * 0.1031);
                n *= n + 33.33;
                n *= n + n;
                return frac(n);
            #else
                return frac(sin(n * 12.9898) * 43758.5453);
            #endif
            }

            // Normal of a gently rolling liquid: finite differences of the smooth noise read from a coarse mip, so
            // only the broad swells tilt it (texture space uv; strength ~2-3 gives swells of up to ~30 degrees).
            float3 LiquidNormal(float2 uv, float strength, out float height)
            {
                const float lod = 2.0;
                const float e = 2.0 / 64.0;
                height = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv, lod).r;
                float hx = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv + float2(e, 0.0), lod).r;
                float hz = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv + float2(0.0, e), lod).r;
                return normalize(float3((height - hx) * strength, 1.0, (height - hz) * strength));
            }

            // Stylised moon glint from a fixed direction, independent of the lighting preset. The half vector sits
            // about 26 degrees off the vertical for the top-down camera, so flat liquid stays dark and only the
            // swells facing the moon light up.
            float Glint(float3 normal, float3 viewDir, float power)
            {
                const float3 lightDir = float3(0.55, 0.35, 0.75);
                float3 h = normalize(normalize(lightDir) + viewDir);
                return pow(saturate(dot(normal, h)), power);
            }

            // Domed bubbles in jittered world cells: each swells, then pops into a fading ring. A bubble never
            // reaches the edge of its cell and anti-aliasing uses the continuous coordinate, so cells never show.
            void Bubbles(float2 p, float cellSize, float rate, float density, float maxRadius, float t,
                out float dome, out float outline, out float popRing, out float glint)
            {
                float2 cp = p / cellSize;
                float2 cell = floor(cp);
                float2 f = cp - cell;
                float4 h = Hash4(cell + 17.0);
                float present = step(h.z, density);
                float margin = min(0.49, maxRadius * 1.6 + 0.05);
                float2 centre = margin + frac(h.ww * float2(7.13, 3.71) + h.zx) * (1.0 - 2.0 * margin);
                float life = frac(t * rate * (0.65 + 0.7 * h.x) + h.y);
                float grow = maxRadius * smoothstep(0.0, 0.82, life);
                float pop = smoothstep(0.84, 1.0, life);
                float pixel = length(fwidth(cp)) * 0.75 + 1e-4;
                float dist = length(f - centre);
                float alive = (1.0 - pop) * present * step(0.02, grow);
                dome = (1.0 - smoothstep(grow - pixel, grow + pixel, dist)) * alive;
                outline = (1.0 - smoothstep(pixel * 0.5, pixel * 1.8 + 0.012, abs(dist - grow))) * alive;
                float ringRadius = grow + pop * maxRadius * 0.6;
                popRing = (1.0 - smoothstep(pixel, pixel * 2.5 + 0.02, abs(dist - ringRadius))) * present
                    * saturate(pop * (1.0 - pop) * 4.0);
                float2 spot = centre + float2(-0.38, 0.38) * grow;
                float spotRadius = grow * 0.26;
                glint = (1.0 - smoothstep(spotRadius - pixel, spotRadius + pixel, length(f - spot))) * alive;
            }

            // Expanding rings from random points (drops on water), kept inside their cell.
            float Ripples(float2 p, float cellSize, float rate, float density, float t)
            {
                float2 cp = p / cellSize;
                float2 cell = floor(cp);
                float2 f = cp - cell;
                float4 h = Hash4(cell + 3.1);
                float present = step(h.z, density);
                float2 centre = 0.3 + 0.4 * frac(h.ww * float2(5.31, 2.17) + h.zx);
                float life = frac(t * rate * (0.7 + 0.6 * h.x) + h.y);
                float radius = life * 0.3;
                float pixel = length(fwidth(cp)) * 0.75 + 1e-4;
                float ring = 1.0 - smoothstep(pixel, pixel * 2.0 + 0.02, abs(length(f - centre) - radius));
                return ring * (1.0 - life) * present;
            }

            // Tiny star glints that twinkle one at a time.
            float Sparkles(float2 p, float cellSize, float rate, float density, float t)
            {
                float2 cp = p / cellSize;
                float2 cell = floor(cp);
                float2 f = cp - cell;
                float4 h = Hash4(cell + 41.7);
                float present = step(h.z, density);
                float2 centre = 0.25 + 0.5 * frac(h.ww * float2(3.17, 6.29) + h.yx);
                float phase = frac(t * rate * (0.6 + 0.8 * h.x) + h.y);
                float twinkle = pow(saturate(sin(phase * 3.14159265)), 12.0);
                float pixel = length(fwidth(cp)) * 0.75 + 1e-4;
                float2 d = abs(f - centre);
                // A small four-pointed star: a dot plus two thin bars.
                float star = max(1.0 - smoothstep(pixel, pixel * 2.5, length(d)),
                    (1.0 - smoothstep(pixel * 0.6, pixel * 1.4, min(d.x, d.y))) * (1.0 - smoothstep(0.0, 0.07, max(d.x, d.y))));
                return star * twinkle * present;
            }

            // Offset of a zigzag bolt at s (0..len) from its straight line: random vertices every seg (plus a finer
            // octave), pinned at both ends; slope is d(offset)/ds of the main octave, for an even line width.
            float BoltOffset(float s, float len, float amp, float seg, float seed, out float slope)
            {
                float env = sin(3.14159265 * s / len);
                float u = s / seg;
                float i = floor(u);
                float h0 = Hash1(i + seed) - 0.5;
                float h1 = Hash1(i + 1.0 + seed) - 0.5;
                float u2 = u * 2.6 + 0.37;
                float i2 = floor(u2);
                float g0 = Hash1(i2 + seed * 1.37 + 57.0) - 0.5;
                float g1 = Hash1(i2 + 1.0 + seed * 1.37 + 57.0) - 0.5;
                slope = ((h1 - h0) + (g1 - g0) * 0.9) * amp * env / seg;
                return (lerp(h0, h1, u - i) + lerp(g0, g1, u2 - i2) * 0.35) * amp * env;
            }

            // Distance from p to a zigzag bolt that starts at a and runs len along dir; along: position on it (0..1).
            float BoltDistance(float2 p, float2 a, float2 dir, float len, float amp, float seg, float seed, out float along)
            {
                float2 rel = p - a;
                float s = dot(rel, dir);
                float side = rel.y * dir.x - rel.x * dir.y;
                float sc = clamp(s, 0.0, len);
                float slope;
                float offset = BoltOffset(sc, len, amp, seg, seed, slope);
                along = sc / len;
                return length(float2(abs(side - offset) * rsqrt(1.0 + slope * slope), s - sc));
            }

            // The bolt of one grid cell (all in cell units): present in a share of the cells, re-rolled at its own pace,
            // a random spot, direction and length, sometimes a fork from its middle. Keeps the nearest distance and
            // the brightest tapered core.
            void CellBolt(float2 cell, float2 c, float t, float4 arcs, float cellM, float pxCells,
                inout float nearest, inout float core, inout float glow)
            {
                float4 pace = Hash4(cell + 91.7);
                float roll = floor(t * arcs.w * (0.75 + 0.5 * pace.y) + pace.x);
                float4 h = Hash4(cell + roll * float2(17.31, 29.73));
                if (h.z >= arcs.z) return;
                float angle = h.w * 6.2831853;
                float2 dir = float2(cos(angle), sin(angle));
                float len = 0.6 + 0.4 * frac(h.x * 7.31 + h.y * 3.17);
                float2 a = cell + 0.3 + 0.4 * h.xy - dir * len * 0.5;
                float amp = arcs.y / cellM;
                float seg = 0.14 / cellM;
                float seed = dot(h.xy, float2(91.3, 47.9)) + roll * 3.7;
                float bright = 0.65 + 0.35 * frac(h.x * 13.7 + h.y * 7.3 + roll * 0.618);
                float along;
                float d = BoltDistance(c, a, dir, len, amp, seg, seed, along);
                float taper = sqrt(saturate(sin(3.14159265 * along)));
                float dpx = d / pxCells;
                nearest = min(nearest, d * cellM / bright);
                core = max(core, saturate(1.9 * taper * bright - dpx + 0.5));
                glow = max(glow, exp2(-dpx * 0.32) * bright * taper);

            #if !defined(PROJECTB_FX_LITE)
                float4 f = Hash4(cell + roll * float2(5.13, 11.71) + 3.3);
                if (f.x < 0.65)
                {
                    float sb = (0.3 + 0.4 * f.y) * len;
                    float slopeB;
                    float2 normal = float2(-dir.y, dir.x);
                    float2 start = a + dir * sb + normal * BoltOffset(sb, len, amp, seg, seed, slopeB);
                    float turn = (f.z < 0.5 ? -1.0 : 1.0) * (0.45 + 0.5 * f.w);
                    float cs = cos(turn), sn = sin(turn);
                    float2 forkDir = float2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
                    float forkLen = (0.28 + 0.22 * f.y) * len;
                    float forkAlong;
                    float df = BoltDistance(c, start, forkDir, forkLen, amp * 0.7, seg * 0.8, seed + 13.1, forkAlong);
                    // A fork is thick at its root and thins out to its tip.
                    float forkTaper = saturate(1.0 - forkAlong) * 0.8;
                    float dfpx = df / pxCells;
                    nearest = min(nearest, df * cellM / (bright * 0.8));
                    core = max(core, saturate(1.5 * forkTaper * bright - dfpx + 0.5) * step(0.05, forkTaper));
                    glow = max(glow, exp2(-dfpx * 0.38) * bright * forkTaper);
                }
            #endif
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.positionWS.xz;

                // The four nearest cells, blended (their centres are half a cell off the cell corners).
                float2 c = (p - _SurfaceMapGrid.x) * _SurfaceMapGrid.y - 0.5;
                float2 c0 = floor(c);
                float2 f = c - c0;
                float s00, w00, g00, o00, h00;
                float s10, w10, g10, o10, h10;
                float s01, w01, g01, o01, h01;
                float s11, w11, g11, o11, h11;
                ReadCell(c0, s00, w00, g00, o00, h00);
                ReadCell(c0 + float2(1.0, 0.0), s10, w10, g10, o10, h10);
                ReadCell(c0 + float2(0.0, 1.0), s01, w01, g01, o01, h01);
                ReadCell(c0 + float2(1.0, 1.0), s11, w11, g11, o11, h11);
                float4 bx = float4(1.0 - f.x, f.x, 1.0 - f.x, f.x) * float4(1.0 - f.y, 1.0 - f.y, f.y, f.y);
                float signedDist = dot(bx, float4(s00, s10, s01, s11));
                // Far from any edge of this kind: nothing to draw (the widest soft edge, wobble and halo reach ~1.2 m).
                clip(signedDist + 1.6);
                float shown = dot(bx, float4(w00, w10, w01, w11));
                float danger = saturate(dot(bx, float4(g00, g10, g01, g11)));
                float other = dot(bx, float4(o00, o10, o01, o11));
                float flash = saturate(dot(bx, float4(h00, h10, h01, h11)));
                // Distance outside the puddle (negative inside), as the looks below expect.
                float d = -signedDist;

                float t = _Time.y;

                // Organic edge from smooth noise in world space, drifting slowly (fire flickers faster). Where two
                // kinds meet, the edge is shared and does not wobble (each kind would wobble it its own way).
            #if defined(_KIND_FIRE)
                float2 wobbleUv = p * 0.31 + float2(0.37, -t * 0.22);
            #else
                float2 wobbleUv = p * 0.23 + float2(0.37, 0.11) + t * float2(0.010, 0.007);
            #endif
                float wobbleAmount = _Pattern.z * (1.0 - saturate(other * 2.0));
                float wobble = NOISE(wobbleUv).r;
                float e = d + (wobble - 0.5) * wobbleAmount;
                float pixel = max(fwidth(e), 1e-4);
                // Enemy surfaces: a pulsing red outline straddling the edge (the border itself, also under a soft fade).
                float band = 1.0 - smoothstep(0.035, 0.035 + pixel * 1.5, abs(e - 0.01));
                float outline = band * danger * (0.75 + 0.25 * sin(t * 8.8));

                float feather = lerp(_SurfaceEdge.x, _SurfaceEdge.y, danger);
                // Wet halo: liquids darken the ground just past their edge, so they sit on it.
                float haloWidth = 0.16;
                float rimWidth = max(0.02, _Pattern.w);
                float rimKept = 1.0;
                float inside;
                float halo;
                if (feather > 0.0)
                {
                    // Soft edge: the puddle fades out over the band centred on its border, half opaque on the border
                    // itself, so the look still covers the area it acts on. The border is shaped from coarse mips only
                    // (explicit LOD: no gradients in a branch) and gently: an offset that changes faster than the
                    // distance itself would squeeze the fade into a hard contour in one place and spread it into a flat
                    // veil in another. So the soak lobes grow with the band (about 3 bands long, up to a quarter band
                    // deep) and the wobble keeps only its base octave (~1.1 m) at about half strength. The light rim
                    // spreads over the inner half of the band and keeps only its share.
                    float wobbleSoft = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, wobbleUv, 4.0).r;
                #if defined(PROJECTB_FX_LITE)
                    float soak = 0.5;
                #else
                    float soak = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex,
                        p * (0.06 / max(feather, 0.5)) + float2(0.71, 0.29), 3.0).g;
                #endif
                    float soakAmount = 1.0 - saturate(other * 2.0);
                    e = d + ((wobbleSoft - 0.5) * wobbleAmount * 0.6 + (soak - 0.5) * feather * 0.5 * soakAmount);
                    float x = saturate(0.5 - e / feather);
                    inside = x * x * (3.0 - 2.0 * x);
                    halo = _Gloss.w * (1.0 - smoothstep(-0.5 * feather, 0.5 * feather + haloWidth, e)) * (1.0 - inside);
                    rimWidth += 0.5 * feather;
                    rimKept = _SurfaceEdge.z;
                }
                else
                {
                    inside = saturate(0.5 - e / pixel);
                    halo = _Gloss.w * (1.0 - smoothstep(0.0, haloWidth, e)) * (1.0 - inside);
                }
                clip((inside + halo + outline) * shown - 0.001);

                float depth = saturate(-e / max(0.05, _Shading.y));
                float rim = (1.0 - smoothstep(0.0, rimWidth, -e)) * rimKept;
                float2 q = p * _Pattern.x;
                float speed = _Pattern.y;
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                // Metres per pixel (the longer axis of the footprint).
                float pxM = max(length(ddx(p)), length(ddy(p)));

                float3 color = _Mid.rgb;
                float alpha = _Mid.a;
                float3 emission = 0.0;

            #if defined(_KIND_FIRE)
                // Scorched ground under flame bands that lick up the screen (+Z) through a slowly warping field,
                // hotter towards the middle, a burning edge, embers twinkling in the char between the flames.
                // The field is stretched along Z, so the bright bands are tongues that lick up the screen.
                float2 fq = float2(q.x, q.y * 0.55);
                float2 warp = NOISE(fq * 0.55 + float2(0.0, -t * 0.06 * speed)).rg - 0.5;
                float n1 = NOISE(fq * 1.2 + warp * 0.8 + float2(0.0, -t * 0.32 * speed)).r;
            #if defined(PROJECTB_FX_LITE)
                // The second channel of the slow warp stands in for the fast fine layer.
                float n2 = warp.y + 0.5;
            #else
                float n2 = NOISE(fq * 2.8 + warp * 1.4 + float2(0.53, -t * 0.8 * speed)).g;
            #endif
                float heat = n1 * 0.68 + n2 * 0.32 + (depth - 0.45) * 0.14;
                // The burning front: a line inside a crisp edge, a broad glow (the rim's share) in a soft one.
                float front = exp2(-abs(e + 0.13 + 0.3 * feather) * 13.0 / (1.0 + 2.5 * feather))
                    * smoothstep(0.0, 0.05 + 0.3 * feather, -e) * rimKept;
                heat = max(heat, front * (0.64 + 0.2 * n2));
                heat = saturate(heat + flash * 0.15);
                float smolder = smoothstep(0.42, 0.56, heat);
                float b1 = smoothstep(0.56, 0.61, heat);
                float b2 = smoothstep(0.66, 0.71, heat);
                float b3 = smoothstep(0.76, 0.80, heat);
                float b4 = smoothstep(0.86, 0.90, heat);
                color = _Deep.rgb;
                alpha = _Deep.a * smoothstep(0.0, 0.35, -e);
                float3 glow = _Mid.rgb * (b1 + smolder * 0.22 * (1.0 - b1));
                glow = lerp(glow, _Bright.rgb, b2);
                glow = lerp(glow, _Accent.rgb, b3);
                glow = lerp(glow, _Rim.rgb, b4);
            #if defined(PROJECTB_FX_LITE)
                float ember = 0.0;
            #else
                float2 cq = q * _Features.x + float2(0.0, -t * 0.15 * speed);
                float cells = NOISE(cq).b;
                float twinkle = NOISE(cq * 0.43 + float2(t * 0.8, -t * 0.5)).g;
                float ember = (1.0 - smoothstep(_Features.w, _Features.w + 0.06, cells)) * smoothstep(0.5, 0.78, twinkle)
                    * (1.0 - b1);
            #endif
                emission = glow + _Accent.rgb * ember * _Features.z;
                alpha = max(alpha, saturate(b1 + ember) * 0.92);

            #elif defined(_KIND_POISON)
                // Toxic goo: a slow swirl with luminous streaks, a wet glint, domed bubbles that pop, a bright meniscus.
                float2 warp = NOISE(q * 0.5 + t * float2(0.020, 0.013) * speed).rg - 0.5;
                float swirl = NOISE(q * 1.1 + warp * 1.3 + float2(t * 0.03, -t * 0.02) * speed).r;
                color = lerp(_Deep.rgb, _Mid.rgb, smoothstep(0.1, 0.9, swirl));
                color = lerp(color, _Deep.rgb, smoothstep(0.4, 1.0, depth) * 0.25);
                alpha = lerp(_Mid.a, _Deep.a, depth);
                float inner = smoothstep(0.05, 0.3, depth);
                // A faint glow of its own plus luminous streaks: toxic, readable at night.
                emission = _Accent.rgb * (0.05 + smoothstep(0.78, 0.94, swirl) * 0.3) * inner;
            #if !defined(PROJECTB_FX_LITE)
                float height;
                float3 normal = LiquidNormal(q * 0.9 + warp * 0.6 + float2(-t * 0.03, t * 0.02) * speed, _Gloss.z, height);
                emission += _Bright.rgb * Glint(normal, viewDir, _Gloss.y) * _Gloss.x * inner;
            #endif
                float dome, bubbleEdge, popRing, glint;
                Bubbles(p, _Features.x, _Features.y, _Features.z, _Features.w, t, dome, bubbleEdge, popRing, glint);
                float deep = smoothstep(0.12, 0.4, depth);
                color = lerp(color, _Mid.rgb * 1.8, dome * 0.65 * deep);
                color = lerp(color, _Deep.rgb * 0.5, bubbleEdge * 0.7 * deep);
                emission += _Accent.rgb * (popRing * 0.6 + glint * 1.1) * deep;
                emission += _Rim.rgb * rim * _Rim.a * (1.0 + flash);
                alpha = max(alpha, rim * 0.92);

            #elif defined(_KIND_WATER) || defined(_KIND_ELECTRIC)
                // Water: dark and deeper in the middle, patches of caustics, a moving glint, drop ripples, a foam edge.
                // The caustic web is bent by a coarse mip (never folds) and brightest where its lines meet, with an
                // uneven brightness along it, so it reads as light on water rather than a net of cells.
                float2 causticBend = (SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex,
                    q * 0.6 + t * float2(0.012, -0.009) * speed, 3.0).rg - 0.5) * 0.06;
                float4 cn1 = NOISE(q + causticBend + t * float2(0.022, 0.016) * speed);
                float w1 = BORDER_GRAD * _Pattern.x * pxM;
                float junction1 = lerp(0.45, 1.25, smoothstep(0.45, 0.9, cn1.b));
            #if defined(PROJECTB_FX_LITE)
                // One web, a little brighter, still in patches.
                float caustic = (1.0 - smoothstep(w1 * 0.5, w1 * 2.0 + 0.025, cn1.a)) * 0.8 * junction1;
                caustic *= smoothstep(0.42, 0.78, NOISE(q * 0.45 + t * float2(-0.010, 0.012) * speed).g) * 0.7;
            #else
                float4 cn2 = NOISE(q * 1.43 + causticBend * 1.3 + float2(0.41, 0.17) - t * float2(0.018, 0.027) * speed);
                float w2 = BORDER_GRAD * _Pattern.x * 1.43 * pxM;
                float junction2 = lerp(0.45, 1.25, smoothstep(0.45, 0.9, cn2.b));
                float caustic = (1.0 - smoothstep(w1 * 0.5, w1 * 2.0 + 0.025, cn1.a)) * 0.65 * junction1
                    + (1.0 - smoothstep(w2 * 0.5, w2 * 2.0 + 0.02, cn2.a)) * 0.3 * junction2;
                caustic *= smoothstep(0.42, 0.78, NOISE(q * 0.45 + t * float2(-0.010, 0.012) * speed).g)
                    * lerp(0.35, 1.0, NOISE(q * 1.7 + 0.29).r);
            #endif
            #if defined(_KIND_ELECTRIC)
                // Under live current the bolts carry the look; a busy web of caustics would compete with them.
                caustic *= 0.35;
            #endif
                color = lerp(_Mid.rgb, _Deep.rgb, depth);
                alpha = lerp(_Mid.a, _Deep.a, depth);
                float inner = smoothstep(0.08, 0.35, depth);
                color += _Bright.rgb * caustic * 0.26 * inner;
            #if defined(PROJECTB_FX_LITE)
                emission = 0.0;
            #else
                float height;
                float3 normal = LiquidNormal(q * 0.8 + t * float2(0.025, -0.02) * speed, _Gloss.z, height);
            #if defined(_KIND_ELECTRIC)
                // Accent is the colour of the arcs; the moon glint stays a soft blue.
                float3 glintColor = _Bright.rgb * 0.6;
            #else
                float3 glintColor = _Accent.rgb;
            #endif
                emission = glintColor * Glint(normal, viewDir, _Gloss.y) * _Gloss.x * inner;
            #endif
                float ripple = Ripples(p, _Features.x, _Features.y, _Features.z, t);
                emission += _Bright.rgb * ripple * 0.35 * inner;
                emission += _Rim.rgb * rim * _Rim.a;
                alpha = max(alpha, rim * 0.85);
            #if defined(_KIND_ELECTRIC)
                // Current: short jagged bolts crackle across the water. Each cell of a world grid (_Arcs.x metres)
                // holds at most one bolt at a time: a zigzag polyline pinned at both ends, sometimes with a fork,
                // re-rolled at its own pace about _Arcs.w times a second, so bolts flick on and off all over the puddle.
                // The distance to a bolt is analytic, so the lines stay crisp at any zoom; a soft glow and a lit patch
                // of water surround each bolt, the caustics and the rim strobe with the current and everything flares
                // when it arrives.
                float cellM = max(0.3, _Arcs.x);
                float2 cc = p / cellM;
                float2 corner = floor(cc - 0.5);
                float pxCells = pxM / cellM;
                float nearest = 1e3;
                float core = 0.0;
                float boltGlow = 0.0;
                // One copy of the bolt code in a loop over the 2x2 cells, not four inlined copies: unrolled, this
                // variant was 69 KB of GLSL and the browser spent ~0.4 s compiling it on the loading screen.
                [loop]
                for (int k = 0; k < 4; k++)
                    CellBolt(corner + float2(k & 1, k >> 1), cc, t, _Arcs, cellM, pxCells, nearest, core, boltGlow);
                float aura = exp2(-nearest / 0.06);
                float strobe = 0.6 + 0.4 * Hash1(floor(t * 13.0));
                float charged = smoothstep(0.03, 0.2, depth);
                float boost = (1.0 + flash * _Shading.w) * charged;
                color += _Bright.rgb * 0.03 * strobe * charged;
                emission += _Accent.rgb * core * boost;
                emission += _Bright.rgb * (boltGlow * 0.8 + aura * 0.35) * boost;
                emission += _Rim.rgb * rim * (0.25 + 0.55 * strobe) * (1.0 + flash * _Shading.w);
                alpha = max(alpha, saturate(core + boltGlow * 0.5) * 0.85 * charged);
            #endif

            #elif defined(_KIND_TAR)
                // Tar: glossy black with amber glints, faint brown body, lazy bubbles and a sticky brown lip.
                float2 warp = NOISE(q * 0.5 + t * float2(0.008, 0.005) * speed).rg - 0.5;
                color = _Deep.rgb;
                alpha = _Deep.a;
                float inner = smoothstep(0.05, 0.3, depth);
                float2 tarUv = q * 0.75 + warp * 0.8 + float2(t * 0.010, -t * 0.007) * speed;
            #if defined(PROJECTB_FX_LITE)
                // Tar has no other highlight, so it keeps a cheap sheen: the swells that rise towards the moon, from
                // two coarse samples instead of a normal and a glint.
                float height = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, tarUv, 2.0).r;
                float towardsMoon = SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, tarUv - float2(0.035, 0.05), 2.0).r;
                float sheen = saturate((height - towardsMoon) * _Gloss.z * 3.0 - 0.25);
                color += _Mid.rgb * smoothstep(0.55, 0.9, height) * 0.3;
                emission = _Bright.rgb * sheen * sheen * _Gloss.x * 0.8 * inner;
            #else
                float height;
                float3 normal = LiquidNormal(tarUv, _Gloss.z, height);
                color += _Mid.rgb * smoothstep(0.55, 0.9, height) * 0.3;
                emission = _Bright.rgb * Glint(normal, viewDir, _Gloss.y) * _Gloss.x * inner;
            #endif
                float dome, bubbleEdge, popRing, glint;
                Bubbles(p, _Features.x, _Features.y, _Features.z, _Features.w, t, dome, bubbleEdge, popRing, glint);
                float deep = smoothstep(0.15, 0.45, depth);
                color = lerp(color, _Mid.rgb * 0.7, popRing * 0.6 * deep);
                emission += _Bright.rgb * glint * 0.7 * deep;
                color = lerp(color, _Rim.rgb, rim * 0.85);
                alpha = max(alpha, rim * _Rim.a);

            #elif defined(_KIND_ICE)
                // Ice: a translucent sheet with a few long cracks (coarse cell borders, gently bent so they are not
                // straight polygons) in patches, finer branches only next to them, frost, a frosted rim, glints and
                // sparkles. The bend comes from a coarse mip, so it never folds the lines.
                float2 iceBend = (SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, q * 0.7 + 2.9, 3.0).rg - 0.5) * 0.06;
                float cr1 = NOISE(q * 0.75 + iceBend + float2(0.13, 0.71)).a;
                float pw1 = BORDER_GRAD * _Pattern.x * 0.75 * pxM;
                float crackMask = smoothstep(0.42, 0.68, NOISE(q * 0.5 + 3.7).g);
                float mainCrack = (1.0 - smoothstep(pw1 * 0.8, pw1 * 2.0 + 0.008, cr1)) * crackMask;
            #if defined(PROJECTB_FX_LITE)
                // Long cracks only; the frost grain comes from the crack field instead of its own layer.
                float crack = mainCrack;
                float frost = 0.35 + 0.3 * cr1;
            #else
                float cr2 = NOISE(q * 2.1 + iceBend * 2.0 + float2(0.57, 0.29)).a;
                float pw2 = BORDER_GRAD * _Pattern.x * 2.1 * pxM;
                float nearCrack = 1.0 - smoothstep(0.05, 0.3, cr1);
                float branchCrack = (1.0 - smoothstep(pw2 * 0.5, pw2 * 1.4, cr2)) * crackMask * nearCrack * 0.6;
                float crack = saturate(mainCrack + branchCrack);
                float frost = NOISE(q * 3.0).r;
            #endif
                color = lerp(_Mid.rgb, _Deep.rgb, depth * 0.7) * (0.9 + 0.2 * frost);
                alpha = lerp(_Mid.a, _Deep.a, depth);
                color = lerp(color, _Bright.rgb, crack * 0.85);
                float frostEdge = rim * (0.55 + 0.45 * frost);
                color = lerp(color, _Rim.rgb, frostEdge);
                alpha = max(alpha, frostEdge * _Rim.a);
                float inner = smoothstep(0.05, 0.3, depth);
            #if defined(PROJECTB_FX_LITE)
                emission = 0.0;
            #else
                float height;
                float3 normal = LiquidNormal(q * 0.7 + 1.3, _Gloss.z, height);
                emission = _Accent.rgb * Glint(normal, viewDir, _Gloss.y) * _Gloss.x * inner;
            #endif
                emission += _Accent.rgb * Sparkles(p, _Features.x, _Features.y, _Features.z, t) * inner;
                emission += _Rim.rgb * flash * rim;
            #endif

                // Nearby light pools (hero light, lanterns, burning ground) brighten the liquid, not its glow.
            #if defined(PROJECTB_FX_LITE)
                float3 litColor = color;
            #else
                half3 local = PBLocalLights(float3(p.x, 0.05, p.y), half3(0.0h, 1.0h, 0.0h));
                float3 litColor = color * (1.0 + (float3)local * _Shading.z);
            #endif
                alpha = saturate(alpha);
                float3 premul = (litColor * alpha + emission) * inside;
                alpha *= inside;
                // The halo only darkens what is under it.
                alpha += halo * (1.0 - alpha);
                float pulse = outline;
                premul = lerp(premul, _Danger.rgb * (0.8 + 0.4 * pulse), pulse);
                alpha = lerp(alpha, 1.0, pulse);

                premul *= shown;
                alpha *= shown;
                premul = MixFogColor(premul, unity_FogColor.rgb * alpha, input.fog);
                return half4(premul, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
