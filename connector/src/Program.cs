using Boreal.Connector;
using Curiosity.Library;
using Microsoft.Extensions.Logging;

// Usage:
//   Boreal.Connector <export folder> [--mode full|data|delta] [--dry-run] [--report <file>]
//     data   load <export>/data only (the export as delivered)
//     delta  apply <export>/delta on top of a workspace loaded with "data"
//     full   data + delta in one run (default)
//   --dry-run  read and check the export, print the data-quality report, write nothing
//   Boreal.Connector --snapshot <file>   dump all cases with their edges (to compare two workspaces)

if (args.Length == 2 && args[0] == "--snapshot")
{
    var t = Environment.GetEnvironmentVariable("CURIOSITY_API_TOKEN");
    using var g = Graph.Connect(Environment.GetEnvironmentVariable("CURIOSITY_URL") ?? "http://localhost:8080/", t, "Boreal Snapshot");
    var lines = await Snapshot.TakeAsync(g);
    File.WriteAllLines(args[1], lines);
    Console.WriteLine($"{lines.Count} cases written to {args[1]}");
    return 0;
}

var positional = args.Where(a => !a.StartsWith("--")).ToList();
string Option(string name, string fallback) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
var exportFolder = positional.FirstOrDefault(p => p != Option("--mode", "") && p != Option("--report", ""));
var mode = Option("--mode", "full");
var dryRun = args.Contains("--dry-run");
var reportPath = Option("--report", "");

if (exportFolder is null || !Directory.Exists(Path.Combine(exportFolder, "data")) || mode is not ("full" or "data" or "delta"))
{
    Console.Error.WriteLine("Usage: Boreal.Connector <export folder containing data/ and delta/> [--mode full|data|delta] [--dry-run] [--report <file>]");
    return 2;
}

using var loggerFactory = LoggerFactory.Create(l => l.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; }));
var logger = loggerFactory.CreateLogger("Boreal.Connector");

var state = ExportLoader.Load(exportFolder, applyDelta: mode != "data");
logger.LogInformation("Export read ({Mode}): {Cases} cases ({Stubs} stubs), {Withdrawn} withdrawn, {Parts} parts, {Turbines} turbines",
    mode, state.Cases.Count, state.Cases.Values.Count(c => c.IsStub), state.Withdrawn.Count, state.Parts.Count, state.Turbines.Count);
Console.WriteLine("Data quality:");
foreach (var line in state.Quality.Lines()) Console.WriteLine(line);
if (reportPath.Length > 0)
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
    File.WriteAllText(reportPath, state.Quality.ToJson());
}
if (dryRun) return 0;

var token = Environment.GetEnvironmentVariable("CURIOSITY_API_TOKEN");
var server = Environment.GetEnvironmentVariable("CURIOSITY_URL") ?? "http://localhost:8080/";
if (string.IsNullOrWhiteSpace(token)) { Console.Error.WriteLine("Set CURIOSITY_API_TOKEN (a Library token)."); return 2; }

using var graph = Graph.Connect(server, token, "Boreal Connector").WithLoggingFactory(loggerFactory);
var writer = new GraphWriter(graph, logger);
await GraphWriter.CreateSchemasAsync(graph);
var existing = await writer.ExistingCaseIdsAsync();
logger.LogInformation("Workspace has {Count} cases before this run", existing.Count);

if (mode == "delta")
{
    // Recompute the state without the delta and write every case whose result changed. This includes cases the
    // delta does not name: boilerplate detection and part statistics are corpus-wide.
    var before = ExportLoader.Load(exportFolder, applyDelta: false);
    var changed = GraphWriter.ChangedCases(before, state);
    logger.LogInformation("Delta: {Changed} cases changed ({Named} named by the delta), {Withdrawn} withdrawn", changed.Count, state.TouchedByDelta.Count, state.Withdrawn.Count);
    await writer.WriteCasesAsync(state, changed, removeStaleEdges: true);
}
else
{
    writer.WriteReference(state);
    await graph.CommitPendingAsync();
    // Only cases already in the workspace can have stale edges; skip the per-case check on a fresh load.
    await writer.WriteCasesAsync(state, state.Cases.Values.Where(c => !existing.Contains(c.Id)), removeStaleEdges: false);
    await writer.WriteCasesAsync(state, state.Cases.Values.Where(c => existing.Contains(c.Id)), removeStaleEdges: true);
}
await writer.DeleteCasesAsync(state.Withdrawn);

var after = await writer.ExistingCaseIdsAsync();
logger.LogInformation("Done. Workspace has {Count} cases", after.Count);
return 0;
