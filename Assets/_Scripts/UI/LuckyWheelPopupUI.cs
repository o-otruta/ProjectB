using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7c: "Lucky wheel" — eight equal sectors with their prize and chance written on them, the tickets, and
    /// "Spin" (the window's one Primary button; without tickets it is Secondary, disabled, with a line saying where
    /// tickets come from). The outcome is picked and credited before the wheel turns (<see cref="LuckyWheelService"/>);
    /// the wheel then slows down for about three seconds and stops inside the won sector, away from its edges. A press
    /// on the wheel or on the button skips to the result; closing the window mid-spin loses nothing.
    /// </summary>
    public sealed class LuckyWheelPopupUI : MenuPopupUI
    {
        [Header("Content")]
        [Tooltip("Turns with the sectors and their labels; the pointer stays at the top.")]
        [SerializeField] private RectTransform wheel;
        [Tooltip("Sector slices (radial fills of a disc), clockwise from the top, in the order of RetentionConfig.wheelSectors.")]
        [SerializeField] private Image[] sectorSlices;
        [Tooltip("Lines between sectors: divider i sits between sector i and sector i + 1.")]
        [SerializeField] private RectTransform[] sectorDividers;
        [Tooltip("Sector labels; each sits in its own holder at the wheel centre, turned to its sector.")]
        [SerializeField] private TMP_Text[] sectorLabels;
        [SerializeField] private TMP_Text ticketsText;
        [SerializeField] private TMP_Text resultText;
        [SerializeField] private TMP_Text hintText;
        [SerializeField] private Button spinButton;
        [Tooltip("A press on the wheel skips the spin to its result.")]
        [SerializeField] private Button wheelButton;

        private readonly StringBuilder textBuilder = new StringBuilder(96);
        private LuckyWheelService wheelService;
        private InputModeService inputModeService;
        private ThemedButton spinStyle;
        private bool contentWired;

        private bool spinning;
        private float spinTime;
        private float spinDuration;
        private float startAngle;
        private float endAngle;
        private WheelSpinResult pendingResult;

        protected override InputModeService FocusInputMode => inputModeService;

        public bool IsSpinning => spinning;

        /// <summary>The wheel's current turn in degrees (counter-clockwise, as Unity UI rotates).</summary>
        public float WheelAngle => wheel != null ? wheel.localEulerAngles.z : 0f;

        [Inject]
        public void Construct(LuckyWheelService wheelService, InputModeService inputModeService = null)
        {
            this.wheelService = wheelService;
            this.inputModeService = inputModeService;
        }

        protected override void Awake()
        {
            base.Awake();
            WireContent();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (!contentWired) return;
            if (spinButton != null) spinButton.onClick.RemoveListener(OnSpinClicked);
            if (wheelButton != null) wheelButton.onClick.RemoveListener(OnWheelPressed);
        }

        private void WireContent()
        {
            if (contentWired) return;
            contentWired = true;
            if (spinButton != null)
            {
                spinButton.onClick.AddListener(OnSpinClicked);
                spinStyle = spinButton.GetComponent<ThemedButton>();
            }
            if (wheelButton != null) wheelButton.onClick.AddListener(OnWheelPressed);
        }

        private void Update()
        {
            if (!spinning) return;
            spinTime += Time.unscaledDeltaTime;
            float t = spinDuration > 0f ? Mathf.Clamp01(spinTime / spinDuration) : 1f;
            SetWheelAngle(Mathf.LerpUnclamped(startAngle, endAngle, EaseOut(t)));
            if (t >= 1f) FinishSpin();
        }

        protected override void OnShown()
        {
            WireContent();
            BindSectors();
            ShowResult(false);
            Refresh();
        }

        protected override void OnHiding()
        {
            // The prize is already in the save: closing mid-spin just stops the wheel on it.
            if (spinning) FinishSpin(silent: true);
        }

        public override Selectable GetFirstSelectable()
        {
            if (spinButton != null && spinButton.gameObject.activeInHierarchy && spinButton.interactable) return spinButton;
            return base.GetFirstSelectable();
        }

        /// <summary>"Spin": starts a spin, or skips the running one to its result.</summary>
        public void OnSpinClicked()
        {
            WireContent();
            if (spinning)
            {
                FinishSpin();
                return;
            }
            if (wheelService == null || !wheelService.TrySpin(out WheelSpinResult result)) return;
            StartSpin(result);
        }

        private void OnWheelPressed()
        {
            if (spinning) FinishSpin();
        }

        private void StartSpin(WheelSpinResult result)
        {
            pendingResult = result;
            int count = Mathf.Max(1, wheelService.SectorCount);
            float sectorAngle = 360f / count;
            // Sector i is drawn i sectors clockwise from the top; turning the wheel by i sectors counter-clockwise
            // brings it under the pointer. The stop point stays in the middle 60 % of the sector.
            float target = Mod360(result.sector * sectorAngle + wheelService.PickStopOffset() * sectorAngle * 0.5f);
            float current = WheelAngle;
            float delta = Mod360(current - target);
            startAngle = current;
            endAngle = current - (360f * Mathf.Max(1, wheelService.SpinTurns) + delta); // clockwise
            spinDuration = Mathf.Max(0.1f, wheelService.SpinSeconds);
            spinTime = 0f;
            spinning = true;
            ShowResult(false);
            Refresh();
            UiAudio.Play(SfxType.UiConfirm);
        }

        private void FinishSpin(bool silent = false)
        {
            spinning = false;
            SetWheelAngle(endAngle);
            ShowResult(true);
            Refresh();
            if (!silent) UiAudio.Play(SfxType.CoinPickup);
            UiFocusHelper.SetFirstSelected(GetFirstSelectable(), FocusInputMode);
        }

        private void SetWheelAngle(float angle)
        {
            if (wheel != null) wheel.localEulerAngles = new Vector3(0f, 0f, Mod360(angle));
        }

        /// <summary>
        /// Lays the sectors out from the config (count, colour by prize) and writes every prize and chance (the coins
        /// follow the best run). Sector i is centred i sectors clockwise from the top.
        /// </summary>
        private void BindSectors()
        {
            if (wheelService == null) return;
            int count = wheelService.SectorCount;
            float step = 360f / Mathf.Max(1, count);
            if (sectorSlices != null)
            {
                for (int i = 0; i < sectorSlices.Length; i++)
                {
                    Image slice = sectorSlices[i];
                    if (slice == null) continue;
                    bool exists = i < count;
                    if (slice.gameObject.activeSelf != exists) slice.gameObject.SetActive(exists);
                    if (!exists) continue;
                    slice.fillAmount = 1f / count;
                    slice.rectTransform.localEulerAngles = new Vector3(0f, 0f, step * 0.5f - i * step);
                    var themed = slice.GetComponent<ThemedGraphic>();
                    if (themed != null) themed.Configure(SectorColor(wheelService.GetSector(i)), 1f, UiSprite.Disc);
                }
            }
            if (sectorDividers != null)
            {
                for (int i = 0; i < sectorDividers.Length; i++)
                {
                    RectTransform divider = sectorDividers[i];
                    if (divider == null) continue;
                    bool exists = i < count && count > 1;
                    if (divider.gameObject.activeSelf != exists) divider.gameObject.SetActive(exists);
                    if (exists) divider.localEulerAngles = new Vector3(0f, 0f, -(i + 0.5f) * step);
                }
            }
            if (sectorLabels == null) return;
            for (int i = 0; i < sectorLabels.Length; i++)
            {
                TMP_Text label = sectorLabels[i];
                if (label == null) continue;
                Transform holder = label.transform.parent;
                bool exists = i < count;
                if (holder.gameObject.activeSelf != exists) holder.gameObject.SetActive(exists);
                if (!exists) continue;

                holder.localEulerAngles = new Vector3(0f, 0f, -i * step);
                WheelSector sector = wheelService.GetSector(i);
                textBuilder.Clear();
                AppendPrize(wheelService.CoinsFor(i), sector.shards, sector.tickets, stacked: true);
                textBuilder.Append("\n<size=80%>")
                    .Append(Loc.Format("ui.wheel.chance", FormatPercent(wheelService.ChanceOf(i) * 100f)))
                    .Append("</size>");
                label.text = textBuilder.ToString();
            }
        }

        /// <summary>A sector's colour says what it gives: coins violet, Shards blue, a ticket green.</summary>
        public static UiColor SectorColor(WheelSector sector)
        {
            if (sector.tickets > 0) return UiColor.Success;
            if (sector.shards > 0) return UiColor.Ad;
            return UiColor.Accent;
        }

        private void Refresh()
        {
            int tickets = wheelService != null ? wheelService.Tickets : 0;
            if (ticketsText != null)
                ticketsText.text = "<sprite name=\"ticket\"> " + Loc.Format("ui.wheel.tickets", tickets.ToString(CultureInfo.InvariantCulture));

            bool canSpin = wheelService != null && wheelService.CanSpin;
            bool active = spinning || canSpin;
            if (spinButton != null) spinButton.interactable = active;
            if (spinStyle != null)
            {
                ButtonStyle style = active ? ButtonStyle.Primary : ButtonStyle.Secondary;
                if (spinStyle.Style != style) spinStyle.SetStyle(style);
            }
            if (hintText != null)
            {
                bool showHint = !active;
                if (hintText.gameObject.activeSelf != showHint) hintText.gameObject.SetActive(showHint);
            }
        }

        private void ShowResult(bool show)
        {
            if (resultText == null) return;
            if (show)
            {
                textBuilder.Clear();
                AppendPrize(pendingResult.coins, pendingResult.shards, pendingResult.tickets, stacked: false);
                resultText.text = textBuilder.ToString();
            }
            if (resultText.gameObject.activeSelf != show) resultText.gameObject.SetActive(show);
        }

        /// <summary>"+120 (coin)" etc.; on a sector the icon sits above the number.</summary>
        private void AppendPrize(int coins, int shards, int tickets, bool stacked)
        {
            bool first = true;
            void Part(string sprite, int amount)
            {
                if (amount <= 0) return;
                if (!first) textBuilder.Append(stacked ? "\n" : "  ");
                first = false;
                if (stacked)
                {
                    textBuilder.Append("<size=140%><sprite name=\"").Append(sprite).Append("\"></size>\n")
                        .Append(amount.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    textBuilder.Append('+').Append(amount.ToString(CultureInfo.InvariantCulture))
                        .Append(" <sprite name=\"").Append(sprite).Append("\">");
                }
            }
            Part("coin", coins);
            Part("shard", shards);
            Part("ticket", tickets);
        }

        private static float EaseOut(float t)
        {
            float u = 1f - t;
            return 1f - u * u * u;
        }

        private static float Mod360(float angle)
        {
            angle %= 360f;
            return angle < 0f ? angle + 360f : angle;
        }

        private static string FormatPercent(float value) => ConstellationTreeUI.FormatNumber(Mathf.Round(value * 10f) / 10f);
    }
}
