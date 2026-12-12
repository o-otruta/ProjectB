using ProjectB.Elements;
using UnityEngine;
using UnityEngine.UI;
using VContainer;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.4d: the hero's element statuses as badges next to the health bar under the hero (built by
    /// <c>HeroStatusHudTool</c> as a child of <c>HpBar</c>, so it follows the hero and shares the bar's nested canvas).
    /// Up to three badges in the priority of <see cref="ElementRules.DominantTint"/>: the element icon and colour of
    /// <see cref="ElementConfig"/> on a themed plate, a ring of the time left around it; Frozen and Stunned get a bigger
    /// badge. No text. A badge is laid out only when the set of shown statuses changes, and its ring moves in whole
    /// steps (<see cref="ringSteps"/>), so the canvas is not rebuilt every frame. No allocations in the frame.
    /// </summary>
    public sealed class HeroStatusHudUI : MonoBehaviour
    {
        public const int MaxBadges = 3;

        [SerializeField] private RectTransform[] badges = new RectTransform[MaxBadges];
        [SerializeField] private Image[] rings = new Image[MaxBadges];
        [SerializeField] private Image[] icons = new Image[MaxBadges];
        [Tooltip("Badge size in canvas units (Burning, Wet, Chilled, Shocked, Poisoned, Tarred)")]
        [SerializeField, Min(8f)] private float badgeSize = 52f;
        [Tooltip("Badge size of Frozen and Stunned: the strong slows")]
        [SerializeField, Min(8f)] private float bigBadgeSize = 64f;
        [SerializeField, Min(0f)] private float spacing = 6f;
        [Tooltip("The time-left ring moves in this many steps around the circle")]
        [SerializeField, Range(8, 128)] private int ringSteps = 48;

        private HeroElementStatus status;
        private ElementConfig elements;
        private const int StatusBits = 10;

        private readonly StatusFlags[] shown = new StatusFlags[MaxBadges];
        private readonly int[] ringStep = new int[MaxBadges];
        // The longest time left seen for each status since it started (the ring's full circle), by flag bit: a refresh
        // fills the ring again, and a status that moves to another badge keeps its ring.
        private readonly float[] fullTime = new float[StatusBits];

        /// <summary>The statuses on the badges, in order; <see cref="StatusFlags.None"/> for a hidden badge.</summary>
        public StatusFlags ShownAt(int index) => index >= 0 && index < MaxBadges ? shown[index] : StatusFlags.None;

        public int ShownCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxBadges; i++)
                {
                    if (shown[i] != StatusFlags.None) count++;
                }
                return count;
            }
        }

        public RectTransform BadgeAt(int index) => index >= 0 && index < badges.Length ? badges[index] : null;

        public Image RingAt(int index) => index >= 0 && index < rings.Length ? rings[index] : null;

        public Image IconAt(int index) => index >= 0 && index < icons.Length ? icons[index] : null;

        public float BadgeSize => badgeSize;

        public float BigBadgeSize => bigBadgeSize;

        public float Spacing => spacing;

        [Inject]
        public void Construct(HeroElementStatus heroStatus, ElementConfig elementConfig)
        {
            status = heroStatus;
            elements = elementConfig;
        }

#if UNITY_EDITOR
        /// <summary>Wiring by the HUD tool.</summary>
        public void EditorSetup(RectTransform[] badgeRoots, Image[] ringImages, Image[] iconImages, float size,
            float bigSize, float gap)
        {
            badges = badgeRoots;
            rings = ringImages;
            icons = iconImages;
            badgeSize = size;
            bigBadgeSize = bigSize;
            spacing = gap;
        }
