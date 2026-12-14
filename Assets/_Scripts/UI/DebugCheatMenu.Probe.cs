#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Core;
using ProjectB.Data.Platform;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.UI.DevMenu;
using ProjectB.Visuals;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Scripting;

namespace ProjectB.UI
{
    /// <summary>
    /// Device probe (DEV builds): text commands from the page, <c>window.projectBProbe("command args")</c> over CDP, to
    /// stage a scene and switch graphics parts on and off while frames are measured on a phone or tablet
    /// (tools/webcheck/phone_probe.py). Each command returns a short reply; "help" lists them.
    /// </summary>
    public partial class DebugCheatMenu
    {
        private const string ProbeHelp =
            "status | stage <minute> <ids,csv> <level> | time <minute> | spawns frozen|live | ring <count> <rMin> <rMax> | " +
            "topup <target> <rMin> <rMax> | clear | grant <id> <level> | god 0|1 | autopause 0|1 | resume | pick | " +
            "freeze 0|1 | ult | hero | hud 0|1 [all] | bot 0|1 | run <map id> | restore | " + DeviceProbeCore.Help;

        private MoveInputService probeMoveInput;
        private int probeTopUpTarget;
        private float probeTopUpMin;
        private float probeTopUpMax;
        private float probeNextTopUp;
        private int probeMixCursor;
        private bool probeKeepsRunning;
#if !UNITY_EDITOR
        private bool probeOriginalRunInBackground;
#endif
        private ProjectB.Core.BalanceBot.BalanceBotBrain probeBot;

        private void RegisterProbe() => WebBrowserBridge.RegisterProbe(gameObject.name);

        /// <summary>Called from the page through SendMessage; the reply goes back through the jslib bridge.</summary>
        [Preserve]
        public void ProbeCommand(string line)
        {
            string reply;
            try
            {
                reply = RunProbeCommand(line ?? string.Empty);
            }
            catch (Exception e)
            {
                reply = "error: " + e.Message;
            }
            WebBrowserBridge.ProbeReply(reply);
        }

        private void TickProbe()
        {
            probeCore.Tick();
            if (probeTopUpTarget <= 0 || enemySpawner == null || Time.time < probeNextTopUp) return;
            probeNextTopUp = Time.time + 0.5f;
            int missing = probeTopUpTarget - enemySpawner.Registry.Count;
            if (missing > 0) SpawnProbeRing(Mathf.Min(missing, 40), probeTopUpMin, probeTopUpMax);
        }

