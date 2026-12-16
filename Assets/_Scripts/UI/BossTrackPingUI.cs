using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// The boss badge on the bar to the boss (author 16.12.2026). When the run reaches a boss moment it lands there like
    /// an RTS map alert: the badge's spiked ring appears several times larger, spins in and closes on the moment's mark
    /// (two waves), flashes and glints on impact, and the badge (red disc, the skull on the boss's moment, a diamond on a
    /// mini-boss's) stays on the mark while the boss is alive (<see cref="SetHeld"/>); once nobody holds it, it fades out. <see cref="BossTrackUI"/> decides when
    /// and drives it with <see cref="Tick"/>, so it never runs on its own while the bar is hidden. Timings are seconds of
    /// game time: a paused game freezes it. Nothing allocates per frame.
    /// </summary>
    public class BossTrackPingUI : MonoBehaviour
    {
        [Tooltip("The badge left on the mark while the boss lives: red disc and spikes.")]
        [SerializeField] private Image badge;
        [Tooltip("Fades the badge together with its icon.")]
        [SerializeField] private CanvasGroup badgeGroup;
        [Tooltip("The badge's icon on the boss's moment: the skull (author 16.12.2026).")]
        [SerializeField] private GameObject bossIcon;
        [Tooltip("The badge's icon on a mini-boss's moment: a diamond, no skull (author 16.12.2026).")]
        [SerializeField] private GameObject miniBossIcon;
        [SerializeField] private Image ring;
        [Tooltip("The second, later wave of the closing ring.")]
        [SerializeField] private Image echo;
        [Tooltip("Glow burst on impact.")]
        [SerializeField] private Image flash;
        [SerializeField] private Image twinkle;

        [Header("Timing (s)")]
        [SerializeField, Min(0.05f)] private float closeTime = 0.5f;
        [SerializeField, Min(0f)] private float echoDelay = 0.14f;
        [SerializeField, Min(0.05f)] private float punchTime = 0.3f;
        [SerializeField, Min(0.05f)] private float flashTime = 0.4f;
        [Tooltip("The ring fades over this long at the end of the landing; the badge over this long once released.")]
        [SerializeField, Min(0.05f)] private float fadeTime = 0.4f;
        [Tooltip("Length of the landing: the ring closes, punches, pulses and fades; the badge stays.")]
        [SerializeField, Min(0.1f)] private float duration = 1.6f;

        [Header("Motion")]
        [Tooltip("How many times larger the ring appears before it closes.")]
        [SerializeField, Min(1f)] private float startScale = 4.5f;
        [SerializeField, Min(1f)] private float echoStartScale = 3.3f;
        [Tooltip("Turn of the ring while it closes, degrees.")]
        [SerializeField] private float spin = 140f;
        [SerializeField, Range(0f, 1f)] private float punch = 0.22f;
        [Tooltip("The badge pops in this much larger on impact and settles.")]
        [SerializeField, Range(0f, 1f)] private float badgePop = 0.3f;
        [SerializeField, Range(0f, 0.3f)] private float pulse = 0.06f;
        [SerializeField, Min(0f)] private float pulseHz = 2.2f;
        [SerializeField, Min(0f)] private float flashScale = 2.2f;
        [SerializeField, Min(0f)] private float twinkleScale = 2f;

        private float elapsed = -1f;
        private float released = -1f;
        private bool held;
        private bool boss;

        /// <summary>The ping lands or its badge is on the bar.</summary>
        public bool IsPlaying => elapsed >= 0f;
        /// <summary>The landing is over and the badge stays on the mark (a boss is alive).</summary>
        public bool IsHolding => IsPlaying && elapsed >= duration && released < 0f;
        public bool IsBadgeShown => badge != null && badge.enabled;
        /// <summary>The badge shows the skull (the boss's moment), not the diamond (a mini-boss's).</summary>
        public bool IsSkullShown => bossIcon != null && bossIcon.activeSelf;
        public bool IsDiamondShown => miniBossIcon != null && miniBossIcon.activeSelf;
        public float Fraction => ((RectTransform)transform).anchorMin.x;
        public float Duration => duration;
        public float FadeTime => fadeTime;

        /// <summary>
        /// Lands the badge at <paramref name="fraction"/> of the bar (0 = 0:00, 1 = the boss's moment), with the skull on
        /// the boss's moment (<paramref name="bossMoment"/>) and the diamond on a mini-boss's.
        /// </summary>
        public void Play(float fraction, bool bossMoment)
        {
            boss = bossMoment;
            if (badge != null && badge.enabled) ShowBadge(true);
            var root = (RectTransform)transform;
            root.anchorMin = new Vector2(fraction, root.anchorMin.y);
            root.anchorMax = new Vector2(fraction, root.anchorMax.y);
            elapsed = 0f;
            released = -1f;
            if (flash != null)
            {
                UiTheme theme = UiTheme.Current;
                if (theme != null) flash.color = Color.Lerp(theme.danger, theme.white, 0.4f);
            }
            gameObject.SetActive(true);
            Apply();
        }

        /// <summary>Whether a boss is alive: the badge stays on the mark while held and fades out once released.</summary>
        public void SetHeld(bool value)
        {
            held = value;
        }

        public void Stop()
        {
            elapsed = -1f;
            released = -1f;
            gameObject.SetActive(false);
        }

        public void Tick(float deltaTime)
        {
            if (elapsed < 0f) return;
            if (elapsed < duration)
            {
                elapsed = Mathf.Min(duration, elapsed + deltaTime);
            }
            else if (held)
            {
                if (released < 0f) return;
                released = -1f; // held again while fading (a new boss on the same mark)
            }
            else
            {
                released = released < 0f ? deltaTime : released + deltaTime;
                if (released >= fadeTime)
                {
                    Stop();
                    return;
                }
            }
            Apply();
        }

        private void Apply()
        {
            float t = elapsed;
            // The ring: closes with growing speed while spinning in, punches on impact, pulses, fades.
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

            // Impact: a glow burst and a glint; the badge pops in and stays.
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

            float badgeScale = ti < 0f ? 0f : 1f + badgePop * Mathf.Clamp01(1f - ti / punchTime);
            float badgeAlpha = ti < 0f ? 0f : released < 0f ? 1f : Mathf.Clamp01(1f - released / fadeTime);
            SetBadge(badgeScale, badgeAlpha);
        }

        private void SetBadge(float scale, float alpha)
        {
            if (badge == null) return;
            bool visible = alpha > 0.001f && scale > 0.001f;
            if (badge.enabled != visible) ShowBadge(visible);
            if (!visible) return;
            badge.rectTransform.localScale = new Vector3(scale, scale, 1f);
            if (badgeGroup != null && badgeGroup.alpha != alpha) badgeGroup.alpha = alpha;
        }

        private static void Set(Image image, float scale, float alpha, float angle)
        {
            if (image == null) return;
            bool visible = alpha > 0.001f && scale > 0.001f;
            if (image.enabled != visible) SetShown(image, visible);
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

        private static void SetShown(Image image, bool visible)
        {
            image.enabled = visible;
        }

        /// <summary>Shows or hides the badge with its icon: the skull on the boss's moment, else the diamond.</summary>
        private void ShowBadge(bool visible)
        {
            badge.enabled = visible;
            if (bossIcon != null && bossIcon.activeSelf != (visible && boss)) bossIcon.SetActive(visible && boss);
            if (miniBossIcon != null && miniBossIcon.activeSelf != (visible && !boss)) miniBossIcon.SetActive(visible && !boss);
        }

#if UNITY_EDITOR
        public void EditorSetup(Image pingBadge, GameObject skull, GameObject diamond, Image pingRing, Image pingEcho,
            Image pingFlash, Image pingTwinkle)
        {
            badge = pingBadge;
            bossIcon = skull;
            miniBossIcon = diamond;
            badgeGroup = pingBadge != null ? pingBadge.GetComponent<CanvasGroup>() : null;
            ring = pingRing;
            echo = pingEcho;
            flash = pingFlash;
            twinkle = pingTwinkle;
        }
#endif
    }
}
