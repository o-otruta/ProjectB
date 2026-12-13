#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// What the DEV menu tabs act on: the run's services (any may be null in tests and in scenes without them), the
    /// graphics switches shared with the device probe, and the few actions several tabs need (test mode, clearing
    /// the map, closing the menu).
    /// </summary>
    public sealed class DevMenuContext
    {
        public EnemySpawner Waves;
        public HeroHealth Health;
        public HeroExperience Experience;
        public HeroEconomy Economy;
        public HeroUltimate Ultimate;
        public GameManager Game;
        public SecretItemSpawner Secrets;
        public SaveManager Save;
        public HeroAbilities Abilities;
        public UpgradeManager Upgrades;
        public ArenaGenerator Arena;
        public VacuumMagnetSpawner Magnets;
        public RunEventService Events;
        public LightingPresetService Lighting;
        /// <summary>The run clock (22.1a): DEV time jumps move it.</summary>
        public RunClock Clock;
        /// <summary>Offline income (22.7a): DEV absences fill the pile the hub window shows.</summary>
        public OfflineIncomeService OfflineIncome;
        /// <summary>Playtime gifts (22.7b): DEV minutes and a new day.</summary>
        public PlaytimeGiftService Gifts;
        /// <summary>Endless quests (22.7d): DEV completes the first quest on the board.</summary>
        public QuestService Quests;

        public DevAbilityGranter Granter;
        public GraphicsDebugToggles Graphics;

        /// <summary>Coroutines (scripted scenes) run on the menu's component.</summary>
        public MonoBehaviour Host;

        /// <summary>Hides the menu panel (actions that need to see the arena call it).</summary>
        public Action CloseMenu;

        /// <summary>Frames per second over the last half second.</summary>
        public float Fps;

        /// <summary>DEV gameplay speed (1, 2 or 3); the menu returns it to 1 when it goes away.</summary>
        public float GameplaySpeed = 1f;

        public bool TestMode => Waves != null && Waves.IsSpawnFrozen;

        /// <summary>Test mode freezes the wave flow and clears the map, so enemies can be spawned by hand.</summary>
        public void SetTestMode(bool enabled)
        {
            if (Waves == null) return;
            Waves.SetSpawnFrozen(enabled);
            if (enabled) ClearAllMobs();
        }

        /// <summary>Removes every enemy without rewards and hides a leftover boss HP bar.</summary>
        public void ClearAllMobs()
        {
            Waves?.DespawnAllActiveEnemies();
            HideBossBar();
        }

        public void HideBossBar()
        {
            var bossBar = UnityEngine.Object.FindAnyObjectByType<BossHealthBarUI>(FindObjectsInactive.Include);
            if (bossBar != null) bossBar.Hide();
        }

        public void SetGameplaySpeed(float speed)
        {
            GameplaySpeed = speed;
            if (Game == null) Time.timeScale = speed;
            else if (Game.CurrentState == GameState.Playing) Game.SetGameplaySpeed(speed);
        }

        /// <summary>Run line for the menu header: run time, enemies, level, HP and test mode.</summary>
        public string RunStatus()
        {
            int seconds = Waves != null ? Mathf.FloorToInt(Waves.RunSeconds) : 0;
            int mobs = Waves != null ? Waves.Registry.Count : 0;
            int level = Experience != null ? Experience.CurrentLevel : 1;
            int hp = Health != null ? Health.CurrentHp : 0;
            int maxHp = Health != null ? Health.MaxHp : 0;
            return $"{seconds / 60}:{seconds % 60:00} | Mobs {mobs} | Lv {level} | HP {hp}/{maxHp}{(TestMode ? " | TEST MODE" : string.Empty)}";
        }
    }
}
#endif
