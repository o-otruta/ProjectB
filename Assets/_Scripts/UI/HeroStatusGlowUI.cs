using ProjectB.Elements;
using ProjectB.Player;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.4d, <see cref="HeroStatusFeedback.Quiet"/>: while a status that hurts the hero runs, a soft glow of its
    /// colour holds at the screen edges instead of a red flash on every tick — orange for Burning, green for Poisoned,
    /// blue for current (Shocked or Stunned). Colours from <see cref="ElementConfig"/>, strength and fade from
    /// <see cref="HeroStatusConfig"/>. The glow has its own nested canvas: its fade never re-batches the screen. It fades
    /// in and out and holds still between, so it costs nothing while it holds. No allocations in the frame.
    /// </summary>
    public sealed class HeroStatusGlowUI : MonoBehaviour
    {
        private const StatusFlags GlowStatuses =
            StatusFlags.Burning | StatusFlags.Poisoned | StatusFlags.Shocked | StatusFlags.Stunned;

        [SerializeField] private Image glowImage;

        private HeroElementStatus status;
        private ElementConfig elements;
        private HeroStatusConfig config;
        private StatusFlags shownStatus;
        private Color colour;
        private float alpha;
        private float appliedAlpha = -1f;

        /// <summary>The status whose colour glows now (<see cref="StatusFlags.None"/> while fading out or off).</summary>
        public StatusFlags GlowStatus { get; private set; }

        public float CurrentAlpha => Mathf.Max(0f, appliedAlpha);

        public Image GlowImage => glowImage;

        [Inject]
        public void Construct(HeroElementStatus heroStatus, ElementConfig elementConfig, HeroStatusConfig statusConfig)
        {
            status = heroStatus;
            elements = elementConfig;
            config = statusConfig;
        }

#if UNITY_EDITOR
        /// <summary>Wiring by the HUD tool.</summary>
        public void EditorSetup(Image image) => glowImage = image;
#endif

        private HeroStatusConfig Config => config != null ? config : HeroStatusConfig.Default;

        private void Awake()
        {
            if (glowImage == null) glowImage = GetComponent<Image>();
            if (glowImage != null) glowImage.raycastTarget = false;
            Apply(0f);
        }

        private void Start()
        {
            UiCanvasIsolation.Isolate(gameObject);
        }

        public static StatusFlags FilterDamagingStatuses(HeroElementStatus status)
        {
            if (status == null) return StatusFlags.None;
            StatusFlags flags = status.Flags;
            if (flags == StatusFlags.None) return StatusFlags.None;
            if (status.ElementDamageMultiplier(Element.Fire) <= 0f) flags &= ~StatusFlags.Burning;
            if (status.ElementDamageMultiplier(Element.Poison) <= 0f) flags &= ~StatusFlags.Poisoned;
            if (status.ElementDamageMultiplier(Element.Lightning) <= 0f)
                flags &= ~(StatusFlags.Shocked | StatusFlags.Stunned);
            return flags;
        }

        private void Update()
        {
            HeroHealth hero = status != null && status.Enabled ? status.Hero : null;
            StatusFlags flags = hero != null && !hero.IsDead ? FilterDamagingStatuses(status) : StatusFlags.None;
            HeroStatusFeedback mode = hero != null ? hero.StatusFeedback : HeroStatusFeedback.Full;
            Tick(flags, mode, Time.unscaledDeltaTime);
        }

        /// <summary>One frame of the glow (Update; tests).</summary>
        public void Tick(StatusFlags flags, HeroStatusFeedback mode, float deltaTime)
        {
            StatusFlags target = HeroDamageFeedback.StatusGlow(mode)
                ? ElementRules.DominantTint(flags & GlowStatuses)
                : StatusFlags.None;
            GlowStatus = target;

            if (target != StatusFlags.None && target != shownStatus)
            {
                shownStatus = target;
                ElementConfig cfg = elements != null ? elements : ElementConfig.Default;
                colour = cfg.GetElementColor(HeroStatusHudUI.ElementOf(target));
                appliedAlpha = -1f; // the colour changed: write it even at the same alpha
            }

            HeroStatusConfig c = Config;
            float goal = target != StatusFlags.None ? Mathf.Clamp01(c.glowAlpha) : 0f;
            // From the current strength too: a glow lowered mid-run (DEV, tests) still fades out in glowFadeSeconds.
            float speed = c.glowFadeSeconds > 0.001f
                ? Mathf.Max(Mathf.Clamp01(c.glowAlpha), alpha) / c.glowFadeSeconds
                : float.MaxValue;
            alpha = Mathf.MoveTowards(alpha, goal, speed * Mathf.Max(0f, deltaTime));
            if (alpha <= 0f) shownStatus = StatusFlags.None;
            Apply(alpha);
        }

        private void Apply(float value)
        {
            // Whole steps of 1/255: a held glow writes nothing.
            float quantized = Mathf.Round(Mathf.Clamp01(value) * 255f) / 255f;
            if (Mathf.Approximately(quantized, appliedAlpha)) return;
            appliedAlpha = quantized;
            if (glowImage == null) return;
            Color c = colour;
            c.a = quantized;
            glowImage.color = c;
            bool visible = quantized > 0f;
            if (glowImage.enabled != visible) glowImage.enabled = visible;
        }
    }
}
