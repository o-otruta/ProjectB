using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// The ping on the bar to the boss when the run reaches a boss moment (author 16.12.2026), like an RTS map alert:
    /// the boss badge's spiked ring appears several times larger, spins in and closes on the moment's mark (two waves),
    /// flashes and glints on impact, then pulses on the mark for a moment and fades. On the boss's own moment it closes
    /// on the badge at the end of the bar. <see cref="BossTrackUI"/> decides when and drives it with <see cref="Tick"/>,
    /// so it never runs on its own while the bar is hidden. Timings are in seconds of game time: a paused game freezes
    /// it. Nothing allocates per frame.
    /// </summary>
    public class BossTrackPingUI : MonoBehaviour
    {
        [SerializeField] private Image ring;
        [Tooltip("The second, later wave of the closing ring.")]
        [SerializeField] private Image echo;
        [Tooltip("Glow burst on impact.")]
        [SerializeField] private Image flash;
        [SerializeField] private Image twinkle;

        [Header("Size")]
        [Tooltip("Side of the ping on a mini-boss moment: its ring rings the runner.")]
        [SerializeField, Min(1f)] private float markSize = 56f;
        [Tooltip("Side of the ping on the boss's moment: the badge's side, so the ring closes exactly on it.")]
        [SerializeField, Min(1f)] private float bossSize = 60f;

        [Header("Timing (s)")]
        [SerializeField, Min(0.05f)] private float closeTime = 0.5f;
        [SerializeField, Min(0f)] private float echoDelay = 0.14f;
        [SerializeField, Min(0.05f)] private float punchTime = 0.3f;
        [SerializeField, Min(0.05f)] private float flashTime = 0.4f;
        [SerializeField, Min(0.05f)] private float fadeTime = 0.45f;
        [SerializeField, Min(0.1f)] private float duration = 2.2f;

        [Header("Motion")]
        [Tooltip("How many times larger the ring appears before it closes.")]
        [SerializeField, Min(1f)] private float startScale = 3.2f;
        [SerializeField, Min(1f)] private float echoStartScale = 2.4f;
        [Tooltip("Turn of the ring while it closes, degrees.")]
        [SerializeField] private float spin = 120f;
        [SerializeField, Range(0f, 1f)] private float punch = 0.22f;
        [SerializeField, Range(0f, 0.3f)] private float pulse = 0.06f;
        [SerializeField, Min(0f)] private float pulseHz = 2.2f;
        [SerializeField, Min(0f)] private float flashScale = 2.2f;
        [SerializeField, Min(0f)] private float twinkleScale = 2f;

        private float elapsed = -1f;
        private bool isBoss;

        public bool IsPlaying => elapsed >= 0f;
        /// <summary>The ping plays on the boss's own moment: the bar stays up until it is over.</summary>
        public bool IsPlayingBoss => IsPlaying && isBoss;
        public float Duration => duration;

        /// <summary>Starts the ping at <paramref name="fraction"/> of the bar (0 = 0:00, 1 = the boss's badge).</summary>
        public void Play(float fraction, bool boss)
        {
            var root = (RectTransform)transform;
            root.anchorMin = new Vector2(fraction, root.anchorMin.y);
            root.anchorMax = new Vector2(fraction, root.anchorMax.y);
            float size = boss ? bossSize : markSize;
            root.sizeDelta = new Vector2(size, size);
            isBoss = boss;
            elapsed = 0f;
            if (flash != null)
            {
                UiTheme theme = UiTheme.Current;
                if (theme != null) flash.color = Color.Lerp(theme.danger, theme.white, 0.4f);
            }
            gameObject.SetActive(true);
            Apply(0f);
        }

        public void Stop()
        {
            elapsed = -1f;
            isBoss = false;
            gameObject.SetActive(false);
        }

        public void Tick(float deltaTime)
        {
            if (elapsed < 0f) return;
            elapsed += deltaTime;
            if (elapsed >= duration)
            {
                Stop();
                return;
            }
            Apply(elapsed);
        }

        private void Apply(float t)
        {
            // The main ring: closes with growing speed while spinning in, punches on impact, pulses, fades.
            float scale, alpha, angle = 0f;
            if (t < closeTime)
            {
                float k = t / closeTime;
                float e = k * k * k;
                scale = Mathf.Lerp(startScale, 1f, e);
                alpha = Mathf.Clamp01(k * 2.5f);
                angle = Mathf.Lerp(spin, 0f, e);
            }
            else if (t < closeTime + punchTime)
            {
                scale = 1f + punch * Mathf.Sin((t - closeTime) / punchTime * Mathf.PI);
                alpha = 1f;
            }
            else
            {
                scale = 1f + pulse * Mathf.Sin((t - closeTime - punchTime) * pulseHz * 2f * Mathf.PI);
                alpha = Mathf.Clamp01((duration - t) / fadeTime);
            }
            Set(ring, scale, alpha, angle);

            // The echo: a second wave a little later and fainter, gone once it lands.
            float te = t - echoDelay;
            if (te > 0f && te < closeTime)
            {
                float k = te / closeTime;
                float e = k * k * k;
                Set(echo, Mathf.Lerp(echoStartScale, 1f, e), 0.6f * Mathf.Clamp01(k * 3f) * (1f - e), Mathf.Lerp(-spin, 0f, e));
            }
            else
            {
                Set(echo, 1f, 0f, 0f);
            }

            // Impact: a glow burst and a glint.
            float ti = t - closeTime;
            if (ti >= 0f && ti < flashTime)
            {
                float u = ti / flashTime;
                float easeOut = 1f - (1f - u) * (1f - u);
                Set(flash, Mathf.Lerp(0.5f, flashScale, easeOut), (1f - u) * (1f - u), 0f);
                Set(twinkle, twinkleScale * Mathf.Sin(u * Mathf.PI), 1f, 45f * u);
            }
            else
            {
                Set(flash, 1f, 0f, 0f);
                Set(twinkle, 1f, 0f, 0f);
            }
        }

        private static void Set(Image image, float scale, float alpha, float angle)
        {
            if (image == null) return;
            bool visible = alpha > 0.001f && scale > 0.001f;
            if (image.enabled != visible) image.enabled = visible;
            if (!visible) return;
            Transform t = image.rectTransform;
            t.localScale = new Vector3(scale, scale, 1f);
            t.localEulerAngles = new Vector3(0f, 0f, angle);
            Color c = image.color;
            if (c.a != alpha)
            {
                c.a = alpha;
                image.color = c;
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(Image pingRing, Image pingEcho, Image pingFlash, Image pingTwinkle, float sizeOnMark, float sizeOnBoss)
        {
            ring = pingRing;
            echo = pingEcho;
            flash = pingFlash;
            twinkle = pingTwinkle;
            markSize = sizeOnMark;
            bossSize = sizeOnBoss;
        }
#endif
    }
}
