using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Moves the edge of a filled <see cref="Image"/> in whole screen pixels. A bar that drains every frame (an event
    /// timer) otherwise rebuilds its mesh on every frame although its edge moves by a fraction of a pixel; with pixel
    /// steps it rebuilds only when the picture changes.
    /// </summary>
    public static class UiFill
    {
        /// <summary>Sets <see cref="Image.fillAmount"/> rounded to the bar's length in screen pixels.</summary>
        public static void SetPixelStep(Image image, float value)
        {
            if (image == null) return;
            float steps = PixelSteps(image);
            // The setter ignores an unchanged value, so an edge that stays on its pixel rebuilds nothing.
            image.fillAmount = Mathf.Round(Mathf.Clamp01(value) * steps) / steps;
        }

        /// <summary>How many screen pixels the fill edge travels from empty to full (at least 16).</summary>
        public static float PixelSteps(Image image)
        {
            Rect rect = image.rectTransform.rect;
            float length = image.fillMethod switch
            {
                Image.FillMethod.Horizontal => rect.width,
                Image.FillMethod.Vertical => rect.height,
                // Radial fills sweep an arc: the outer edge of a circle is about π times its diameter.
                _ => Mathf.PI * Mathf.Max(rect.width, rect.height),
            };
            return PixelSteps(length, image.canvas);
        }

        /// <summary>How many screen pixels a bar <paramref name="length"/> units long spans (at least 16).</summary>
        public static float PixelSteps(float length, Canvas canvas)
        {
            float scale = canvas != null ? canvas.rootCanvas.scaleFactor : 1f;
            return Mathf.Max(16f, Mathf.Ceil(length * scale));
        }
    }
}
