using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Per-frame values for <c>ProjectB/UI/Channel</c> images: a radial fill fraction and a colour tint per channel.
    /// Each animated image holds a channel (<see cref="UiChannelImage"/>); its owner writes the values whenever it
    /// likes, and both arrays go to the global shader arrays once a frame, just before canvases render. A value change
    /// never touches a canvas mesh, so a running cooldown, a pulsing glow or a colour cycle does not re-batch the HUD.
    /// Tints are written in sRGB like <see cref="UnityEngine.UI.Graphic.color"/>; in a linear project the shader gets
    /// them in linear space, as the canvas does with vertex colours, so a tinted image matches a coloured one.
    /// Zero-GC: fixed arrays, uploaded in place (two native calls a frame).
    /// </summary>
    public static class UiChannels
    {
        /// <summary>Must match <c>PROJECTB_UI_CHANNELS</c> in UiChannel.shader.</summary>
        public const int Count = 32;

        private static readonly int FillArrayId = Shader.PropertyToID("_ProjectBUiFill");
        private static readonly int TintArrayId = Shader.PropertyToID("_ProjectBUiTint");
        private static readonly float[] fills = new float[Count];
        private static readonly Color[] tints = new Color[Count];
        // What the shader multiplies with: the tint in the project's colour space.
        private static readonly Vector4[] shaderTints = new Vector4[Count];
        private static readonly bool[] taken = new bool[Count];
        private static bool hooked;

        static UiChannels()
        {
            ResetValues();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ResetValues();
        }

        private static void ResetValues()
        {
            for (int i = 0; i < Count; i++)
            {
                fills[i] = i == 0 ? 1f : 0f;
                tints[i] = Color.white;
                shaderTints[i] = Vector4.one;
                taken[i] = false;
            }
        }

        /// <summary>Channels in use (diagnostics, tests).</summary>
        public static int InUse
        {
            get
            {
                int n = 0;
                for (int i = 1; i < Count; i++) if (taken[i]) n++;
                return n;
            }
        }

        /// <summary>A free channel at fill 0 and a white tint, or 0 when all are taken (channel 0 is "no channel").</summary>
        public static int Acquire()
        {
            EnsureHooked();
            for (int i = 1; i < Count; i++)
            {
                if (taken[i]) continue;
                taken[i] = true;
                fills[i] = 0f;
                tints[i] = Color.white;
                shaderTints[i] = Vector4.one;
                return i;
            }
            return 0;
        }

        public static void Release(int channel)
        {
            if (channel <= 0 || channel >= Count) return;
            taken[channel] = false;
            fills[channel] = 0f;
            tints[channel] = Color.white;
            shaderTints[channel] = Vector4.one;
        }

        public static void SetFill(int channel, float fraction)
        {
            if (channel <= 0 || channel >= Count) return;
            fills[channel] = Mathf.Clamp01(fraction);
        }

        public static float GetFill(int channel)
        {
            return channel > 0 && channel < Count ? fills[channel] : 0f;
        }

        public static void SetTint(int channel, Color tint)
        {
            if (channel <= 0 || channel >= Count) return;
            tints[channel] = tint;
            shaderTints[channel] = QualitySettings.activeColorSpace == ColorSpace.Linear ? tint.linear : tint;
        }

        public static Color GetTint(int channel)
        {
            return channel > 0 && channel < Count ? tints[channel] : Color.white;
        }

        private static void EnsureHooked()
        {
            if (hooked) return;
            hooked = true;
            // Runs after every LateUpdate and before any canvas draws; the event outlives scene loads.
            Canvas.willRenderCanvases += Upload;
            Upload();
        }

        // Every frame rather than on change: global shader values are cheap to set and nothing can leave them stale.
        private static void Upload()
        {
            Shader.SetGlobalFloatArray(FillArrayId, fills);
            Shader.SetGlobalVectorArray(TintArrayId, shaderTints);
        }
    }
}