        private string RunProbeCommand(string line)
        {
            string[] a = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0) return ProbeHelp;
            GraphicsDebugToggles g = graphicsToggles;
            if (probeCore.TryRun(line, a, out string shared)) return shared;
            switch (a[0].ToLowerInvariant())
            {
                case "help": return ProbeHelp;
                case "status": return ProbeStatus();

                case "stage":
                {
                    // The staged moment in run minutes (22.1h; was a wave number: wave 20 was 5:57).
                    float minute = DeviceProbeCore.Float(a, 1, 6f);
                    string[] ids = a.Length > 2 ? a[2].Split(',') : Array.Empty<string>();
                    int level = DeviceProbeCore.Int(a, 3, 5);
                    StageProbeBuild(ids, level);
                    enemySpawner?.JumpToTime(minute * 60f);
                    return ProbeStatus();
                }
                case "time": enemySpawner?.JumpToTime(DeviceProbeCore.Float(a, 1, 0f) * 60f); return "ok";
                case "spawns": enemySpawner?.SetSpawnFrozen(a.Length > 1 && a[1] == "frozen"); return "ok";
                case "ring": return "spawned " + SpawnProbeRing(DeviceProbeCore.Int(a, 1, 60), DeviceProbeCore.Float(a, 2, 8f), DeviceProbeCore.Float(a, 3, 14f));
                case "topup":
                    probeTopUpTarget = DeviceProbeCore.Int(a, 1, 0);
                    probeTopUpMin = DeviceProbeCore.Float(a, 2, 9f);
                    probeTopUpMax = DeviceProbeCore.Float(a, 3, 15f);
                    probeNextTopUp = 0f;
                    return "ok";
                case "clear": ClearAllMobs(); return "ok";
                case "grant": return Granter.GrantUpTo(a.Length > 1 ? a[1] : string.Empty, DeviceProbeCore.Int(a, 2, 1)) ? "ok" : "not granted";
                case "god": heroHealth?.SetGodMode(DeviceProbeCore.Bool(a)); return "ok";
                // Some phones blur the page whenever a debugger detaches: "autopause 0" keeps a measured run going.
                case "autopause": SetProbeKeepRunning(!DeviceProbeCore.Bool(a)); return "ok";
                case "resume": return gameManager != null && gameManager.ResumeGame() ? "ok" : "not paused";
                case "pick":
                {
                    // An open LevelUp stops the clock; taps would need the layout of each orientation.
                    var cards = FindAnyObjectByType<CardSelectionUI>();
                    return cards != null && cards.IsActive && cards.SelectCardForAutomation(0) ? "ok" : "no card offer";
                }
                case "freeze":
                {
                    // Gameplay speed stops at 0.01, where puddles still burn out over a few minutes; time 0 keeps every
                    // frame identical for A/B measurements. Hit-stop and slow motion are event-driven, so 0 holds.
                    bool on = DeviceProbeCore.Bool(a);
                    if (gameManager != null) gameManager.SetGameplaySpeed(on ? 0.01f : 1f);
                    if (on) Time.timeScale = 0f;
                    return "ok";
                }
                case "hero": return ProbeHero();
                case "ult":
                    if (heroUltimate == null) return "no ultimate";
                    heroUltimate.ResetCooldown();
                    heroUltimate.TryActivate();
                    return "ok";

                // "hud 0" keeps the root canvas with the DEV button, and that canvas is the HUD itself: it hides only the
                // other overlays (popups, joystick). "hud 0 all" hides the HUD too (the probe needs no button).
                case "hud":
                    g.SetHud(DeviceProbeCore.Bool(a), a.Length > 2 && a[2] == "all" ? null : GetComponentInParent<Canvas>());
                    return "ok";
                case "bot": return ProbeBot(DeviceProbeCore.Bool(a));
                // A new run on any map, a locked one too.
                case "run":
                {
                    MapData map = DevMapLaunch.Find(a.Length > 1 ? a[1] : string.Empty);
                    if (map == null) return "no such map; maps: " + DevMapLaunch.PlayableIds();
                    if (gameManager == null || !DevMapLaunch.TryPrepare(map)) return "cannot start " + map.id;
                    gameManager.RestartGame();
                    return "ok";
                }
                case "restore":
                    probeTopUpTarget = 0;
                    SetProbeKeepRunning(false);
                    ProbeBot(false);
                    probeCore.Restore();
                    return "ok";
                default: return "unknown command; " + ProbeHelp;
            }
        }


