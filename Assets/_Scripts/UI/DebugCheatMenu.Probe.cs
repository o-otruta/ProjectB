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
            "status | stage <wave> <ids,csv> <level> | wave <n> | waves frozen|live | ring <count> <rMin> <rMax> | " +
            "topup <target> <rMin> <rMax> | clear | grant <id> <level> | god 0|1 | autopause 0|1 | resume | pick | " +
            "freeze 0|1 | ult | hero | " +
            "dpr <x> | scale <x> | floor full|grooves|norelief|flat | floorlast 0|1 | floorkw <KEYWORD> 0|1 | " +
            "shadows 0|1 | shadowres <n> | " +
            "shadowdist <m> | decor 0|1 | post 0|1 | post3d 0|1 | hdr 0|1 | outline 0|1 | silhouette 0|1 | lights <n> | " +
            "bloom 0|1 | bloomquarter 0|1 | bloomiter <n> | bloomhq 0|1 | hide 0|1 <shader name> | shaders | " +
            "meshes [shader] [top] | hidemesh 0|1 <name part> | decorstats | pickups 0|1|old | popups 0|1 | enemies 0|1 | " +
            "hud 0|1 [all] | bot 0|1 | " +
            "litefx 0|1 | gfx | gfx level <n> [persist] | gfx auto 0|1 | floorinfo | floorbake [rebake|reset] | " +
            "cpu start [frames] [markers,csv | @categories,csv] | cpu read [top] | cpu spike [n] [min ms] | cpu list <filter> | restore";

        // Main-thread split for "cpu start" without a list: the whole frame, player-loop phases, the project's markers.
        private static readonly string[] ProbeCpuMarkers =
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

        private MoveInputService probeMoveInput;
        private int probeTopUpTarget;
        private float probeTopUpMin;
        private float probeTopUpMax;
        private float probeNextTopUp;
        private int probeMixCursor;
        private bool probeEnemiesHidden;
        private float probeNextEnemyHide;
        private bool probePopupsHidden;
        private DamageNumberMode probePopupsMode;
        private bool probeKeepsRunning;
#if !UNITY_EDITOR
        private bool probeOriginalRunInBackground;
