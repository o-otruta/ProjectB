#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using ProjectB.Core.Telemetry;

namespace ProjectB.Core.Benchmark
{
    /// <summary>Frame / density stats of one measure window (one scene in one orientation pass).</summary>
    public struct VisualBenchmarkWindowStats
    {
        public int Frames;
        public float FrameMsP50;
        public float FrameMsP95;
        public float FrameMsMax;
        public float MainThreadMsP50;
        public float MainThreadMsP95;
        public float AliveAvg;
        public int AliveMax;
        public float DamageNumbersAvg;
        public int DamageNumbersMax;
        public float DrawCallsAvg;
        public float InstancedDrawCallsAvg;
        /// <summary>Calls sent to the GPU: draws merged into a batch are not counted (−1 when unavailable).</summary>
        public float SubmittedDrawCallsAvg;
        public float SetPassAvg;
        public float TrianglesAvg;
        public float ShadowCastersAvg;
        public float GcBytesPerFrameAvg;
    }

    /// <summary>One captured frame: variant, counters at the shot and screen rects of hero and boss.</summary>
    public struct VisualBenchmarkCapture
    {
        public string Pass;
        public string Variant;
        public VisualBenchmarkScene Scene;
        public float Fov;
        public int ScreenWidth;
        public int ScreenHeight;
        public int Alive;
        public int DamageNumbers;
        public bool HasHero;
        public Rect HeroRect;
        public bool HasBoss;
        public Rect BossRect;
        public bool BossOnScreen;
        public string FilePath;
    }

    /// <summary>Collects benchmark results and writes report.md, windows.csv and captures.csv.</summary>
    public sealed class VisualBenchmarkReport
    {
        /// <summary>Smallest CrazyGames iframe height (907×510 at DPR 1) used to rescale on-screen sizes (AUDIT 8.4).</summary>
        public const float SMALL_IFRAME_HEIGHT = 510f;

        private struct WindowEntry
        {
            public string Pass;
            public VisualBenchmarkScene Scene;
            public VisualBenchmarkWindowStats Stats;
            public string Case;
        }

        private readonly List<WindowEntry> windows = new List<WindowEntry>();
        private readonly List<VisualBenchmarkCapture> captures = new List<VisualBenchmarkCapture>();
        private VisualBenchmarkSettings settings;
        private DateTime startedUtc;

        public IReadOnlyList<VisualBenchmarkCapture> Captures => captures;

        public void Begin(VisualBenchmarkSettings benchmarkSettings, List<VisualBenchmarkPass> passes)
        {
            settings = benchmarkSettings;
            startedUtc = DateTime.UtcNow;
            windows.Clear();
            captures.Clear();
        }

        public void AddWindow(VisualBenchmarkPass pass, VisualBenchmarkScene scene, VisualBenchmarkWindowStats stats, string caseName = null)
        {
            windows.Add(new WindowEntry { Pass = pass.Label, Scene = scene, Stats = stats, Case = caseName });
        }

        public void AddCapture(VisualBenchmarkCapture capture)
        {
            captures.Add(capture);
        }

        public static float NearestRank(float[] sorted, float percentile)
        {
            if (sorted == null || sorted.Length == 0) return 0f;
            int rank = Mathf.CeilToInt(Mathf.Clamp01(percentile) * sorted.Length) - 1;
            return sorted[Mathf.Clamp(rank, 0, sorted.Length - 1)];
        }

        /// <summary>
        /// Screen-space rect (pixels, bottom-left origin) of the mesh renderers under the unit's visual root.
        /// Prefers a child named "Visuals" (project convention), then a "*Visual" child, then the whole hierarchy.
        /// </summary>
        public static bool TryGetScreenRect(Camera cam, Transform unit, out Rect rect)
        {
            rect = default;
            if (cam == null || unit == null) return false;

            Transform root = FindVisualRoot(unit);
            var renderers = root.GetComponentsInChildren<Renderer>(false);
            bool hasBounds = false;
            Bounds bounds = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            if (!hasBounds) return false;

            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            for (int c = 0; c < 8; c++)
            {
                var corner = new Vector3((c & 1) == 0 ? min.x : max.x, (c & 2) == 0 ? min.y : max.y, (c & 4) == 0 ? min.z : max.z);
                Vector3 sp = cam.WorldToScreenPoint(corner);
                if (sp.z <= 0f) return false;
                xMin = Mathf.Min(xMin, sp.x);
                xMax = Mathf.Max(xMax, sp.x);
                yMin = Mathf.Min(yMin, sp.y);
                yMax = Mathf.Max(yMax, sp.y);
            }
            rect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            return true;
        }

