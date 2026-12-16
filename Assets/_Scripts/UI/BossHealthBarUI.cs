using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Platform;
using ProjectB.Visuals;

namespace ProjectB.UI
{
    public class BossHealthBarUI : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private GameObject barRoot;
        [SerializeField] private TextMeshProUGUI bossNameText;
        [SerializeField] private TextMeshProUGUI hpValueText;
        [SerializeField] private Slider hpSlider;
        [SerializeField] private Image fillImage;
        [Tooltip("Sprint 13: themed bar with a damage ghost-trail (replaces the Slider when assigned).")]
        [SerializeField] private ProgressBarUI progressBar;
        [Tooltip("Sprint 19.3: running damage sum under the bar. Created at runtime under barRoot when empty.")]
        [SerializeField] private TextMeshProUGUI damageSummaryText;

        private GameEventBus eventBus;
        private string activeBossId;
        private bool activeIsMiniBoss;
        private bool isSubscribed;
        private int lastDisplayedCur = int.MinValue;
        private int lastDisplayedMax = int.MinValue;
        private readonly char[] hpCharBuffer = new char[24];

        // Sprint 19.3: boss damage summary (no numbers over the boss body; the sum lives here).
        private DamageNumberConfig damageNumberConfig;
        private DamageNumberSettings damageNumberSettings;
        private readonly char[] summaryCharBuffer = new char[24];
        private int lastBossHp = -1;
        private long summarySum;
        private float summaryIdleTime;
        private float summaryPunch;
        private LayoutMode currentLayoutMode = LayoutMode.Portrait;
        private LayoutModeBinding layoutBinding;

        public long DamageSummaryValue => summarySum;
        public bool IsDamageSummaryVisible => damageSummaryText != null && damageSummaryText.enabled && summarySum > 0;
        public TextMeshProUGUI DamageSummaryText => damageSummaryText;

