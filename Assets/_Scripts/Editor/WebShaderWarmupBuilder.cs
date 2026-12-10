using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using ProjectB.Visuals;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Writes the Web shader warmup list (<see cref="ShaderWarmupConfig.variants"/>) from variants recorded on a device.
    /// The source of truth is a text file in the repository, <c>tools/webcheck/shader_variants_web.txt</c>: one variant per
    /// line, <c>shader | pass | keywords</c>, sorted.
    /// <para>Recording: a Development build with <see cref="ShaderWarmupConfig.logCompilesInDevelopmentBuilds"/> prints
    /// one "Uploaded shader variant to the GPU driver" line per GPU program it creates; the lines printed after the HTML
    /// loader is gone (tools/webcheck/shader_warmup_log.py saves them) go into the list through <see cref="ImportLog"/>.
    /// Variants compiled before the loader hides are not listed: they cost the same in Boot as in the start scene's first
    /// frames. <see cref="Rebuild"/> checks every line against the project (shader, pass, each keyword) and writes the
    /// config; stale lines are reported, never silently dropped.</para>
    /// </summary>
    public static class WebShaderWarmupBuilder
    {
        public const string LIST_PATH = "tools/webcheck/shader_variants_web.txt";
        public const string CONFIG_PATH = "Assets/Resources/" + ShaderWarmupConfig.RESOURCE_PATH + ".asset";

        // "Uploaded shader variant to the GPU driver: ProjectB/VoxelLit (instance 0x166), pass: ForwardLit, stage: all,
        //  keywords FOG_LINEAR _MAIN_LIGHT_SHADOWS, time: 1.3e+02 ms"
        private static readonly Regex LogLine = new Regex(
            @"GPU driver: (?<shader>.+?)(?: \(instance 0x[0-9A-Fa-f]+\))?, pass: (?<pass>.+?), stage: (?<stage>\w+), " +
            @"keywords (?<kw>.*?), time: (?<ms>[0-9.eE+-]+) ms",
            RegexOptions.Compiled);

        private static readonly Regex UnnamedPass = new Regex(@"^<Unnamed Pass (?<index>\d+)>$", RegexOptions.Compiled);

        private const string NoKeywords = "<no keywords>";

        /// <summary>Shaders only development builds draw (IMGUI of the DEV menu): never part of the list.</summary>
        private static readonly string[] IgnoredShaderPrefixes = { "Hidden/Internal-GUI" };

        /// <summary>
        /// Global keywords the quality ladder flips at run time
        /// (<see cref="ProjectB.Data.Platform.GraphicsQualityConfig"/> levels). A list recorded on one device holds only
        /// the state that device ran at, yet every new player starts at level 0 (full effects) and a weak device steps
        /// down to the lite ones during calibration. So each recorded variant of a shader that declares one of these
        /// keywords is also warmed with that keyword flipped: measured 10.12.2026, a desktop at the top level linked the
        /// full GroundFX program (altar ring) mid-run for 140–155 ms because the list, recorded on the tablet, held only
        /// its PROJECTB_FX_LITE variants.
        /// </summary>
        public static readonly string[] QualityLadderKeywords = { GraphicsQualityService.LiteEffectsKeyword };

        /// <summary>One recorded variant: shader name, pass name and sorted keywords.</summary>
        public readonly struct Entry : IEquatable<Entry>
        {
            public readonly string Shader;
            public readonly string Pass;
            public readonly string[] Keywords;

            public Entry(string shader, string pass, string[] keywords)
            {
                Shader = shader.Trim();
                Pass = pass.Trim();
                var sorted = new List<string>();
                foreach (string k in keywords)
                {
                    string t = k.Trim();
                    if (t.Length > 0 && !sorted.Contains(t)) sorted.Add(t);
                }
                sorted.Sort(StringComparer.Ordinal);
                Keywords = sorted.ToArray();
            }

            public string ToLine() => Shader + " | " + Pass + " | " + string.Join(" ", Keywords);

            public bool Equals(Entry other) => ToLine() == other.ToLine();
            public override bool Equals(object obj) => obj is Entry e && Equals(e);
            public override int GetHashCode() => ToLine().GetHashCode();
        }

        [MenuItem("ProjectB/Rendering/Rebuild Web Shader Warmup")]
        public static void RebuildMenu()
        {
            Report report = Rebuild();
            Debug.Log("[WebShaderWarmupBuilder] " + report);
        }

        [MenuItem("ProjectB/Rendering/Import Web Shader Log…")]
        public static void ImportLogMenu()
        {
            string path = EditorUtility.OpenFilePanel("Console log with shader uploads", "Builds/webcheck", "txt,log,json");
            if (string.IsNullOrEmpty(path)) return;
            int added = ImportLog(File.ReadAllText(path));
            Debug.Log($"[WebShaderWarmupBuilder] {added} new variants added to {LIST_PATH}. Rebuild to update the collection.");
        }

        /// <summary>Parses "Uploaded shader variant" lines out of any text and merges them into the list file.</summary>
        public static int ImportLog(string logText)
        {
            var entries = new SortedSet<string>(ReadList(), StringComparer.Ordinal);
            int before = entries.Count;
            foreach (Entry e in ParseLog(logText)) entries.Add(e.ToLine());
            WriteList(entries);
            return entries.Count - before;
        }

        public static List<Entry> ParseLog(string logText)
        {
            var result = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in LogLine.Matches(logText ?? string.Empty))
            {
                string shader = m.Groups["shader"].Value;
                if (IsIgnored(shader)) continue;
                string kw = m.Groups["kw"].Value.Trim();
                string[] keywords = kw == NoKeywords || kw.Length == 0 ? Array.Empty<string>() : kw.Split(' ');
                var e = new Entry(shader, m.Groups["pass"].Value, keywords);
                if (seen.Add(e.ToLine())) result.Add(e);
            }
            return result;
        }

        private static bool IsIgnored(string shader)
        {
            foreach (string prefix in IgnoredShaderPrefixes)
            {
                if (shader.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public static List<string> ReadList()
        {
            var lines = new List<string>();
            if (!File.Exists(LIST_PATH)) return lines;
            foreach (string raw in File.ReadAllLines(LIST_PATH))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                lines.Add(line);
            }
            return lines;
        }

        private static void WriteList(IEnumerable<string> lines)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Shader variants the Web build compiles, recorded on a device (WebShaderWarmupBuilder, Docs/workflow.md).");
            sb.AppendLine("# shader | pass | keywords - one per line, sorted. Rebuild: ProjectB/Rendering/Rebuild Web Shader Warmup.");
            foreach (string line in lines) sb.AppendLine(line);
            File.WriteAllText(LIST_PATH, sb.ToString());
        }

        public static Entry ParseListLine(string line)
        {
            string[] parts = line.Split('|');
            string kw = parts.Length > 2 ? parts[2].Trim() : string.Empty;
            return new Entry(parts[0], parts.Length > 1 ? parts[1] : string.Empty,
                kw.Length == 0 ? Array.Empty<string>() : kw.Split(' '));
        }

        /// <summary>What a rebuild did, for the log and the tests.</summary>
        public sealed class Report
        {
            public int Lines;
            public int Added;
            /// <summary>Variants added with a <see cref="QualityLadderKeywords"/> keyword flipped (not in the list).</summary>
            public int Twins;
            public readonly List<string> MissingShaders = new List<string>();
            public readonly List<string> MissingPasses = new List<string>();
            public readonly List<string> InvalidVariants = new List<string>();

            public override string ToString() =>
                $"{CONFIG_PATH}: {Added} of {Lines} variants + {Twins} quality-ladder twins" +
                (MissingShaders.Count > 0 ? "; shaders not found: " + string.Join(", ", MissingShaders) : string.Empty) +
                (MissingPasses.Count > 0 ? "; passes not found: " + string.Join(", ", MissingPasses) : string.Empty) +
                (InvalidVariants.Count > 0 ? "; keywords the shader no longer declares: " + string.Join(", ", InvalidVariants) : string.Empty);
        }

        /// <summary>Writes the config's variant list from the list file.</summary>
        public static Report Rebuild()
        {
            var report = new Report();
            ShaderWarmupVariant[] variants = BuildVariants(ReadList(), report);
            var config = AssetDatabase.LoadAssetAtPath<ShaderWarmupConfig>(CONFIG_PATH);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<ShaderWarmupConfig>();
                AssetDatabase.CreateAsset(config, CONFIG_PATH);
            }
            config.variants = variants;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            return report;
        }

        /// <summary>
        /// Every list line that still resolves, in list order, then the <see cref="QualityLadderKeywords"/> twins the list
        /// lacks; the rest is described in the report.
        /// </summary>
        public static ShaderWarmupVariant[] BuildVariants(IEnumerable<string> lines, Report report)
        {
            var result = new List<ShaderWarmupVariant>();
            var recorded = new List<Entry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string line in lines)
            {
                report.Lines++;
                Entry entry = ParseListLine(line);
                Shader shader = Shader.Find(entry.Shader);
                if (shader == null)
                {
                    AddOnce(report.MissingShaders, entry.Shader);
                    continue;
                }
                if (!HasPass(shader, entry.Pass))
                {
                    AddOnce(report.MissingPasses, entry.Shader + "/" + entry.Pass);
                    continue;
                }
                if (!KeywordsDeclared(shader, entry.Keywords))
                {
                    AddOnce(report.InvalidVariants, entry.ToLine());
                    continue;
                }
                result.Add(new ShaderWarmupVariant { shader = shader, pass = entry.Pass, keywords = entry.Keywords });
                recorded.Add(entry);
                seen.Add(entry.ToLine());
                report.Added++;
            }

            foreach (Entry entry in recorded)
            {
                Shader shader = Shader.Find(entry.Shader);
                foreach (string keyword in QualityLadderKeywords)
                {
                    if (!shader.keywordSpace.FindKeyword(keyword).isValid) continue;
                    Entry twin = WithKeywordFlipped(entry, keyword);
                    if (!seen.Add(twin.ToLine())) continue;
                    result.Add(new ShaderWarmupVariant { shader = shader, pass = twin.Pass, keywords = twin.Keywords });
                    report.Twins++;
                }
            }
            return result.ToArray();
        }

        private static Entry WithKeywordFlipped(Entry entry, string keyword)
        {
            var keywords = new List<string>(entry.Keywords);
            if (!keywords.Remove(keyword)) keywords.Add(keyword);
            return new Entry(entry.Shader, entry.Pass, keywords.ToArray());
        }

        private static bool KeywordsDeclared(Shader shader, string[] keywords)
        {
            foreach (string keyword in keywords)
            {
                if (!shader.keywordSpace.FindKeyword(keyword).isValid) return false;
            }
            return true;
        }

        /// <summary>The named pass (or "&lt;Unnamed Pass N&gt;") exists; an unnamed index refers to the first subshader.</summary>
        public static bool HasPass(Shader shader, string passName)
        {
            ShaderData data = ShaderUtil.GetShaderData(shader);
            Match unnamed = UnnamedPass.Match(passName);
            for (int s = 0; s < data.SubshaderCount; s++)
            {
                ShaderData.Subshader sub = data.GetSubshader(s);
                for (int p = 0; p < sub.PassCount; p++)
                {
                    string name = sub.GetPass(p).Name;
                    if (name == passName) return true;
                    if (unnamed.Success && p == int.Parse(unnamed.Groups["index"].Value) && string.IsNullOrEmpty(name)) return true;
                }
                if (unnamed.Success) break;
            }
            return false;
        }

        private static void AddOnce(List<string> list, string item)
        {
            if (!list.Contains(item)) list.Add(item);
        }
    }
}