        private static Transform FindVisualRoot(Transform unit)
        {
            Transform named = FindChildRecursive(unit, t => string.Equals(t.name, "Visuals", StringComparison.OrdinalIgnoreCase));
            if (named != null) return named;
            Transform suffixed = FindChildRecursive(unit, t => t.name.EndsWith("Visual", StringComparison.OrdinalIgnoreCase)
                                                             || t.name.EndsWith("Visual(Clone)", StringComparison.OrdinalIgnoreCase));
            return suffixed != null ? suffixed : unit;
        }

        private static Transform FindChildRecursive(Transform parent, Func<Transform, bool> match)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (match(child)) return child;
            }
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindChildRecursive(parent.GetChild(i), match);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Writes report.md, windows.csv and captures.csv; returns the report path.</summary>
        public string Write(string outputDirectory, string telemetryDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            File.WriteAllText(Path.Combine(outputDirectory, "windows.csv"), BuildWindowsCsv(), CsvUtility.Utf8NoBom);
            File.WriteAllText(Path.Combine(outputDirectory, "captures.csv"), BuildCapturesCsv(outputDirectory), CsvUtility.Utf8NoBom);
            string reportPath = Path.Combine(outputDirectory, "report.md");
            File.WriteAllText(reportPath, BuildMarkdown(outputDirectory, telemetryDirectory), CsvUtility.Utf8NoBom);
            return reportPath;
        }