        [Inject]
        public void Construct(GameEventBus eventBus, DamageNumberConfig damageNumberConfig = null, DamageNumberSettings damageNumberSettings = null)
        {
            this.eventBus = eventBus;
            this.damageNumberConfig = damageNumberConfig;
            this.damageNumberSettings = damageNumberSettings;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void Awake()
        {
            // HP fill, ghost trail and the damage summary punch change every frame of a boss fight.
            UiCanvasIsolation.Isolate(gameObject);
            EnsureSummaryText();
            Hide();
        }

        private void Update()
        {
            TickDamageSummary(Time.deltaTime);
        }

        private DamageNumberConfig SummaryConfig
        {
            get
            {
                if (damageNumberConfig == null)
                {
                    damageNumberConfig = Resources.Load<DamageNumberConfig>(DamageNumberConfig.DEFAULT_RESOURCE_PATH);
                }
                return damageNumberConfig;
            }
        }

        private bool SummaryAllowed => (damageNumberSettings ?? DamageNumberSettings.Current).Mode != DamageNumberMode.Off;

        private void EnsureSummaryText()
        {
            if (damageSummaryText != null || barRoot == null) return;

            var go = new GameObject("DamageSummary", typeof(RectTransform));
            go.transform.SetParent(barRoot.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -6f);
            rt.sizeDelta = new Vector2(-44f, 46f);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 36f;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            UiTheme theme = UiTheme.Current;
            if (theme != null && theme.displayFont != null && theme.numberMaterial != null)
            {
                tmp.font = theme.displayFont;
                tmp.fontSharedMaterial = theme.numberMaterial;
            }
            tmp.text = "-0000000";
            tmp.enabled = false;
            damageSummaryText = tmp;
            PositionDamageSummary();
        }

        public void ApplyLayoutMode(LayoutMode mode)
        {
            currentLayoutMode = mode;
            PositionDamageSummary();
        }

        private void PositionDamageSummary()
        {
            if (damageSummaryText == null) return;
            var rt = damageSummaryText.rectTransform;
            if (currentLayoutMode == LayoutMode.Landscape)
            {
                rt.anchorMin = new Vector2(1f, 0.5f);
                rt.anchorMax = new Vector2(1f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(14f, 0f);
                rt.sizeDelta = new Vector2(190f, 46f);
                damageSummaryText.alignment = TextAlignmentOptions.MidlineLeft;
                damageSummaryText.fontSize = 30f;
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -6f);
                rt.sizeDelta = new Vector2(-44f, 46f);
                damageSummaryText.alignment = TextAlignmentOptions.Center;
                damageSummaryText.fontSize = 36f;
            }
        }

        /// <summary>Accumulates a positive HP drop of the tracked boss into the running sum.</summary>
        public void AddBossDamage(int amount)
        {
            if (amount <= 0) return;
            summarySum += amount;
            summaryIdleTime = 0f;
            summaryPunch = 1f;
            RefreshSummaryText();
        }

        public void TickDamageSummary(float deltaTime)
        {
            if (damageSummaryText == null) return;

            bool allowed = SummaryAllowed;
            if (summarySum <= 0 || !allowed || barRoot == null || !barRoot.activeSelf)
            {
                if (damageSummaryText.enabled) damageSummaryText.enabled = false;
                if (!allowed) summarySum = 0;
                return;
            }

            DamageNumberConfig c = SummaryConfig;
            float hold = c != null ? c.bossSummaryHoldSeconds : 2f;
            float fade = c != null ? Mathf.Max(0.05f, c.bossSummaryFadeSeconds) : 0.5f;

            summaryIdleTime += Mathf.Max(0f, deltaTime);
            summaryPunch = Mathf.Max(0f, summaryPunch - deltaTime * 6f);

            float alpha = summaryIdleTime <= hold ? 1f : 1f - (summaryIdleTime - hold) / fade;
            if (alpha <= 0f)
            {
                summarySum = 0;
                damageSummaryText.enabled = false;
                return;
            }

            if (!damageSummaryText.enabled) damageSummaryText.enabled = true;
            Color col = c != null ? c.bossColor : Color.white;
            col.a = alpha;
            damageSummaryText.color = col;
            float s = 1f + 0.12f * summaryPunch;
            damageSummaryText.rectTransform.localScale = new Vector3(s, s, 1f);
        }

        private void RefreshSummaryText()
        {
            if (damageSummaryText == null) return;
            int len = WriteDamageSummary(summaryCharBuffer, summarySum);
            damageSummaryText.SetCharArray(summaryCharBuffer, 0, len);
        }

        /// <summary>"-12 345" with space grouping, written without allocations.</summary>
        public static int WriteDamageSummary(char[] buffer, long value)
        {
            if (value < 0) value = 0;
            int digits = 0;
            long tmp = value;
            do { digits++; tmp /= 10; } while (tmp > 0);
            int groups = (digits - 1) / 3;
            int len = 1 + digits + groups;
            if (len > buffer.Length) return 0;

            buffer[0] = '-';
            int pos = len - 1;
            int written = 0;
            tmp = value;
            do
            {
                if (written > 0 && written % 3 == 0) buffer[pos--] = ' ';
                buffer[pos--] = (char)('0' + (int)(tmp % 10));
                tmp /= 10;
                written++;
            } while (tmp > 0);
            return len;
        }

        private void Start()
        {
            Subscribe();
        }

        private void OnEnable()
        {
            layoutBinding ??= new LayoutModeBinding(ApplyLayoutMode);
            if (layoutBinding.Enable())
            {
                currentLayoutMode = layoutBinding.Service.Mode;
            }
            EnsureSummaryText();
            PositionDamageSummary();
            Subscribe();
        }

        private void OnDisable()
        {
            layoutBinding?.Disable();
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (eventBus == null || isSubscribed) return;

            eventBus.Subscribe<BossSpawnedEvent>(OnBossSpawned);
            eventBus.Subscribe<BossHealthChangedEvent>(OnBossHealthChanged);
            eventBus.Subscribe<BossDefeatedEvent>(OnBossDefeated);
            eventBus.Subscribe<RunEndedEvent>(OnRunEnded);
            isSubscribed = true;
        }

        private void Unsubscribe()
        {
            if (eventBus == null || !isSubscribed) return;

            eventBus.Unsubscribe<BossSpawnedEvent>(OnBossSpawned);
            eventBus.Unsubscribe<BossHealthChangedEvent>(OnBossHealthChanged);
            eventBus.Unsubscribe<BossDefeatedEvent>(OnBossDefeated);
            eventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
            isSubscribed = false;
        }

        private void OnBossSpawned(BossSpawnedEvent evt)
        {
            Sprite fill = evt.Boss != null && evt.Boss.BossData != null ? evt.Boss.BossData.hpBarFill : null;
            Show(evt.BossId, evt.DisplayName, evt.CurrentHp, evt.MaxHp, evt.IsMiniBoss, fill);
        }

        /// <summary>The map boss's bar is shown with its own fill; mini-bosses (author 16.12.2026: the bar is back) take
        /// <see cref="UiTheme.bossHpFillSprite"/>. A mini-boss never takes the bar from the map boss.</summary>
        public void Show(string bossId, string displayName, int currentHp, int maxHp, bool isMiniBoss, Sprite fill = null)
        {
            if (isMiniBoss && IsShowingMapBoss) return;

            activeBossId = bossId;
            activeIsMiniBoss = isMiniBoss;
            lastBossHp = currentHp;
            summarySum = 0;
            summaryIdleTime = 0f;

            if (barRoot != null) barRoot.SetActive(true);
            if (bossNameText != null)
            {
                bossNameText.text = string.IsNullOrEmpty(displayName)
                    ? Loc.Get("ui.hud.boss_upper", "BOSS")
                    : displayName.ToUpperInvariant();
            }

            Sprite fillSprite = fill != null ? fill : UiTheme.Current.bossHpFillSprite;
            if (progressBar != null)
            {
                // The fills carry their own colours: the image stays white.
                if (progressBar.FillImage != null && fillSprite != null) progressBar.FillImage.sprite = fillSprite;
                progressBar.SetFillColor(fillSprite != null ? UiColor.White : (isMiniBoss ? UiColor.Warning : UiColor.Danger));
                progressBar.SetValue(currentHp, Mathf.Max(1, maxHp), instant: true);
            }
            else if (fillImage != null)
            {
                fillImage.color = isMiniBoss ? UiTheme.Current.warning : UiTheme.Current.danger;
            }

            UpdateBar(currentHp, maxHp);
        }

        public bool IsShowing => barRoot != null && barRoot.activeSelf;
        public bool IsShowingMapBoss => IsShowing && !activeIsMiniBoss;
        public string ActiveBossId => activeBossId;
        public Sprite ActiveFill => progressBar != null && progressBar.FillImage != null ? progressBar.FillImage.sprite : null;

        private void OnBossHealthChanged(BossHealthChangedEvent evt)
        {
            if (barRoot == null || !barRoot.activeSelf) return;
            if (!string.IsNullOrEmpty(activeBossId) && evt.BossId != activeBossId) return;

            if (lastBossHp >= 0 && evt.CurrentHp < lastBossHp && SummaryAllowed)
            {
                AddBossDamage(lastBossHp - evt.CurrentHp);
            }
            lastBossHp = evt.CurrentHp;

            UpdateBar(evt.CurrentHp, evt.MaxHp);
        }

        private void OnBossDefeated(BossDefeatedEvent evt)
        {
            if (string.IsNullOrEmpty(activeBossId) || evt.BossId == activeBossId)
            {
                Hide();
            }
        }

        private void OnRunEnded(RunEndedEvent _)
        {
            Hide();
        }

        private void UpdateBar(int currentHp, int maxHp)
        {
            int safeMax = Mathf.Max(1, maxHp);
            int safeCur = Mathf.Clamp(currentHp, 0, safeMax);

            if (hpSlider != null)
            {
                hpSlider.maxValue = safeMax;
                hpSlider.value = safeCur;
            }
            if (progressBar != null)
            {
                progressBar.SetValue(safeCur, safeMax);
            }

            if (hpValueText != null && (safeCur != lastDisplayedCur || safeMax != lastDisplayedMax))
            {
                lastDisplayedCur = safeCur;
                lastDisplayedMax = safeMax;
                int len = HpBarUI.WriteRatioToBuffer(hpCharBuffer, safeCur, safeMax);
                hpValueText.SetCharArray(hpCharBuffer, 0, len);
            }
        }

        public void Hide()
        {
            activeBossId = null;
            activeIsMiniBoss = false;
            lastBossHp = -1;
            summarySum = 0;
            if (damageSummaryText != null) damageSummaryText.enabled = false;
            lastDisplayedCur = int.MinValue;
            lastDisplayedMax = int.MinValue;
            if (barRoot != null) barRoot.SetActive(false);
        }
    }
}
