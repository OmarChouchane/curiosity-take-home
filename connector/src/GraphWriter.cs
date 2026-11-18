using Curiosity.Library;
using Microsoft.Extensions.Logging;
using static Boreal.Connector.Schema;

namespace Boreal.Connector;

/// <summary>
/// Writes an <see cref="ExportState"/> to the workspace. Every node has a natural key and every link is unique,
/// so a second run updates in place and never duplicates. When a case already exists, its connector-owned edges
/// that the new state no longer has are removed, so an update (delta) ends in the same graph as a full load.
/// </summary>
public sealed class GraphWriter(Graph graph, ILogger logger)
{
    private static readonly Dictionary<string, string> KeyField = new()
    {
        [nameof(Nodes.Part)] = nameof(Nodes.Part.Number),
        [nameof(Nodes.FaultCode)] = nameof(Nodes.FaultCode.Code),
        [nameof(Nodes.Bulletin)] = nameof(Nodes.Bulletin.Id),
        [nameof(Nodes.Section)] = nameof(Nodes.Section.Code),
        [nameof(Nodes.Turbine)] = nameof(Nodes.Turbine.Serial),
        [nameof(Nodes.Message)] = nameof(Nodes.Message.Id),
    };

    public static async Task CreateSchemasAsync(Graph graph)
    {
        await graph.CreateNodeSchemaAsync<Nodes.Case>();
        await graph.CreateNodeSchemaAsync<Nodes.Message>();
        await graph.CreateNodeSchemaAsync<Nodes.Turbine>();
        await graph.CreateNodeSchemaAsync<Nodes.Model>();
        await graph.CreateNodeSchemaAsync<Nodes.Site>();
        await graph.CreateNodeSchemaAsync<Nodes.Operator>();
        await graph.CreateNodeSchemaAsync<Nodes.Chapter>();
        await graph.CreateNodeSchemaAsync<Nodes.Section>();
        await graph.CreateNodeSchemaAsync<Nodes.Part>();
        await graph.CreateNodeSchemaAsync<Nodes.FaultCode>();
        await graph.CreateNodeSchemaAsync<Nodes.Bulletin>();
        await graph.CreateEdgeSchemaAsync(typeof(Edges));
    }

    private void Link(Node from, string toType, string toKey, string edge, string reverse) =>
        graph.Link(from, Node.FromKey(toType, toKey), edge, reverse, unique: true, ignoreMissingNodes: true);

    public void WriteReference(ExportState s)
    {
        foreach (var m in s.Models)
            graph.AddOrUpdate(new Nodes.Model { Name = m.Name, Family = m.Family ?? "", RatedKw = m.RatedKw ?? 0, RotorM = m.RotorM ?? 0 });

        foreach (var sec in s.Sections)
        {
            graph.AddOrUpdate(new Nodes.Chapter { Code = sec.Chapter, Name = sec.ChapterName ?? "" });
            var n = graph.AddOrUpdate(new Nodes.Section { Code = sec.Code, Name = sec.Name ?? "" });
            Link(n, nameof(Nodes.Chapter), sec.Chapter, Edges.InChapter, Edges.ChapterOf);
        }

        foreach (var site in s.Sites)
        {
            var n = graph.AddOrUpdate(new Nodes.Site { Name = site.Name, Country = site.Country ?? "" });
            if (site.Operator is not null)
            {
                graph.AddOrUpdate(new Nodes.Operator { Name = site.Operator });
                Link(n, nameof(Nodes.Operator), site.Operator, Edges.OperatedBy, Edges.Operates);
            }
        }

        foreach (var t in s.Turbines)
        {
            var n = graph.AddOrUpdate(new Nodes.Turbine { Serial = t.Serial, Commissioned = t.Commissioned ?? default });
            if (t.Model is not null) Link(n, nameof(Nodes.Model), t.Model, Edges.OfModel, Edges.ModelOf);
            if (t.Site is not null) Link(n, nameof(Nodes.Site), t.Site, Edges.AtSite, Edges.SiteOf);
            if (t.Operator is not null)
            {
                graph.AddOrUpdate(new Nodes.Operator { Name = t.Operator });
                Link(n, nameof(Nodes.Operator), t.Operator, Edges.OperatedBy, Edges.Operates);
            }
        }

        foreach (var p in s.Parts)
        {
            var n = graph.AddOrUpdate(new Nodes.Part { Number = p.Number, Description = p.Description, Manufacturer = p.Manufacturer ?? "" });
            graph.AddAlias(n, Mosaik.Core.Language.Any, p.Number.Replace("-", ""), ignoreCase: true);
            graph.AddAlias(n, Mosaik.Core.Language.Any, p.Number.Replace("-", " "), ignoreCase: true);
            if (p.Section is not null) Link(n, nameof(Nodes.Section), p.Section, Edges.InSection, Edges.SectionOf);
            foreach (var m in p.Models) Link(n, nameof(Nodes.Model), m, Edges.AppliesToModel, Edges.ModelHasPart);
        }

        foreach (var c in s.FaultCodes)
        {
            var n = graph.AddOrUpdate(new Nodes.FaultCode { Code = c.Code, Description = c.Description ?? "" });
            if (c.Section is not null) Link(n, nameof(Nodes.Section), c.Section, Edges.InSection, Edges.SectionOf);
        }

        foreach (var b in s.Bulletins)
        {
            var n = graph.AddOrUpdate(new Nodes.Bulletin { Id = b.Id, Title = b.Title ?? "", Issued = b.Issued ?? default });
            if (b.Section is not null) Link(n, nameof(Nodes.Section), b.Section, Edges.InSection, Edges.SectionOf);
            foreach (var m in b.Models) Link(n, nameof(Nodes.Model), m, Edges.AffectsModel, Edges.ModelAffectedBy);
            foreach (var p in b.PartsReplaced) Link(n, nameof(Nodes.Part), p, Edges.BulletinReplaces, Edges.ReplacedByBulletin);
            foreach (var p in b.PartsIntroduced) Link(n, nameof(Nodes.Part), p, Edges.BulletinIntroduces, Edges.IntroducedByBulletin);
            // New part supersedes each part the bulletin replaces. Not merged into one key: one bulletin can replace
            // two different parts (drive-end and non-drive-end bearing) with one new part.
            foreach (var newPart in b.PartsIntroduced)
            foreach (var oldPart in b.PartsReplaced)
                graph.Link(Node.FromKey(nameof(Nodes.Part), newPart), Node.FromKey(nameof(Nodes.Part), oldPart), Edges.Supersedes, Edges.SupersededBy, unique: true, ignoreMissingNodes: true);
        }
    }

