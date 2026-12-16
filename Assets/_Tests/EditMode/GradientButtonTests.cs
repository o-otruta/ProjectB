using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Button looks (<see cref="ButtonLook"/>): the gradient look of the author's mockup (16.12.2026,
    /// <see cref="GradientButtonSkin"/>) on every button, and the toy look kept to bring back per button or for all.
    /// </summary>
    public class GradientButtonTests
    {
        private readonly List<GameObject> created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in created) Object.DestroyImmediate(go);
            created.Clear();
        }

        [Test]
        public void Primary_PaintsTheFlatFace_RimAndGlow_AndTheLabelInTheGoldColours()
        {
            UiTheme theme = Theme();
            ThemedButton button = Build(ButtonStyle.Primary, out TMP_Text label, out _);

            GradientButtonSkin skin = button.GetComponent<GradientButtonSkin>();
            Assert.IsNotNull(skin, "the theme pass adds the skin");
            Assert.IsTrue(button.IsGradient);
            Image face = button.Face;
            Assert.AreSame(theme.gradientButtonFaceSprite, face.sprite);
            Assert.AreEqual(Color.white, face.color, "the face tint colours the vertices");
            Assert.IsNull(face.material == face.defaultMaterial ? null : face.material, "no toy surface shader on the flat face");
            GradientButtonColors gold = theme.GetGradientButton(ButtonStyle.Primary);
            Assert.AreEqual(gold.faceTop, skin.FaceTint.Top);
            Assert.AreEqual(gold.faceBottom, skin.FaceTint.Bottom);
            Assert.AreEqual(gold.rimTop, skin.RimTint.Top);
            Assert.IsTrue(skin.Rim.enabled && skin.Glow.enabled);
            Assert.AreEqual(gold.glow, skin.Glow.color);
            Assert.AreEqual(theme.goldButtonText, label.color);
            Assert.AreSame(skin.Glow.transform, button.transform.GetChild(0), "glow and rim under the content");
            Assert.AreSame(skin.Rim.transform, button.transform.GetChild(1));
        }

        [Test]
        public void EveryStyle_HasItsOwnGradient_AndOnlyPrimaryGlows()
        {
            UiTheme theme = Theme();
            foreach (ButtonStyle style in new[] { ButtonStyle.Secondary, ButtonStyle.Danger, ButtonStyle.Ad, ButtonStyle.Success, ButtonStyle.Accent })
            {
                ThemedButton button = Build(style, out TMP_Text label, out _);
                GradientButtonSkin skin = button.GetComponent<GradientButtonSkin>();
                GradientButtonColors colors = theme.GetGradientButton(style);
                Assert.IsTrue(button.IsGradient, $"{style}");
                Assert.AreEqual(colors.faceTop, skin.FaceTint.Top, $"{style}");
                Assert.AreNotEqual(theme.GetGradientButton(ButtonStyle.Primary).faceTop, colors.faceTop, $"{style} is not gold");
                Assert.IsFalse(skin.Glow.enabled, $"{style} does not glow");
                Assert.AreEqual(theme.GetColor(colors.label), label.color, $"{style}");
            }
        }

        [Test]
        public void RoundIconButton_GetsTheDisc()
        {
            UiTheme theme = Theme();
            ThemedButton button = Build(ButtonStyle.Icon, out _, out _);

            Assert.AreSame(theme.gradientButtonCircleFaceSprite, button.Face.sprite);
            Assert.AreSame(theme.gradientButtonCircleRimSprite, button.GetComponent<GradientButtonSkin>().Rim.sprite);
        }

        [Test]
        public void ToyLook_BringsBackTheKitSprite_AndTheLiftedContent()
        {
            UiTheme theme = Theme();
            ThemedButton button = Build(ButtonStyle.Success, out TMP_Text label, out RectTransform content);
            Assert.AreEqual(content.offsetMin.y, -content.offsetMax.y, 0.01f, "gradient look: content centred");

            button.SetLook(ButtonLook.Toy);

            Assert.IsFalse(button.IsGradient);
            Assert.AreSame(theme.buttonSprite, button.Face.sprite);
            Assert.AreEqual(1f, button.Face.pixelsPerUnitMultiplier);
            Assert.AreEqual(theme.GetColor(theme.successButton.face), button.Face.color);
            Assert.AreEqual(new Vector2(16f, 28f), content.offsetMin, "toy lift above the lip");
            Assert.AreEqual(new Vector2(-16f, -2f), content.offsetMax);
            GradientButtonSkin skin = button.GetComponent<GradientButtonSkin>();
            Assert.IsFalse(skin.FaceTint.enabled || skin.Rim.enabled || skin.Glow.enabled, "gradient layers hidden");

            button.SetLook(ButtonLook.Default);
            Assert.IsTrue(button.IsGradient, "and back");
            Assert.AreEqual(content.offsetMin.y, -content.offsetMax.y, 0.01f);
        }

        [Test]
        public void ThemeDefaultToy_RevertsEveryButtonLeftAtDefault()
        {
            UiTheme theme = Theme();
            ButtonLook saved = theme.defaultButtonLook;
            try
            {
                ThemedButton follows = Build(ButtonStyle.Primary, out _, out _);
                ThemedButton own = Build(ButtonStyle.Primary, out _, out _);
                own.SetLook(ButtonLook.Gradient);

                theme.defaultButtonLook = ButtonLook.Toy;
                follows.ApplyTheme(theme);
                own.ApplyTheme(theme);

                Assert.IsFalse(follows.IsGradient, "follows the theme");
                Assert.AreSame(theme.buttonSprite, follows.Face.sprite);
                Assert.IsTrue(own.IsGradient, "a button's own look wins");
            }
            finally
            {
                theme.defaultButtonLook = saved;
            }
        }

        [Test]
        public void CustomNonKitSprite_KeepsTheToyLook()
        {
            UiTheme theme = Theme();
            var go = new GameObject("Custom", typeof(RectTransform), typeof(Image), typeof(Button));
            created.Add(go);
            Image face = go.GetComponent<Image>();
            face.sprite = theme.glowSprite;
            ThemedButton button = go.AddComponent<ThemedButton>();
            button.EditorSetup(ButtonStyle.Secondary, face, null, null, customSprite: true);

            Assert.IsFalse(button.IsGradient);
            Assert.AreSame(theme.glowSprite, face.sprite);
        }

        [Test]
        public void Disabled_DropsTheGlow()
        {
            ThemedButton button = Build(ButtonStyle.Primary, out _, out _);
            button.Button.interactable = false;

            button.ApplyTheme(UiTheme.Current);

            GradientButtonSkin skin = button.GetComponent<GradientButtonSkin>();
            Assert.IsFalse(skin.Glow.enabled, "a disabled button does not glow");
            Assert.IsTrue(skin.Rim.enabled);
        }

        [Test]
        public void StyleChange_FromPrimary_LeavesNoGlowToComeBack()
        {
            ThemedButton button = Build(ButtonStyle.Primary, out _, out _);
            button.SetStyle(ButtonStyle.Danger);
            button.Button.interactable = false;
            button.ApplyTheme(UiTheme.Current);
            button.Button.interactable = true;
            button.ApplyTheme(UiTheme.Current);

            Assert.IsFalse(button.GetComponent<GradientButtonSkin>().Glow.enabled, "Danger does not glow after Primary did");
        }

        private static UiTheme Theme()
        {
            UiTheme theme = UiTheme.Current;
            Assume.That(theme.gradientButtonFaceSprite, Is.Not.Null, "theme has the gradient button sprites");
            Assume.That(theme.gradientButtonCircleFaceSprite, Is.Not.Null, "theme has the round gradient sprites");
            Assume.That(theme.defaultButtonLook, Is.EqualTo(ButtonLook.Gradient), "gradient look is the default");
            return theme;
        }

        /// <summary>A toy-built button: content lifted above the kit_button lip, as the UI builders make it.</summary>
        private ThemedButton Build(ButtonStyle style, out TMP_Text label, out RectTransform content)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            created.Add(go);
            ((RectTransform)go.transform).sizeDelta = new Vector2(400f, 124f);
            content = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(go.transform, false);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.offsetMin = new Vector2(16f, 28f);
            content.offsetMax = new Vector2(-16f, -2f);
            label = content.gameObject.AddComponent<TextMeshProUGUI>();

            ThemedButton button = go.AddComponent<ThemedButton>();
            button.EditorSetup(style, go.GetComponent<Image>(), label, null);
            return button;
        }
    }
}
