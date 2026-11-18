// Shared engine for similar-cases and similar-cases/ids. Edit here, then run endpoints/build.sh.
// Cases like this one.
// Body: {"caseId": "CS-2024-00123"};
// optional "query": text typed in the view's search box, used as one more signal.
// Returns the Similarity Engine's SimilarityResult: per candidate the fused score and the contribution of each signal.

class Request
{
    public string CaseId { get; set; }
    public int? Top { get; set; }
    public string Query { get; set; }   // text from the view's search box, optional
}

var request = Body.FromJson<Request>();
if (string.IsNullOrWhiteSpace(request?.CaseId)) return BadRequest("caseId missing");
var seed = Q().StartAt(N.Case.Type, request.CaseId.Trim().ToUpperInvariant()).AsEnumerable().FirstOrDefault();   // ids are stored upper case
if (seed is null) return NotFound($"case {request.CaseId} not found");

// Weights, set by reasoning about the data and checked on the dev set.
// The diagnosed part carries the issue; the other signals order the cases inside it and catch cases without one.
var weights = new Dictionary<string, float>
{
    ["DiagnosedPart"] = 1.0f,
    ["MentionedPart"] = 0.5f,
    ["SupersededPart"] = 0.3f,
    ["PrimaryFaultCode"] = 0.3f,
    ["Bulletin"] = 0.3f,
    ["InferredSection"] = 0.3f,
    ["Text"] = 1.0f,
    ["QueryText"] = 2.0f,   // only used when the view sends search-box text
    // Measured and dropped (weight 0). Set a weight above 0 to switch a signal back on.
    ["IncidentalPart"] = 0f,
    ["StructuredPart"] = 0f,
    ["AnyFaultCode"] = 0f,
    ["FiledSection"] = 0f,
    ["Turbine"] = 0f,
    ["Model"] = 0f,
    ["Site"] = 0f,
};

var totalCases = Math.Max(2, Q().StartAt(N.Case.Type).Count());

// One hop out of a node over several edge types.
IEnumerable<UID128> Hop(UID128 from, string nodeType, params string[] edges) =>
    edges.SelectMany(e => Q().StartAt(from).Out(nodeType, e).AsUIDEnumerable()).Distinct();

var builder = Q().StartAt(seed.UID).ToSimilarity(o => o.MaxCandidates(200).MaxCandidatesPerSignal(200));

// A graph signal: seed -> shared things (hits) -> other cases. Each hit is weighted by its rarity (IDF):
// sharing a part that 5 cases name says more than sharing a section that 300 cases share.
void Signal(string name, string description, Func<UID128, IEnumerable<UID128>> hitsOfSeed, Func<UID128, IEnumerable<UID128>> casesOfHit)
{
    if (!weights.TryGetValue(name, out var w) || w <= 0) return;
    builder = builder.AddSignal(name, s => s
        .Describe(description)
        .Weight(w)
        .WeightHitsByInverseFrequency(freq => (float)Math.Log((double)totalCases / Math.Max(1, freq)))
        .FromHits(ctx => hitsOfSeed(seed.UID).ToList(), (ctx, hit) => casesOfHit(hit).Where(c => c != seed.UID).ToList()));
}

Signal("DiagnosedPart", "Same part named in the diagnosis",
    s => Hop(s, N.Part.Type, E.DiagnosedPart), h => Hop(h, N.Case.Type, E.DiagnosedIn));
Signal("MentionedPart", "Same part diagnosed or listed as affected",
    s => Hop(s, N.Part.Type, E.DiagnosedPart, E.ListedPart), h => Hop(h, N.Case.Type, E.DiagnosedIn, E.ListedIn));
Signal("SupersededPart", "Diagnosed part replaces, or is replaced by, the other case's diagnosed part (service bulletin)",
    s => Hop(s, N.Part.Type, E.DiagnosedPart).SelectMany(p => Hop(p, N.Part.Type, E.Supersedes, E.SupersededBy)).Distinct(),
    h => Hop(h, N.Case.Type, E.DiagnosedIn));
Signal("PrimaryFaultCode", "Same primary fault code",
    s => Hop(s, N.FaultCode.Type, E.PrimaryFaultCode), h => Hop(h, N.Case.Type, E.PrimaryCodeOf));
Signal("Bulletin", "Same service bulletin",
    s => Hop(s, N.Bulletin.Type, E.RefersToBulletin), h => Hop(h, N.Case.Type, E.BulletinOf));
