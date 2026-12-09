using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.Visuals;

namespace ProjectB.UI
{
    public class SettingsPopupUI : MonoBehaviour
    {
        [SerializeField] private GameObject popupPanel;
        [SerializeField] private Slider musicSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private TextMeshProUGUI musicValueText;
        [SerializeField] private TextMeshProUGUI sfxValueText;
        [SerializeField] private Button closeButton;
        [Tooltip("Sprint 12.3: language switch row.")]
        [SerializeField] private GameObject languageRow;
        [SerializeField] private TMP_Text languageValueText;
        [SerializeField] private ThemedButton englishButton;
        [SerializeField] private ThemedButton ukrainianButton;
        [SerializeField] private ThemedButton russianButton;
        [Tooltip("Sprint 19.3: damage numbers Full / Compact / Off row.")]
        [SerializeField] private GameObject damageNumbersRow;
        [SerializeField] private TMP_Text damageNumbersValueText;
        [SerializeField] private ThemedButton damageNumbersFullButton;
        [SerializeField] private ThemedButton damageNumbersCompactButton;
        [SerializeField] private ThemedButton damageNumbersOffButton;
        [SerializeField] private TMP_Text screenShakeValueText;
        [SerializeField] private ThemedButton screenShakeFullButton;
        [SerializeField] private ThemedButton screenShakeReducedButton;
        [SerializeField] private ThemedButton screenShakeOffButton;
        [Tooltip("Sprint 21.4: MainMenu background Live / Static toggle row.")]
        [SerializeField] private GameObject menuBackgroundRow;
        [SerializeField] private TMP_Text menuBackgroundValueText;
        [SerializeField] private ThemedButton menuBackgroundLiveButton;
        [SerializeField] private ThemedButton menuBackgroundStaticButton;
        [SerializeField] private Button backgroundButton;

        private AudioManager audioManager;
        private LocalizationService localization;
        private InputModeService inputModeService;
        private DamageNumberSettings damageNumberSettings;
        private HitFeelOptions hitFeelOptions;
        private MenuBackgroundSettings menuBackgroundSettings;
        private Action cachedLanguageChanged;
        private Action<MenuBackgroundMode> cachedBackgroundChanged;
        private MenuBackgroundSettings subscribedBackgroundSettings;

        public bool IsOpen => popupPanel != null && popupPanel.activeSelf;
        public event Action OnClosed;

        private LocalizationService ActiveLocalization => localization ?? LocalizationService.Current;
        private DamageNumberSettings ActiveDamageNumberSettings => damageNumberSettings ?? DamageNumberSettings.Current;
        private MenuBackgroundSettings ActiveMenuBackgroundSettings => menuBackgroundSettings ?? MenuBackgroundSettings.Current;

        [Inject]
        public void Construct(
            AudioManager audioManager,
            LocalizationService localization = null,
            InputModeService inputModeService = null,
            DamageNumberSettings damageNumberSettings = null,
            HitFeelOptions hitFeelOptions = null,
            MenuBackgroundSettings menuBackgroundSettings = null)
        {
            UnsubscribeLanguage();
            UnsubscribeBackground();
            this.audioManager = audioManager;
            this.localization = localization;
            this.inputModeService = inputModeService;
            this.damageNumberSettings = damageNumberSettings;
            this.hitFeelOptions = hitFeelOptions;
            this.menuBackgroundSettings = menuBackgroundSettings;
            if (isActiveAndEnabled)
            {
                SubscribeLanguage();
                SubscribeBackground();
            }
        }