#endif

        private void Awake()
        {
            for (int i = 0; i < badges.Length; i++)
            {
                if (badges[i] != null) badges[i].gameObject.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            if (status == null || !status.Enabled || status.Hero == null || status.Hero.IsDead)
            {
                Show(default);
                return;
            }
            Show(status.State);
        }

        /// <summary>Shows the statuses of <paramref name="state"/> (LateUpdate; tests).</summary>
        public void Show(in ElementState state)
        {
            for (int bit = 0; bit < StatusBits; bit++)
            {
                StatusFlags flag = (StatusFlags)(1 << bit);
                if ((state.Flags & flag) == 0) fullTime[bit] = 0f;
                else fullTime[bit] = Mathf.Max(fullTime[bit], Remaining(in state, flag));
            }

            StatusFlags left = state.Flags;
            bool layout = false;
            for (int i = 0; i < MaxBadges; i++)
            {
                StatusFlags next = ElementRules.DominantTint(left);
                left &= ~next;
                if (next != shown[i])
                {
                    layout = true;
                    shown[i] = next;
                    ringStep[i] = -1;
                    if (next != StatusFlags.None) Dress(i, next);
                }
                if (next != StatusFlags.None) SetRing(i, Remaining(in state, next), fullTime[BitOf(next)]);
            }

            if (layout) Layout();
        }

        private static int BitOf(StatusFlags flag)
        {
            int value = (int)flag;
            int bit = 0;
            while (value > 1 && bit < StatusBits - 1)
            {
                value >>= 1;
                bit++;
            }
            return bit;
        }

        private void Dress(int index, StatusFlags flag)
        {
            ElementConfig cfg = elements != null ? elements : ElementConfig.Default;
            Element element = ElementOf(flag);
            Color colour = cfg.GetElementColor(element);
            Image icon = index < icons.Length ? icons[index] : null;
            if (icon != null)
            {
                Sprite sprite = cfg.GetElementIcon(element);
                if (icon.sprite != sprite) icon.sprite = sprite;
                icon.color = colour;
            }
            Image ring = index < rings.Length ? rings[index] : null;
            if (ring != null) ring.color = colour;
        }

        private void SetRing(int index, float remaining, float full)
        {
            Image ring = index < rings.Length ? rings[index] : null;
            if (ring == null) return;
            float fraction = full > 0.0001f ? Mathf.Clamp01(remaining / full) : 0f;
            int steps = Mathf.Max(1, ringSteps);
            int step = Mathf.CeilToInt(fraction * steps);
            if (step == ringStep[index]) return;
            ringStep[index] = step;
            ring.fillAmount = (float)step / steps;
        }

        /// <summary>Badges side by side from the left edge, the big ones for Frozen and Stunned.</summary>
        private void Layout()
        {
            float x = 0f;
            for (int i = 0; i < MaxBadges && i < badges.Length; i++)
            {
                RectTransform badge = badges[i];
                if (badge == null) continue;
                bool visible = shown[i] != StatusFlags.None;
                if (badge.gameObject.activeSelf != visible) badge.gameObject.SetActive(visible);
                if (!visible) continue;

                float size = IsBig(shown[i]) ? bigBadgeSize : badgeSize;
                badge.sizeDelta = new Vector2(size, size);
                badge.anchoredPosition = new Vector2(x + size * 0.5f, 0f);
                x += size + spacing;
            }
        }

        public static bool IsBig(StatusFlags flag) => flag == StatusFlags.Frozen || flag == StatusFlags.Stunned;

        public static Element ElementOf(StatusFlags flag) => flag switch
        {
            StatusFlags.Burning => Element.Fire,
            StatusFlags.Wet => Element.Water,
            StatusFlags.Chilled => Element.Frost,
            StatusFlags.Frozen => Element.Frost,
            StatusFlags.Shocked => Element.Lightning,
            StatusFlags.Stunned => Element.Lightning,
            StatusFlags.Poisoned => Element.Poison,
            StatusFlags.Tarred => Element.Tar,
            _ => Element.None
        };

        /// <summary>Seconds left of one status in <paramref name="state"/>.</summary>
        public static float Remaining(in ElementState state, StatusFlags flag) => flag switch
        {
            StatusFlags.Burning => state.BurningTime,
            StatusFlags.Wet => state.WetTime,
            StatusFlags.Chilled => state.ChilledTime,
            StatusFlags.Frozen => state.FrozenTime,
            StatusFlags.Shocked => state.ShockedTime,
            StatusFlags.Stunned => state.StunnedTime,
            StatusFlags.Poisoned => state.PoisonedTime,
            StatusFlags.Tarred => state.TarredTime,
            _ => 0f
        };
    }
}
