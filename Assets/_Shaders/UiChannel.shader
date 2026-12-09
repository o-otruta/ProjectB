// UI/Default plus per-frame values that never touch the canvas. One material for every HUD image that animates and
// for its neighbours, so they still batch together:
//   uv0.z  channel, 0 = none (plain UI/Default look)
//   uv1.xy position inside the rect, 0..1 (radial fill only)
//   uv1.z  fill mode: 0 none, 1 radial 360
//   uv1.w  radial origin (Bottom 0, Right 1, Top 2, Left 3) + 4 when clockwise
// C# writes each channel's fill fraction and tint once a frame into the global _ProjectBUiFill / _ProjectBUiTint
// arrays (UiChannels); UiChannelImage writes the vertex data. A running cooldown, a pulsing glow or a colour cycle
// therefore never rebuilds a mesh or re-batches the HUD canvas.
Shader "ProjectB/UI/Channel"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15
        _ClipRect ("Clip Rect", Vector) = (-32767, -32767, 32767, 32767)

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            // Must match UiChannels.Count. Channel 0 is never handed out: fill 1, tint white.
            #define PROJECTB_UI_CHANNELS 32
            #define INV_TWO_PI 0.15915494

            struct appdata_t
            {
                float4 vertex    : POSITION;
                float4 color     : COLOR;
                float4 texcoord  : TEXCOORD0; // xy sprite UV, z channel
                float4 texcoord1 : TEXCOORD1; // xy position in the rect, z fill mode, w origin + 4 * clockwise
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex        : SV_POSITION;
                fixed4 color         : COLOR;
                float2 texcoord      : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                half4  mask          : TEXCOORD2;
                float3 fill          : TEXCOORD3; // xy offset from the rect centre, z filled share of the turn (2 = no cut)
                float2 radial        : TEXCOORD4; // x origin as a share of the turn clockwise from the top, y clockwise
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;
            float _UIMaskSoftnessX;
            float _UIMaskSoftnessY;
            int _UIVertexColorAlwaysGammaSpace;
            float _ProjectBUiFill[PROJECTB_UI_CHANNELS];
            float4 _ProjectBUiTint[PROJECTB_UI_CHANNELS];

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float4 vPosition = UnityObjectToClipPos(v.vertex);
                OUT.worldPosition = v.vertex;
                OUT.vertex = vPosition;

                float2 pixelSize = vPosition.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));

                float4 clampedRect = clamp(_ClipRect, -2e10, 2e10);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord.xy, _MainTex);
                OUT.mask = half4(v.vertex.xy * 2 - clampedRect.xy - clampedRect.zw, 0.25 / (0.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize.xy)));

                int channel = (int)clamp(v.texcoord.z + 0.5, 0.0, PROJECTB_UI_CHANNELS - 1.0);
                float fraction = channel > 0 ? _ProjectBUiFill[channel] : 1.0;
                float4 tint = channel > 0 ? _ProjectBUiTint[channel] : float4(1.0, 1.0, 1.0, 1.0);
                bool radial = v.texcoord1.z > 0.5;
                float clockwise = step(3.5, v.texcoord1.w);
                float origin = v.texcoord1.w - 4.0 * clockwise;
                // atan2(x, y) runs clockwise from the top; origins Bottom / Right / Top / Left sit 0.5 / 0.25 / 0 / 0.75
                // of a turn clockwise from the top.
                OUT.fill = float3(v.texcoord1.xy - 0.5, radial ? fraction : 2.0);
                OUT.radial = float2(frac((2.0 - origin) * 0.25), clockwise);

                if (_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                {
                    v.color.rgb = UIGammaToLinear(v.color.rgb);
                }
                OUT.color = v.color * _Color * tint;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 color = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;

                float fraction = IN.fill.z;
                float2 p = IN.fill.xy;
                // One pixel as a share of the turn at this radius: soft sector edges, no seam along the origin line.
                // Derivatives stay outside the branch.
                float edge = max(length(fwidth(p)) / max(length(p), 1e-4) * INV_TWO_PI, 1e-4);
                if (fraction < 0.9999)
                {
                    float turns = atan2(p.x, p.y) * INV_TWO_PI - IN.radial.x;
                    turns = frac(IN.radial.y > 0.5 ? turns : -turns);
                    half cover = saturate((fraction - turns) / edge + 0.5) * saturate(turns / edge + 0.5);
                    color.a *= fraction > 0.0 ? cover : 0.0;
                }

                #if UNITY_UI_CLIP_RECT
                half2 m = saturate((_ClipRect.zw - _ClipRect.xy - abs(IN.mask.xy)) * IN.mask.zw);
                color.a *= m.x * m.y;
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
