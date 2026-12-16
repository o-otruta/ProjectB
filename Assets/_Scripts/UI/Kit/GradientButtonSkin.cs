using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Gradient look of a <see cref="ThemedButton"/> by the author's mockup (16.12.2026): a flat face and a lighter rim,
    /// each tinted top to bottom (<see cref="UiVerticalTint"/>), and a soft glow round the button where the style has one
    /// (<see cref="GradientButtonColors"/>). Rounded rect for kit buttons, pills and squircles; a disc for round icon
    /// buttons; a button with its own non-kit sprite keeps the toy look.
    /// <para>
    /// <see cref="ThemedButton.ApplyTheme"/> adds this skin and calls it when the button's look resolves to
    /// <see cref="ButtonLook.Gradient"/>, and calls <see cref="Restore"/> for <see cref="ButtonLook.Toy"/>. The skin
    /// builds its two layers itself (glow, rim — under the content), centres the content (the flat face has no toy lip
    /// to clear) and remembers the toy face sprite and the toy content offsets, so the toy look comes back exactly.
    /// Art — <c>GradientButtonSpec</c>; glow reach and sprite scale — <see cref="UiTheme"/>.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ThemedButton))]
    public sealed class GradientButtonSkin : MonoBehaviour
    {
        public const string GLOW_NAME = "GradientGlow";
        public const string RIM_NAME = "GradientRim";
        private const string FOCUS_RING_NAME = "FocusRing";

        [Serializable]
        private struct ToyOffset
        {
            public RectTransform rect;
            public Vector2 offsetMin;
            public Vector2 offsetMax;
        }

        [SerializeField] private UiVerticalTint faceTint;
        [SerializeField] private Image rim;
        [SerializeField] private UiVerticalTint rimTint;
        [SerializeField] private Image glow;
        [SerializeField] private bool applied;

        [Header("Toy look, kept to restore it")]
        [SerializeField] private bool toyFaceRecorded;
        [SerializeField] private Sprite toySprite;
        [SerializeField] private Image.Type toyType;
        [SerializeField] private float toyPixelsPerUnit = 1f;
        [SerializeField] private Material toyMaterial;
        [SerializeField] private List<ToyOffset> toyOffsets = new List<ToyOffset>();
        [SerializeField] private bool toyPaddingRecorded;
        [SerializeField] private int toyPaddingTop;
        [SerializeField] private int toyPaddingBottom;

        /// <summary>True while the button is drawn in the gradient look.</summary>
        public bool IsApplied => applied;
        public UiVerticalTint FaceTint => faceTint;
        public Image Rim => rim;
        public UiVerticalTint RimTint => rimTint;
        public Image Glow => glow;

        /// <summary>
        /// Paints <paramref name="face"/>, the rim and the glow in <paramref name="style"/>'s gradient colours, centres the
        /// content and returns the label colour. False — and the toy look restored — when the face's shape has no
        /// gradient art (a custom non-kit sprite) or the gradient sprites are missing.
        /// </summary>
        public bool Apply(UiTheme theme, ButtonStyle style, Image face, bool keepCustomSprite, out UiColor label)
        {
            label = UiColor.White;
            if (theme == null || face == null)
            {
                Restore(face);
                return false;
            }

            if (!IsGradientSprite(theme, face.sprite)) RecordToyFace(face);
            Sprite shapeSource = keepCustomSprite
                ? (toyFaceRecorded ? toySprite : face.sprite)
                : (style == ButtonStyle.Icon ? theme.circleSprite : theme.buttonSprite);
            bool circle = shapeSource != null && (shapeSource == theme.circleSprite || shapeSource == theme.knobSprite);
            bool rect = !circle && theme.IsButtonSurface(shapeSource);
            Sprite faceSprite = circle ? theme.gradientButtonCircleFaceSprite : theme.gradientButtonFaceSprite;
            Sprite rimSprite = circle ? theme.gradientButtonCircleRimSprite : theme.gradientButtonRimSprite;
            if ((!circle && !rect) || faceSprite == null || rimSprite == null)
            {
                Restore(face);
                return false;
            }

            GradientButtonColors colors = theme.GetGradientButton(style);
            EnsureLayers(face);

            SetSprite(face, faceSprite, theme);
            face.material = null;
            face.color = Color.white;
            faceTint.enabled = true;
            faceTint.Configure(colors.faceTop, colors.faceBottom);

            SetSprite(rim, rimSprite, theme);
            rim.color = Color.white;
            rim.enabled = true;
            rimTint.enabled = true;
            rimTint.Configure(colors.rimTop, colors.rimBottom);

            bool hasGlow = !circle && colors.HasGlow && theme.gradientButtonGlowSprite != null;
            if (hasGlow)
            {
                SetSprite(glow, theme.gradientButtonGlowSprite, theme);
                glow.color = colors.glow;
                Vector4 reach = theme.gradientButtonGlowReach; // left, bottom, right, top
                RectTransform glowRect = glow.rectTransform;
                glowRect.offsetMin = new Vector2(-reach.x, -reach.y);
                glowRect.offsetMax = new Vector2(reach.z, reach.w);
            }
            else
            {
                glow.color = Color.clear; // SetInteractable turns on only a glow with colour
            }
            glow.enabled = hasGlow;

            CenterContent();
            applied = true;
            label = colors.label;
            return true;
        }

        /// <summary>Back to the toy look: hides the layers and puts back the toy face sprite and content offsets.</summary>
        public void Restore(Image face)
        {
            if (faceTint != null) faceTint.enabled = false;
            if (rim != null) rim.enabled = false;
            if (rimTint != null) rimTint.enabled = false;
            if (glow != null) glow.enabled = false;
            if (!applied) return;
            applied = false;

            if (face != null && toyFaceRecorded)
            {
                face.sprite = toySprite;
                face.type = toyType;
                face.pixelsPerUnitMultiplier = toyPixelsPerUnit;
                face.material = toyMaterial;
            }
            for (int i = 0; i < toyOffsets.Count; i++)
            {
                ToyOffset toy = toyOffsets[i];
                if (toy.rect == null) continue;
                toy.rect.offsetMin = toy.offsetMin;
                toy.rect.offsetMax = toy.offsetMax;
            }
            toyOffsets.Clear();
            if (toyPaddingRecorded && TryGetComponent(out LayoutGroup group))
            {
                group.padding.top = toyPaddingTop;
                group.padding.bottom = toyPaddingBottom;
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
            }
            toyPaddingRecorded = false;
        }

        /// <summary>A disabled button dims its rim like the face (<see cref="UiTheme.disabledTint"/>) and loses its glow.</summary>
        public void SetInteractable(bool interactable)
        {
            if (!applied) return;
            UiTheme theme = UiTheme.Current;
            if (rim != null) rim.canvasRenderer.SetColor(interactable || theme == null ? Color.white : theme.disabledTint);
            if (glow != null && glow.sprite != null && glow.color.a > 0f) glow.enabled = interactable;
        }

        /// <summary>
        /// Symmetric vertical padding for a layout group on the button: the gradient look's content sits in the middle,
        /// the toy look's is lifted above the lip. <see cref="HubButtonVisual"/> asks this for its own padding.
        /// </summary>
        public static void CenterVertically(ref int top, ref int bottom)
        {
            int m = Mathf.Min(top, bottom);
            top = m;
            bottom = m;
        }

        private void RecordToyFace(Image face)
        {
            toyFaceRecorded = true;
            toySprite = face.sprite;
            toyType = face.type;
            toyPixelsPerUnit = face.pixelsPerUnitMultiplier;
            toyMaterial = face.material == face.defaultMaterial ? null : face.material;
        }

        private static bool IsGradientSprite(UiTheme theme, Sprite sprite)
        {
            return sprite != null && (sprite == theme.gradientButtonFaceSprite || sprite == theme.gradientButtonCircleFaceSprite);
        }

        private static void SetSprite(Image image, Sprite sprite, UiTheme theme)
        {
            image.sprite = sprite;
            bool sliced = sprite.border.sqrMagnitude > 0f;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = sliced ? theme.gradientButtonSpriteScale : 1f;
            image.preserveAspect = false;
        }

        /// <summary>Glow (first) and rim (second) under the face's other children, stretched over it, out of layout.</summary>
        private void EnsureLayers(Image face)
        {
            Transform parent = face.transform;
            if (glow == null) glow = FindOrCreateLayer(parent, GLOW_NAME);
            if (rim == null) rim = FindOrCreateLayer(parent, RIM_NAME);
            if (glow.transform.GetSiblingIndex() != 0) glow.transform.SetSiblingIndex(0);
            if (rim.transform.GetSiblingIndex() != 1) rim.transform.SetSiblingIndex(1);
            if (rimTint == null && !rim.TryGetComponent(out rimTint)) rimTint = rim.gameObject.AddComponent<UiVerticalTint>();
            if (faceTint == null && !face.TryGetComponent(out faceTint)) faceTint = face.gameObject.AddComponent<UiVerticalTint>();
        }

        private static Image FindOrCreateLayer(Transform parent, string name)
        {
            Transform existing = parent.Find(name);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
                go.layer = parent.gameObject.layer;
                go.transform.SetParent(parent, false);
            }
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;
            if (!go.TryGetComponent(out LayoutElement le)) le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            if (!go.TryGetComponent(out Image image)) image = go.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// Centres the content vertically: a layout group on the button gets equal top and bottom padding, stretched
        /// children equal top and bottom insets, children anchored to the middle lose their lift. Corner-anchored badges
        /// and key hints stay. Toy values are remembered for <see cref="Restore"/>.
        /// </summary>
        private void CenterContent()
        {
            if (TryGetComponent(out LayoutGroup group) && group.enabled)
            {
                RectOffset pad = group.padding;
                if (pad.top != pad.bottom)
                {
                    toyPaddingRecorded = true;
                    toyPaddingTop = pad.top;
                    toyPaddingBottom = pad.bottom;
                    int top = pad.top, bottom = pad.bottom;
                    CenterVertically(ref top, ref bottom);
                    pad.top = top;
                    pad.bottom = bottom;
                    LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
                }
                return;
            }

            Transform root = transform;
            for (int i = 0; i < root.childCount; i++)
            {
                if (!(root.GetChild(i) is RectTransform child)) continue;
                if (child.name == GLOW_NAME || child.name == RIM_NAME || child.name == FOCUS_RING_NAME) continue;
                bool middle = Mathf.Approximately(child.anchorMin.y, 0.5f) && Mathf.Approximately(child.anchorMax.y, 0.5f);
                if (middle)
                {
                    if (Mathf.Approximately(child.anchoredPosition.y, 0f)) continue;
                    SetToyOffset(child);
                    child.anchoredPosition = new Vector2(child.anchoredPosition.x, 0f);
                    continue;
                }
                if (!Mathf.Approximately(child.anchorMin.y, 0f) || !Mathf.Approximately(child.anchorMax.y, 1f)) continue;
                float bottomInset = child.offsetMin.y;
                float topInset = -child.offsetMax.y;
                if (Mathf.Approximately(bottomInset, topInset)) continue;

                SetToyOffset(child);
                float m = Mathf.Min(bottomInset, topInset);
                child.offsetMin = new Vector2(child.offsetMin.x, m);
                child.offsetMax = new Vector2(child.offsetMax.x, -m);
            }
        }

        private void SetToyOffset(RectTransform child)
        {
            var toy = new ToyOffset { rect = child, offsetMin = child.offsetMin, offsetMax = child.offsetMax };
            for (int i = 0; i < toyOffsets.Count; i++)
            {
                if (toyOffsets[i].rect != child) continue;
                toyOffsets[i] = toy;
                return;
            }
            toyOffsets.Add(toy);
        }
    }
}