        /// <summary>
        /// "bot 1": the balance bot's brain plays the run (kiting, dodging, boss engagement), so a measured scene moves
        /// and collects like a real one; "bot 0" hands control back.
        /// </summary>
        private string ProbeBot(bool on)
        {
            if (!on)
            {
                if (probeBot != null) Destroy(probeBot.gameObject);
                probeBot = null;
                return "ok";
            }
            if (probeBot != null) return "already on";
            var scope = FindAnyObjectByType<ProjectB.Core.GameLifetimeScope>();
            if (scope == null || scope.Container == null) return "no GameLifetimeScope";
            var c = scope.Container;
            var config = ProjectB.Core.BalanceBot.BalanceBotConfig.CreateRuntimeDefault();
            config.hideFlags = HideFlags.DontSave;
            probeBot = new GameObject("ProbeBotBrain").AddComponent<ProjectB.Core.BalanceBot.BalanceBotBrain>();
            probeBot.Initialize(
                config,
                new ProjectB.Core.BalanceBot.GreedyDamageCardPickStrategy(),
                c.Resolve(typeof(ProjectB.Core.MoveInputService)) as ProjectB.Core.MoveInputService,
                c.Resolve(typeof(ProjectB.Core.GameManager)) as ProjectB.Core.GameManager,
                c.Resolve(typeof(ProjectB.Player.HeroHealth)) as ProjectB.Player.HeroHealth,
                c.Resolve(typeof(ProjectB.Combat.HeroCombat)) as ProjectB.Combat.HeroCombat,
                c.Resolve(typeof(HeroAbilities)) as HeroAbilities,
                c.Resolve(typeof(ProjectB.Player.HeroUltimate)) as ProjectB.Player.HeroUltimate,
                c.Resolve(typeof(ProjectB.Core.RunStatistics)) as ProjectB.Core.RunStatistics,
                c.Resolve(typeof(ProjectB.Enemies.EnemySpawner)) as ProjectB.Enemies.EnemySpawner,
                c.Resolve(typeof(ProjectB.Arena.ArenaGenerator)) as ProjectB.Arena.ArenaGenerator,
                c.Resolve(typeof(ProjectB.Combat.EnemyProjectilePool)) as ProjectB.Combat.EnemyProjectilePool,
                c.Resolve(typeof(CardSelectionUI)) as CardSelectionUI,
                c.Resolve(typeof(ProjectB.Core.Events.GameEventBus)) as ProjectB.Core.Events.GameEventBus,
                4242);
            return "ok";
        }


        private void StageProbeBuild(string[] abilityIds, int level)
        {
            heroHealth?.SetGodMode(true);
            if (saveManager != null)
            {
                // No card modals while measuring: auto-pick is off in the first run, so the probe run counts as a later one.
                if (saveManager.Data != null && saveManager.Data.totalRuns == 0) saveManager.Data.totalRuns = 1;
                saveManager.SetAutoPickCards(true);
                saveManager.AddBonusActiveSlots(4, false);
                saveManager.AddBonusPassiveSlots(2, false);
            }
            heroAbilities?.SetAbilityLevelCapOverride(Mathf.Max(30, level));
            for (int i = 0; i < abilityIds.Length; i++) Granter.GrantUpTo(abilityIds[i].Trim(), level);
        }

        /// <summary>The run's enemies available at its moment (the map's schedule), spawned around the hero at rMin..rMax.</summary>
        private int SpawnProbeRing(int count, float rMin, float rMax)
        {
            if (enemySpawner == null) return 0;
            EnemyRoster roster = enemySpawner.Scaling.Roster;
            if (roster == null || roster.Count == 0) return 0;
            float seconds = enemySpawner.Scaling.Seconds;
            int spawned = 0;
            for (int i = 0, tries = 0; i < count && tries < count * 4; tries++)
            {
                RunEnemyEntry entry = roster[probeMixCursor++ % roster.Count];
                if (entry == null || entry.enemy == null || !entry.IsAvailableAt(seconds) || entry.enemy is BossData) continue;
                i++;
                if (enemySpawner.DebugSpawnEnemyNearHero(entry.enemy, UnityEngine.Random.Range(rMin, rMax)) != null) spawned++;
            }
            return spawned;
        }