    /// <summary>Desired connector-owned edges of one case, as (edge, reverse, target type, target key).</summary>
    public static List<(string Edge, string Reverse, string Type, string Key)> CaseLinks(CaseState c, ISet<string> knownTurbines)
    {
        var links = new List<(string, string, string, string)>();
        void Add(string e, string r, string t, string? k) { if (!string.IsNullOrEmpty(k)) links.Add((e, r, t, k)); }
        foreach (var p in c.PartsOfKind(PartMentionKind.Diagnosed)) Add(Edges.DiagnosedPart, Edges.DiagnosedIn, nameof(Nodes.Part), p);
        foreach (var p in c.PartsOfKind(PartMentionKind.Listed)) Add(Edges.ListedPart, Edges.ListedIn, nameof(Nodes.Part), p);
        foreach (var p in c.PartsOfKind(PartMentionKind.Incidental)) Add(Edges.IncidentalPart, Edges.IncidentalIn, nameof(Nodes.Part), p);
        foreach (var p in c.StructuredParts)
            if (p.Role == "replaced") Add(Edges.ReplacedPart, Edges.ReplacedIn, nameof(Nodes.Part), p.PartNumber);
            else Add(Edges.ReportedPart, Edges.ReportedIn, nameof(Nodes.Part), p.PartNumber);
        Add(Edges.PrimaryFaultCode, Edges.PrimaryCodeOf, nameof(Nodes.FaultCode), c.PrimaryFaultCode);
        foreach (var code in c.FaultCodes) Add(Edges.HasFaultCode, Edges.FaultCodeOf, nameof(Nodes.FaultCode), code);
        foreach (var b in c.Bulletins) Add(Edges.RefersToBulletin, Edges.BulletinOf, nameof(Nodes.Bulletin), b);
        Add(Edges.FiledUnder, Edges.FiledCase, nameof(Nodes.Section), c.FiledSection);
        Add(Edges.InferredSection, Edges.InferredCase, nameof(Nodes.Section), c.InferredSection);
        if (c.Turbine is not null && knownTurbines.Contains(c.Turbine)) Add(Edges.ForTurbine, Edges.TurbineCase, nameof(Nodes.Turbine), c.Turbine);
        foreach (var m in c.Messages) Add(Edges.HasMessage, Edges.MessageOf, nameof(Nodes.Message), m.Id);
        return links;
    }