        public string BuildMarkdown(string outputDirectory, string telemetryDirectory)
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(8192);
            sb.AppendLine($"# Visual Benchmark — {settings?.Label}");
            sb.AppendLine();
            sb.AppendLine($"- **Started (UTC):** {startedUtc.ToString("yyyy-MM-dd HH:mm:ss", ci)}");
            sb.AppendLine($"- **Unity:** {Application.unityVersion}, {(Application.isEditor ? "Editor" : "Player")}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}");
            if (settings != null)
            {
                sb.AppendLine($"- **Seed:** {settings.Seed}, hero `{settings.HeroId}`, meta `{(settings.MetaProfile != null ? settings.MetaProfile.ResolvedProfileId : "Fresh")}`, staged moment {settings.StagedMinute:0.#} min");
                sb.AppendLine($"- **Quality level:** {(settings.UseWebQualityLevel ? "Web, as shipped" : "the Editor's own (ability passes on Web)")}");
                if (settings.CaptureAbilities) sb.AppendLine("- **Abilities:** Web quality, Day, Compact, isolated runs; one window per level.");
                sb.AppendLine($"- **Windows:** settle {settings.SettleSeconds.ToString("F1", ci)} s (natural {settings.NaturalSettleSeconds.ToString("F1", ci)} s), measure {settings.MeasureSeconds.ToString("F1", ci)} s at a fixed 1/60 s step, frames uncapped");
            }
            if (!string.IsNullOrEmpty(telemetryDirectory)) sb.AppendLine($"- **Bot telemetry:** `{telemetryDirectory}`");
            sb.AppendLine();
            sb.AppendLine("Frame time = real time between frames with uncapped frame rate (vSync off), so it is the full per-frame cost " +
                          "including Editor overhead: compare runs on the same machine, not with device targets. " +
                          "Frames with a LevelUp modal or a capture are excluded.");
            sb.AppendLine();
            sb.AppendLine("Draw calls count every drawn object, including the ones merged into an instanced batch (in brackets: " +
                          "instanced). Submitted = calls actually sent to the GPU, merged draws excluded: compare this one for " +
                          "render cost, because each visible pickup or enemy adds to the first number while its batch stays one call.");
            sb.AppendLine();

            sb.AppendLine("## Frame cost and density per scene");
            sb.AppendLine();
            sb.AppendLine("| Pass | Scene | Frames | Frame p50 / p95 / max (ms) | Main thread p50 / p95 (ms) | Alive avg / max | Damage numbers avg / max | Draw calls (instanced) | Submitted | SetPass | Triangles (k) | Shadow casters | GC B/frame |");
            sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            for (int i = 0; i < windows.Count; i++)
            {
                WindowEntry w = windows[i];
                VisualBenchmarkWindowStats s = w.Stats;
                sb.AppendLine(
                    $"| {w.Pass} | {w.Case ?? SceneTitle(w.Scene)} | {s.Frames} | " +
                    $"{F(s.FrameMsP50)} / {F(s.FrameMsP95)} / {F(s.FrameMsMax)} | " +
                    $"{OptF(s.MainThreadMsP50)} / {OptF(s.MainThreadMsP95)} | " +
                    $"{s.AliveAvg.ToString("F0", ci)} / {s.AliveMax} | " +
                    $"{s.DamageNumbersAvg.ToString("F0", ci)} / {s.DamageNumbersMax} | " +
                    $"{OptF0(s.DrawCallsAvg)} ({OptF0(s.InstancedDrawCallsAvg)}) | {OptF0(s.SubmittedDrawCallsAvg)} | {OptF0(s.SetPassAvg)} | " +
                    $"{(s.TrianglesAvg >= 0f ? (s.TrianglesAvg / 1000f).ToString("F0", ci) : "n/a")} | " +
                    $"{OptF0(s.ShadowCastersAvg)} | {OptF0(s.GcBytesPerFrameAvg)} |");
            }
            sb.AppendLine();

            sb.AppendLine("## Captures");
            sb.AppendLine();
            sb.AppendLine("Hero / boss height = screen-space height of the mesh renderers' bounds (pixels at the capture resolution). " +
                          "\"@907×510\" rescales a landscape height to the smallest CrazyGames iframe (target: boss silhouette >= 150 px). " +
                          "Area ratio = boss rect area / hero rect area (target >= 3×).");
            sb.AppendLine();
            sb.AppendLine("| Variant | Scene | FOV (v) | Alive | Damage numbers | Hero height (px) | Boss height (px) | Boss @907×510 (px) | Boss / hero area | File |");
            sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---|");
            for (int i = 0; i < captures.Count; i++)
            {
                VisualBenchmarkCapture c = captures[i];
                string heroH = c.HasHero ? c.HeroRect.height.ToString("F0", ci) : "-";
                string bossH = c.HasBoss ? c.BossRect.height.ToString("F0", ci) + (c.BossOnScreen ? string.Empty : " (off-screen)") : "-";
                string bossSmall = c.HasBoss && c.ScreenWidth > c.ScreenHeight
                    ? (c.BossRect.height * SMALL_IFRAME_HEIGHT / Mathf.Max(1, c.ScreenHeight)).ToString("F0", ci)
                    : "-";
                string ratio = c.HasBoss && c.HasHero && c.HeroRect.width * c.HeroRect.height > 1f
                    ? (c.BossRect.width * c.BossRect.height / (c.HeroRect.width * c.HeroRect.height)).ToString("F2", ci) + "×"
                    : "-";
                sb.AppendLine(
                    $"| {c.Variant} | {SceneTitle(c.Scene)} | {c.Fov.ToString("F1", ci)}° | {c.Alive} | {c.DamageNumbers} | " +
                    $"{heroH} | {bossH} | {bossSmall} | {ratio} | {RelativeLink(outputDirectory, c.FilePath)} |");
            }
            sb.AppendLine();
            return sb.ToString();
        }

