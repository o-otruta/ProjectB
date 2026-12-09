using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.UI
{
    /// <summary>
    /// In-game developer cheat menu for fast testing (waves, bosses, god mode, levelups, coins, speed, manual ability grant).
    /// Automatically disabled in Release builds (only active in Unity Editor and Development Builds).
    /// Toggle via on-screen "DEV" button (bottom-left) or F1 key.
    /// </summary>
    public partial class DebugCheatMenu : MonoBehaviour
    {
        private WaveManager waveManager;
        private HeroHealth heroHealth;
        private HeroExperience heroExperience;
        private HeroEconomy heroEconomy;
        private HeroUltimate heroUltimate;
        private GameManager gameManager;
        private SecretItemSpawner secretItemSpawner;
        private SaveManager saveManager;
        private HeroAbilities heroAbilities;
        private UpgradeManager upgradeManager;
        private UpgradeApplier upgradeApplier;
        private ArenaGenerator arenaGenerator;
        private VacuumMagnetSpawner vacuumMagnetSpawner;
        private WaveEventManager waveEventManager;
        private CardCatalog cardCatalog;
        private CameraController cameraController;
        private ProjectB.Visuals.LightingPresetService lighting;

        [Inject]
        public void Construct(
            WaveManager waveManager,
            HeroHealth heroHealth,
            HeroExperience heroExperience,
            HeroEconomy heroEconomy,
            HeroUltimate heroUltimate,
            GameManager gameManager,
            SecretItemSpawner secretItemSpawner = null,
            SaveManager saveManager = null,
            HeroAbilities heroAbilities = null,
            UpgradeManager upgradeManager = null,
            UpgradeApplier upgradeApplier = null,
            ArenaGenerator arenaGenerator = null,
            VacuumMagnetSpawner vacuumMagnetSpawner = null,
            WaveEventManager waveEventManager = null,
            CardCatalog cardCatalog = null,
            CameraController cameraController = null,
            ProjectB.Visuals.LightingPresetService lighting = null)
        {
            this.waveManager = waveManager;
            this.heroHealth = heroHealth;
            this.heroExperience = heroExperience;
            this.heroEconomy = heroEconomy;
            this.heroUltimate = heroUltimate;
            this.gameManager = gameManager;
            this.secretItemSpawner = secretItemSpawner;
            this.saveManager = saveManager;
            this.heroAbilities = heroAbilities;
            this.upgradeManager = upgradeManager;
            this.upgradeApplier = upgradeApplier;
            this.arenaGenerator = arenaGenerator;
            this.vacuumMagnetSpawner = vacuumMagnetSpawner;
            this.waveEventManager = waveEventManager;
            this.cardCatalog = cardCatalog;
            this.cameraController = cameraController;
            this.lighting = lighting;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private GameObject menuPanel;
        private GameObject abilityPickerPanel;
        private TextMeshProUGUI infoText;
        private TextMeshProUGUI godModeLabel;
        private TextMeshProUGUI speedLabel;
        private TextMeshProUGUI pickerHeaderText;
        private Button activesTabBtn;
        private Button passivesTabBtn;
        private TextMeshProUGUI activesTabLabel;
        private TextMeshProUGUI passivesTabLabel;
        private ScrollRect pickerScrollRect;
        private Transform pickerContentTransform;

        private readonly List<Button> pickerButtons = new List<Button>();
        private readonly List<AbilityCardData> cachedCards = new List<AbilityCardData>();
        private bool showPassiveTab;
        private string pickerStatusNotice;

        // Enemy spawn picker + test mode
        private GameObject enemyPickerPanel;
        private Transform enemyPickerContent;
        private TextMeshProUGUI enemyPickerHeader;
        private TextMeshProUGUI testModeLabel;
        private TextMeshProUGUI spawnCountLabel;
        private TextMeshProUGUI spawnEliteLabel;
        private readonly List<EnemyData> cachedEnemyTypes = new List<EnemyData>();
        private readonly List<string> cachedEnemyLabels = new List<string>();
        private int spawnCount = 1;
        private bool spawnElite;
        private string enemyPickerNotice;

        /// <summary>Landscape FOV variants for Sprint 19 decision D2; 0 = config value.</summary>
        public static readonly float[] LandscapeFovVariants = { 0f, 50f, 44f, 40f };
        private TextMeshProUGUI fovLabel;
        private TextMeshProUGUI lightingLabel;
        private TextMeshProUGUI damageNumbersLabel;

        // Graphics panel: GPU-cost bisection switches (mobile Web perf).
        private readonly ProjectB.Visuals.GraphicsDebugToggles graphicsToggles = new ProjectB.Visuals.GraphicsDebugToggles();
        private GameObject graphicsPanel;
        private TextMeshProUGUI graphicsStatusLabel;
        private TextMeshProUGUI graphicsLadderLabel;
        private readonly List<(TextMeshProUGUI label, Func<string> text)> graphicsButtonLabels = new List<(TextMeshProUGUI, Func<string>)>();
        private int fpsFrames;
        private float fpsWindowStart;
        private float fpsValue;

        private float timeSpeedScale = 1f;
        private float nextInfoRefreshTime;
        private TextMeshProUGUI telemetryLabel;

        private void Start()
        {
            BuildOverlayUI();
            RegisterProbe();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            {
                ToggleMenu();
            }

            TickProbe();

            fpsFrames++;
            float fpsElapsed = Time.unscaledTime - fpsWindowStart;
            if (fpsElapsed >= 0.5f)
            {
                fpsValue = fpsFrames / fpsElapsed;
                fpsFrames = 0;
                fpsWindowStart = Time.unscaledTime;
            }

            if (Time.unscaledTime >= nextInfoRefreshTime)
            {
                if (graphicsPanel != null && graphicsPanel.activeSelf)
                {
                    nextInfoRefreshTime = Time.unscaledTime + 0.25f;
                    RefreshGraphicsPanel();
                }
                else if (menuPanel != null && menuPanel.activeSelf)
                {
                    nextInfoRefreshTime = Time.unscaledTime + 0.2f;
                    RefreshInfoHeader();
                }
                else if (enemyPickerPanel != null && enemyPickerPanel.activeSelf)
                {
                    nextInfoRefreshTime = Time.unscaledTime + 0.2f;
                    RefreshEnemyPickerHeader();
                }
            }
        }

        private void OnDestroy()
        {
            graphicsToggles.RestoreAll();
            StopProbeCpu();
            if (Mathf.Abs(timeSpeedScale - 1f) > 0.01f && gameManager != null && gameManager.CurrentState == GameState.Playing)
            {
                gameManager.SetGameplaySpeed(1f);
            }
        }

        private void ToggleMenu()
        {
            if (abilityPickerPanel != null && abilityPickerPanel.activeSelf)
            {
                abilityPickerPanel.SetActive(false);
                return;
            }
            if (enemyPickerPanel != null && enemyPickerPanel.activeSelf)
            {
                enemyPickerPanel.SetActive(false);
                return;
            }
            if (graphicsPanel != null && graphicsPanel.activeSelf)
            {
                graphicsPanel.SetActive(false);
                return;
            }

            if (menuPanel == null) return;
            bool nextState = !menuPanel.activeSelf;
            menuPanel.SetActive(nextState);
            if (nextState)
            {
                FitPanelToScreen(menuPanel, 50f);
                RefreshInfoHeader();
            }
        }

        /// <summary>Scales a panel down when the canvas is shorter than it (landscape), so every row stays on screen.</summary>
        private void FitPanelToScreen(GameObject panel, float offsetY)
        {
            if (panel == null || !(transform is RectTransform area)) return;
            var rt = (RectTransform)panel.transform;
            float available = area.rect.height - 24f;
            float height = rt.sizeDelta.y;
            float scale = available > 0f && height > available ? available / height : 1f;
            rt.localScale = new Vector3(scale, scale, 1f);
            rt.anchoredPosition = new Vector2(0f, scale < 1f ? 0f : offsetY);
        }

        private void OpenAbilityPicker()
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            if (abilityPickerPanel != null)
            {
                pickerStatusNotice = null;
                abilityPickerPanel.SetActive(true);
                RefreshAbilityPicker(true);
            }
        }

        private void BackToCheatMenu()
        {
            if (abilityPickerPanel != null) abilityPickerPanel.SetActive(false);
            if (enemyPickerPanel != null) enemyPickerPanel.SetActive(false);
            if (graphicsPanel != null) graphicsPanel.SetActive(false);
            if (menuPanel != null)
            {
                menuPanel.SetActive(true);
                RefreshInfoHeader();
            }
        }

        public bool GrantOrUpgradeAbility(AbilityCardData abilityCard)
        {
            if (abilityCard == null || abilityCard.abilityData == null || heroAbilities == null) return false;

            AbilityData data = abilityCard.abilityData;
            if (!heroAbilities.HasAbility(data.id))
            {
                bool canAdd = data.type == AbilityType.Active
                    ? heroAbilities.CanAddActive()
                    : heroAbilities.CanAddPassive();

                if (!canAdd)
                {
                    pickerStatusNotice = data.type == AbilityType.Active
                        ? "Active slots full — tap +1 Slot"
                        : "Passive slots full — tap +1 Slot";
                    return false;
                }

                if (upgradeApplier != null)
                {
                    upgradeApplier.ApplyCard(abilityCard, upgradeManager);
                }
                else
                {
                    bool added = heroAbilities.AddAbility(data);
                    if (added && abilityCard.unlockedModifiers != null && abilityCard.unlockedModifiers.Count > 0 && upgradeManager != null)
                    {
                        upgradeManager.AddCardsToPool(abilityCard.unlockedModifiers);
                    }
                }

                pickerStatusNotice = null;
                return heroAbilities.HasAbility(data.id);
            }

            if (heroAbilities.IsAbilityAtMaxLevel(data.id))
            {
                pickerStatusNotice = $"{data.abilityName}: Lv {heroAbilities.MaxAbilityLevel} cap (Constellation Path of Mastery)";
                return false;
            }

            int level = Mathf.Max(1, heroAbilities.GetAbilityLevel(data.id));
            AbilityModifierCardData chosenMod = PickModifierForUpgrade(abilityCard, level);
            if (chosenMod != null)
            {
                if (upgradeApplier != null)
                {
                    upgradeApplier.ApplyCard(chosenMod, upgradeManager);
                }
                else
                {
                    heroAbilities.UpgradeAbility(
                        chosenMod.targetAbilityId,
                        chosenMod.modifierType,
                        chosenMod.value,
                        chosenMod.hasSecondaryModifier,
                        chosenMod.secondaryModifierType,
                        chosenMod.secondaryValue);
                }
            }
            else
            {
                heroAbilities.UpgradeAbility(data.id, ModifierType.Damage, 5f);
            }

            pickerStatusNotice = null;
            return true;
        }

        private static AbilityModifierCardData PickModifierForUpgrade(AbilityCardData abilityCard, int currentLevel)
        {
            if (abilityCard.unlockedModifiers == null || abilityCard.unlockedModifiers.Count == 0) return null;

            int validCount = 0;
            for (int i = 0; i < abilityCard.unlockedModifiers.Count; i++)
            {
                if (abilityCard.unlockedModifiers[i] is AbilityModifierCardData) validCount++;
            }
            if (validCount == 0) return null;

            int targetIdx = (currentLevel - 1) % validCount;
            int seen = 0;
            for (int i = 0; i < abilityCard.unlockedModifiers.Count; i++)
            {
                if (abilityCard.unlockedModifiers[i] is AbilityModifierCardData mod)
                {
                    if (seen == targetIdx) return mod;
                    seen++;
                }
            }
            return null;
        }

        private void RefreshInfoHeader()
        {
            if (infoText == null) return;
            int wave = waveManager != null ? waveManager.CurrentWave : 0;
            int enemies = waveManager != null ? waveManager.EnemiesAlive : 0;
            int lvl = heroExperience != null ? heroExperience.CurrentLevel : 1;
            int hp = heroHealth != null ? heroHealth.CurrentHp : 0;
            int maxHp = heroHealth != null ? heroHealth.MaxHp : 0;
            bool frozen = waveManager != null && waveManager.IsWaveFrozen;
            infoText.text = $"W:{wave}{(frozen ? " FROZEN" : "")} | Mobs:{enemies} | Lv:{lvl} | HP:{hp}/{maxHp}";
            if (testModeLabel != null) testModeLabel.text = frozen ? "Test Mode: ON" : "Test Mode: OFF";
        }

        /// <summary>Test mode: freezes the wave flow and clears the map, so enemies can be spawned by hand.</summary>
        public void SetTestMode(bool enabled)
        {
            if (waveManager == null) return;
            waveManager.SetWavesFrozen(enabled);
            if (enabled)
            {
                ClearAllMobs();
            }
            RefreshInfoHeader();
        }

        /// <summary>Removes every enemy without rewards and hides a leftover boss HP bar.</summary>
        public void ClearAllMobs()
        {
            waveManager?.DespawnAllActiveEnemies();
            HideBossBar();
        }

        private static void HideBossBar()
        {
            var bossBar = FindAnyObjectByType<BossHealthBarUI>(FindObjectsInactive.Include);
            if (bossBar != null) bossBar.Hide();
        }

        private void BuildOverlayUI()
        {
            // 1. Compact "DEV" toggle button in bottom-left corner, above the ability slot rows
            var toggleGo = CreateButton(transform, "CheatToggleBtn", "DEV", new Color(0.16f, 0.18f, 0.24f, 0.85f), 26, ToggleMenu);
            var toggleRt = toggleGo.GetComponent<RectTransform>();
            toggleRt.anchorMin = new Vector2(0f, 0f);
            toggleRt.anchorMax = new Vector2(0f, 0f);
            toggleRt.pivot = new Vector2(0f, 0f);
            toggleRt.anchoredPosition = new Vector2(28f, 200f);
            toggleRt.sizeDelta = new Vector2(124f, 68f);

            // 2. Cheat menu panel (centered upper-mid)
            menuPanel = new GameObject("CheatMenuPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            menuPanel.transform.SetParent(transform, false);
            var panelRt = menuPanel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = new Vector2(0f, 50f);
            panelRt.sizeDelta = new Vector2(760f, 1443f);

            var panelImg = menuPanel.GetComponent<Image>();
            panelImg.color = new Color(0.05f, 0.06f, 0.09f, 0.93f);

            var vlg = menuPanel.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 20, 20);
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header row (Title + Close X)
            var headerRow = CreateRow(menuPanel.transform, 58f, 12f);
            var titleTmp = CreateLabel(headerRow.transform, "DEV CHEAT MENU (F1)", 32, Color.yellow, TextAlignmentOptions.MidlineLeft);
            titleTmp.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var closeBtn = CreateButton(headerRow.transform, "CloseBtn", "X", new Color(0.75f, 0.18f, 0.18f, 1f), 28, ToggleMenu);
            var closeLe = closeBtn.gameObject.AddComponent<LayoutElement>();
            closeLe.preferredWidth = 70f;
            closeLe.minWidth = 70f;

            // Live status line
            infoText = CreateLabel(menuPanel.transform, "W:1 | Mobs:0 | Lv:1 | HP:200/200", 24, new Color(0.6f, 0.9f, 1f, 1f), TextAlignmentOptions.Center);
            infoText.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 36f);

            // Section: Waves & Bosses
            var waveRow1 = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(waveRow1.transform, "+1 Wave", new Color(0.22f, 0.42f, 0.68f, 1f), () =>
            {
                if (waveManager != null) waveManager.JumpToWave(waveManager.CurrentWave + 1);
                RefreshInfoHeader();
            });
            AddFlexButton(waveRow1.transform, "Wave 5 (Mini-Boss)", new Color(0.82f, 0.45f, 0.14f, 1f), () =>
            {
                waveManager?.JumpToWave(5);
                RefreshInfoHeader();
            });
            var testModeBtn = AddFlexButton(waveRow1.transform, "Test Mode: OFF", new Color(0.12f, 0.5f, 0.46f, 1f), () =>
            {
                SetTestMode(waveManager != null && !waveManager.IsWaveFrozen);
            });
            testModeLabel = testModeBtn.GetComponentInChildren<TextMeshProUGUI>();

            var waveRow2 = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(waveRow2.transform, "W25 Golem", new Color(0.72f, 0.18f, 0.22f, 1f), () =>
            {
                waveManager?.JumpToWave(25);
                RefreshInfoHeader();
            });
            AddFlexButton(waveRow2.transform, "W50 Necro", new Color(0.5f, 0.2f, 0.72f, 1f), () =>
            {
                waveManager?.JumpToWave(50);
                RefreshInfoHeader();
            });
            AddFlexButton(waveRow2.transform, "W75 Lich", new Color(0.16f, 0.54f, 0.78f, 1f), () =>
            {
                waveManager?.JumpToWave(75);
                RefreshInfoHeader();
            });
            AddFlexButton(waveRow2.transform, "W100 Demon", new Color(0.84f, 0.14f, 0.14f, 1f), () =>
            {
                waveManager?.JumpToWave(100);
                RefreshInfoHeader();
            });

            var waveRow3 = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(waveRow3.transform, "Kill All Enemies", new Color(0.65f, 0.22f, 0.22f, 1f), () =>
            {
                waveManager?.KillAllActiveEnemies();
                RefreshInfoHeader();
            });
            AddFlexButton(waveRow3.transform, "Clear Mobs (no loot)", new Color(0.36f, 0.26f, 0.3f, 1f), () =>
            {
                ClearAllMobs();
                RefreshInfoHeader();
            });
            AddFlexButton(waveRow3.transform, "+1 Level Up", new Color(0.2f, 0.62f, 0.34f, 1f), () =>
            {
                menuPanel.SetActive(false);
                heroExperience?.ForceLevelUp();
            });

            // Sprint 21.7: statuses on the 10 nearest enemies (element rules, 1 damage per hit).
            var statusRow = CreateRow(menuPanel.transform, 72f, 8f);
            AddFlexButton(statusRow.transform, "Freeze", new Color(0.36f, 0.66f, 0.86f, 1f), () =>
            {
                ApplyDebugElement(ProjectB.Elements.Element.Water);
                ApplyDebugElement(ProjectB.Elements.Element.Frost);
            });
            AddFlexButton(statusRow.transform, "Ignite", new Color(0.86f, 0.46f, 0.16f, 1f), () =>
                ApplyDebugElement(ProjectB.Elements.Element.Fire));
            AddFlexButton(statusRow.transform, "Wet", new Color(0.22f, 0.44f, 0.82f, 1f), () =>
                ApplyDebugElement(ProjectB.Elements.Element.Water));
            AddFlexButton(statusRow.transform, "Shock", new Color(0.52f, 0.56f, 0.9f, 1f), () =>
                ApplyDebugElement(ProjectB.Elements.Element.Lightning));
            AddFlexButton(statusRow.transform, "Poison", new Color(0.4f, 0.68f, 0.2f, 1f), () =>
                ApplyDebugElement(ProjectB.Elements.Element.Poison));
            AddFlexButton(statusRow.transform, "Tar", new Color(0.4f, 0.28f, 0.14f, 1f), () =>
                ApplyDebugElement(ProjectB.Elements.Element.Tar));

            // Sprint 21.7c: hero surfaces 3 m ahead of the hero (Steam is a cloud).
            var surfaceRow = CreateRow(menuPanel.transform, 72f, 8f);
            AddFlexButton(surfaceRow.transform, "Fire", new Color(0.86f, 0.46f, 0.16f, 1f), () =>
                SpawnDebugSurface(ProjectB.Elements.SurfaceType.Fire));
            AddFlexButton(surfaceRow.transform, "Water", new Color(0.22f, 0.44f, 0.82f, 1f), () =>
                SpawnDebugSurface(ProjectB.Elements.SurfaceType.Water));
            AddFlexButton(surfaceRow.transform, "Ice", new Color(0.36f, 0.66f, 0.86f, 1f), () =>
                SpawnDebugSurface(ProjectB.Elements.SurfaceType.Ice));
            AddFlexButton(surfaceRow.transform, "Elec", new Color(0.52f, 0.56f, 0.9f, 1f), () =>
                SpawnDebugSurface(ProjectB.Elements.SurfaceType.ElectrifiedWater));
            AddFlexButton(surfaceRow.transform, "Poison", new Color(0.4f, 0.68f, 0.2f, 1f), () =>
                SpawnDebugSurface(ProjectB.Elements.SurfaceType.Poison));
            AddFlexButton(surfaceRow.transform, "Tar", new Color(0.4f, 0.28f, 0.14f, 1f), () =>
                SpawnDebugSurface(ProjectB.Elements.SurfaceType.Tar));
            AddFlexButton(surfaceRow.transform, "Steam", new Color(0.55f, 0.6f, 0.68f, 1f), SpawnDebugSteam);

            // Sprint 21.7c: a scripted chain — poison explodes, tar catches the fire, water carries the current.
            var chemistryRow = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(chemistryRow.transform, "Chain Scene", new Color(0.76f, 0.42f, 0.14f, 1f), () =>
            {
                if (waveManager == null || waveManager.Elemental == null || heroHealth == null) return;
                StartCoroutine(DebugChainScene());
                menuPanel.SetActive(false);
            });
            AddFlexButton(chemistryRow.transform, "Clear Surfaces", new Color(0.32f, 0.36f, 0.44f, 1f), () =>
            {
                ProjectB.Elements.ElementalSystem elemental = waveManager != null ? waveManager.Elemental : null;
                elemental?.Surfaces.Clear();
                elemental?.Clouds.Clear();
            });

            // Section: Hero & Combat
            var heroRow1 = CreateRow(menuPanel.transform, 72f, 14f);
            var godBtn = AddFlexButton(heroRow1.transform, "God Mode: OFF", new Color(0.26f, 0.28f, 0.36f, 1f), () =>
            {
                if (heroHealth == null) return;
                bool next = !heroHealth.IsGodMode;
                heroHealth.SetGodMode(next);
                if (godModeLabel != null) godModeLabel.text = next ? "God Mode: ON" : "God Mode: OFF";
            });
            godModeLabel = godBtn.GetComponentInChildren<TextMeshProUGUI>();

            AddFlexButton(heroRow1.transform, "Heal Full HP", new Color(0.18f, 0.58f, 0.45f, 1f), () =>
            {
                if (heroHealth != null) heroHealth.Heal(heroHealth.MaxHp);
                RefreshInfoHeader();
            });

            var heroRow2 = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(heroRow2.transform, "Reset Ult CD", new Color(0.18f, 0.56f, 0.82f, 1f), () =>
            {
                heroUltimate?.ResetCooldown();
            });
            AddFlexButton(heroRow2.transform, "+1000 Coins", new Color(0.75f, 0.6f, 0.14f, 1f), () =>
            {
                heroEconomy?.AddCoin(1000);
            });
            var fovBtn = AddFlexButton(heroRow2.transform, FormatFovLabel(), new Color(0.26f, 0.28f, 0.36f, 1f), CycleLandscapeFov);
            fovLabel = fovBtn.GetComponentInChildren<TextMeshProUGUI>();
            var dmgBtn = AddFlexButton(heroRow2.transform, FormatDamageNumbersLabel(), new Color(0.26f, 0.28f, 0.36f, 1f), CycleDamageNumberMode);
            damageNumbersLabel = dmgBtn.GetComponentInChildren<TextMeshProUGUI>();
            var lightBtn = AddFlexButton(heroRow2.transform, FormatLightingLabel(), new Color(0.26f, 0.28f, 0.36f, 1f), CycleLighting);
            lightingLabel = lightBtn.GetComponentInChildren<TextMeshProUGUI>();

            var feelRow = CreateRow(menuPanel.transform, 72f, 14f);
            var feelOptions = ProjectB.Visuals.HitFeelOptions.Current;
            var shakeButton = AddFlexButton(feelRow.transform, "Shake: " + feelOptions.ShakeMode,
                new Color(0.26f, 0.28f, 0.36f, 1f), null);
            var shakeLabel = shakeButton.GetComponentInChildren<TextMeshProUGUI>();
            shakeButton.onClick.AddListener(() =>
            {
                feelOptions.SetShakeMode((ProjectB.Visuals.ScreenShakeMode)(((int)feelOptions.ShakeMode + 1) % 3), persist: false);
                shakeLabel.text = "Shake: " + feelOptions.ShakeMode;
            });
            var feelButton = AddFlexButton(feelRow.transform, feelOptions.EffectsEnabled ? "Hit-feel off" : "Hit-feel on",
                new Color(0.26f, 0.28f, 0.36f, 1f), null);
            var feelLabel = feelButton.GetComponentInChildren<TextMeshProUGUI>();
            feelButton.onClick.AddListener(() =>
            {
                feelOptions.EffectsEnabled = !feelOptions.EffectsEnabled;
                feelLabel.text = feelOptions.EffectsEnabled ? "Hit-feel off" : "Hit-feel on";
            });

            var utilRow = CreateRow(menuPanel.transform, 72f, 14f);
            var speedBtn = AddFlexButton(utilRow.transform, "Speed: 1x", new Color(0.26f, 0.28f, 0.36f, 1f), () =>
            {
                timeSpeedScale = timeSpeedScale < 1.5f ? 2f : (timeSpeedScale < 2.5f ? 3f : 1f);
                if (gameManager == null) Time.timeScale = timeSpeedScale;
                else if (gameManager.CurrentState == GameState.Playing) gameManager.SetGameplaySpeed(timeSpeedScale);
                if (speedLabel != null) speedLabel.text = $"Speed: {timeSpeedScale:0}x";
            });
            speedLabel = speedBtn.GetComponentInChildren<TextMeshProUGUI>();

            var telemetryBtn = AddFlexButton(
                utilRow.transform,
                ProjectB.Core.Telemetry.RunTelemetrySession.IsEnabled ? "Telemetry: ON" : "Telemetry: OFF",
                ProjectB.Core.Telemetry.RunTelemetrySession.IsEnabled ? new Color(0.16f, 0.56f, 0.36f, 1f) : new Color(0.26f, 0.28f, 0.36f, 1f),
                () =>
                {
                    if (ProjectB.Core.Telemetry.RunTelemetrySession.IsEnabled)
                    {
                        ProjectB.Core.Telemetry.RunTelemetrySession.Disable();
                    }
                    else
                    {
                        ProjectB.Core.Telemetry.RunTelemetrySession.EnableManualSession();
                        DevLog.Log($"[RunTelemetry] Enabled -> {ProjectB.Core.Telemetry.RunTelemetrySession.SessionDirectory}");
                    }
                    if (telemetryLabel != null)
                    {
                        telemetryLabel.text = ProjectB.Core.Telemetry.RunTelemetrySession.IsEnabled ? "Telemetry: ON" : "Telemetry: OFF";
                    }
                });
            telemetryLabel = telemetryBtn.GetComponentInChildren<TextMeshProUGUI>();

            AddFlexButton(utilRow.transform, "Kill Hero (GameOver)", new Color(0.55f, 0.12f, 0.12f, 1f), () =>
            {
                menuPanel.SetActive(false);
                heroHealth?.SetGodMode(false);
                heroHealth?.SetInvulnerable(false);
                heroHealth?.DebugKill();
            });

            var secretRow = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(secretRow.transform, "Spawn All 3 Secrets", new Color(0.45f, 0.25f, 0.72f, 1f), () =>
            {
                secretItemSpawner?.SpawnAllSecretsNearHero(5.0f);
                menuPanel.SetActive(false);
            });
            AddFlexButton(secretRow.transform, "+1 Act/Pas Slot", new Color(0.24f, 0.56f, 0.62f, 1f), () =>
            {
                saveManager?.AddBonusActiveSlots(1, false);
                saveManager?.AddBonusPassiveSlots(1, false);
            });

            // Sprint 21.6: meta testing for the Constellation (written to the save, used from the next menu visit).
            var metaRow = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(metaRow.transform, "+5000 Meta Coins", new Color(0.75f, 0.6f, 0.14f, 1f), () =>
            {
                saveManager?.AddCoins(5000, saveImmediately: true);
            });
            AddFlexButton(metaRow.transform, "+25 Shards", new Color(0.3f, 0.66f, 0.62f, 1f), () =>
            {
                saveManager?.AddBossShards(25, saveImmediately: true);
            });
            AddFlexButton(metaRow.transform, "Reset Constellation", new Color(0.55f, 0.12f, 0.12f, 1f), () =>
            {
                saveManager?.ClearTalentLevels(saveImmediately: true);
            });

            var abilityRow = CreateRow(menuPanel.transform, 72f, 14f);
            AddFlexButton(abilityRow.transform, "Grant Abilities...", new Color(0.76f, 0.42f, 0.14f, 1f), OpenAbilityPicker);
            AddFlexButton(abilityRow.transform, "Spawn Mobs...", new Color(0.62f, 0.2f, 0.32f, 1f), OpenEnemyPicker);
            AddFlexButton(abilityRow.transform, "Graphics...", new Color(0.2f, 0.46f, 0.4f, 1f), OpenGraphicsPanel);

            var arenaRow = CreateRow(menuPanel.transform, 72f, 12f);
            AddFlexButton(arenaRow.transform, "Spawn Barrel", new Color(0.78f, 0.24f, 0.18f, 1f), () =>
            {
                arenaGenerator?.SpawnBarrelNearHero(4.5f);
                menuPanel.SetActive(false);
            });
            AddFlexButton(arenaRow.transform, "Spawn Magnet", new Color(0.18f, 0.64f, 0.82f, 1f), () =>
            {
                vacuumMagnetSpawner?.SpawnNearHero(3.5f);
                menuPanel.SetActive(false);
            });
            AddFlexButton(arenaRow.transform, "Spawn Shrine", new Color(0.56f, 0.22f, 0.78f, 1f), () =>
            {
                arenaGenerator?.SpawnShrineNearHero(5.5f);
                menuPanel.SetActive(false);
            });

            var eventRow = CreateRow(menuPanel.transform, 72f, 10f);
            AddFlexButton(eventRow.transform, "Swarm", new Color(0.84f, 0.44f, 0.14f, 1f), () =>
            {
                waveEventManager?.StartEvent(ProjectB.Data.Enemies.WaveEventType.SwarmRush);
                menuPanel.SetActive(false);
            });
            AddFlexButton(eventRow.transform, "GoldGob", new Color(0.82f, 0.64f, 0.14f, 1f), () =>
            {
                waveEventManager?.StartEvent(ProjectB.Data.Enemies.WaveEventType.GoldGoblin);
                menuPanel.SetActive(false);
            });
            AddFlexButton(eventRow.transform, "BloodMn", new Color(0.76f, 0.16f, 0.22f, 1f), () =>
            {
                waveEventManager?.StartEvent(ProjectB.Data.Enemies.WaveEventType.BloodMoon);
                menuPanel.SetActive(false);
            });
            AddFlexButton(eventRow.transform, "Ambush", new Color(0.58f, 0.24f, 0.78f, 1f), () =>
            {
                waveEventManager?.StartEvent(ProjectB.Data.Enemies.WaveEventType.EliteAmbush);
                menuPanel.SetActive(false);
            });

            var mutatorRow = CreateRow(menuPanel.transform, 72f, 10f);
            AddFlexButton(mutatorRow.transform, "Fog", new Color(0.22f, 0.56f, 0.78f, 1f), () =>
            {
                waveEventManager?.StartMutator(WaveMutatorType.Fog);
                menuPanel.SetActive(false);
            });
            AddFlexButton(mutatorRow.transform, "EliteSrg", new Color(0.64f, 0.28f, 0.82f, 1f), () =>
            {
                waveEventManager?.StartMutator(WaveMutatorType.EliteSurge);
                menuPanel.SetActive(false);
            });
            AddFlexButton(mutatorRow.transform, "GlassHrd", new Color(0.84f, 0.48f, 0.16f, 1f), () =>
            {
                waveEventManager?.StartMutator(WaveMutatorType.GlassHorde);
                menuPanel.SetActive(false);
            });
            AddFlexButton(mutatorRow.transform, "End Mut", new Color(0.32f, 0.36f, 0.44f, 1f), () =>
            {
                waveEventManager?.EndCurrentMutator(false);
                menuPanel.SetActive(false);
            });

            menuPanel.SetActive(false);

            BuildAbilityPickerPanel();
            BuildEnemyPickerPanel();
            BuildGraphicsPanel();
        }

        private void OpenGraphicsPanel()
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            if (graphicsPanel == null) return;
            graphicsPanel.SetActive(true);
            RefreshGraphicsPanel();
        }

        /// <summary>Graphics switches for measuring GPU cost on a device (Chrome remote DevTools + this FPS line).</summary>
        private const int DebugStatusTargets = 10;
        private static readonly int DebugElementSource = ProjectB.Elements.ElementSource.FromId("debug_cheat");
        private readonly List<EnemyBase> debugStatusTargets = new List<EnemyBase>(64);

        /// <summary>Sprint 21.7: one elemental hit (1 damage) on the ten enemies nearest to the hero.</summary>
        private void ApplyDebugElement(ProjectB.Elements.Element element)
        {
            if (waveManager == null || heroHealth == null) return;
            Vector3 heroPos = heroHealth.transform.position;
            debugStatusTargets.Clear();
            foreach (EnemyBase enemy in waveManager.ActiveEnemies)
            {
                if (enemy != null && !enemy.IsDead) debugStatusTargets.Add(enemy);
            }
            debugStatusTargets.Sort((a, b) =>
                (a.transform.position - heroPos).sqrMagnitude.CompareTo((b.transform.position - heroPos).sqrMagnitude));

            int count = Mathf.Min(DebugStatusTargets, debugStatusTargets.Count);
            for (int i = 0; i < count; i++)
            {
                EnemyBase enemy = debugStatusTargets[i];
                if (enemy == null || enemy.IsDead) continue;
                enemy.TakeDamageFrom(1, false, heroPos, isAoE: true, knockbackScale: 0f,
                    element: element, elementSource: DebugElementSource);
            }
            debugStatusTargets.Clear();
            DevLog.Log($"[DebugCheatMenu] {element} on {count} enemies");
        }

        private const float DebugSurfaceRadius = 2.5f;
        private const float DebugSurfaceDuration = 10f;
        private const float DebugSurfacePotency = 20f;

        /// <summary>A point on the floor <paramref name="ahead"/> metres in front of the hero and <paramref name="right"/> to its right.</summary>
        private Vector3 DebugPointNearHero(float ahead, float right = 0f)
        {
            Transform hero = heroHealth.transform;
            Vector3 forward = hero.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 side = new Vector3(forward.z, 0f, -forward.x);
            Vector3 point = hero.position + forward * ahead + side * right;
            point.y = 0f;
            return point;
        }

        /// <summary>Sprint 21.7c: a hero surface 3 m ahead of the hero; it reacts with what is already there.</summary>
        private void SpawnDebugSurface(ProjectB.Elements.SurfaceType type)
        {
            ProjectB.Elements.ElementalSystem elemental = waveManager != null ? waveManager.Elemental : null;
            if (elemental == null || heroHealth == null) return;
            elemental.Surfaces.Create(type, DebugPointNearHero(3f), DebugSurfaceRadius, DebugSurfaceDuration,
                ProjectB.Elements.ElementOwner.Hero, DebugSurfacePotency, "debug_cheat");
            DevLog.Log($"[DebugCheatMenu] {type} surface, {elemental.Surfaces.ActiveCount} active");
        }

        private void SpawnDebugSteam()
        {
            ProjectB.Elements.ElementalSystem elemental = waveManager != null ? waveManager.Elemental : null;
            if (elemental == null || heroHealth == null) return;
            elemental.Clouds.Create(ProjectB.Elements.CloudType.Steam, DebugPointNearHero(3f), DebugSurfaceRadius,
                DebugSurfaceDuration, ProjectB.Elements.ElementOwner.Hero, 0f);
        }

        /// <summary>
        /// Sprint 21.7c: two poison puddles and two tar puddles in a line ahead of the hero, three water puddles to the
        /// right. Fire on the first poison after 1 s (Explosion, then Wildfire through the tar), lightning on the
        /// first water after 2.5 s (Electrify jumps along the water).
        /// </summary>
        private System.Collections.IEnumerator DebugChainScene()
        {
            ProjectB.Elements.ElementalSystem elemental = waveManager.Elemental;
            ProjectB.Elements.SurfaceSystem surfaces = elemental.Surfaces;
            const ProjectB.Elements.ElementOwner hero = ProjectB.Elements.ElementOwner.Hero;

            Vector3 poisonA = DebugPointNearHero(4f);
            Vector3 waterA = DebugPointNearHero(4f, 4.5f);
            surfaces.Create(ProjectB.Elements.SurfaceType.Poison, poisonA, 1.6f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");
            surfaces.Create(ProjectB.Elements.SurfaceType.Poison, DebugPointNearHero(6.6f), 1.6f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");
            surfaces.Create(ProjectB.Elements.SurfaceType.Tar, DebugPointNearHero(9.2f), 1.5f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");
            surfaces.Create(ProjectB.Elements.SurfaceType.Tar, DebugPointNearHero(11.6f), 1.5f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");
            surfaces.Create(ProjectB.Elements.SurfaceType.Water, waterA, 1.4f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");
            surfaces.Create(ProjectB.Elements.SurfaceType.Water, DebugPointNearHero(6.2f, 4.5f), 1.4f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");
            surfaces.Create(ProjectB.Elements.SurfaceType.Water, DebugPointNearHero(8.4f, 4.5f), 1.4f, DebugSurfaceDuration, hero, DebugSurfacePotency, "debug_cheat");

            yield return new WaitForSeconds(1f);
            if (waveManager == null || waveManager.Elemental != elemental) yield break;
            surfaces.Touch(ProjectB.Elements.Element.Fire, poisonA, 0.6f, hero, DebugSurfacePotency, DebugSurfacePotency);

            yield return new WaitForSeconds(1.5f);
            if (waveManager == null || waveManager.Elemental != elemental) yield break;
            surfaces.Touch(ProjectB.Elements.Element.Lightning, waterA, 0.6f, hero, DebugSurfacePotency, DebugSurfacePotency);
            DevLog.Log($"[DebugCheatMenu] chain scene: {surfaces.ExplosionsTotal} explosions so far");
        }

        private void BuildGraphicsPanel()
        {
            graphicsPanel = new GameObject("GraphicsPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            graphicsPanel.transform.SetParent(transform, false);
            var panelRt = graphicsPanel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = Vector2.zero;
            panelRt.sizeDelta = new Vector2(760f, 1010f);
            graphicsPanel.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 0.93f);

            var vlg = graphicsPanel.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 20, 20);
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var headerRow = CreateRow(graphicsPanel.transform, 58f, 12f);
            var titleTmp = CreateLabel(headerRow.transform, "GRAPHICS (perf)", 32, Color.yellow, TextAlignmentOptions.MidlineLeft);
            titleTmp.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var backBtn = CreateButton(headerRow.transform, "BackBtn", "Back", new Color(0.26f, 0.28f, 0.36f, 1f), 26, BackToCheatMenu);
            var backLe = backBtn.gameObject.AddComponent<LayoutElement>();
            backLe.preferredWidth = 120f;
            backLe.minWidth = 120f;
            var closeBtn = CreateButton(headerRow.transform, "CloseBtn", "X", new Color(0.75f, 0.18f, 0.18f, 1f), 28, ToggleMenu);
            var closeLe = closeBtn.gameObject.AddComponent<LayoutElement>();
            closeLe.preferredWidth = 70f;
            closeLe.minWidth = 70f;

            graphicsStatusLabel = CreateLabel(graphicsPanel.transform, "", 24, new Color(0.6f, 0.9f, 1f, 1f), TextAlignmentOptions.Center);
            graphicsStatusLabel.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 72f);

            graphicsButtonLabels.Clear();

            // Quality ladder: the level, its settings and the last decision; a level set here stops calibration until
            // "Auto" is on again (the switches below that the ladder also sets stop it too).
            graphicsLadderLabel = CreateLabel(graphicsPanel.transform, "", 22, new Color(0.75f, 1f, 0.7f, 1f), TextAlignmentOptions.Center);
            graphicsLadderLabel.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 96f);
            var ladderRow1 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(ladderRow1.transform, () => "Level: better (-)", () => StepGraphicsLevel(-1));
            AddGraphicsButton(ladderRow1.transform, () => "Level: cheaper (+)", () => StepGraphicsLevel(1));
            var ladderRow2 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(ladderRow2.transform, GraphicsAutoLabel, ToggleGraphicsAuto);
            AddGraphicsButton(ladderRow2.transform, GraphicsStartLabel, SaveGraphicsStartLevel);

            var t = graphicsToggles;
            var row1 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(row1.transform, () => t.PixelRatioLabel, () => { StopGraphicsCalibration(); t.CyclePixelRatio(); });
            AddGraphicsButton(row1.transform, () => t.RenderScaleLabel, () => { StopGraphicsCalibration(); t.CycleRenderScale(); });
            var row2 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(row2.transform, () => t.FloorModeLabel, () => { StopGraphicsCalibration(); t.CycleFloorMode(); });
            AddGraphicsButton(row2.transform, () => t.FloorQueueLabel, t.ToggleFloorQueue);
            var row3 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(row3.transform, () => t.ShadowsLabel, t.ToggleShadows);
            AddGraphicsButton(row3.transform, () => t.DecorLabel, t.ToggleDecor);
            var row4 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(row4.transform, () => t.PostLabel, t.TogglePost);
            AddGraphicsButton(row4.transform, () => t.HdrLabel, t.ToggleHdr);
            var row5 = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddGraphicsButton(row5.transform, () => t.OutlineLabel, t.ToggleOutline);
            AddGraphicsButton(row5.transform, () => t.SilhouetteLabel, t.ToggleSilhouette);

            var resetRow = CreateRow(graphicsPanel.transform, 72f, 14f);
            AddFlexButton(resetRow.transform, "Reset all", new Color(0.55f, 0.3f, 0.16f, 1f), () =>
            {
                graphicsToggles.RestoreAll();
                RefreshGraphicsPanel();
            });

            graphicsPanel.SetActive(false);
        }

        private void AddGraphicsButton(Transform row, Func<string> text, Action onClick)
        {
            var button = AddFlexButton(row, text(), new Color(0.26f, 0.28f, 0.36f, 1f), null);
            var label = button.GetComponentInChildren<TextMeshProUGUI>();
            graphicsButtonLabels.Add((label, text));
            button.onClick.AddListener(() =>
            {
                onClick();
                RefreshGraphicsPanel();
            });
        }

        private void RefreshGraphicsPanel()
        {
            if (graphicsStatusLabel != null)
            {
                int mobs = waveManager != null ? waveManager.EnemiesAlive : 0;
                graphicsStatusLabel.text = $"{fpsValue:0} fps | Mobs:{mobs}\n{graphicsToggles.StatusLine}";
            }
            if (graphicsLadderLabel != null) graphicsLadderLabel.text = GraphicsLadderText();
            for (int i = 0; i < graphicsButtonLabels.Count; i++)
            {
                var entry = graphicsButtonLabels[i];
                if (entry.label != null) entry.label.text = entry.text();
            }
        }

        private static string GraphicsLadderText()
        {
            var q = ProjectB.Visuals.GraphicsQualityService.Current;
            if (q == null) return "Ladder: no service";
            ProjectB.Data.Platform.GraphicsLevelState s = q.CurrentState;
            string dpr = q.LoaderPixelRatio > 0f ? $"dpr {s.PixelRatio:0.##} of {q.LoaderPixelRatio:0.##}" : "dpr native";
            return $"Ladder level {q.Level}/{q.LevelCount - 1} ({(q.AutoCalibrate ? "auto" : "manual")}), start level {q.StartLevel}\n" +
                   $"scale {s.RenderScale:0.##} | {dpr} | lights {s.LightCap} | {s.Floor}{(s.LiteEffects ? "+lite" : "")} | " +
                   $"phys {ProjectB.Visuals.GraphicsQualityService.PhysicsRate:0} Hz{(s.Shadows ? "" : " | no shadows")}\n" +
                   $"last: {q.LastVerdict}, frame {q.LastFrameMs:0.0} ms, CPU {q.LastCpuMs:0.0} ms";
        }

        /// <summary>One visible step on this device (levels that look the same here are skipped); calibration goes off.</summary>
        private static void StepGraphicsLevel(int direction)
        {
            var q = ProjectB.Visuals.GraphicsQualityService.Current;
            if (q == null) return;
            q.AutoCalibrate = false;
            int level = direction < 0
                ? q.Config.StepUp(q.Level, q.LoaderPixelRatio)
                : q.Config.StepDown(q.Level, 1, q.LoaderPixelRatio);
            q.SetLevel(level, persist: false);
        }

        private static string GraphicsAutoLabel()
        {
            var q = ProjectB.Visuals.GraphicsQualityService.Current;
            return q == null ? "Auto: -" : q.AutoCalibrate ? "Auto: ON" : "Auto: OFF";
        }

        private static void ToggleGraphicsAuto()
        {
            var q = ProjectB.Visuals.GraphicsQualityService.Current;
            if (q != null) q.AutoCalibrate = !q.AutoCalibrate;
        }

        private static string GraphicsStartLabel()
        {
            var q = ProjectB.Visuals.GraphicsQualityService.Current;
            return q == null ? "Save as start: -" : $"Save as start (now {q.StartLevel})";
        }

        /// <summary>The current level becomes this device's start level (saved, used by every next scene).</summary>
        private static void SaveGraphicsStartLevel()
        {
            var q = ProjectB.Visuals.GraphicsQualityService.Current;
            if (q != null) q.SetLevel(q.Level, persist: true);
        }

        /// <summary>Cycles the landscape FOV override: config → 50° → 44° → 40° (Sprint 19, D2).</summary>
        public void CycleLandscapeFov()
        {
            var cam = ResolveCameraController();
            if (cam == null) return;
            float current = cam.LandscapeFovOverride;
            int index = 0;
            for (int i = 0; i < LandscapeFovVariants.Length; i++)
            {
                if (Mathf.Approximately(LandscapeFovVariants[i], current)) { index = i; break; }
            }
            cam.SetLandscapeFovOverride(LandscapeFovVariants[(index + 1) % LandscapeFovVariants.Length]);
            if (fovLabel != null) fovLabel.text = FormatFovLabel();
        }

        /// <summary>Sprint 19.7 (D3): cycles the arena lighting presets; the choice holds for later runs of the session.</summary>
        public void CycleLighting()
        {
            lighting?.Cycle();
            if (lightingLabel != null) lightingLabel.text = FormatLightingLabel();
        }

        private string FormatLightingLabel() =>
            lighting != null && lighting.Current != null ? "Light: " + lighting.Current.id : "Light: -";

        /// <summary>Sprint 19.3 (D5): Full → Compact → Off on the fly, persisted like the Settings row.</summary>
        public void CycleDamageNumberMode()
        {
            ProjectB.Visuals.DamageNumberSettings.Current.Cycle();
            if (damageNumbersLabel != null) damageNumbersLabel.text = FormatDamageNumbersLabel();
        }

        private static string FormatDamageNumbersLabel()
        {
            return "Dmg #: " + ProjectB.Visuals.DamageNumberSettings.Current.Mode;
        }

        private string FormatFovLabel()
        {
            var cam = ResolveCameraController();
            float fov = cam != null ? cam.LandscapeFovOverride : 0f;
            return fov > 0f ? $"Land FOV: {fov:0}" : "Land FOV: Cfg";
        }

        private CameraController ResolveCameraController()
        {
            if (cameraController == null) cameraController = FindAnyObjectByType<CameraController>();
            return cameraController;
        }

        private void OpenEnemyPicker()
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            if (enemyPickerPanel == null) return;
            enemyPickerNotice = null;
            enemyPickerPanel.SetActive(true);
            RebuildEnemyPickerButtons();
            RefreshEnemyPickerHeader();
        }

        private void BuildEnemyPickerPanel()
        {
            enemyPickerPanel = new GameObject("EnemyPickerPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            enemyPickerPanel.transform.SetParent(transform, false);
            var panelRt = enemyPickerPanel.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = new Vector2(0f, 30f);
            panelRt.sizeDelta = new Vector2(880f, 1040f);
            enemyPickerPanel.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 0.95f);

            var vlg = enemyPickerPanel.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 18, 18);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header: status + Back + Close
            var headerRow = CreateRow(enemyPickerPanel.transform, 60f, 10f);
            var headerLe = headerRow.AddComponent<LayoutElement>();
            headerLe.minHeight = 60f;
            headerLe.preferredHeight = 60f;
            enemyPickerHeader = CreateLabel(headerRow.transform, "SPAWN MOBS", 24, Color.yellow, TextAlignmentOptions.MidlineLeft);
            enemyPickerHeader.enableAutoSizing = true;
            enemyPickerHeader.fontSizeMin = 14;
            enemyPickerHeader.fontSizeMax = 24;
            enemyPickerHeader.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            var backBtn = CreateButton(headerRow.transform, "BackBtn", "< Back", new Color(0.28f, 0.34f, 0.44f, 1f), 24, BackToCheatMenu);
            var backLe = backBtn.gameObject.AddComponent<LayoutElement>();
            backLe.preferredWidth = 130f;
            backLe.minWidth = 130f;
            var closeBtn = CreateButton(headerRow.transform, "CloseBtn", "X", new Color(0.75f, 0.18f, 0.18f, 1f), 26, ToggleMenu);
            var closeLe = closeBtn.gameObject.AddComponent<LayoutElement>();
            closeLe.preferredWidth = 70f;
            closeLe.minWidth = 70f;

            // Options: test mode, clear, count, elite, wave scaling
            var optRow1 = CreateRow(enemyPickerPanel.transform, 64f, 10f);
            var opt1Le = optRow1.AddComponent<LayoutElement>();
            opt1Le.minHeight = 64f;
            opt1Le.preferredHeight = 64f;
            AddFlexButton(optRow1.transform, "Test Mode", new Color(0.12f, 0.5f, 0.46f, 1f), () =>
            {
                SetTestMode(waveManager != null && !waveManager.IsWaveFrozen);
                RefreshEnemyPickerHeader();
            });
            AddFlexButton(optRow1.transform, "Clear Mobs", new Color(0.36f, 0.26f, 0.3f, 1f), () =>
            {
                ClearAllMobs();
                enemyPickerNotice = null;
                RefreshEnemyPickerHeader();
            });
            var countBtn = AddFlexButton(optRow1.transform, "Count: x1", new Color(0.26f, 0.28f, 0.36f, 1f), () =>
            {
                spawnCount = spawnCount == 1 ? 3 : (spawnCount == 3 ? 5 : (spawnCount == 5 ? 10 : 1));
                if (spawnCountLabel != null) spawnCountLabel.text = $"Count: x{spawnCount}";
            });
            spawnCountLabel = countBtn.GetComponentInChildren<TextMeshProUGUI>();
            var eliteBtn = AddFlexButton(optRow1.transform, "Elite: OFF", new Color(0.26f, 0.28f, 0.36f, 1f), () =>
            {
                spawnElite = !spawnElite;
                if (spawnEliteLabel != null) spawnEliteLabel.text = spawnElite ? "Elite: ON" : "Elite: OFF";
            });
            spawnEliteLabel = eliteBtn.GetComponentInChildren<TextMeshProUGUI>();

            var optRow2 = CreateRow(enemyPickerPanel.transform, 64f, 10f);
            var opt2Le = optRow2.AddComponent<LayoutElement>();
            opt2Le.minHeight = 64f;
            opt2Le.preferredHeight = 64f;
            AddWaveScaleButton(optRow2.transform, "W-5", -5);
            AddWaveScaleButton(optRow2.transform, "W-1", -1);
            AddWaveScaleButton(optRow2.transform, "W+1", 1);
            AddWaveScaleButton(optRow2.transform, "W+5", 5);
            AddFlexButton(optRow2.transform, "W25", new Color(0.72f, 0.18f, 0.22f, 1f), () => SetScalingWave(25));

            // Scrollable enemy grid
            var scrollGo = new GameObject("EnemyScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(enemyPickerPanel.transform, false);
            scrollGo.GetComponent<Image>().color = new Color(0.08f, 0.1f, 0.14f, 0.7f);
            var scrollLe = scrollGo.GetComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 640f;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var grid = contentGo.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.cellSize = new Vector2(398f, 76f);
            grid.spacing = new Vector2(14f, 10f);
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = scrollGo.GetComponent<RectTransform>();
            scroll.content = contentRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            enemyPickerContent = contentGo.transform;
            enemyPickerPanel.SetActive(false);
        }

        private void AddWaveScaleButton(Transform parent, string label, int delta)
        {
            AddFlexButton(parent, label, new Color(0.22f, 0.36f, 0.58f, 1f), () =>
            {
                int current = waveManager != null ? waveManager.CurrentWave : 1;
                SetScalingWave(current + delta);
            });
        }

        /// <summary>Changes the current wave (HP/damage scaling for spawned mobs). Clears the map, like any wave jump.</summary>
        private void SetScalingWave(int wave)
        {
            if (waveManager == null) return;
            waveManager.JumpToWave(Mathf.Max(1, wave));
            if (waveManager.IsWaveFrozen) HideBossBar();
            enemyPickerNotice = waveManager.IsWaveFrozen ? null : "Waves are running: enable Test Mode to stop spawns";
            RefreshEnemyPickerHeader();
        }

        private void RefreshEnemyPickerHeader()
        {
            if (enemyPickerHeader == null) return;
            if (!string.IsNullOrEmpty(enemyPickerNotice))
            {
                enemyPickerHeader.text = enemyPickerNotice;
                enemyPickerHeader.color = new Color(1f, 0.6f, 0.35f, 1f);
                return;
            }

            int wave = waveManager != null ? waveManager.CurrentWave : 0;
            int mobs = waveManager != null ? waveManager.EnemiesAlive : 0;
            bool frozen = waveManager != null && waveManager.IsWaveFrozen;
            enemyPickerHeader.text = $"SPAWN  •  W{wave} scaling  •  Mobs {mobs}  •  {(frozen ? "TEST MODE" : "waves running")}";
            enemyPickerHeader.color = frozen ? new Color(0.45f, 1f, 0.75f, 1f) : Color.yellow;
        }

        private void RebuildEnemyPickerButtons()
        {
            if (enemyPickerContent == null) return;
            for (int i = enemyPickerContent.childCount - 1; i >= 0; i--)
            {
                GameObject child = enemyPickerContent.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }

            CollectEnemyTypes();
            for (int i = 0; i < cachedEnemyTypes.Count; i++)
            {
                EnemyData data = cachedEnemyTypes[i];
                bool isBoss = data is BossData;
                Color bg = isBoss ? new Color(0.58f, 0.16f, 0.2f, 1f) : new Color(0.22f, 0.26f, 0.36f, 1f);
                CreateButton(enemyPickerContent, $"Spawn_{data.name}", cachedEnemyLabels[i], bg, 22, () => SpawnEnemyFromPicker(data));
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(enemyPickerContent as RectTransform);
        }

        private void SpawnEnemyFromPicker(EnemyData data)
        {
            if (waveManager == null || data == null) return;
            bool isBoss = data is BossData;
            int count = isBoss ? 1 : spawnCount;
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                if (waveManager.DebugSpawnEnemyNearHero(data, 6f + i * 0.6f, spawnElite && !isBoss) != null)
                {
                    spawned++;
                }
            }

            enemyPickerNotice = spawned > 0 ? null : "Spawn failed (enemy limit reached?)";
            RefreshEnemyPickerHeader();
        }

        private void CollectEnemyTypes()
        {
            cachedEnemyTypes.Clear();
            cachedEnemyLabels.Clear();
            WaveConfig config = waveManager != null ? waveManager.Config : null;
            if (config == null) return;

            if (config.bosses != null)
            {
                for (int i = 0; i < config.bosses.Count; i++)
                {
                    BossData boss = config.bosses[i];
                    if (boss == null) continue;
                    int bossWave = config.bossInterval * (i + 1);
                    AddEnemyType(boss, $"BOSS {boss.bossDisplayName} · W{bossWave}");
                }
            }

            if (config.enemySchedule != null)
            {
                for (int i = 0; i < config.enemySchedule.Count; i++)
                {
                    EnemyWaveEntry entry = config.enemySchedule[i];
                    if (entry == null || entry.enemy == null) continue;
                    AddEnemyType(entry.enemy, $"{PrettyEnemyName(entry.enemy)} · W{entry.minWave}");
                }
            }

            // Summons and special spawns that are not in the regular schedule
            int scheduledCount = cachedEnemyTypes.Count;
            for (int i = 0; i < scheduledCount; i++)
            {
                EnemyData data = cachedEnemyTypes[i];
                if (data is SummonerEnemyData summoner) AddEnemyType(summoner.minionData, $"{PrettyEnemyName(summoner.minionData)} · summon");
                else if (data is SplitterEnemyData splitter) AddEnemyType(splitter.splitChildData, $"{PrettyEnemyName(splitter.splitChildData)} · split");
                else if (data is BossData boss) AddEnemyType(boss.minionData, $"{PrettyEnemyName(boss.minionData)} · boss summon");
            }
            AddEnemyType(config.goldGoblinData, "Gold Goblin · event");
            AddEnemyType(config.swarmRushEnemyData, $"{PrettyEnemyName(config.swarmRushEnemyData)} · swarm");
            AddEnemyType(config.corridorHordeEnemyData, $"{PrettyEnemyName(config.corridorHordeEnemyData)} · corridor");
        }

        private void AddEnemyType(EnemyData data, string label)
        {
            if (data == null || cachedEnemyTypes.Contains(data)) return;
            cachedEnemyTypes.Add(data);
            cachedEnemyLabels.Add(label);
        }

        private static string PrettyEnemyName(EnemyData data)
        {
            if (data == null) return string.Empty;
            string raw = data.name;
            if (raw.EndsWith("Data", StringComparison.Ordinal)) raw = raw.Substring(0, raw.Length - 4);
            var sb = new System.Text.StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(raw[i - 1])) sb.Append(' ');
                sb.Append(c == '_' ? ' ' : c);
            }
            return sb.ToString();
        }

        private void BuildAbilityPickerPanel()
        {
            abilityPickerPanel = new GameObject("AbilityPickerPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            abilityPickerPanel.transform.SetParent(transform, false);
            var pickerRt = abilityPickerPanel.GetComponent<RectTransform>();
            pickerRt.anchorMin = new Vector2(0.5f, 0.5f);
            pickerRt.anchorMax = new Vector2(0.5f, 0.5f);
            pickerRt.pivot = new Vector2(0.5f, 0.5f);
            pickerRt.anchoredPosition = new Vector2(0f, 30f);
            pickerRt.sizeDelta = new Vector2(880f, 1040f);

            var pickerImg = abilityPickerPanel.GetComponent<Image>();
            pickerImg.color = new Color(0.05f, 0.06f, 0.09f, 0.95f);

            var vlg = abilityPickerPanel.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(22, 22, 18, 18);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header row
            var headerRow = CreateRow(abilityPickerPanel.transform, 60f, 10f);
            var headerLe = headerRow.AddComponent<LayoutElement>();
            headerLe.minHeight = 60f;
            headerLe.preferredHeight = 60f;
            headerLe.flexibleHeight = 0f;
            pickerHeaderText = CreateLabel(headerRow.transform, "ABILITIES", 28, Color.yellow, TextAlignmentOptions.MidlineLeft);
            pickerHeaderText.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var backBtn = CreateButton(headerRow.transform, "BackBtn", "< Back", new Color(0.28f, 0.34f, 0.44f, 1f), 24, BackToCheatMenu);
            var backLe = backBtn.gameObject.AddComponent<LayoutElement>();
            backLe.preferredWidth = 130f;
            backLe.minWidth = 130f;

            var closeBtn = CreateButton(headerRow.transform, "CloseBtn", "X", new Color(0.75f, 0.18f, 0.18f, 1f), 26, ToggleMenu);
            var closeLe = closeBtn.gameObject.AddComponent<LayoutElement>();
            closeLe.preferredWidth = 70f;
            closeLe.minWidth = 70f;

            // Tab row
            var tabRow = CreateRow(abilityPickerPanel.transform, 64f, 12f);
            var tabLe = tabRow.AddComponent<LayoutElement>();
            tabLe.minHeight = 64f;
            tabLe.preferredHeight = 64f;
            tabLe.flexibleHeight = 0f;
            activesTabBtn = AddFlexButton(tabRow.transform, "ACTIVES", new Color(0.82f, 0.44f, 0.14f, 1f), () =>
            {
                showPassiveTab = false;
                pickerStatusNotice = null;
                RefreshAbilityPicker(true);
            });
            activesTabLabel = activesTabBtn.GetComponentInChildren<TextMeshProUGUI>();
            passivesTabBtn = AddFlexButton(tabRow.transform, "PASSIVES", new Color(0.22f, 0.28f, 0.36f, 1f), () =>
            {
                showPassiveTab = true;
                pickerStatusNotice = null;
                RefreshAbilityPicker(true);
            });
            passivesTabLabel = passivesTabBtn.GetComponentInChildren<TextMeshProUGUI>();
            var addSlotBtn = CreateButton(tabRow.transform, "AddSlotBtn", "+1 Slot", new Color(0.24f, 0.56f, 0.62f, 1f), 24, () =>
            {
                saveManager?.AddBonusActiveSlots(1, false);
                saveManager?.AddBonusPassiveSlots(1, false);
                pickerStatusNotice = null;
                RefreshAbilityPicker(false);
            });
            var slotLe = addSlotBtn.gameObject.AddComponent<LayoutElement>();
            slotLe.preferredWidth = 165f;
            slotLe.minWidth = 165f;

            // Scroll view
            var scrollGo = new GameObject("AbilityScroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(abilityPickerPanel.transform, false);
            scrollGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 856f);
            scrollGo.GetComponent<Image>().color = new Color(0.08f, 0.1f, 0.14f, 0.7f);
            var scrollLe = scrollGo.GetComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 780f;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var grid = contentGo.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.cellSize = new Vector2(398f, 84f);
            grid.spacing = new Vector2(14f, 12f);
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = scrollGo.GetComponent<RectTransform>();
            scroll.content = contentRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            pickerScrollRect = scroll;
            pickerContentTransform = contentGo.transform;
            abilityPickerPanel.SetActive(false);
        }

        private void RefreshAbilityPicker(bool resetScroll = false)
        {
            if (pickerContentTransform == null) return;

            for (int i = 0; i < pickerButtons.Count; i++)
            {
                if (pickerButtons[i] != null)
                {
                    GameObject oldGo = pickerButtons[i].gameObject;
                    oldGo.SetActive(false);
                    oldGo.transform.SetParent(null, false);
                    if (Application.isPlaying)
                    {
                        Destroy(oldGo);
                    }
                    else
                    {
                        DestroyImmediate(oldGo);
                    }
                }
            }
            pickerButtons.Clear();

            CollectAbilityCards();
            int activeCount = 0;
            int passiveCount = 0;
            for (int i = 0; i < cachedCards.Count; i++)
            {
                AbilityCardData card = cachedCards[i];
                if (card == null || card.abilityData == null) continue;
                if (card.abilityData.type == AbilityType.Active) activeCount++;
                else if (card.abilityData.type == AbilityType.Passive) passiveCount++;
            }

            if (activesTabLabel != null) activesTabLabel.text = $"ACTIVES ({activeCount})";
            if (passivesTabLabel != null) passivesTabLabel.text = $"PASSIVES ({passiveCount})";

            if (activesTabBtn != null)
            {
                var img = activesTabBtn.GetComponent<Image>();
                if (img != null) img.color = !showPassiveTab ? new Color(0.84f, 0.44f, 0.14f, 1f) : new Color(0.22f, 0.26f, 0.34f, 1f);
            }
            if (passivesTabBtn != null)
            {
                var img = passivesTabBtn.GetComponent<Image>();
                if (img != null) img.color = showPassiveTab ? new Color(0.16f, 0.62f, 0.74f, 1f) : new Color(0.22f, 0.26f, 0.34f, 1f);
            }

            if (pickerHeaderText != null)
            {
                if (!string.IsNullOrEmpty(pickerStatusNotice))
                {
                    pickerHeaderText.text = pickerStatusNotice;
                    pickerHeaderText.color = new Color(1f, 0.45f, 0.35f, 1f);
                }
                else
                {
                    int actCur = heroAbilities != null ? heroAbilities.ActiveAbilities.Count : 0;
                    int actMax = heroAbilities != null ? heroAbilities.UnlockedActiveSlots : 3;
                    int pasCur = heroAbilities != null ? heroAbilities.PassiveAbilities.Count : 0;
                    int pasMax = heroAbilities != null ? heroAbilities.UnlockedPassiveSlots : 3;
                    pickerHeaderText.text = $"ABILITIES  •  Act {actCur}/{actMax}  |  Pas {pasCur}/{pasMax}";
                    pickerHeaderText.color = Color.yellow;
                }
            }

            AbilityType targetType = showPassiveTab ? AbilityType.Passive : AbilityType.Active;

            for (int i = 0; i < cachedCards.Count; i++)
            {
                AbilityCardData card = cachedCards[i];
                if (card == null || card.abilityData == null || card.abilityData.type != targetType) continue;

                int level = heroAbilities != null ? heroAbilities.GetAbilityLevel(card.abilityData.id) : 0;
                bool owned = level > 0;
                string label = owned ? $"{card.abilityData.abilityName} [Lv {level}]" : card.abilityData.abilityName;
                Color bgColor = owned
                    ? new Color(0.18f, 0.56f, 0.30f, 1f)
                    : (targetType == AbilityType.Active ? new Color(0.22f, 0.26f, 0.36f, 1f) : new Color(0.18f, 0.28f, 0.34f, 1f));

                AbilityCardData captured = card;
                var btn = CreateButton(pickerContentTransform, $"Grant_{card.abilityData.id}", label, bgColor, 22, () =>
                {
                    GrantOrUpgradeAbility(captured);
                    RefreshAbilityPicker(false);
                });
                pickerButtons.Add(btn);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(pickerContentTransform as RectTransform);
            if (abilityPickerPanel != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(abilityPickerPanel.transform as RectTransform);
            }

            if (resetScroll && pickerScrollRect != null)
            {
                pickerScrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private void CollectAbilityCards()
        {
            cachedCards.Clear();
            IReadOnlyList<CardData> sourcePool = upgradeManager != null ? upgradeManager.ResolvedCardPool : null;
            if (sourcePool == null || sourcePool.Count == 0)
            {
                sourcePool = cardCatalog != null ? cardCatalog.cards : null;
            }
            if (sourcePool == null || sourcePool.Count == 0)
            {
                CardCatalog fallbackCatalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
                sourcePool = fallbackCatalog != null ? fallbackCatalog.cards : null;
            }
            if (sourcePool == null) return;

            for (int i = 0; i < sourcePool.Count; i++)
            {
                if (sourcePool[i] is AbilityCardData abilityCard && abilityCard.abilityData != null)
                {
                    bool duplicate = false;
                    for (int j = 0; j < cachedCards.Count; j++)
                    {
                        if (cachedCards[j].abilityData.id == abilityCard.abilityData.id)
                        {
                            duplicate = true;
                            break;
                        }
                    }

                    if (!duplicate)
                    {
                        cachedCards.Add(abilityCard);
                    }
                }
            }

            cachedCards.Sort((a, b) => string.Compare(a.abilityData.abilityName, b.abilityData.abilityName, StringComparison.OrdinalIgnoreCase));
        }

        private static GameObject CreateRow(Transform parent, float height, float spacing)
        {
            var row = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(parent, false);
            var rt = row.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, height);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            return row;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string text, float fontSize, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Button AddFlexButton(Transform parent, string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var btn = CreateButton(parent, label, label, bgColor, 24, onClick);
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            return btn;
        }

        private static Button CreateButton(Transform parent, string goName, string label, Color bgColor, float fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(goName, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = bgColor;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            if (onClick != null) btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(8f, 4f);
            txtRt.offsetMax = new Vector2(-8f, -4f);
            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 15;
            tmp.fontSizeMax = fontSize;
            tmp.raycastTarget = false;

            return btn;
        }
#endif
    }
}
