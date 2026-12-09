#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Data.Platform;
using ProjectB.Visuals;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Graphics on a device: the quality ladder (level, its settings, the last decision; manual steps, Auto, saving the
    /// start level) and the switches that bisect GPU cost (DPR, render scale, floor, shadows, decor, post, HDR, outline,
    /// silhouette), plus the lighting preset. A manual level or a DPR / scale / floor switch stops the ladder until
    /// "Auto" is on again.
    /// </summary>
    public sealed class DevGraphicsTab : IDevMenuTab
    {
        private readonly DevMenuContext c;

        public DevGraphicsTab(DevMenuContext context) => c = context;

        public string Title => "Graphics";

        public void OnShown() { }

        public void Build(DevMenuBuilder b)
        {
            GraphicsDebugToggles t = c.Graphics;
            b.Text(() => $"{c.Fps:0} fps  |  {t.StatusLine}", DevMenuStyle.Status);

            b.Section("Quality ladder");
            b.Text(LadderText, DevMenuStyle.Ladder);
            b.Button("Level: better (-)", () => StepLevel(-1), DevMenuStyle.Action);
            b.Button("Level: cheaper (+)", () => StepLevel(1), DevMenuStyle.Action);
            b.Toggle("Auto", () => GraphicsQualityService.Current != null && GraphicsQualityService.Current.AutoCalibrate, on =>
            {
                if (GraphicsQualityService.Current != null) GraphicsQualityService.Current.AutoCalibrate = on;
            });
            b.Button(() => GraphicsQualityService.Current == null ? "Save start: -" : $"Save start (now {GraphicsQualityService.Current.StartLevel})",
                SaveStartLevel);

            b.Section("Resolution and floor");
            b.Button(() => t.PixelRatioLabel, () => { StopCalibration(); t.CyclePixelRatio(); });
            b.Button(() => t.RenderScaleLabel, () => { StopCalibration(); t.CycleRenderScale(); });
            b.Button(() => t.FloorModeLabel, () => { StopCalibration(); t.CycleFloorMode(); });
            b.Button(() => t.FloorQueueLabel, t.ToggleFloorQueue);

            b.Section("Passes");
            b.Button(() => t.ShadowsLabel, t.ToggleShadows);
            b.Button(() => t.DecorLabel, t.ToggleDecor);
            b.Button(() => t.PostLabel, t.TogglePost);
            b.Button(() => t.HdrLabel, t.ToggleHdr);
            b.Button(() => t.OutlineLabel, t.ToggleOutline);
            b.Button(() => t.SilhouetteLabel, t.ToggleSilhouette);

            b.Section("Look");
            b.Button(() => c.Lighting != null && c.Lighting.Current != null ? "Light: " + c.Lighting.Current.id : "Light: -",
                () => c.Lighting?.Cycle());
            b.EndRow();
            b.Button("Reset switches", t.RestoreAll, DevMenuStyle.Warn);
        }

        /// <summary>Manual graphics settings in a measurement: the adaptive ladder must not move them meanwhile.</summary>
        public static void StopCalibration()
        {
            if (GraphicsQualityService.Current != null) GraphicsQualityService.Current.AutoCalibrate = false;
        }

        private static string LadderText()
        {
            GraphicsQualityService q = GraphicsQualityService.Current;
            if (q == null) return "Ladder: no service";
            GraphicsLevelState s = q.CurrentState;
            string dpr = q.LoaderPixelRatio > 0f ? $"dpr {s.PixelRatio:0.##} of {q.LoaderPixelRatio:0.##}" : "dpr native";
            return $"Level {q.Level}/{q.LevelCount - 1} ({(q.AutoCalibrate ? "auto" : "manual")}), start level {q.StartLevel}\n" +
                   $"scale {s.RenderScale:0.##} | {dpr} | lights {s.LightCap} | {s.Floor}{(s.LiteEffects ? "+lite" : "")} | " +
                   $"phys {GraphicsQualityService.PhysicsRate:0} Hz{(s.Shadows ? "" : " | no shadows")}\n" +
                   $"last: {q.LastVerdict}, frame {q.LastFrameMs:0.0} ms, CPU {q.LastCpuMs:0.0} ms, refresh {q.RefreshMs:0.0} ms";
        }

        /// <summary>One visible step on this device (levels that look the same here are skipped); the ladder stops.</summary>
        private static void StepLevel(int direction)
        {
            GraphicsQualityService q = GraphicsQualityService.Current;
            if (q == null) return;
            q.AutoCalibrate = false;
            int level = direction < 0
                ? q.Config.StepUp(q.Level, q.LoaderPixelRatio)
                : q.Config.StepDown(q.Level, 1, q.LoaderPixelRatio);
            q.SetLevel(level, persist: false);
        }

        /// <summary>The current level becomes this device's start level (saved, used by every next scene).</summary>
        private static void SaveStartLevel()
        {
            GraphicsQualityService q = GraphicsQualityService.Current;
            if (q != null) q.SetLevel(q.Level, persist: true);
        }
    }
}
#endif
