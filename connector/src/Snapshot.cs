using Curiosity.Library;
using static Boreal.Connector.Schema;

namespace Boreal.Connector;

/// <summary>
/// Dumps every case in the workspace with its properties and edges (by target key), one sorted line each.
/// Two workspaces hold the same cases exactly when their snapshots are equal: used to check that
/// "data, then delta" ends in the same graph as a full load.
/// </summary>
public static class Snapshot
{
    private static readonly (string Type, string KeyField)[] Targets =
    [
        (nameof(Nodes.Part), nameof(Nodes.Part.Number)), (nameof(Nodes.FaultCode), nameof(Nodes.FaultCode.Code)),
        (nameof(Nodes.Bulletin), nameof(Nodes.Bulletin.Id)), (nameof(Nodes.Section), nameof(Nodes.Section.Code)),
        (nameof(Nodes.Turbine), nameof(Nodes.Turbine.Serial)), (nameof(Nodes.Message), nameof(Nodes.Message.Id)),
    ];

    private static readonly string[] CaseFields =
    [
        nameof(Nodes.Case.Id), nameof(Nodes.Case.Title), nameof(Nodes.Case.Status), nameof(Nodes.Case.Priority), nameof(Nodes.Case.Source),
        nameof(Nodes.Case.FiledSection), nameof(Nodes.Case.InferredSection), nameof(Nodes.Case.FaultCodes), nameof(Nodes.Case.Closed),
        nameof(Nodes.Case.SimilarityText),
    ];

    public static async Task<List<string>> TakeAsync(Graph graph)
    {
        var keyOf = new Dictionary<string, string>();
        foreach (var (type, field) in Targets)
        {
            var r = await graph.QueryAsync(q => q.StartAt(type).Emit("N", [field]));
            foreach (var n in r.GetEmitted("N")) keyOf[n.UID] = $"{type}:{n.GetField<string>(field)}";
        }
        var caseEdges = CaseEdges.Select(e => e.Edge).ToHashSet();
        var cases = await graph.QueryAsync(q => q.StartAt(nameof(Nodes.Case)).EmitWithEdges("N", CaseFields));
        var lines = new List<string>();
        foreach (var c in cases.GetEmitted("N"))
        {
            var props = string.Join(" | ", CaseFields.Select(f => c.GetField<string>(f)));
            var edges = (c.Edges ?? []).Where(e => caseEdges.Contains(e.EdgeType))
                .Select(e => $"{e.EdgeType}>{(keyOf.TryGetValue(e.To.UID, out var k) ? k : "?" + e.To.UID)}").Order();
            lines.Add(props + " || " + string.Join(" ", edges));
        }
        lines.Sort(StringComparer.Ordinal);
        return lines;
    }
}
