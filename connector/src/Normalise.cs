using System.Globalization;
using System.Text.RegularExpressions;

namespace Boreal.Connector;

/// <summary>
/// Normalisers for the keys that the three source systems write differently.
/// Every method returns null when the input cannot be read, so the caller can count and report it.
/// </summary>
public static partial class Normalise
{
    // BW-000123, BW123, bw123, "BW 123" -> BW-000123
    [GeneratedRegex(@"^\s*BW[\s-]*0*(\d{1,6})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TurbineRx();

    public static string? Turbine(string? raw)
    {
        var m = TurbineRx().Match(raw ?? "");
        return m.Success ? $"BW-{int.Parse(m.Groups[1].Value):000000}" : null;
    }

    // 21-10, 2110, CH 21-10, "ch21 10" -> 21-10
    [GeneratedRegex(@"^\s*(?:CH\s*)?(\d{2})[\s-]?(\d{2})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionRx();

    public static string? Section(string? raw)
    {
        var m = SectionRx().Match(raw ?? "");
        return m.Success ? $"{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    }

    public static string? Chapter(string? section) => section is { Length: >= 2 } ? section[..2] : null;

    // GB-3795-G, GB3795G, "GB 3795 G", gb-3795-g -> GB-3795-G
    public const string PartPattern = @"\b([A-Z]{2})[ -]?(\d{4})[ -]?([A-Z])\b";

    [GeneratedRegex("^" + PartPattern + "$", RegexOptions.IgnoreCase)]
    private static partial Regex PartRx();

    public static string? Part(string? raw)
    {
        var m = PartRx().Match((raw ?? "").Trim());
        return m.Success ? Part(m) : null;
    }

    public static string Part(Match m) =>
        $"{m.Groups[1].Value.ToUpperInvariant()}-{m.Groups[2].Value}-{m.Groups[3].Value.ToUpperInvariant()}";

    [GeneratedRegex(@"^E-?(\d{4})$", RegexOptions.IgnoreCase)]
    private static partial Regex FaultCodeRx();

    public static string? FaultCode(string? raw)
    {
        var m = FaultCodeRx().Match((raw ?? "").Trim());
        return m.Success ? $"E-{m.Groups[1].Value}" : null;
    }

    /// <summary>"E-2201; e-2204" or "E-2201;E-2204" -> [E-2201, E-2204], order kept, duplicates removed.</summary>
    public static List<string> FaultCodes(string? raw, Action<string>? onInvalid = null)
    {
        var result = new List<string>();
        foreach (var token in (raw ?? "").Split([';', ',', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var code = FaultCode(token);
            if (code is null) { onInvalid?.Invoke(token); continue; }
            if (!result.Contains(code)) result.Add(code);
        }
        return result;
    }

    [GeneratedRegex(@"^\s*SB[\s-]?(\d{2})[\s-]?(\d{3})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BulletinRx();

    public static string? Bulletin(string? raw)
    {
        var m = BulletinRx().Match(raw ?? "");
        return m.Success ? $"SB-{m.Groups[1].Value}-{m.Groups[2].Value}" : null;
    }

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss"];

    /// <summary>
    /// S1 writes ISO dates, S2 and the delta write dd/MM/yyyy (day first: values such as 19/11/2023 exist,
    /// so MM/dd is excluded). The two formats cannot be confused. Unparseable values are reported by the caller.
    /// </summary>
    public static DateTimeOffset? Date(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.Length == 0) return null;
        return DateTimeOffset.TryParseExact(s, DateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d) ? d : null;
    }

    public static string? Status(string? raw) => (raw ?? "").Trim().ToLowerInvariant() switch
    {
        "open" => "Open",
        "pending customer" or "pending" => "Pending customer",
        "resolved" => "Resolved",
        "closed" => "Closed",
        _ => null,
    };

    public static string? Priority(string? raw)
    {
        var s = (raw ?? "").Trim().ToUpperInvariant();
        return s is "P1" or "P2" or "P3" or "P4" ? s : null;
    }

    public static string[] SplitList(string? raw) =>
        (raw ?? "").Split(['|', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
