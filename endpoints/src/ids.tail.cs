
// Lower-case property names: the output format in SUBMISSION.md is {"caseId": ..., "score": ...}.
class Item
{
    public string caseId { get; set; }
    public float score { get; set; }
}

var seedId = request.CaseId.Trim().ToUpperInvariant();
var top = Math.Clamp(request.Top ?? 20, 1, 200);
return result.Scores
    .Select(kv => new Item { caseId = Graph.TryGet(kv.Key, out var n) ? n.GetString(N.Case.Id) : null, score = kv.Value.Score })
    .Where(i => i.caseId is not null && i.caseId != seedId)
    .OrderByDescending(i => i.score).ThenBy(i => i.caseId, StringComparer.Ordinal)   // ties broken by id, so runs are stable
    .Take(top)
    .ToList();