#endif
        private ProfilerRecorder[] probeCpuRecorders;
        private string[] probeCpuNames;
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
            // New spawns come in drawn: "enemies 0" hides them as they arrive (every 0.25 s of real time).
            if (probeEnemiesHidden && Time.unscaledTime >= probeNextEnemyHide)
            {
                probeNextEnemyHide = Time.unscaledTime + 0.25f;
                SetProbeEnemiesDrawn(false);
            }
            if (probeTopUpTarget <= 0 || waveManager == null || Time.time < probeNextTopUp) return;
            probeNextTopUp = Time.time + 0.5f;
            int missing = probeTopUpTarget - waveManager.EnemiesAlive;
            if (missing > 0) SpawnProbeRing(Mathf.Min(missing, 40), probeTopUpMin, probeTopUpMax);
        }

        private string RunProbeCommand(string line)
        {
            string[] a = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0) return ProbeHelp;
            GraphicsDebugToggles g = graphicsToggles;
            switch (a[0].ToLowerInvariant())
            {
                case "help": return ProbeHelp;
                case "status": return ProbeStatus();

                case "stage":
                {
                    int wave = ProbeInt(a, 1, 20);
                    string[] ids = a.Length > 2 ? a[2].Split(',') : Array.Empty<string>();
                    int level = ProbeInt(a, 3, 5);
                    StageProbeBuild(ids, level);
                    waveManager?.JumpToWave(wave);
                    return ProbeStatus();
                }
                case "wave": waveManager?.JumpToWave(ProbeInt(a, 1, 1)); return "ok";
                case "waves": waveManager?.SetWavesFrozen(a.Length > 1 && a[1] == "frozen"); return "ok";
                case "ring": return "spawned " + SpawnProbeRing(ProbeInt(a, 1, 60), ProbeFloat(a, 2, 8f), ProbeFloat(a, 3, 14f));
                case "topup":
                    probeTopUpTarget = ProbeInt(a, 1, 0);
                    probeTopUpMin = ProbeFloat(a, 2, 9f);
                    probeTopUpMax = ProbeFloat(a, 3, 15f);
                    probeNextTopUp = 0f;
                    return "ok";
                case "clear": ClearAllMobs(); return "ok";
                case "grant": return Granter.GrantUpTo(a.Length > 1 ? a[1] : string.Empty, ProbeInt(a, 2, 1)) ? "ok" : "not granted";
                case "god": heroHealth?.SetGodMode(ProbeBool(a)); return "ok";
                // Some phones blur the page whenever a debugger detaches: "autopause 0" keeps a measured run going.
                case "autopause": SetProbeKeepRunning(!ProbeBool(a)); return "ok";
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
                    bool on = ProbeBool(a);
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

                case "dpr": g.SetPixelRatio(ProbeFloat(a, 1, 0f)); return "ok";
                case "scale": DevGraphicsTab.StopCalibration(); g.SetRenderScale(ProbeFloat(a, 1, 1f)); return "ok";
                case "gfx": return ProbeGraphicsQuality(a);
                case "floorinfo": return ProbeFloorInfo();
                case "floorbake": return ProbeFloorBake(a);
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
                case "floorlast": g.SetFloorLast(ProbeBool(a)); return "ok";
                case "floorkw":
                    if (a.Length < 3) return "usage: floorkw <KEYWORD> 0|1";
                    g.SetFloorKeyword(a[1], a[2] == "1" || a[2] == "on" || a[2] == "true");
                    return "ok";
                case "shadows": g.SetShadows(ProbeBool(a)); return "ok";
                case "shadowres": g.SetShadowResolution(ProbeInt(a, 1, 1024)); return "ok";
                case "shadowdist": g.SetShadowDistance(ProbeFloat(a, 1, 56f)); return "ok";
                case "decor": g.SetDecor(ProbeBool(a)); return "ok";
                case "post": g.SetPost(ProbeBool(a)); return "ok";
                case "post3d":
                    // Post-processing at the 3D resolution (only while the render scale is below 1).
                    PostAtSceneResolution.Enabled = ProbeBool(a);
                    return $"ok, queued in {PostAtSceneResolution.QueuedFrames} frames so far";
                case "hdr": g.SetHdr(ProbeBool(a)); return "ok";
                case "outline": g.SetOutline(ProbeBool(a)); return "ok";
                case "silhouette": g.SetSilhouette(ProbeBool(a)); return "ok";
                case "lights": g.SetLightCap(ProbeInt(a, 1, LocalLightService.MaxLights)); return "ok";
                case "litefx":
                    // Cheap puddles and ground effects on their own, for A/B against the full ones.
                    DevGraphicsTab.StopCalibration();
                    if (ProbeBool(a)) Shader.EnableKeyword(GraphicsQualityService.LiteEffectsKeyword);
                    else Shader.DisableKeyword(GraphicsQualityService.LiteEffectsKeyword);
                    return "ok";
                case "bloom": g.SetBloom(ProbeBool(a)); return g.BloomStatus ?? "no bloom";
                case "bloomquarter": g.SetBloomQuarter(ProbeBool(a)); return g.BloomStatus ?? "no bloom";
                case "bloomiter": g.SetBloomIterations(ProbeInt(a, 1, 6)); return g.BloomStatus ?? "no bloom";
                case "bloomhq": g.SetBloomHighQuality(ProbeBool(a)); return g.BloomStatus ?? "no bloom";
                case "hide":
                {
                    // hide 1 Universal Render Pipeline/Particles/Unlit — the shader name is the rest of the line.
                    string[] parts = line.Trim().Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 3) return "usage: hide 0|1 <shader name>";
                    return "changed " + g.SetShaderHidden(parts[2].Trim(), ProbeBool(a));
                }
                case "shaders": return g.VisibleShaderCounts();
                case "meshes":
                    return g.VisibleMeshCounts(a.Length > 1 && a[1] != "*" ? a[1] : string.Empty, ProbeInt(a, 2, 25));
                case "hidemesh":
                    if (a.Length < 2) return "usage: hidemesh 0|1 <name part>";
                    return "changed " + g.SetMeshHidden(a.Length > 2 ? a[2] : null, ProbeBool(a));
                case "decorstats":
                {
                    var decor = FindAnyObjectByType<ProjectB.Arena.ArenaDecorationRenderer>();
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
                    PickupInstancer.DebugHidden = old || !ProbeBool(a);
                    return ProbePickupRenderers(old);
                }
                // "popups 0" hides the world text: event popups and reaction labels (their canvas) and the damage numbers.
                case "popups":
                    return SetProbePopups(ProbeBool(a));
                // "enemies 0" stops drawing the enemies (forceRenderingOff, new spawns too): the most that cheaper enemy
                // drawing could save. Their logic, hits and colliders keep running.
                case "enemies":
                    probeEnemiesHidden = !ProbeBool(a);
                    return "drawn renderers changed " + SetProbeEnemiesDrawn(!probeEnemiesHidden);
                // "hud 0" keeps the root canvas with the DEV button, and that canvas is the HUD itself: it hides only the
                // other overlays (popups, joystick). "hud 0 all" hides the HUD too (the probe needs no button).
                case "hud":
                    g.SetHud(ProbeBool(a), a.Length > 2 && a[2] == "all" ? null : GetComponentInParent<Canvas>());
                    return "ok";
                case "bot": return ProbeBot(ProbeBool(a));
                case "cpu": return ProbeCpu(a);
                case "restore":
                    probeTopUpTarget = 0;
                    SetProbeKeepRunning(false);
                    ProbeBot(false);
                    g.RestoreAll();
                    PickupInstancer.DebugHidden = false;
                    ProbePickupRenderers(false);
                    SetProbePopups(true);
                    probeEnemiesHidden = false;
                    SetProbeEnemiesDrawn(true);
                    return "ok";
                default: return "unknown command; " + ProbeHelp;
            }
        }

        /// <summary>
        /// "cpu start [frames] [names]" records profiler markers frame by frame (Development builds), "cpu read" gives
        /// mean / p50 / max ms and calls per frame, sorted by mean; "cpu list &lt;filter&gt;" finds marker names.
        /// </summary>
        private string ProbeCpu(string[] a)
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
                StopProbeCpu();
                int frames = Mathf.Clamp(ProbeInt(a, 2, 240), 10, 2000);
                // Commands split on spaces, so "~" stands for a space in marker names ("Voxel~Outline").
                string[] wanted = a.Length > 3 ? a[3].Replace('~', ' ').Split(',') : ProbeCpuMarkers;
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
                probeCpuRecorders = recorders.ToArray();
                probeCpuNames = names.ToArray();
                return "recording " + names.Count + " markers, " + frames + " frames" +
                    (missing.Length > 0 ? "; not found: " + missing : string.Empty);
            }
            if (probeCpuRecorders == null) return "not recording: cpu start first";
            if (mode == "spike") return ProbeCpuSpikes(ProbeInt(a, 2, 3), ProbeFloat(a, 3, 1f));

            var rows = new List<KeyValuePair<double, string>>();
            var samples = new List<ProfilerRecorderSample>();
            var values = new List<double>();
            for (int r = 0; r < probeCpuRecorders.Length; r++)
            {
                ProfilerRecorder recorder = probeCpuRecorders[r];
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
                    probeCpuNames[r], mean, values[values.Count / 2], values[values.Count - 1],
                    (double)calls / samples.Count, samples.Count);
                rows.Add(new KeyValuePair<double, string>(mean, row));
            }
            rows.Sort((x, y) => y.Key.CompareTo(x.Key));
            int top = ProbeInt(a, 2, 60);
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
        private string ProbeCpuSpikes(int count, float minMs)
        {
            var inv = CultureInfo.InvariantCulture;
            var all = new List<ProfilerRecorderSample>[probeCpuRecorders.Length];
            for (int r = 0; r < probeCpuRecorders.Length; r++)
            {
                all[r] = new List<ProfilerRecorderSample>();
                probeCpuRecorders[r].CopyTo(all[r]);
            }
            List<ProfilerRecorderSample> lead = all[0];
            if (lead.Count == 0) return "no frames yet";
            var order = new List<int>(lead.Count);
            for (int i = 0; i < lead.Count; i++) order.Add(i);
            order.Sort((x, y) => lead[y].Value.CompareTo(lead[x].Value));
            var text = new StringBuilder();
            text.AppendFormat(inv, "{0} frames; {1} p50 {2:0.0} ms\n", lead.Count, probeCpuNames[0],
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
                    if (ms >= minMs) parts.Add(new KeyValuePair<double, string>(ms, probeCpuNames[r]));
                }
                parts.Sort((x, y) => y.Key.CompareTo(x.Key));
                for (int p = 0; p < parts.Count; p++) text.AppendFormat(inv, " {0} {1:0.0};", parts[p].Value, parts[p].Key);
                text.Append('\n');
            }
            return text.ToString();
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
                c.Resolve(typeof(ProjectB.Enemies.WaveManager)) as ProjectB.Enemies.WaveManager,
                c.Resolve(typeof(ProjectB.Arena.ArenaGenerator)) as ProjectB.Arena.ArenaGenerator,
                c.Resolve(typeof(ProjectB.Combat.EnemyProjectilePool)) as ProjectB.Combat.EnemyProjectilePool,
                c.Resolve(typeof(CardSelectionUI)) as CardSelectionUI,
                c.Resolve(typeof(ProjectB.Core.Events.GameEventBus)) as ProjectB.Core.Events.GameEventBus,
                4242);
            return "ok";
        }

        /// <summary>The material the arena floor draws with and its relief keywords, next to the quality level.</summary>
        private static string ProbeFloorInfo()
        {
            var sb = new StringBuilder(200);
            MeshRenderer[] renderers = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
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
            sb.Append(ProbeFloorBake(null));
            return sb.Length > 0 ? sb.ToString() : "no floor";
        }

        /// <summary>The floor bake's size, state and work so far; "rebake" bakes the whole window again.</summary>
        private static string ProbeFloorBake(string[] a)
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

        private static string ProbeGraphicsQuality(string[] a)
        {
            GraphicsQualityService q = GraphicsQualityService.Current;
            if (q == null) return "no graphics quality service";
            string mode = a.Length > 1 ? a[1].ToLowerInvariant() : "status";
            if (mode == "level")
            {
                q.AutoCalibrate = false;
                q.SetLevel(ProbeInt(a, 2, q.Level), a.Length > 3 && a[3] == "persist");
            }
            else if (mode == "auto")
            {
                q.AutoCalibrate = a.Length > 2 && (a[2] == "1" || a[2] == "on" || a[2] == "true");
            }
            GraphicsLevelState s = q.CurrentState;
            return string.Format(CultureInfo.InvariantCulture,
                "level {0}/{1} ({2}, dpr {3:0.##} of loader {4:0.##}, scale {5:0.##}, lights {6}, lite fx {7}, " +
                "physics {18:0} Hz, shadows {19}), auto {8}, " +
                "last {9} (frames {10:0.0} ms, CPU {11:0.0} ms, refresh {12:0.0} ms), hold {13} at {14:0.0} ms, " +
                "start level {15}, scene {16:0} s, run {17}",
                q.Level, q.LevelCount - 1, s.Floor, s.PixelRatio, q.LoaderPixelRatio, s.RenderScale, s.LightCap,
                s.LiteEffects ? 1 : 0, q.AutoCalibrate, q.LastVerdict, q.LastFrameMs, q.LastCpuMs,
                q.RefreshMs, q.HoldLevel, q.HoldMs, q.StartLevel, q.SceneSeconds, q.InRun ? 1 : 0,
                GraphicsQualityService.PhysicsRate, s.Shadows ? 1 : 0);
        }

        private void StopProbeCpu()
        {
            if (probeCpuRecorders == null) return;
            for (int i = 0; i < probeCpuRecorders.Length; i++) probeCpuRecorders[i].Dispose();
            probeCpuRecorders = null;
            probeCpuNames = null;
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

        /// <summary>Regular enemies of the current wave's schedule, spawned around the hero at rMin..rMax.</summary>
        private int SpawnProbeRing(int count, float rMin, float rMax)
        {
            WaveConfig config = waveManager != null ? waveManager.Config : null;
            if (config == null || config.enemySchedule == null || config.enemySchedule.Count == 0) return 0;
            int wave = waveManager.CurrentWave;
            int spawned = 0;
            for (int i = 0, tries = 0; i < count && tries < count * 4; tries++)
            {
                EnemyWaveEntry entry = config.enemySchedule[probeMixCursor++ % config.enemySchedule.Count];
                if (entry == null || entry.enemy == null || entry.minWave > wave || entry.enemy is BossData) continue;
                i++;
                if (waveManager.DebugSpawnEnemyNearHero(entry.enemy, UnityEngine.Random.Range(rMin, rMax)) != null) spawned++;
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
            sb.Append("{\"wave\":").Append(waveManager != null ? waveManager.CurrentWave : 0);
            sb.Append(",\"wavesFrozen\":").Append(waveManager != null && waveManager.IsWaveFrozen ? "true" : "false");
            sb.Append(",\"alive\":").Append(waveManager != null ? waveManager.EnemiesAlive : 0);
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

        private static int ProbeInt(string[] a, int index, int fallback) =>
            a.Length > index && int.TryParse(a[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        private static float ProbeFloat(string[] a, int index, float fallback) =>
            a.Length > index && float.TryParse(a[index], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

        private static bool ProbeBool(string[] a) => a.Length > 1 && (a[1] == "1" || a[1] == "on" || a[1] == "true");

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

        private string SetProbePopups(bool on)
        {
            var vfx = FindAnyObjectByType<VfxFeedbackManager>();
            Transform popups = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
            if (popups != null) popups.gameObject.SetActive(on);
            DamageNumberSettings numbers = DamageNumberSettings.Current;
            if (!on && !probePopupsHidden)
            {
                probePopupsMode = numbers.Mode;
                numbers.SetMode(DamageNumberMode.Off, persist: false);
            }
            else if (on && probePopupsHidden)
            {
                numbers.SetMode(probePopupsMode, persist: false);
            }
            probePopupsHidden = !on;
            return string.Format(CultureInfo.InvariantCulture, "popup canvas {0}, damage numbers {1}",
                popups != null ? (on ? "on" : "off") : "missing", numbers.Mode);
        }

        private static int SetProbeEnemiesDrawn(bool drawn)
        {
            int changed = 0;
            var enemies = FindObjectsByType<ProjectB.Enemies.EnemyBase>(FindObjectsSortMode.None);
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
        private static string ProbePickupRenderers(bool on)
        {
            int xp = 0, coins = 0;
            var xpManager = FindAnyObjectByType<XpManager>();
            if (xpManager != null)
                foreach (XpCrystal crystal in xpManager.ActiveCrystals)
                    if (crystal != null && SetProbeRenderers(crystal.gameObject, on)) xp++;
            var coinManager = FindAnyObjectByType<CoinManager>();
            if (coinManager != null)
                foreach (CoinPickup coin in coinManager.ActiveCoins)
                    if (coin != null && SetProbeRenderers(coin.gameObject, on)) coins++;
            return string.Format(CultureInfo.InvariantCulture, "xp {0}, coins {1}, own renderers {2}, instanced {3}",
                xp, coins, on ? "on" : "off", PickupInstancer.DebugHidden ? "hidden" : "drawn");
        }

        private static bool SetProbeRenderers(GameObject go, bool on)
        {
            MeshRenderer[] renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = on;
            return renderers.Length > 0;
        }
    }
}
#endif