        private string BuildWindowsCsv()
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("pass,scene,frames,frame_ms_p50,frame_ms_p95,frame_ms_max,main_thread_ms_p50,main_thread_ms_p95,alive_avg,alive_max,damage_numbers_avg,damage_numbers_max,draw_calls_avg,instanced_draw_calls_avg,submitted_draw_calls_avg,setpass_avg,triangles_avg,shadow_casters_avg,gc_bytes_per_frame_avg");
            for (int i = 0; i < windows.Count; i++)
            {
                WindowEntry w = windows[i];
                VisualBenchmarkWindowStats s = w.Stats;
                sb.Append(w.Pass).Append(',').Append(w.Case ?? w.Scene.ToString()).Append(',').Append(s.Frames).Append(',')
                    .Append(F(s.FrameMsP50)).Append(',').Append(F(s.FrameMsP95)).Append(',').Append(F(s.FrameMsMax)).Append(',')
                    .Append(F(s.MainThreadMsP50)).Append(',').Append(F(s.MainThreadMsP95)).Append(',')
                    .Append(F(s.AliveAvg)).Append(',').Append(s.AliveMax).Append(',')
                    .Append(F(s.DamageNumbersAvg)).Append(',').Append(s.DamageNumbersMax).Append(',')
                    .Append(F(s.DrawCallsAvg)).Append(',').Append(F(s.InstancedDrawCallsAvg)).Append(',')
                    .Append(F(s.SubmittedDrawCallsAvg)).Append(',').Append(F(s.SetPassAvg)).Append(',')
                    .Append(F(s.TrianglesAvg)).Append(',').Append(F(s.ShadowCastersAvg)).Append(',')
                    .Append(F(s.GcBytesPerFrameAvg)).AppendLine();
            }
            return sb.ToString();
        }

        private string BuildCapturesCsv(string outputDirectory)
        {
            var sb = new StringBuilder(2048);
            sb.AppendLine("variant,scene,fov,screen_w,screen_h,alive,damage_numbers,hero_w,hero_h,boss_w,boss_h,boss_on_screen,file");
            for (int i = 0; i < captures.Count; i++)
            {
                VisualBenchmarkCapture c = captures[i];
                sb.Append(c.Variant).Append(',').Append(c.Scene).Append(',').Append(F(c.Fov)).Append(',')
                    .Append(c.ScreenWidth).Append(',').Append(c.ScreenHeight).Append(',')
                    .Append(c.Alive).Append(',').Append(c.DamageNumbers).Append(',')
                    .Append(c.HasHero ? F(c.HeroRect.width) : string.Empty).Append(',')
                    .Append(c.HasHero ? F(c.HeroRect.height) : string.Empty).Append(',')
                    .Append(c.HasBoss ? F(c.BossRect.width) : string.Empty).Append(',')
                    .Append(c.HasBoss ? F(c.BossRect.height) : string.Empty).Append(',')
                    .Append(c.HasBoss ? (c.BossOnScreen ? "1" : "0") : string.Empty).Append(',')
                    .Append(RelativePath(outputDirectory, c.FilePath)).AppendLine();
            }
            return sb.ToString();
        }

        public static string SceneTitle(VisualBenchmarkScene scene)
        {
            switch (scene)
            {
                case VisualBenchmarkScene.NaturalW34: return "Natural W34";
                case VisualBenchmarkScene.Horde: return "Horde W34";
                case VisualBenchmarkScene.Boss: return "Boss";
                case VisualBenchmarkScene.Reactions: return "Reactions Lv 20";
                case VisualBenchmarkScene.Barrels: return "Barrels";
                case VisualBenchmarkScene.Surfaces: return "Puddle shapes and fronts";
                case VisualBenchmarkScene.HitFlash: return "Hit flash styles";
                case VisualBenchmarkScene.NumberColours: return "Damage number colour styles";
                case VisualBenchmarkScene.Frozen: return "Frozen look";
                case VisualBenchmarkScene.EnemyAttacks: return "Enemy attack motion";
                default: return scene.ToString();
            }
        }

        private static string RelativeLink(string root, string path)
        {
            string rel = RelativePath(root, path);
            return string.IsNullOrEmpty(rel) ? "-" : $"[{Path.GetFileName(rel)}]({rel})";
        }

        private static string RelativePath(string root, string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            if (string.IsNullOrEmpty(root)) return path.Replace('\\', '/');
            string fullRoot = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string fullPath = Path.GetFullPath(path);
            string rel = fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) ? fullPath.Substring(fullRoot.Length) : fullPath;
            return rel.Replace('\\', '/');
        }

        private static string F(float v) => v.ToString("F2", CultureInfo.InvariantCulture);
        private static string OptF(float v) => v >= 0f ? F(v) : "n/a";
        private static string OptF0(float v) => v >= 0f ? v.ToString("F0", CultureInfo.InvariantCulture) : "n/a";
    }
}
#endif
