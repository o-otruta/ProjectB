using UnityEngine;
using UnityEngine.InputSystem;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.UI.DevMenu;
#endif

namespace ProjectB.UI
{
    /// <summary>
    /// In-game developer menu for fast testing: run flow, hero, abilities, spawning, elements, meta and graphics, one tab
    /// each (<see cref="DevMenuView"/>). Only in the Editor and Development builds; Release keeps the empty component.
    /// Toggle with the on-screen "DEV" button or F1. Also answers the device probe (<c>DebugCheatMenu.Probe.cs</c>).
    /// </summary>
    public partial class DebugCheatMenu : MonoBehaviour
    {
        private EnemySpawner enemySpawner;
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
        private RunEventService runEvents;
        private CardCatalog cardCatalog;
        private ProjectB.Visuals.LightingPresetService lighting;
        private RunClock runClock;
        private OfflineIncomeService offlineIncome;
        private PlaytimeGiftService gifts;
        private QuestService quests;

        [Inject]
        public void Construct(
            EnemySpawner enemySpawner,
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
            RunEventService runEvents = null,
            CardCatalog cardCatalog = null,
            ProjectB.Visuals.LightingPresetService lighting = null,
            RunClock runClock = null,
            OfflineIncomeService offlineIncome = null,
            PlaytimeGiftService gifts = null,
            QuestService quests = null)
        {
            this.enemySpawner = enemySpawner;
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
            this.runEvents = runEvents;
            this.cardCatalog = cardCatalog;
            this.lighting = lighting;
            this.runClock = runClock;
            this.offlineIncome = offlineIncome;
            this.gifts = gifts;
            this.quests = quests;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            context = null;
            granter = null;
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The device probe's commands that need no run; its graphics switches are shared with the Graphics tab.
        private readonly DeviceProbeCore probeCore = new DeviceProbeCore(new ProjectB.Visuals.GraphicsDebugToggles());
        private ProjectB.Visuals.GraphicsDebugToggles graphicsToggles => probeCore.Graphics;
        private DevMenuContext context;
        private DevAbilityGranter granter;
        private DevMenuView view;
        private IDevMenuTab[] tabs;
        private int fpsFrames;
        private float fpsWindowStart;

        /// <summary>Ability grants (DEV menu, probe, Visual Benchmark, perf tests).</summary>
        public DevAbilityGranter Granter => granter ??= new DevAbilityGranter(heroAbilities, upgradeManager, upgradeApplier, cardCatalog);

        /// <summary>The menu shell (null until <see cref="BuildOverlayUI"/>).</summary>
        public DevMenuView View => view;

        public DevMenuContext Context => context ??= new DevMenuContext
        {
            Waves = enemySpawner,
            Health = heroHealth,
            Experience = heroExperience,
            Economy = heroEconomy,
            Ultimate = heroUltimate,
            Game = gameManager,
            Secrets = secretItemSpawner,
            Save = saveManager,
            Abilities = heroAbilities,
            Upgrades = upgradeManager,
            Arena = arenaGenerator,
            Magnets = vacuumMagnetSpawner,
            Events = runEvents,
            Lighting = lighting,
            Clock = runClock,
            OfflineIncome = offlineIncome,
            Gifts = gifts,
            Quests = quests,
            Granter = Granter,
            Graphics = graphicsToggles,
            Host = this,
            CloseMenu = () => view?.Close(),
        };

        /// <summary>The tab of type <typeparamref name="T"/> (tests open and inspect tabs).</summary>
        public T GetTab<T>() where T : class, IDevMenuTab
        {
            if (tabs == null) return null;
            for (int i = 0; i < tabs.Length; i++)
            {
                if (tabs[i] is T tab) return tab;
            }
            return null;
        }

        private void Start()
        {
            BuildOverlayUI();
            RegisterProbe();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) view?.Toggle();

            TickProbe();

            fpsFrames++;
            float elapsed = Time.unscaledTime - fpsWindowStart;
            if (elapsed >= 0.5f)
            {
                Context.Fps = fpsFrames / elapsed;
                fpsFrames = 0;
                fpsWindowStart = Time.unscaledTime;
            }

            view?.Tick(Time.unscaledTime);
        }

        private void OnDestroy()
        {
            probeCore.Dispose();
            if (context != null && Mathf.Abs(context.GameplaySpeed - 1f) > 0.01f &&
                gameManager != null && gameManager.CurrentState == GameState.Playing)
            {
                gameManager.SetGameplaySpeed(1f);
            }
        }

        private void BuildOverlayUI()
        {
            if (view != null) return;
            DevMenuContext c = Context;
            tabs = new IDevMenuTab[]
            {
                new DevRunTab(c),
                new DevHeroTab(c),
                new DevAbilitiesTab(c),
                new DevSpawnTab(c),
                new DevElementsTab(c),
                new DevMetaTab(c),
                new DevGraphicsTab(c),
            };
            view = new DevMenuView((RectTransform)transform, tabs, HeaderStatus);
        }

        private string HeaderStatus() => $"{Context.Fps:0} fps  |  {Context.RunStatus()}";

        /// <summary>Grants a locked or new ability, or levels up an owned one (slots and the level cap apply).</summary>
        public bool GrantOrUpgradeAbility(AbilityCardData abilityCard) => Granter.GrantOrUpgrade(abilityCard);

        /// <summary>Test mode: freezes the wave flow and clears the map, so enemies can be spawned by hand.</summary>
        public void SetTestMode(bool enabled) => Context.SetTestMode(enabled);

        /// <summary>Removes every enemy without rewards and hides a leftover boss HP bar.</summary>
        public void ClearAllMobs() => Context.ClearAllMobs();
#endif
    }
}