        private void Awake()
        {
            if (musicSlider != null) musicSlider.onValueChanged.AddListener(OnMusicSliderChanged);
            if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSfxSliderChanged);
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (backgroundButton != null) backgroundButton.onClick.AddListener(Hide);
            if (englishButton != null && englishButton.Button != null) englishButton.Button.onClick.AddListener(SelectEnglish);
            if (ukrainianButton != null && ukrainianButton.Button != null) ukrainianButton.Button.onClick.AddListener(SelectUkrainian);
            if (russianButton != null && russianButton.Button != null) russianButton.Button.onClick.AddListener(SelectRussian);
            if (damageNumbersFullButton != null && damageNumbersFullButton.Button != null) damageNumbersFullButton.Button.onClick.AddListener(SelectDamageNumbersFull);
            if (damageNumbersCompactButton != null && damageNumbersCompactButton.Button != null) damageNumbersCompactButton.Button.onClick.AddListener(SelectDamageNumbersCompact);
            if (damageNumbersOffButton != null && damageNumbersOffButton.Button != null) damageNumbersOffButton.Button.onClick.AddListener(SelectDamageNumbersOff);
            if (screenShakeFullButton != null && screenShakeFullButton.Button != null) screenShakeFullButton.Button.onClick.AddListener(SelectShakeFull);
            if (screenShakeReducedButton != null && screenShakeReducedButton.Button != null) screenShakeReducedButton.Button.onClick.AddListener(SelectShakeReduced);
            if (screenShakeOffButton != null && screenShakeOffButton.Button != null) screenShakeOffButton.Button.onClick.AddListener(SelectShakeOff);
            if (menuBackgroundLiveButton != null && menuBackgroundLiveButton.Button != null) menuBackgroundLiveButton.Button.onClick.AddListener(SelectBackgroundLive);
            if (menuBackgroundStaticButton != null && menuBackgroundStaticButton.Button != null) menuBackgroundStaticButton.Button.onClick.AddListener(SelectBackgroundStatic);

            if (popupPanel != null) popupPanel.SetActive(false);
        }

        private void OnEnable()
        {
            SubscribeLanguage();
            SubscribeBackground();
            RefreshLanguageButtons();
            RefreshDamageNumberButtons();
            RefreshShakeButtons();
            RefreshBackgroundButtons();
        }

        private void OnDisable()
        {
            UnsubscribeLanguage();
            UnsubscribeBackground();
        }

        private void OnDestroy()
        {
            UnsubscribeLanguage();
            UnsubscribeBackground();
            if (musicSlider != null) musicSlider.onValueChanged.RemoveListener(OnMusicSliderChanged);
            if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(OnSfxSliderChanged);
            if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
            if (backgroundButton != null) backgroundButton.onClick.RemoveListener(Hide);
            if (englishButton != null && englishButton.Button != null) englishButton.Button.onClick.RemoveListener(SelectEnglish);
            if (ukrainianButton != null && ukrainianButton.Button != null) ukrainianButton.Button.onClick.RemoveListener(SelectUkrainian);
            if (russianButton != null && russianButton.Button != null) russianButton.Button.onClick.RemoveListener(SelectRussian);
            if (damageNumbersFullButton != null && damageNumbersFullButton.Button != null) damageNumbersFullButton.Button.onClick.RemoveListener(SelectDamageNumbersFull);
            if (damageNumbersCompactButton != null && damageNumbersCompactButton.Button != null) damageNumbersCompactButton.Button.onClick.RemoveListener(SelectDamageNumbersCompact);
            if (damageNumbersOffButton != null && damageNumbersOffButton.Button != null) damageNumbersOffButton.Button.onClick.RemoveListener(SelectDamageNumbersOff);
            if (screenShakeFullButton != null) screenShakeFullButton.Button.onClick.RemoveListener(SelectShakeFull);
            if (screenShakeReducedButton != null) screenShakeReducedButton.Button.onClick.RemoveListener(SelectShakeReduced);
            if (screenShakeOffButton != null) screenShakeOffButton.Button.onClick.RemoveListener(SelectShakeOff);
            if (menuBackgroundLiveButton != null && menuBackgroundLiveButton.Button != null) menuBackgroundLiveButton.Button.onClick.RemoveListener(SelectBackgroundLive);
            if (menuBackgroundStaticButton != null && menuBackgroundStaticButton.Button != null) menuBackgroundStaticButton.Button.onClick.RemoveListener(SelectBackgroundStatic);
        }