Signal("InferredSection", "Same section, inferred from the diagnosed part and the fault code",
    s => Hop(s, N.Section.Type, E.InferredSection), h => Hop(h, N.Case.Type, E.InferredCase));
Signal("IncidentalPart", "Same part checked or changed on the side",
    s => Hop(s, N.Part.Type, E.IncidentalPart), h => Hop(h, N.Case.Type, E.IncidentalIn));
Signal("StructuredPart", "Same part in the reported/replaced part rows",
    s => Hop(s, N.Part.Type, E.ReportedPart, E.ReplacedPart), h => Hop(h, N.Case.Type, E.ReportedIn, E.ReplacedIn));
Signal("AnyFaultCode", "Any fault code in common",
    s => Hop(s, N.FaultCode.Type, E.HasFaultCode), h => Hop(h, N.Case.Type, E.FaultCodeOf));
Signal("FiledSection", "Same section as filed by the operator",
    s => Hop(s, N.Section.Type, E.FiledUnder), h => Hop(h, N.Case.Type, E.FiledCase));
Signal("Turbine", "Same turbine",
    s => Hop(s, N.Turbine.Type, E.ForTurbine), h => Hop(h, N.Case.Type, E.TurbineCase));
Signal("Model", "Same turbine model",
    s => Hop(s, N.Turbine.Type, E.ForTurbine).SelectMany(t => Hop(t, N.Model.Type, E.OfModel)).Distinct(),
    h => Hop(h, N.Turbine.Type, E.ModelOf).SelectMany(t => Hop(t, N.Case.Type, E.TurbineCase)));
Signal("Site", "Same site",
    s => Hop(s, N.Turbine.Type, E.ForTurbine).SelectMany(t => Hop(t, N.Site.Type, E.AtSite)).Distinct(),
    h => Hop(h, N.Turbine.Type, E.SiteOf).SelectMany(t => Hop(t, N.Case.Type, E.TurbineCase)));

// Text signals use the embedding index on Case.SimilarityText and the engine's reciprocal rank fusion (RRF): a
// candidate scores 1/(k + rank) by its rank in the embedding results, not by its raw cosine score (raw scores of this
// model sit in a narrow 0.85-0.92 band). The weight is multiplied by k + 1, so the best text match adds the weight
// (1.0 for Text), the same scale as before.
const int RrfK = 60;
var textIndex = Graph.Internals.Indexes.OfType<SentenceEmbeddingsIndex>(N.Case.Type).FirstOrDefault(i => i.FieldName == N.Case.SimilarityText);

void TextSignal(string name, string description, IEnumerable<ScoredUID> raw)
{
    if (!weights.TryGetValue(name, out var w) || w <= 0) return;
    var ranked = raw.Where(h => (UID128)h.UID != seed.UID).Take(200).Select(h => (UID128)h.UID).ToList();
    if (ranked.Count == 0) return;
    builder = builder.AddSignal(name, s => s
        .Describe(description)
        .Weight(w * (RrfK + 1))
        .UsingReciprocalRankFusion(o => o.RankOffset(RrfK).MaxRankConsidered(200))
        .From(ctx => ranked));
}

if (textIndex is not null)
{
    // "Text": the seed's cleaned problem + diagnosis text. Uses the seed's stored vector; embeds the text only if the
    // vector is not there yet.
    var text = seed.GetString(N.Case.SimilarityText);
    if (weights.GetValueOrDefault("Text") > 0 && !string.IsNullOrWhiteSpace(text))
        TextSignal("Text", "Similar problem and diagnosis text (embedding, by rank)",
            textIndex.TryGetVector(seed.UID, out var vector)
                ? textIndex.FindSimilar(CurrentUser, vector, 201, null, null)
                : await textIndex.FindSimilarAsync(CurrentUser, text, 201));

    // "QueryText": words typed in the view's search box ("grounding brush"), so typing re-ranks the similar cases
    // instead of leaving them. Never sent by the ids endpoint.
    var queryText = request.Query?.Trim();
    if (weights.GetValueOrDefault("QueryText") > 0 && !string.IsNullOrEmpty(queryText) && queryText != "*")
        TextSignal("QueryText", "Matches the text typed in the search box (embedding, by rank)",
            await textIndex.FindSimilarAsync(CurrentUser, queryText, 201));
}

var result = await builder.Fuse(Mosaik.GraphDB.Similarity.Fusion.Sum).ExecuteAsync(CancellationToken);
result.Scores.Remove(seed.UID);
