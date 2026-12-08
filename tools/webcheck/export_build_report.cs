// Exports the asset list of the last player build for tools/webcheck/build_size.js.
// Run inside the Editor, after a build:
//     unity command eval --file tools/webcheck/export_build_report.cs --timeout 120
// (or the MCP eval tool with file = tools/webcheck/export_build_report.cs).
// Writes <build output>/buildreport_packed.json: every packed asset with its file, offset, size, type and source path.
// Not compiled by Unity (outside Assets): it is a Roslyn script for the eval command.

var objs = UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget("Library/LastBuild.buildreport");
var report = objs.OfType<UnityEditor.Build.Reporting.BuildReport>().FirstOrDefault();
if (report == null) return "No Library/LastBuild.buildreport: make a player build first.";

var sb = new System.Text.StringBuilder("[\n");
var first = true;
foreach (var file in report.packedAssets)
{
    foreach (var a in file.contents)
    {
        if (!first) sb.Append(",\n");
        first = false;
        var path = (a.sourceAssetPath ?? "").Replace("\\", "/").Replace("\"", "'");
        sb.Append("{\"f\":\"").Append(file.shortPath).Append("\",\"o\":").Append(a.offset)
          .Append(",\"s\":").Append(a.packedSize)
          .Append(",\"t\":\"").Append(a.type != null ? a.type.Name : "?")
          .Append("\",\"p\":\"").Append(path).Append("\"}");
    }
}
sb.Append("\n]\n");

var outDir = report.summary.outputPath;
if (!System.IO.Directory.Exists(outDir)) outDir = System.IO.Path.GetDirectoryName(outDir);
var outPath = System.IO.Path.Combine(outDir, "buildreport_packed.json");
System.IO.File.WriteAllText(outPath, sb.ToString());

var largest = report.packedAssets.SelectMany(p => p.contents)
    .GroupBy(c => c.type != null ? c.type.Name : "?")
    .Select(g => (Type: g.Key, Size: g.Sum(c => (long)c.packedSize)))
    .OrderByDescending(x => x.Size).Take(6)
    .Select(x => x.Type + " " + x.Size / 1024 + " KiB");
return "Build " + report.summary.outputPath + " (" + report.summary.buildEndedAt + ", " + report.summary.totalSize / 1024 + " KiB on disk)\n"
    + "Wrote " + outPath + "\nLargest types before compression: " + string.Join(", ", largest);
