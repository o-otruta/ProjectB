#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Telemetry;
using ProjectB.Data;
using ProjectB.Data.Enemies;

namespace ProjectB.UI.DevMenu
{
    /// <summary>Run flow: time jumps and bosses, test mode, clearing the map, speed, run events, mutators, run end.</summary>
    public sealed class DevRunTab : IDevMenuTab
    {
        private readonly DevMenuContext c;

        public DevRunTab(DevMenuContext context) => c = context;

        public string Title => "Run";

        public void OnShown() { }

        public void Build(DevMenuBuilder b)
        {
            if (c.Game != null && !c.Game.IsAttractMode && !BalanceBotRunner.IsBatchRunning &&
                RootServices.TryResolve(out MapSelectionService maps))
            {
                b.Section("Start a new run");
                foreach (MapData map in maps.Maps)
                {
                    if (map == null || map.runSchedule == null) continue;
                    b.Button(Loc.Resolve(map.nameKey, map.id), () => StartMap(map), DevMenuStyle.Action);
                }
            }

            b.Section("Run time and bosses");
            b.Button("+1 min", () => c.Clock?.JumpTo(c.Clock.Seconds + 60f), DevMenuStyle.Action);
            b.Button("Mini-boss now", () => c.Waves?.SpawnMiniBoss(), DevMenuStyle.Warn);
            b.Button(BossLabel, JumpToBoss, () => DevMenuStyle.Boss);

            b.Section("Flow");
            b.Toggle("Test mode", () => c.TestMode, c.SetTestMode);
            b.Button("Kill all (loot)", () => c.Waves?.KillAllActiveEnemies(), DevMenuStyle.Danger);
            b.Button("Clear (no loot)", c.ClearAllMobs, DevMenuStyle.Neutral);
            b.Button(() => $"Speed: {c.GameplaySpeed:0}x", () =>
                c.SetGameplaySpeed(c.GameplaySpeed < 1.5f ? 2f : c.GameplaySpeed < 2.5f ? 3f : 1f),
                () => c.GameplaySpeed > 1.01f ? DevMenuStyle.On : DevMenuStyle.Neutral);
            b.Note("Test mode stops spawning and clears the map; spawn enemies by hand in the Spawn tab (other maps' bosses too).");

            b.Section("Run events");
            Event(b, "Gold Goblin", RunEventType.GoldGoblin, DevMenuStyle.Gold);
            Event(b, "Blood Moon", RunEventType.BloodMoon, DevMenuStyle.Danger);
            Event(b, "Elite Ambush", RunEventType.EliteAmbush, DevMenuStyle.Magic);
            if (c.Events?.CanStartEvent(RunEventType.Hail) == true || c.Events?.ActiveEventType == RunEventType.Hail)
                Event(b, "Hail", RunEventType.Hail, DevMenuStyle.Action);

            b.Section("Mutators");
            Mutator(b, "Fog", RunMutatorType.Fog, DevMenuStyle.Action);
            Mutator(b, "Elite Surge", RunMutatorType.EliteSurge, DevMenuStyle.Magic);
            Mutator(b, "Glass Horde", RunMutatorType.GlassHorde, DevMenuStyle.Warn);
            b.Button("End mutator", () => c.Events?.EndCurrentMutator(false), DevMenuStyle.Neutral);
            b.Note("The Spawn tab lists this map's formations.");

            b.Section("Run end and data");
            b.Button("Kill hero", () =>
            {
                c.CloseMenu();
                c.Health?.SetGodMode(false);
                c.Health?.SetInvulnerable(false);
                c.Health?.DebugKill();
            }, DevMenuStyle.Danger);
            b.Toggle("Telemetry", () => RunTelemetrySession.IsEnabled, on =>
            {
                if (!on)
                {
                    RunTelemetrySession.Disable();
                    return;
                }
                RunTelemetrySession.EnableManualSession();
                DevLog.Log($"[RunTelemetry] Enabled -> {RunTelemetrySession.SessionDirectory}");
            });
        }

        private RunScheduleConfig Schedule => c.Waves != null ? c.Waves.Scaling.Schedule : null;

        private void StartMap(MapData map)
        {
            if (!DevMapLaunch.TryPrepare(map)) return;

            c.CloseMenu();
            c.Game.RestartGame();
        }

        private string BossLabel()
        {
            RunScheduleConfig schedule = Schedule;
            if (schedule == null || schedule.boss == null) return "Map boss";
            int s = UnityEngine.Mathf.RoundToInt(schedule.bossTimeSeconds);
            return $"{schedule.boss.bossDisplayName} {s / 60}:{s % 60:00}";
        }

        /// <summary>The map's boss (22.1d2): the clock jumps just before its moment, so it comes now (again, if it was fought).</summary>
        private void JumpToBoss()
        {
            RunScheduleConfig schedule = Schedule;
            if (schedule == null || schedule.boss == null || c.Clock == null) return;
            c.Clock.JumpTo(UnityEngine.Mathf.Max(0f, schedule.bossTimeSeconds - 0.05f));
        }

        private void Event(DevMenuBuilder b, string label, RunEventType type, UnityEngine.Color color) =>
            b.Button(label, () =>
            {
                c.Events?.StartEvent(type);
                c.CloseMenu();
            }, color);

        private void Mutator(DevMenuBuilder b, string label, RunMutatorType type, UnityEngine.Color color) =>
            b.Button(label, () =>
            {
                c.Events?.StartMutator(type);
                c.CloseMenu();
            }, color);
    }
}
#endif
