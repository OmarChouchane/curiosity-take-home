using System.Text.RegularExpressions;

namespace Boreal.Connector;

public enum SentenceKind
{
    /// <summary>States the diagnosis or the fix ("Root cause: hose HY-8385-B ageing").</summary>
    Diagnosis,
    /// <summary>A bare reference list ("Reference part number(s): A, B."). Names the parts, not which one failed.</summary>
    PartList,
    /// <summary>A part that was looked at or changed on the side ("While on site we also checked X; no findings").</summary>
    Incidental,
}

public enum PartMentionKind { Diagnosed, Listed, Incidental }

public sealed record PartMention(string PartNumber, PartMentionKind Kind);

/// <summary>
/// Reads the case conversation. The patterns describe how the support desk writes, not this export's ids,
/// so they carry over to another export from the same tools. They are the most export-sensitive code in the
/// connector, which is why they have their own tests.
/// </summary>
public static partial class TextAnalysis
{
    [GeneratedRegex(@"also (checked|inspected|noticed)|had been (exchanged|replaced) earlier|fitted during the same visit|at the same time as a precaution|no findings|because it is in the same assembly|added it to the next service", RegexOptions.IgnoreCase)]
    private static partial Regex IncidentalRx();

    [GeneratedRegex(@"^\s*(parts|material|reference part number\(?s?\)?|for your records the part reference is|affected part\(?s?\)?|part numbers involved)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PartListRx();

    [GeneratedRegex(@"\bsecond code\b|\balso in the alarm list\b", RegexOptions.IgnoreCase)]
    private static partial Regex SecondaryCodeRx();

    [GeneratedRegex(Normalise.PartPattern, RegexOptions.IgnoreCase)]
    private static partial Regex PartRx();

    [GeneratedRegex(@"\bE-\d{4}\b", RegexOptions.IgnoreCase)]
    private static partial Regex CodeRx();

    [GeneratedRegex(@"\bSB[\s-]?\d{2}[\s-]?\d{3}\b", RegexOptions.IgnoreCase)]
    private static partial Regex BulletinRx();

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z])")]
    private static partial Regex SentenceSplitRx();

    public static IEnumerable<string> Sentences(string? body)
    {
        foreach (var line in (body ?? "").Split('\n'))
        {
            var l = line.Trim();
            if (l.Length == 0) continue;
            foreach (var s in SentenceSplitRx().Split(l))
                if (s.Trim().Length > 0) yield return s.Trim();
        }
    }

    public static SentenceKind Classify(string sentence)
    {
        if (IncidentalRx().IsMatch(sentence)) return SentenceKind.Incidental;
        if (PartListRx().IsMatch(sentence)) return SentenceKind.PartList;
        return SentenceKind.Diagnosis;
    }

    public static bool IsSecondaryCodeSentence(string sentence) => SecondaryCodeRx().IsMatch(sentence);

    public static IEnumerable<string> FaultCodes(string sentence) =>
        CodeRx().Matches(sentence).Select(m => m.Value.ToUpperInvariant()).Distinct();

    public static IEnumerable<string> Bulletins(string sentence) =>
        BulletinRx().Matches(sentence).Select(m => Normalise.Bulletin(m.Value)!).Distinct();

    /// <summary>Part numbers in any spelling, plus catalogue descriptions written out ("the planet carrier bearing").</summary>
    public static IEnumerable<string> PartsIn(string sentence, PartCatalogue catalogue, Action<string>? onUnknown = null)
    {
        var found = new HashSet<string>();
        foreach (Match m in PartRx().Matches(sentence))
        {
            var pn = Normalise.Part(m);
            if (catalogue.Contains(pn)) found.Add(pn);
            else onUnknown?.Invoke(pn);
        }
        foreach (var pn in catalogue.FindDescriptions(sentence)) found.Add(pn);
        return found;
    }

    public static List<PartMention> PartMentions(IEnumerable<string> bodies, PartCatalogue catalogue, Action<string>? onUnknown = null)
    {
        var best = new Dictionary<string, PartMentionKind>();
        foreach (var body in bodies)
        foreach (var s in Sentences(body))
        {
            var kind = Classify(s) switch
            {
                SentenceKind.Incidental => PartMentionKind.Incidental,
                SentenceKind.PartList => PartMentionKind.Listed,
                _ => PartMentionKind.Diagnosed,
            };
            foreach (var pn in PartsIn(s, catalogue, onUnknown))
                // Keep the strongest kind seen for a part: Diagnosed < Listed < Incidental in enum order.
                if (!best.TryGetValue(pn, out var prev) || kind < prev) best[pn] = kind;
        }
        return best.Select(kv => new PartMention(kv.Key, kv.Value)).OrderBy(p => p.PartNumber).ToList();
    }

    [GeneratedRegex(@"[^a-z ]+")]
    private static partial Regex NonLetterRx();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRx();

    /// <summary>
    /// Sentence fingerprint used to find boilerplate: part numbers, codes, digits and punctuation removed, lower case.
    /// "Please send us the event log for BW12" and "... for BW99" get the same fingerprint.
    /// </summary>
    public static string Fingerprint(string sentence)
    {
        var s = PartRx().Replace(sentence, " ");
        s = CodeRx().Replace(s, " ");
        s = NonLetterRx().Replace(s.ToLowerInvariant(), " ");
        return SpaceRx().Replace(s, " ").Trim();
    }
}

public sealed partial class PartCatalogue
{
    private readonly HashSet<string> _numbers;
    private readonly Dictionary<string, string> _byDescription;
    private readonly Regex? _descriptionRx;

    public PartCatalogue(IEnumerable<(string Number, string Description)> parts)
    {
        var list = parts.ToList();
        _numbers = list.Select(p => p.Number).ToHashSet();
        _byDescription = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (n, d) in list)
            if (!string.IsNullOrWhiteSpace(d)) _byDescription.TryAdd(d.Trim(), n);
        if (_byDescription.Count > 0)
        {
            // Longest first, and no match that starts right after a letter or hyphen,
            // so "non-drive-end generator bearing" never also yields "drive-end generator bearing".
            var alternatives = _byDescription.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape);
            _descriptionRx = new Regex(@"(?<![\w-])(" + string.Join("|", alternatives) + @")(?![\w-])",
                RegexOptions.IgnoreCase | RegexOptions.Compiled);
        }
    }

    public bool Contains(string partNumber) => _numbers.Contains(partNumber);

    public IEnumerable<string> FindDescriptions(string sentence) =>
        _descriptionRx is null ? [] : _descriptionRx.Matches(sentence).Select(m => _byDescription[m.Value]);
}
