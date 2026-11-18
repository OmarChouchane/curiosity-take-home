using System.Text.Json;

namespace Boreal.Connector;

/// <summary>Counts every inconsistency the connector meets, with a few examples each, so the run is auditable.</summary>
public sealed class DataQuality
{
    private readonly SortedDictionary<string, (int Count, List<string> Examples)> _issues = new();

    public void Report(string issue, string example)
    {
        if (!_issues.TryGetValue(issue, out var entry)) entry = (0, []);
        if (entry.Examples.Count < 5) entry.Examples.Add(example);
        _issues[issue] = (entry.Count + 1, entry.Examples);
    }

    public int Count(string issue) => _issues.TryGetValue(issue, out var e) ? e.Count : 0;

    public IReadOnlyDictionary<string, int> Counts => _issues.ToDictionary(kv => kv.Key, kv => kv.Value.Count);

    public string ToJson() => JsonSerializer.Serialize(
        _issues.ToDictionary(kv => kv.Key, kv => new { count = kv.Value.Count, examples = kv.Value.Examples }),
        new JsonSerializerOptions { WriteIndented = true });

    public IEnumerable<string> Lines() => _issues.Select(kv => $"{kv.Value.Count,6}  {kv.Key}  e.g. {string.Join(", ", kv.Value.Examples.Take(3))}");
}
