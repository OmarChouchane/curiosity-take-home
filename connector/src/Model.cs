namespace Boreal.Connector;

public sealed record TurbineRow(string Serial, string? Model, string? Operator, string? Site, DateTimeOffset? Commissioned);
public sealed record SiteRow(string Name, string? Operator, string? Country);
public sealed record ModelRow(string Name, string? Family, int? RatedKw, int? RotorM);
public sealed record SectionRow(string Code, string Chapter, string? Name, string? ChapterName);
public sealed record PartRow(string Number, string Description, string? Manufacturer, string? Section, string[] Models);
public sealed record FaultCodeRow(string Code, string? Section, string? Description);
public sealed record BulletinRow(string Id, string? Title, string? Section, DateTimeOffset? Issued, string[] Models, string[] PartsReplaced, string[] PartsIntroduced);
public sealed record MessageRow(string Id, string CaseId, string Author, DateTimeOffset? Sent, string Body);
public sealed record CasePartRow(string PartNumber, string Role);

/// <summary>One case row as a ticketing tool wrote it, with the keys already normalised.</summary>
public sealed record CaseRow
{
    public required string Id { get; init; }
    public required string Source { get; init; }          // S1, S2, Delta
    public string? TurbineRaw { get; init; }
    public string? Turbine { get; init; }
    public DateTimeOffset? Opened { get; init; }
    public DateTimeOffset? Closed { get; init; }
    public string? Status { get; init; }
    public string? Priority { get; init; }
    public string? Section { get; init; }
    public string Title { get; init; } = "";
    public List<string> FaultCodes { get; init; } = [];
    public string? Bulletin { get; init; }
}

/// <summary>A case in its current state, with everything derived from its text.</summary>
public sealed class CaseState
{
    public required string Id { get; init; }
    public required string Source { get; set; }           // S1, S2, Delta, Stub
    public bool IsStub => Source == "Stub";
    public string? Turbine { get; set; }
    public DateTimeOffset? Opened { get; set; }
    public DateTimeOffset? Closed { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public string? FiledSection { get; set; }
    public string Title { get; set; } = "";
    public List<string> FaultCodes { get; set; } = [];
    public string? PrimaryFaultCode { get; set; }
    public HashSet<string> Bulletins { get; set; } = [];
    public List<MessageRow> Messages { get; set; } = [];
    public List<CasePartRow> StructuredParts { get; set; } = [];
    public List<PartMention> PartMentions { get; set; } = [];
    public string? InferredSection { get; set; }
    public string SimilarityText { get; set; } = "";

    public IEnumerable<string> PartsOfKind(PartMentionKind kind) => PartMentions.Where(p => p.Kind == kind).Select(p => p.PartNumber);
}