        public void Show()
        {
            if (popupPanel != null) popupPanel.SetActive(true);

            float musicVol = audioManager != null ? audioManager.MusicVolume : SaveData.DEFAULT_MUSIC_VOLUME;
            float sfxVol = audioManager != null ? audioManager.SfxVolume : SaveData.DEFAULT_SFX_VOLUME;

            if (musicSlider != null) musicSlider.SetValueWithoutNotify(musicVol);
            if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(sfxVol);
            UpdateLabels(musicVol, sfxVol);
            RefreshLanguageButtons();
            RefreshDamageNumberButtons();
            RefreshShakeButtons();
            RefreshBackgroundButtons();
            UiFocusHelper.SetFirstSelected(musicSlider != null ? (Selectable)musicSlider : closeButton, inputModeService);
        }

        public void Hide()
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            audioManager?.SaveSettings();
            if (popupPanel != null) popupPanel.SetActive(false);
            OnClosed?.Invoke();
        }

        public void SelectEnglish() => SelectLanguage(SystemLanguage.English);
        public void SelectUkrainian() => SelectLanguage(SystemLanguage.Ukrainian);
        public void SelectRussian() => SelectLanguage(SystemLanguage.Russian);

        public void SelectLanguage(SystemLanguage language)
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            ActiveLocalization.SetLanguage(language);
            RefreshLanguageButtons();
        }

        public void SelectDamageNumbersFull() => SelectDamageNumberMode(DamageNumberMode.Full);
        public void SelectDamageNumbersCompact() => SelectDamageNumberMode(DamageNumberMode.Compact);
        public void SelectDamageNumbersOff() => SelectDamageNumberMode(DamageNumberMode.Off);

        /// <summary>Sprint 19.3: applies at once (mid-run too) and persists.</summary>
        public void SelectDamageNumberMode(DamageNumberMode mode)
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            ActiveDamageNumberSettings.SetMode(mode);
            RefreshDamageNumberButtons();
            RefreshShakeButtons();
        }

        public static string GetDamageNumberModeLabel(DamageNumberMode mode)
        {
            return mode switch
            {
                DamageNumberMode.Full => Loc.Get("ui.settings.damage_numbers_full", "Full"),
                DamageNumberMode.Off => Loc.Get("ui.settings.damage_numbers_off", "Off"),
                _ => Loc.Get("ui.settings.damage_numbers_compact", "Compact")
            };
        }

        public void RefreshDamageNumberButtons()
        {
            DamageNumberMode current = ActiveDamageNumberSettings.Mode;
            if (damageNumbersValueText != null) damageNumbersValueText.text = GetDamageNumberModeLabel(current);
            if (damageNumbersFullButton != null) damageNumbersFullButton.SetStyle(current == DamageNumberMode.Full ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (damageNumbersCompactButton != null) damageNumbersCompactButton.SetStyle(current == DamageNumberMode.Compact ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (damageNumbersOffButton != null) damageNumbersOffButton.SetStyle(current == DamageNumberMode.Off ? ButtonStyle.Accent : ButtonStyle.Secondary);
        }

        private void SelectShakeFull() => SelectShakeMode(ScreenShakeMode.Full);
        private void SelectShakeReduced() => SelectShakeMode(ScreenShakeMode.Reduced);
        private void SelectShakeOff() => SelectShakeMode(ScreenShakeMode.Off);

        public void SelectShakeMode(ScreenShakeMode mode)
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            (hitFeelOptions ?? HitFeelOptions.Current).SetShakeMode(mode);
            RefreshShakeButtons();
        }

        private void RefreshShakeButtons()
        {
            ScreenShakeMode mode = (hitFeelOptions ?? HitFeelOptions.Current).ShakeMode;
            if (screenShakeValueText != null)
            {
                screenShakeValueText.text = mode switch
                {
                    ScreenShakeMode.Off => Loc.Get("ui.settings.screen_shake_off", "Off"),
                    ScreenShakeMode.Reduced => Loc.Get("ui.settings.screen_shake_reduced", "Reduced"),
                    _ => Loc.Get("ui.settings.screen_shake_full", "Full")
                };
            }
            if (screenShakeFullButton != null) screenShakeFullButton.SetStyle(mode == ScreenShakeMode.Full ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (screenShakeReducedButton != null) screenShakeReducedButton.SetStyle(mode == ScreenShakeMode.Reduced ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (screenShakeOffButton != null) screenShakeOffButton.SetStyle(mode == ScreenShakeMode.Off ? ButtonStyle.Accent : ButtonStyle.Secondary);
        }

        public void RefreshLanguageButtons()
        {
            SystemLanguage current = ActiveLocalization.CurrentLanguage;
            if (languageValueText != null)
            {
                languageValueText.text = LocalizationService.GetNativeLanguageName(current);
            }

            if (englishButton != null) englishButton.SetStyle(current == SystemLanguage.English ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (ukrainianButton != null) ukrainianButton.SetStyle(current == SystemLanguage.Ukrainian ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (russianButton != null) russianButton.SetStyle(current == SystemLanguage.Russian ? ButtonStyle.Accent : ButtonStyle.Secondary);
        }

        private void SubscribeLanguage()
        {
            cachedLanguageChanged ??= RefreshAllLabels;
            ActiveLocalization.LanguageChanged -= cachedLanguageChanged;
            ActiveLocalization.LanguageChanged += cachedLanguageChanged;
        }

        private void RefreshAllLabels()
        {
            RefreshLanguageButtons();
            RefreshDamageNumberButtons();
            RefreshShakeButtons();
            RefreshBackgroundButtons();
        }

        public void SelectBackgroundLive() => SelectBackgroundMode(MenuBackgroundMode.Live);
        public void SelectBackgroundStatic() => SelectBackgroundMode(MenuBackgroundMode.Static);

        public void SelectBackgroundMode(MenuBackgroundMode mode)
        {
            audioManager?.PlaySfx(SfxType.UiClick, randomizePitch: false);
            ActiveMenuBackgroundSettings.SetMode(mode);
            RefreshBackgroundButtons();
        }

        public void RefreshBackgroundButtons()
        {
            if (menuBackgroundRow == null) return;
            // The background the menu shows: after a fallback on a slow device this is Static, and Live is the way back.
            MenuBackgroundMode mode = ActiveMenuBackgroundSettings.EffectiveMode;
            if (menuBackgroundValueText != null)
            {
                menuBackgroundValueText.text = mode == MenuBackgroundMode.Static
                    ? Loc.Get("ui.settings.menu_background_static", "Static")
                    : Loc.Get("ui.settings.menu_background_live", "Live");
            }
            if (menuBackgroundLiveButton != null) menuBackgroundLiveButton.SetStyle(mode == MenuBackgroundMode.Live ? ButtonStyle.Accent : ButtonStyle.Secondary);
            if (menuBackgroundStaticButton != null) menuBackgroundStaticButton.SetStyle(mode == MenuBackgroundMode.Static ? ButtonStyle.Accent : ButtonStyle.Secondary);
        }

        private void UnsubscribeLanguage()
        {
            if (cachedLanguageChanged != null)
            {
                ActiveLocalization.LanguageChanged -= cachedLanguageChanged;
            }
        }

        private void SubscribeBackground()
        {
            UnsubscribeBackground();
            cachedBackgroundChanged ??= HandleBackgroundChanged;
            subscribedBackgroundSettings = ActiveMenuBackgroundSettings;
            subscribedBackgroundSettings.Changed += cachedBackgroundChanged;
        }

        private void UnsubscribeBackground()
        {
            if (subscribedBackgroundSettings == null) return;
            subscribedBackgroundSettings.Changed -= cachedBackgroundChanged;
            subscribedBackgroundSettings = null;
        }

        private void HandleBackgroundChanged(MenuBackgroundMode shown) => RefreshBackgroundButtons();

        private void OnMusicSliderChanged(float value)
        {
            audioManager?.SetMusicVolume(value, saveImmediately: false);
            UpdateLabels(value, sfxSlider != null ? sfxSlider.value : SaveData.DEFAULT_SFX_VOLUME);
        }

        private void OnSfxSliderChanged(float value)
        {
            audioManager?.SetSfxVolume(value, saveImmediately: false);
            UpdateLabels(musicSlider != null ? musicSlider.value : SaveData.DEFAULT_MUSIC_VOLUME, value);
        }

        private void UpdateLabels(float music, float sfx)
        {
            if (musicValueText != null) musicValueText.text = $"{Mathf.RoundToInt(music * 100f)}%";
            if (sfxValueText != null) sfxValueText.text = $"{Mathf.RoundToInt(sfx * 100f)}%";
        }
    }
}