    /// <summary>The case node exactly as written. The delta check compares this, so a new property is compared too.</summary>
    public static Nodes.Case ToNode(CaseState c) => new()
    {
        Id = c.Id, Title = c.Title, Status = c.Status ?? "", Priority = c.Priority ?? "", Source = c.Source, IsStub = c.IsStub,
        FiledSection = c.FiledSection ?? "", InferredSection = c.InferredSection ?? "", FaultCodes = string.Join(", ", c.FaultCodes),
        Closed = c.Closed?.ToString("yyyy-MM-dd") ?? "", SimilarityText = c.SimilarityText, Opened = c.Opened ?? default,
    };

    /// <summary>Everything the connector writes for one case: the node and its links, as one comparable string.</summary>
    public static string Signature(CaseState c, ISet<string> knownTurbines) =>
        System.Text.Json.JsonSerializer.Serialize(ToNode(c)) + "\n" +
        string.Join("\n", CaseLinks(c, knownTurbines).Select(l => $"{l.Edge}>{l.Key}").Order(StringComparer.Ordinal));

    /// <summary>
    /// Cases the delta must write: new cases and cases whose node or links differ from the state without the delta.
    /// Not only the cases the delta names: boilerplate detection and part statistics are corpus-wide.
    /// Withdrawn cases are not here; they are deleted separately.
    /// </summary>
    public static List<CaseState> ChangedCases(ExportState before, ExportState after)
    {
        var knownTurbines = after.Turbines.Select(t => t.Serial).ToHashSet();
        return after.Cases.Values
            .Where(c => !before.Cases.TryGetValue(c.Id, out var b) || Signature(b, knownTurbines) != Signature(c, knownTurbines))
            .OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
    }

    public async Task WriteCasesAsync(ExportState s, IEnumerable<CaseState> cases, bool removeStaleEdges)
    {
        var knownTurbines = s.Turbines.Select(t => t.Serial).ToHashSet();
        int n = 0;
        foreach (var c in cases)
        {
            var node = graph.AddOrUpdate(ToNode(c));
            foreach (var m in c.Messages)
                graph.AddOrUpdate(new Nodes.Message { Id = m.Id, Author = m.Author, Body = m.Body, Sent = m.Sent ?? default });

            var desired = CaseLinks(c, knownTurbines);
            if (removeStaleEdges) await RemoveStaleEdgesAsync(node, desired);
            foreach (var (edge, reverse, type, key) in desired) Link(node, type, key, edge, reverse);

            if (++n % 200 == 0) { await graph.CommitPendingAsync(); logger.LogInformation("Cases written: {Count}", n); }
        }
        await graph.CommitPendingAsync();
        logger.LogInformation("Cases written: {Count}", n);
    }

    private async Task RemoveStaleEdgesAsync(Node caseNode, List<(string Edge, string Reverse, string Type, string Key)> desired)
    {
        foreach (var (edge, reverse, type) in CaseEdges)
        {
            var keep = desired.Where(d => d.Edge == edge).Select(d => d.Key).ToHashSet();
            var keyField = KeyField[type];
            var current = await graph.QueryAsync(q => q.StartAt(caseNode).Out(type, edge).Emit("N", [keyField]));
            foreach (var target in current.GetEmitted("N"))
            {
                var key = target.GetField<string>(keyField);
                if (keep.Contains(key)) continue;
                graph.Unlink(caseNode, Node.FromKey(type, key), edge, reverse, unique: true);
                logger.LogInformation("Removed stale edge {Case} -{Edge}-> {Target}", caseNode.Key, edge, key);
            }
        }
    }

    /// <summary>Withdrawn cases leave the graph with their messages, so no signal can ever reach them.</summary>
    public async Task DeleteCasesAsync(IEnumerable<string> caseIds)
    {
        foreach (var id in caseIds)
        {
            var caseNode = Node.FromKey(nameof(Nodes.Case), id);
            var exists = await graph.QueryAsync(q => q.StartAt(nameof(Nodes.Case), [id]).EmitCount("C"));
            if (exists.GetEmittedCount("C") == 0) continue;
            var msgs = await graph.QueryAsync(q => q.StartAt(caseNode).Out(nameof(Nodes.Message), Edges.HasMessage).Emit("M"));
            foreach (var m in msgs.GetEmitted("M")) graph.Delete(Node.FromUID(m.UID, nameof(Nodes.Message)));
            graph.Delete(caseNode);
            logger.LogInformation("Deleted withdrawn case {Case}", id);
        }
        await graph.CommitPendingAsync();
    }

    public async Task<HashSet<string>> ExistingCaseIdsAsync()
    {
        var r = await graph.QueryAsync(q => q.StartAt(nameof(Nodes.Case)).Emit("N", [nameof(Nodes.Case.Id)]));
        return r.GetEmitted("N").Select(n => n.GetField<string>(nameof(Nodes.Case.Id))).ToHashSet();
    }
}
