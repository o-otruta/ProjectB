#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Visuals;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// The device probe's commands that need no run (DEV builds): graphics switches, the quality ladder, the floor bake,
    /// world text, pickups and enemies drawn or not, and profiler markers frame by frame. The run's probe
    /// (<see cref="DebugCheatMenu"/>) and the menu's (<see cref="MenuDevProbe"/>, 22.10) both answer them, so the
    /// menu background is measured with the same commands as a run (tools/webcheck/phone_probe.py).
    /// </summary>
    public sealed class DeviceProbeCore : IDisposable
    {
        public const string Help =
            "dpr <x> | scale <x> | floor full|grooves|norelief|flat | floorlast 0|1 | floorkw <KEYWORD> 0|1 | " +
            "floorfloat <_Property> <value> | lightframe 0|1 | lightstats | grass <share> | arenatime | " +
            "shadows 0|1 | shadowres <n> | " +
            "shadowdist <m> | decor 0|1 | post 0|1 | post3d 0|1 | hdr 0|1 | outline 0|1 | silhouette 0|1 | lights <n> | " +
            "bloom 0|1 | bloomquarter 0|1 | bloomiter <n> | bloomhq 0|1 | volfx [<Override> 0|1] | grading [ldr|hdr] | " +
            "lutsize <n> | depthfmt default|d24s8|d32s8|d16 | hide 0|1 <shader name> | shaders | " +
            "meshes [shader] [top] | hidemesh 0|1 <name part> | decorstats | pickups 0|1|old | popups 0|1 | enemies 0|1 | " +
            "enemyshadow 0|1 | " +
            "litefx 0|1 | gfx | gfx level <n> [persist] | gfx auto 0|1 | floorinfo | floorbake [rebake|reset] | " +
            "cpu start [frames] [markers,csv | @categories,csv] | cpu read [top] | cpu spike [n] [min ms] | cpu list <filter>";

        // Main-thread split for "cpu start" without a list: the whole frame, player-loop phases, the project's markers.
        private static readonly string[] CpuMarkers =
        {
            "Main Thread", "PlayerLoop",
            "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
            "FixedUpdate.ScriptRunBehaviourFixedUpdate", "FixedUpdate.PhysicsFixedUpdate",
            "Update.ScriptRunDelayedDynamicFrameRate",
            "PreLateUpdate.ParticleSystemBeginUpdateAll", "PostLateUpdate.ParticleSystemEndUpdateAll",
            "PostLateUpdate.PlayerUpdateCanvases", "PostLateUpdate.PlayerEmitCanvasGeometry",
            "PostLateUpdate.UpdateAllRenderers", "PostLateUpdate.FinishFrameRendering", "GC.Collect",
            "EnemyTickSystem.Tick", "SpawnDirector.Tick", "EnemyDeath.Total",
            "Elements.Surfaces", "Elements.Clouds", "Elements.Poll", "Elements.Particles", "Elements.SurfaceVisuals",
            "HitFeel.Knockback", "HitFeel.Squash", "HitFeel.Debris", "HitFeel.GroundMarks",
        };

        private readonly GraphicsDebugToggles g;
        private bool enemiesHidden;
        private float nextEnemyHide;
        // "enemyshadow 0": what the enemies' shadows cost. The renderers' own modes, put back by "enemyshadow 1" and Restore.
        private readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> enemyShadows =
            new Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode>();
        private bool popupsHidden;
        private DamageNumberMode popupsMode;
        private ProfilerRecorder[] cpuRecorders;
        private string[] cpuNames;

        public DeviceProbeCore(GraphicsDebugToggles graphics)
        {
            g = graphics ?? new GraphicsDebugToggles();
        }

        public GraphicsDebugToggles Graphics => g;

        /// <summary>
        /// Runs <paramref name="a"/> (the command split on spaces; <paramref name="line"/> whole) if it is one of these
        /// commands; false leaves it to the caller.
        /// </summary>
        public bool TryRun(string line, string[] a, out string reply)
        {
            reply = Run(line, a);
            return reply != null;
        }

        private string Run(string line, string[] a)
        {
            if (a.Length == 0) return null;
            switch (a[0].ToLowerInvariant())
            {
                case "dpr": g.SetPixelRatio(Float(a, 1, 0f)); return "ok";
                case "scale": DevGraphicsTab.StopCalibration(); g.SetRenderScale(Float(a, 1, 1f)); return "ok";
                case "gfx": return Quality(a);
                case "floorinfo": return FloorInfo();
                case "floorbake": return FloorBake(a);
                case "floor":
                {
                    DevGraphicsTab.StopCalibration();
                    string mode = a.Length > 1 ? a[1].ToLowerInvariant() : "full";
                    g.SetFloorMode(mode == "flat" ? GraphicsDebugToggles.FloorMode.Flat
                        : mode == "norelief" ? GraphicsDebugToggles.FloorMode.NoRelief
                        : mode == "grooves" ? GraphicsDebugToggles.FloorMode.Grooves
                        : GraphicsDebugToggles.FloorMode.Full);
                    return "ok";
                }
                case "floorlast": g.SetFloorLast(Bool(a)); return "ok";
                case "floorkw":
                    if (a.Length < 3) return "usage: floorkw <KEYWORD> 0|1";
                    g.SetFloorKeyword(a[1], a[2] == "1" || a[2] == "on" || a[2] == "true");
                    return "ok";
                case "floorfloat":
                    if (a.Length < 3) return "usage: floorfloat <_Property> <value>";
                    g.SetFloorFloat(a[1], Float(a, 2, 0f));
                    return "ok";
                case "shadows": g.SetShadows(Bool(a)); return "ok";
                case "shadowres": g.SetShadowResolution(Int(a, 1, 1024)); return "ok";
                case "shadowdist": g.SetShadowDistance(Float(a, 1, 56f)); return "ok";
                case "decor": g.SetDecor(Bool(a)); return "ok";
                case "post": g.SetPost(Bool(a)); return "ok";
                case "post3d":
                    // Post-processing at the 3D resolution (only while the render scale is below 1).
                    PostAtSceneResolution.Enabled = Bool(a);
                    return $"ok, queued in {PostAtSceneResolution.QueuedFrames} frames so far";
                case "hdr": g.SetHdr(Bool(a)); return "ok";
                case "outline": g.SetOutline(Bool(a)); return "ok";
                case "silhouette": g.SetSilhouette(Bool(a)); return "ok";
                case "lights": g.SetLightCap(Int(a, 1, LocalLightService.MaxLights)); return "ok";
                // "lightframe 0" writes every lantern in the circle around the frame again (task 50 A/B).
                case "lightframe": LocalLightService.CullToFrame = Bool(a); return "ok";
                case "arenatime": return ProjectB.Arena.ArenaGenerator.LastGenerationTimings;
                // Lights written per frame since the last "lightstats": mean and most.
                case "lightstats":
                {
                    LocalLightService.TakeWrittenStats(out float mean, out int most, out int frames);
                    return string.Format(CultureInfo.InvariantCulture, "lights mean {0:0.00}, max {1} over {2} frames, frame cull {3}",
                        mean, most, frames, LocalLightService.CullToFrame ? 1 : 0);
                }
                // "grass 0.5" draws half the grass (whole clumps go); the ladder level sets it back on its next change.
                case "grass":
                    ProjectB.Arena.ArenaDecorationRenderer.GrassShare = Float(a, 1, 1f);
                    return "ok, share " + ProjectB.Arena.ArenaDecorationRenderer.GrassShare.ToString("0.##", CultureInfo.InvariantCulture);
                case "litefx":
                    // Cheap puddles and ground effects on their own, for A/B against the full ones.
                    DevGraphicsTab.StopCalibration();
                    if (Bool(a)) Shader.EnableKeyword(GraphicsQualityService.LiteEffectsKeyword);
                    else Shader.DisableKeyword(GraphicsQualityService.LiteEffectsKeyword);
                    return "ok";
                case "bloom": g.SetBloom(Bool(a)); return g.BloomStatus ?? "no bloom";
                case "bloomquarter": g.SetBloomQuarter(Bool(a)); return g.BloomStatus ?? "no bloom";
                case "bloomiter": g.SetBloomIterations(Int(a, 1, 6)); return g.BloomStatus ?? "no bloom";
                case "bloomhq": g.SetBloomHighQuality(Bool(a)); return g.BloomStatus ?? "no bloom";
                case "volfx":
                    // volfx Vignette 0 — a post effect off (zero strength above every volume) or back; without
                    // arguments, what the volumes hold.
                    if (a.Length < 3) return g.VolumeComponentsStatus();
                    return g.SetEffectOff(a[1], !(a[2] == "1" || a[2] == "on" || a[2] == "true"));
                case "grading":
                    if (a.Length > 1) g.SetGradingMode(string.Equals(a[1], "hdr", StringComparison.OrdinalIgnoreCase));
                    return g.GradingStatus;
                case "lutsize": g.SetLutSize(Int(a, 1, 32)); return g.GradingStatus;
                case "depthfmt":
                {
                    // Depth-stencil of the camera's intermediate attachment (8 bytes a pixel by default on WebGL).
                    string f = a.Length > 1 ? a[1].ToLowerInvariant() : "default";
                    var format = f == "d24s8" ? UnityEngine.Rendering.Universal.DepthFormat.Depth_24_Stencil_8
                        : f == "d32s8" ? UnityEngine.Rendering.Universal.DepthFormat.Depth_32_Stencil_8
                        : f == "d16" ? UnityEngine.Rendering.Universal.DepthFormat.Depth_16
                        : UnityEngine.Rendering.Universal.DepthFormat.Default;
                    return g.SetDepthAttachmentFormat(format);
                }
                case "hide":
                {
                    // hide 1 Universal Render Pipeline/Particles/Unlit — the shader name is the rest of the line.
                    string[] parts = line.Trim().Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 3) return "usage: hide 0|1 <shader name>";
                    return "changed " + g.SetShaderHidden(parts[2].Trim(), Bool(a));
                }
                case "shaders": return g.VisibleShaderCounts();
                case "meshes":
                    return g.VisibleMeshCounts(a.Length > 1 && a[1] != "*" ? a[1] : string.Empty, Int(a, 2, 25));
                case "hidemesh":
                    if (a.Length < 2) return "usage: hidemesh 0|1 <name part>";
                    return "changed " + g.SetMeshHidden(a.Length > 2 ? a[2] : null, Bool(a));
                case "decorstats":
                {
                    var decor = Object.FindAnyObjectByType<ProjectB.Arena.ArenaDecorationRenderer>();
                    if (decor == null) return "no decoration renderer";
                    return string.Format(CultureInfo.InvariantCulture,
                        "chunks {0}/{1}, calls {2}, instances {3}/{4} (primary {5}, props {6}, seams {7}), enabled {8}",
                        decor.LastVisibleChunks, decor.ChunkCount, decor.LastDrawCalls, decor.LastDrawnInstances,
                        decor.TotalInstanceCount, decor.PrimaryInstanceCount, decor.PropInstanceCount,
                        decor.SeamInstanceCount, decor.enabled);
                }
                // "pickups 0" stops drawing XP crystals and coins (instanced, their renderers are off); "pickups 1" back;
                // "pickups old" draws them with their own renderers again (the path before instancing, for an A/B).
                case "pickups":
                {
                    bool old = a.Length > 1 && a[1].ToLowerInvariant() == "old";
                    PickupInstancer.DebugHidden = old || !Bool(a);
                    return PickupRenderers(old);
                }
                // "popups 0" hides the world text: event popups and reaction labels (their canvas) and the damage numbers.
                case "popups":
                    return SetPopups(Bool(a));
                // "enemies 0" stops drawing the enemies (forceRenderingOff, new spawns too): the most that cheaper enemy
                // drawing could save. Their logic, hits and colliders keep running.
                case "enemies":
                    enemiesHidden = !Bool(a);
                    return "drawn renderers changed " + SetEnemiesDrawn(!enemiesHidden);
                case "enemyshadow": return "changed " + SetEnemyShadows(Bool(a));
                case "cpu": return Cpu(a);
                default: return null;
            }
        }

        /// <summary>New spawns come in drawn: "enemies 0" hides them as they arrive (every 0.25 s of real time).</summary>
        public void Tick()
        {
            if (!enemiesHidden || Time.unscaledTime < nextEnemyHide) return;
            nextEnemyHide = Time.unscaledTime + 0.25f;
            SetEnemiesDrawn(false);
        }

        /// <summary>Every switch back as it was: graphics, pickups, world text and enemies drawn.</summary>
        public void Restore()
        {
            g.RestoreAll();
            PickupInstancer.DebugHidden = false;
            PickupRenderers(false);
            SetPopups(true);
            enemiesHidden = false;
            SetEnemiesDrawn(true);
            SetEnemyShadows(true);
        }

        /// <summary>"enemyshadow 0": no enemy casts a shadow.</summary>
        private int SetEnemyShadows(bool on)
        {
            int changed = 0;
            if (on)
            {
                foreach (KeyValuePair<Renderer, UnityEngine.Rendering.ShadowCastingMode> pair in enemyShadows)
                {
                    if (pair.Key == null) continue;
                    pair.Key.shadowCastingMode = pair.Value;
                    changed++;
                }
                enemyShadows.Clear();
                return changed;
            }
            var enemies = Object.FindObjectsByType<ProjectB.Enemies.EnemyBase>(FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
            {
                Renderer[] renderers = enemies[i].GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    if (enemyShadows.ContainsKey(renderers[r])) continue;
                    enemyShadows.Add(renderers[r], renderers[r].shadowCastingMode);
                    renderers[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    changed++;
                }
            }
            return changed;
        }

        public void Dispose()
        {
            g.RestoreAll();
            StopCpu();
        }

        public static int Int(string[] a, int index, int fallback) =>
            a.Length > index && int.TryParse(a[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        public static float Float(string[] a, int index, float fallback) =>
            a.Length > index && float.TryParse(a[index], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

        public static bool Bool(string[] a) => a.Length > 1 && (a[1] == "1" || a[1] == "on" || a[1] == "true");


        /// <summary>
        /// "cpu start [frames] [names]" records profiler markers frame by frame (Development builds), "cpu read" gives
        /// mean / p50 / max ms and calls per frame, sorted by mean; "cpu list &lt;filter&gt;" finds marker names.
        /// </summary>
        private string Cpu(string[] a)
        {
            string mode = a.Length > 1 ? a[1].ToLowerInvariant() : "read";
            var inv = CultureInfo.InvariantCulture;
            if (mode == "list")
            {
                string filter = a.Length > 2 ? a[2] : string.Empty;
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                var list = new StringBuilder();
                for (int i = 0; i < handles.Count && list.Length < 8000; i++)
                {
                    ProfilerRecorderDescription d = ProfilerRecorderHandle.GetDescription(handles[i]);
                    if (filter.Length > 0 && d.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    list.Append(d.Category.Name).Append('/').Append(d.Name).Append(';');
                }
                return list.ToString();
            }
            if (mode == "start")
            {
                StopCpu();
                int frames = Mathf.Clamp(Int(a, 2, 240), 10, 2000);
                // Commands split on spaces, so "~" stands for a space in marker names ("Voxel~Outline").
                string[] wanted = a.Length > 3 ? a[3].Replace('~', ' ').Split(',') : CpuMarkers;
                var byName = new Dictionary<string, ProfilerRecorderHandle>();
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                if (wanted.Length > 0 && wanted[0].StartsWith("@", StringComparison.Ordinal))
                {
                    // "@Render,Scripts": every marker of these categories, to find where the time goes without names.
                    var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int c = 0; c < wanted.Length; c++) categories.Add(wanted[c].TrimStart('@'));
                    var all = new List<string>();
                    var seen = new HashSet<string>();
                    for (int i = 0; i < handles.Count; i++)
                    {
                        ProfilerRecorderDescription d = ProfilerRecorderHandle.GetDescription(handles[i]);
                        if (categories.Contains(d.Category.Name) && seen.Add(d.Name)) all.Add(d.Name);
                    }
                    wanted = all.ToArray();
                }
                var wantedSet = new HashSet<string>(wanted);
                for (int i = 0; i < handles.Count; i++)
                {
                    string name = ProfilerRecorderHandle.GetDescription(handles[i]).Name;
                    if (wantedSet.Contains(name) && !byName.ContainsKey(name)) byName.Add(name, handles[i]);
                }
                var names = new List<string>();
                var recorders = new List<ProfilerRecorder>();
                var missing = new StringBuilder();
                for (int w = 0; w < wanted.Length; w++)
                {
                    if (!byName.TryGetValue(wanted[w], out ProfilerRecorderHandle handle))
                    {
                        missing.Append(wanted[w]).Append(' ');
                        continue;
                    }
                    var recorder = new ProfilerRecorder(handle, frames,
                        ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                    recorder.Start();
                    recorders.Add(recorder);
                    names.Add(wanted[w]);
                }
                cpuRecorders = recorders.ToArray();
                cpuNames = names.ToArray();
                return "recording " + names.Count + " markers, " + frames + " frames" +
                    (missing.Length > 0 ? "; not found: " + missing : string.Empty);
            }
            if (cpuRecorders == null) return "not recording: cpu start first";
            if (mode == "spike") return CpuSpikes(Int(a, 2, 3), Float(a, 3, 1f));

            var rows = new List<KeyValuePair<double, string>>();
            var samples = new List<ProfilerRecorderSample>();
            var values = new List<double>();
            for (int r = 0; r < cpuRecorders.Length; r++)
            {
                ProfilerRecorder recorder = cpuRecorders[r];
                samples.Clear();
                recorder.CopyTo(samples);
                if (samples.Count == 0) continue;
                values.Clear();
                double sum = 0.0;
                long calls = 0;
                for (int i = 0; i < samples.Count; i++)
                {
                    double ms = samples[i].Value / 1_000_000.0;
                    values.Add(ms);
                    sum += ms;
                    calls += samples[i].Count;
                }
                values.Sort();
                double mean = sum / samples.Count;
                string row = string.Format(inv, "{0}: mean {1:0.00} p50 {2:0.00} max {3:0.00} ms, {4:0.#} calls, {5} frames",
                    cpuNames[r], mean, values[values.Count / 2], values[values.Count - 1],
                    (double)calls / samples.Count, samples.Count);
                rows.Add(new KeyValuePair<double, string>(mean, row));
            }
            rows.Sort((x, y) => y.Key.CompareTo(x.Key));
            int top = Int(a, 2, 60);
            var text = new StringBuilder();
            for (int i = 0; i < rows.Count && i < top; i++)
            {
                if (rows[i].Key <= 0.0 && i > 0) break;
                text.Append(rows[i].Value).Append('\n');
            }
            return text.ToString();
        }

        /// <summary>
        /// "cpu spike [n] [min ms]": the n longest frames of the first recorded marker (Main Thread by default) and, for
        /// each, every marker that took at least min ms in that same frame. Recorders start together and keep one sample
        /// per frame, so samples line up counted from the newest; a lone 100 ms frame shows what it was spent on.
        /// </summary>
        private string CpuSpikes(int count, float minMs)
        {
            var inv = CultureInfo.InvariantCulture;
            var all = new List<ProfilerRecorderSample>[cpuRecorders.Length];
            for (int r = 0; r < cpuRecorders.Length; r++)
            {
                all[r] = new List<ProfilerRecorderSample>();
                cpuRecorders[r].CopyTo(all[r]);
            }
            List<ProfilerRecorderSample> lead = all[0];
            if (lead.Count == 0) return "no frames yet";
            var order = new List<int>(lead.Count);
            for (int i = 0; i < lead.Count; i++) order.Add(i);
            order.Sort((x, y) => lead[y].Value.CompareTo(lead[x].Value));
            var text = new StringBuilder();
            text.AppendFormat(inv, "{0} frames; {1} p50 {2:0.0} ms\n", lead.Count, cpuNames[0],
                lead[order[order.Count / 2]].Value / 1_000_000.0);
            for (int k = 0; k < count && k < order.Count; k++)
            {
                int index = order[k];
                int fromEnd = lead.Count - 1 - index;
                text.AppendFormat(inv, "#{0} frame -{1}: {2:0.0} ms |", k + 1, fromEnd, lead[index].Value / 1_000_000.0);
                var parts = new List<KeyValuePair<double, string>>();
                for (int r = 1; r < all.Length; r++)
                {
                    int at = all[r].Count - 1 - fromEnd;
                    if (at < 0) continue;
                    double ms = all[r][at].Value / 1_000_000.0;
                    if (ms >= minMs) parts.Add(new KeyValuePair<double, string>(ms, cpuNames[r]));
                }
                parts.Sort((x, y) => y.Key.CompareTo(x.Key));
                for (int p = 0; p < parts.Count; p++) text.AppendFormat(inv, " {0} {1:0.0};", parts[p].Value, parts[p].Key);
                text.Append('\n');
            }
            return text.ToString();
        }

        /// <summary>The material the arena floor draws with and its relief keywords, next to the quality level.</summary>
        private static string FloorInfo()
        {
            var sb = new StringBuilder(200);
            MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material m = renderers[i].sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != "ProjectB/ArenaGround") continue;
                sb.Append(renderers[i].name).Append(": ").Append(m.name).Append(" [")
                    .Append(string.Join(",", m.shaderKeywords)).Append("] queue ").Append(m.renderQueue).Append("; ");
            }
            GraphicsQualityService q = GraphicsQualityService.Current;
            if (q != null)
                sb.Append("service level ").Append(q.Level).Append(' ').Append(q.CurrentState.Floor)
                    .Append(q.FloorBakeReady ? " (bake ready); " : "; ");
            sb.Append(FloorBake(null));
            return sb.Length > 0 ? sb.ToString() : "no floor";
        }

        /// <summary>The floor bake's size, state and work so far; "rebake" bakes the whole window again.</summary>
        private static string FloorBake(string[] a)
        {
            GroundSurfaceBakeDriver driver = GroundSurfaceBakeDriver.Active;
            GroundSurfaceBake bake = driver != null ? driver.Bake : null;
            if (bake == null) return driver != null ? "no bake (level does not bake)" : "no bake driver";
            string mode = a != null && a.Length > 1 ? a[1] : string.Empty;
            if (mode == "rebake") bake.Invalidate();
            Rect view = driver.LastView;
            GroundSurfaceBake next = driver.NextBake;
            return string.Format(CultureInfo.InvariantCulture,
                "bake {0}x{1} mips {2} texel {3:0.000} m ({4:0.0}/m, wanted {14:0.000}) window {5:0.0}x{6:0.0} m, " +
                "view {7:0.0}x{8:0.0} m, {9:0.0} MB, ready {10}, full bakes {11}, texels {12}, rebuilds {15}{16}; {13}",
                bake.Width, bake.Height, bake.MipCount, bake.TexelMetres, 1f / bake.TexelMetres,
                bake.Width * bake.TexelMetres, bake.Height * bake.TexelMetres, view.width, view.height,
                bake.BytesUsed / (1024f * 1024f), bake.Ready, bake.FullBakes, bake.TexelsBaked,
                driver.TrackTimeReport(mode == "reset"), driver.WantedTexel, driver.Rebuilds,
                next != null ? string.Format(CultureInfo.InvariantCulture, ", next {0}x{1} texel {2:0.000} m",
                    next.Width, next.Height, next.TexelMetres) : string.Empty);
        }

        public static string Quality(string[] a)
        {
            GraphicsQualityService q = GraphicsQualityService.Current;
            if (q == null) return "no graphics quality service";
            string mode = a.Length > 1 ? a[1].ToLowerInvariant() : "status";
            if (mode == "level")
            {
                q.AutoCalibrate = false;
                q.SetLevel(Int(a, 2, q.Level), a.Length > 3 && a[3] == "persist");
            }
            else if (mode == "auto")
            {
                q.AutoCalibrate = a.Length > 2 && (a[2] == "1" || a[2] == "on" || a[2] == "true");
            }
            GraphicsLevelState s = q.CurrentState;
            return string.Format(CultureInfo.InvariantCulture,
                "level {0}/{1} ({2}, dpr {3:0.##} of loader {4:0.##}, scale {5:0.##}, lights {6}, lite fx {7}, " +
                "physics {18:0} Hz, shadows {19}, grass {20:0.##}), auto {8}, " +
                "last {9} (frames {10:0.0} ms, CPU {11:0.0} ms, refresh {12:0.0} ms), hold {13} at {14:0.0} ms, " +
                "start level {15}, scene {16:0} s, run {17}",
                q.Level, q.LevelCount - 1, s.Floor, s.PixelRatio, q.LoaderPixelRatio, s.RenderScale, s.LightCap,
                s.LiteEffects ? 1 : 0, q.AutoCalibrate, q.LastVerdict, q.LastFrameMs, q.LastCpuMs,
                q.RefreshMs, q.HoldLevel, q.HoldMs, q.StartLevel, q.SceneSeconds, q.InRun ? 1 : 0,
                GraphicsQualityService.PhysicsRate, s.Shadows ? 1 : 0, s.GrassShare);
        }

        private void StopCpu()
        {
            if (cpuRecorders == null) return;
            for (int i = 0; i < cpuRecorders.Length; i++) cpuRecorders[i].Dispose();
            cpuRecorders = null;
            cpuNames = null;
        }

        private string SetPopups(bool on)
        {
            var vfx = Object.FindAnyObjectByType<VfxFeedbackManager>();
            Transform popups = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
            if (popups != null) popups.gameObject.SetActive(on);
            DamageNumberSettings numbers = DamageNumberSettings.Current;
            if (!on && !popupsHidden)
            {
                popupsMode = numbers.Mode;
                numbers.SetMode(DamageNumberMode.Off, persist: false);
            }
            else if (on && popupsHidden)
            {
                numbers.SetMode(popupsMode, persist: false);
            }
            popupsHidden = !on;
            return string.Format(CultureInfo.InvariantCulture, "popup canvas {0}, damage numbers {1}",
                popups != null ? (on ? "on" : "off") : "missing", numbers.Mode);
        }

        private static int SetEnemiesDrawn(bool drawn)
        {
            int changed = 0;
            var enemies = Object.FindObjectsByType<ProjectB.Enemies.EnemyBase>(FindObjectsSortMode.None);
            for (int i = 0; i < enemies.Length; i++)
            {
                Renderer[] renderers = enemies[i].GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    if (renderers[r].forceRenderingOff == drawn)
                    {
                        renderers[r].forceRenderingOff = !drawn;
                        changed++;
                    }
                }
            }
            return changed;
        }

        /// <summary>Turns the renderers of the active XP crystals and coins on (the path before instancing) or off.</summary>
        private static string PickupRenderers(bool on)
        {
            int xp = 0, coins = 0;
            var xpManager = Object.FindAnyObjectByType<XpManager>();
            if (xpManager != null)
                foreach (XpCrystal crystal in xpManager.ActiveCrystals)
                    if (crystal != null && SetRenderers(crystal.gameObject, on)) xp++;
            var coinManager = Object.FindAnyObjectByType<CoinManager>();
            if (coinManager != null)
                foreach (CoinPickup coin in coinManager.ActiveCoins)
                    if (coin != null && SetRenderers(coin.gameObject, on)) coins++;
            return string.Format(CultureInfo.InvariantCulture, "xp {0}, coins {1}, own renderers {2}, instanced {3}",
                xp, coins, on ? "on" : "off", PickupInstancer.DebugHidden ? "hidden" : "drawn");
        }

        private static bool SetRenderers(GameObject go, bool on)
        {
            MeshRenderer[] renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = on;
            return renderers.Length > 0;
        }
    }
}
#endif