        /// <summary>
        /// Hero position, combined move input and game state, so a script can tell whether a touch or a mouse hold
        /// moves the hero and whether releasing it stops him (21.14 checks).
        /// </summary>
        private string ProbeHero()
        {
            var inv = CultureInfo.InvariantCulture;
            Vector3 position = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            if (probeMoveInput == null)
            {
                var scope = FindAnyObjectByType<ProjectB.Core.GameLifetimeScope>();
                if (scope != null && scope.Container != null)
                    probeMoveInput = scope.Container.Resolve(typeof(MoveInputService)) as MoveInputService;
            }
            Vector2 move = probeMoveInput != null ? probeMoveInput.Direction : Vector2.zero;
            var sb = new StringBuilder(128);
            sb.Append("{\"x\":").Append(position.x.ToString("0.###", inv));
            sb.Append(",\"z\":").Append(position.z.ToString("0.###", inv));
            sb.Append(",\"moveX\":").Append(move.x.ToString("0.###", inv));
            sb.Append(",\"moveY\":").Append(move.y.ToString("0.###", inv));
            sb.Append(",\"state\":\"").Append(gameManager != null ? gameManager.CurrentState.ToString() : "none");
            sb.Append("\",\"timeScale\":").Append(Time.timeScale.ToString("0.###", inv)).Append('}');
            return sb.ToString();
        }

        private string ProbeStatus()
        {
            var sb = new StringBuilder(256);
            var inv = CultureInfo.InvariantCulture;
            sb.Append("{\"time\":").Append((enemySpawner != null ? enemySpawner.RunSeconds : 0f).ToString("0.#", inv));
            sb.Append(",\"spawnsFrozen\":").Append(enemySpawner != null && enemySpawner.IsSpawnFrozen ? "true" : "false");
            sb.Append(",\"alive\":").Append(enemySpawner != null ? enemySpawner.Registry.Count : 0);
            sb.Append(",\"timeScale\":").Append(Time.timeScale.ToString("0.###", inv));
            sb.Append(",\"fps\":").Append(Context.Fps.ToString("0.#", inv));
            sb.Append(",\"screen\":\"").Append(Screen.width).Append('x').Append(Screen.height).Append('"');
            sb.Append(",\"dpr\":").Append(WebBrowserBridge.GetDevicePixelRatio().ToString("0.###", inv));
            sb.Append(",\"loaderDpr\":").Append(WebBrowserBridge.GetLoaderDevicePixelRatio().ToString("0.###", inv));
            sb.Append(",\"lightCap\":").Append(LocalLightService.LightCap);
            // Without a renderable R11G11B10, URP keeps HDR colour in RGBA16F: twice the bandwidth for scene and bloom.
            sb.Append(",\"r11g11b10\":").Append(SystemInfo.IsFormatSupported(
                UnityEngine.Experimental.Rendering.GraphicsFormat.B10G11R11_UFloatPack32,
                UnityEngine.Experimental.Rendering.GraphicsFormatUsage.Render) ? "true" : "false");
            sb.Append(",\"god\":").Append(heroHealth != null && heroHealth.IsGodMode ? "true" : "false");
            sb.Append(",\"bloom\":\"").Append(graphicsToggles.BloomStatus ?? "none").Append('"');
            sb.Append(",\"graphics\":\"").Append(graphicsToggles.StatusLine).Append('"');
            sb.Append(",\"actives\":\"");
            if (heroAbilities != null)
            {
                var actives = heroAbilities.ActiveAbilities;
                for (int i = 0; i < actives.Count; i++)
                {
                    if (actives[i] == null || actives[i].Data == null) continue;
                    sb.Append(actives[i].Data.id).Append(' ').Append(heroAbilities.GetAbilityLevel(actives[i].Data.id)).Append(';');
                }
            }
            sb.Append("\"}");
            return sb.ToString();
        }


        // A blurred page is not paused by the game, and the player keeps running too: with Run In Background off,
        // Unity does not keep running content whose page lost focus. The editor writes Application.runInBackground
        // into the project settings, so it is left alone there.
        private void SetProbeKeepRunning(bool keep)
        {
#if !UNITY_EDITOR
            if (keep && !probeKeepsRunning) probeOriginalRunInBackground = Application.runInBackground;
            if (keep) Application.runInBackground = true;
            else if (probeKeepsRunning) Application.runInBackground = probeOriginalRunInBackground;
#endif
            probeKeepsRunning = keep;
            GameManager.DebugKeepRunningInBackground = keep;
        }

    }
}
#endif
