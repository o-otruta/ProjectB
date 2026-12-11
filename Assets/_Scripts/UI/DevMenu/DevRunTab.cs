#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Core;
using ProjectB.Core.Telemetry;
using ProjectB.Data.Enemies;

namespace ProjectB.UI.DevMenu
{
    /// <summary>Run flow: wave jumps and bosses, test mode, clearing the map, speed, wave events, mutators, run end.</summary>
    public sealed class DevRunTab : IDevMenuTab
    {
        private readonly DevMenuContext c;

        public DevRunTab(DevMenuContext context) => c = context;

        public string Title => "Run";

        public void OnShown() { }

        public void Build(DevMenuBuilder b)
        {
            b.Section("Waves and bosses");
            b.Button("+1 Wave", () => c.Waves?.JumpToWave(c.Waves.CurrentWave + 1), DevMenuStyle.Action);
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
            b.Note("Test mode stops the waves and clears the map; spawn enemies by hand in the Spawn tab (other maps' bosses too).");

            b.Section("Wave events");
            Event(b, "Swarm Rush", WaveEventType.SwarmRush, DevMenuStyle.Warn);
            Event(b, "Gold Goblin", WaveEventType.GoldGoblin, DevMenuStyle.Gold);
            Event(b, "Blood Moon", WaveEventType.BloodMoon, DevMenuStyle.Danger);
            Event(b, "Elite Ambush", WaveEventType.EliteAmbush, DevMenuStyle.Magic);
            Event(b, "Corridor Horde", WaveEventType.CorridorHorde, DevMenuStyle.Warn);

            b.Section("Mutators");
            Mutator(b, "Fog", WaveMutatorType.Fog, DevMenuStyle.Action);
            Mutator(b, "Elite Surge", WaveMutatorType.EliteSurge, DevMenuStyle.Magic);
            Mutator(b, "Glass Horde", WaveMutatorType.GlassHorde, DevMenuStyle.Warn);
            b.Button("End mutator", () => c.Events?.EndCurrentMutator(false), DevMenuStyle.Neutral);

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

        private void Event(DevMenuBuilder b, string label, WaveEventType type, UnityEngine.Color color) =>
            b.Button(label, () =>
            {
                c.Events?.StartEvent(type);
                c.CloseMenu();
            }, color);

        private void Mutator(DevMenuBuilder b, string label, WaveMutatorType type, UnityEngine.Color color) =>
            b.Button(label, () =>
            {
                c.Events?.StartMutator(type);
                c.CloseMenu();
            }, color);
    }
}
#endif
