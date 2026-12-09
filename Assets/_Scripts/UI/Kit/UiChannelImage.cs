using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Animates an <see cref="Image"/> through <c>ProjectB/UI/Channel</c> without touching its canvas. While bound the
    /// image holds a <see cref="UiChannels"/> channel: <see cref="Tint"/> multiplies its colour, and a Filled / Radial 360
    /// image becomes a plain quad whose sector the shader cuts from <see cref="Fraction"/>. Writing either value every
    /// frame never rebuilds the mesh or re-batches the canvas. The authored image settings (fill origin and direction,
    /// type, material) stay the source of truth; <see cref="Unbind"/> restores them. When the theme has no channel
    /// material or every channel is taken, <see cref="Bind"/> fails and the owner keeps animating the image directly.
    /// <para>Neighbours of an animated image should share the same material (<see cref="ShareMaterial(Transform)"/>):
    /// channel 0 draws like UI/Default, so plain and animated images still batch together.</para>
    /// </summary>
    [RequireComponent(typeof(Image))]
    [DisallowMultipleComponent]
    public sealed class UiChannelImage : BaseMeshEffect
    {
        private Image image;
        private int channel;
        private bool radial;
        private float radialFlags;
        private Image.Type authoredType;
        private Material authoredMaterial;

        public bool IsBound => channel > 0;
        public int Channel => channel;
        /// <summary>True while the shader cuts a Radial 360 fill from <see cref="Fraction"/>.</summary>
        public bool IsRadial => channel > 0 && radial;

        /// <summary>Filled share of the turn, 0..1 (radial images). Cheap to set every frame.</summary>
        public float Fraction
        {
            get => UiChannels.GetFill(channel);
            set => UiChannels.SetFill(channel, value);
        }

        /// <summary>Multiplies the image colour. Cheap to set every frame.</summary>
        public Color Tint
        {
            get => UiChannels.GetTint(channel);
            set => UiChannels.SetTint(channel, value);
        }

        /// <summary>The shared <c>ProjectB/UI/Channel</c> material from the active theme, or null.</summary>
        public static Material SharedMaterial
        {
            get
            {
                UiTheme theme = UiTheme.Current;
                return theme != null ? theme.channelMaterial : null;
            }
        }

        /// <summary>The channel component of <paramref name="target"/>, added on first use.</summary>
        public static UiChannelImage For(Image target)
        {
            if (target == null) return null;
            return target.TryGetComponent(out UiChannelImage channelImage)
                ? channelImage
                : target.gameObject.AddComponent<UiChannelImage>();
        }

        /// <summary>
        /// Gives every image under <paramref name="root"/> (inactive ones too) that still uses the default UI material the
        /// shared channel material, so it batches with the animated images next to it. Custom materials stay.
        /// </summary>
        public static void ShareMaterial(Transform root)
        {
            Material shared = SharedMaterial;
            if (root == null || shared == null) return;
            Image[] images = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++) ShareMaterial(images[i], shared);
        }

        public static void ShareMaterial(Graphic graphic)
        {
            ShareMaterial(graphic, SharedMaterial);
        }

        private static void ShareMaterial(Graphic graphic, Material shared)
        {
            if (graphic == null || shared == null) return;
            if (graphic.material == graphic.defaultMaterial) graphic.material = shared;
        }

        /// <summary>
        /// Gives the image a channel and the channel material. A Filled / Radial 360 image switches to Simple and keeps
        /// its current fill. False (image untouched) when the theme has no channel material or no channel is free.
        /// </summary>
        public bool Bind()
        {
            if (IsBound) return true;
            Image target = ResolveImage();
            Material material = SharedMaterial;
            if (target == null || material == null) return false;
            int acquired = UiChannels.Acquire();
            if (acquired <= 0) return false;

            channel = acquired;
            authoredType = target.type;
            authoredMaterial = target.material == target.defaultMaterial ? null : target.material;
            radial = target.type == Image.Type.Filled && target.fillMethod == Image.FillMethod.Radial360;
            if (radial)
            {
                radialFlags = Mathf.Clamp(target.fillOrigin, 0, 3) + (target.fillClockwise ? 4f : 0f);
                UiChannels.SetFill(channel, target.fillAmount);
                target.type = Image.Type.Simple;
                EnsurePositionChannel(target);
            }
            target.material = material;
            target.SetVerticesDirty();
            return true;
        }

        /// <summary>Frees the channel and gives the image back its authored type and material.</summary>
        public void Unbind()
        {
            if (!IsBound) return;
            UiChannels.Release(channel);
            channel = 0;
            Image target = ResolveImage();
            if (target != null)
            {
                if (radial) target.type = authoredType;
                target.material = authoredMaterial;
                target.SetVerticesDirty();
            }
            radial = false;
        }

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsBound || !IsActive() || vh.currentVertCount == 0) return;
            Rect rect = graphic.rectTransform.rect;
            float invWidth = rect.width != 0f ? 1f / rect.width : 0f;
            float invHeight = rect.height != 0f ? 1f / rect.height : 0f;
            UIVertex vertex = default;
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref vertex, i);
                vertex.uv0.z = channel;
                vertex.uv0.w = 0f;
                vertex.uv1 = radial
                    ? new Vector4((vertex.position.x - rect.xMin) * invWidth, (vertex.position.y - rect.yMin) * invHeight, 1f, radialFlags)
                    : Vector4.zero;
                vh.SetUIVertex(vertex, i);
            }
        }

        protected override void OnDestroy()
        {
            if (IsBound)
            {
                UiChannels.Release(channel);
                channel = 0;
            }
            base.OnDestroy();
        }

        private Image ResolveImage()
        {
            if (image == null) image = GetComponent<Image>();
            return image;
        }

        // The radial cut needs the position inside the rect (uv1); canvases drop uv1 unless asked for it.
        private static void EnsurePositionChannel(Graphic target)
        {
            Canvas canvas = target.canvas;
            if (canvas == null) return;
            const AdditionalCanvasShaderChannels needed = AdditionalCanvasShaderChannels.TexCoord1;
            if ((canvas.additionalShaderChannels & needed) == 0) canvas.additionalShaderChannels |= needed;
            Canvas root = canvas.rootCanvas;
            if (root != null && (root.additionalShaderChannels & needed) == 0) root.additionalShaderChannels |= needed;
        }
    }
}
