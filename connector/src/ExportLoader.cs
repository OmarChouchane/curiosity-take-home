using System.Text.RegularExpressions;

namespace Boreal.Connector;

/// <summary>Everything the connector writes, computed in memory from one export folder.</summary>
public sealed class ExportState
{
    public List<TurbineRow> Turbines { get; } = [];
    public List<SiteRow> Sites { get; } = [];
    public List<ModelRow> Models { get; } = [];
    public List<SectionRow> Sections { get; } = [];
    public List<PartRow> Parts { get; } = [];
    public List<FaultCodeRow> FaultCodes { get; } = [];
    public List<BulletinRow> Bulletins { get; } = [];
    public Dictionary<string, CaseState> Cases { get; } = new();
    public HashSet<string> Withdrawn { get; } = [];
    /// <summary>Cases whose row or messages the delta touched (only filled when the delta is applied).</summary>
    public HashSet<string> TouchedByDelta { get; } = [];
    public DataQuality Quality { get; } = new();
}

public static partial class ExportLoader
{
    /// <summary>Loads <paramref name="exportFolder"/>/data and, when asked, applies <paramref name="exportFolder"/>/delta on top.</summary>
    public static ExportState Load(string exportFolder, bool applyDelta)
    {
        var state = new ExportState();
        var q = state.Quality;
        string Data(string f) => Path.Combine(exportFolder, "data", f);
        string Delta(string f) => Path.Combine(exportFolder, "delta", f);

        LoadReference(state, Data);

        // ---- case rows: S1, then S2 over it (overlap policy), then the delta over that ----
        var rows = new Dictionary<string, CaseRow>();
        foreach (var r in Csv.Read(Data("cases_S1.csv")).Select(r => ParseCase(r, "S1", q)))
        {
            if (rows.ContainsKey(r.Id)) q.Report("case: duplicate row in one file (last wins)", $"S1 {r.Id}");
            rows[r.Id] = r;
        }
        foreach (var r in Csv.Read(Data("cases_S2.csv")).Select(r => ParseCase(r, "S2", q)))
        {
            if (rows.TryGetValue(r.Id, out var prev) && prev.Source == "S2") q.Report("case: duplicate row in one file (last wins)", $"S2 {r.Id}");
            rows[r.Id] = rows.TryGetValue(r.Id, out var s1) && s1.Source == "S1" ? MergeOverlap(s1, r, q) : r;
        }

        var messages = new Dictionary<string, MessageRow>();
        foreach (var m in Csv.Read(Data("messages.csv")).Select(m => ParseMessage(m, q))) AddMessage(messages, m, q);

        if (applyDelta)
        {
            foreach (var r in Csv.Read(Delta("cases.csv")).Select(r => ParseCase(r, "Delta", q)))
            {
                if (rows.TryGetValue(r.Id, out var before) && before.Source == "Delta") q.Report("case: duplicate row in one file (last wins)", $"Delta {r.Id}");
                if (rows.TryGetValue(r.Id, out before)) ReportChanges(before, r, q);
                else q.Report("delta: new case", r.Id);
                rows[r.Id] = r;
                state.TouchedByDelta.Add(r.Id);
            }
            foreach (var m in Csv.Read(Delta("messages.csv")).Select(m => ParseMessage(m, q)))
            {
                AddMessage(messages, m, q);
                state.TouchedByDelta.Add(m.CaseId);
            }
            foreach (var w in Csv.Read(Delta("withdrawn_cases.csv")))
            {
                var id = w.Get("case_id");
                if (id.Length == 0) continue;
                state.Withdrawn.Add(id);
                q.Report($"delta: withdrawn ({w.Get("reason")})", id);
            }
        }

        // ---- current state per case ----
        foreach (var r in rows.Values)
            state.Cases[r.Id] = new CaseState
            {
                Id = r.Id, Source = r.Source, Turbine = r.Turbine, Opened = r.Opened, Closed = r.Closed, Status = r.Status,
                Priority = r.Priority, FiledSection = r.Section, Title = r.Title, FaultCodes = r.FaultCodes,
                PrimaryFaultCode = r.FaultCodes.FirstOrDefault(),
                Bulletins = r.Bulletin is null ? [] : [r.Bulletin],
            };

        foreach (var m in messages.Values.OrderBy(m => m.Sent).ThenBy(m => m.Id))
        {
            if (!state.Cases.TryGetValue(m.CaseId, out var c))
            {
                // Orphan conversation: no case row in any tool. Policy: keep it as a stub case (see README).
                c = state.Cases[m.CaseId] = new CaseState { Id = m.CaseId, Source = "Stub" };
                q.Report("message: case not in any case file -> stub case", m.CaseId);
            }
            c.Messages.Add(m);
        }

        var partNumbers = state.Parts.Select(p => p.Number).ToHashSet();
        foreach (var r in Csv.Read(Data("case_parts.csv")))
        {
            var id = r.Get("case_id");
            var pn = Normalise.Part(r.Get("part_number"));
            if (pn is null || !partNumbers.Contains(pn)) { q.Report("case_parts: unknown part number", r.Get("part_number")); continue; }
            if (!state.Cases.TryGetValue(id, out var c)) { q.Report("case_parts: unknown case", id); continue; }
            var role = r.Get("role").ToLowerInvariant();
            if (role is not ("reported" or "replaced")) q.Report("case_parts: unknown role", role);
            if (c.StructuredParts.Any(p => p.PartNumber == pn && p.Role == role)) { q.Report("case_parts: duplicate row", $"{id} {pn}"); continue; }
            c.StructuredParts.Add(new CasePartRow(pn, role));
        }

        foreach (var id in state.Withdrawn)
            if (!state.Cases.Remove(id)) q.Report("delta: withdrawn case not found", id);

        DeriveFromText(state);
        Validate(state);
        return state;
    }

    /// <summary>
    /// Overlap policy: a case in both tools keeps one node. S2 is the current tool and holds the later state,
    /// so its row wins as a whole. Every field that differs is reported. Fields that S2 leaves empty are not
    /// filled from S1: an empty "closed" in S2 means the case is open again, not missing data.
    /// </summary>
    public static CaseRow MergeOverlap(CaseRow s1, CaseRow s2, DataQuality q)
    {
        q.Report("overlap: case in S1 and S2 (S2 wins)", s2.Id);
        foreach (var field in Differences(s1, s2)) q.Report($"overlap: {field} differs", s2.Id);
        return s2;
    }

    public static IEnumerable<string> Differences(CaseRow a, CaseRow b)
    {
        if (a.Turbine != b.Turbine) yield return "turbine";
        if (a.Opened != b.Opened) yield return "opened";
        if (a.Closed != b.Closed) yield return "closed";
        if (a.Status != b.Status) yield return "status";
        if (a.Priority != b.Priority) yield return "priority";
        if (a.Section != b.Section) yield return "section";
        if (a.Title != b.Title) yield return "title";
        if (!a.FaultCodes.SequenceEqual(b.FaultCodes)) yield return "fault_codes";
        if (a.Bulletin != b.Bulletin) yield return "bulletin";
    }

    private static void ReportChanges(CaseRow before, CaseRow after, DataQuality q)
    {
        foreach (var f in Differences(before, after)) q.Report($"delta: {f} changed", after.Id);
    }

    public static CaseRow ParseCase(Dictionary<string, string> r, string source, DataQuality q)
    {
        var id = r.Get("case_id");
        var turbineRaw = r.Get("turbine");
        var turbine = Normalise.Turbine(turbineRaw);
        if (turbine is null) q.Report("case: unreadable turbine", $"{id} '{turbineRaw}'");
        else if (turbineRaw != turbine) q.Report($"case: turbine written as non-canonical ({source})", $"{turbineRaw} -> {turbine}");

        var section = Normalise.Section(r.Get("section"));
        if (section is null) q.Report("case: unreadable section", $"{id} '{r.Get("section")}'");

        var opened = Normalise.Date(r.Get("opened"));
        if (opened is null) q.Report("case: unreadable opened date", $"{id} '{r.Get("opened")}'");
        var closedRaw = r.Get("closed");
        var closed = Normalise.Date(closedRaw);
        if (closedRaw.Length > 0 && closed is null) q.Report("case: unreadable closed date", $"{id} '{closedRaw}'");

        var status = Normalise.Status(r.Get("status"));
        if (status is null) q.Report("case: unknown status", $"{id} '{r.Get("status")}'");
        var priority = Normalise.Priority(r.Get("priority"));
        if (priority is null) q.Report("case: unknown priority", $"{id} '{r.Get("priority")}'");

        var rawCodes = r.Get("fault_codes");
        if (rawCodes.Any(char.IsLower)) q.Report("case: fault code in lower case", $"{id} '{rawCodes}'");
        var codes = Normalise.FaultCodes(rawCodes, bad => q.Report("case: unreadable fault code", $"{id} '{bad}'"));

        var bulletinRaw = r.Get("bulletin");
        var bulletin = Normalise.Bulletin(bulletinRaw);
        if (bulletinRaw.Length > 0 && bulletin is null) q.Report("case: unreadable bulletin", $"{id} '{bulletinRaw}'");

        return new CaseRow
        {
            Id = id, Source = source, TurbineRaw = turbineRaw, Turbine = turbine, Opened = opened, Closed = closed,
            Status = status, Priority = priority, Section = section, Title = r.Get("title"), FaultCodes = codes, Bulletin = bulletin,
        };
    }

    private static MessageRow ParseMessage(Dictionary<string, string> r, DataQuality q)
    {
        var sent = Normalise.Date(r.Get("sent"));
        if (sent is null) q.Report("message: unreadable sent time", r.Get("message_id"));
        var author = r.Get("author");
        if (author is not ("Operator" or "Support")) q.Report("message: unknown author", author);
        return new MessageRow(r.Get("message_id"), r.Get("case_id"), author, sent, r.TryGetValue("body", out var b) ? b : "");
    }

    private static void AddMessage(Dictionary<string, MessageRow> messages, MessageRow m, DataQuality q)
    {
        if (messages.TryGetValue(m.Id, out var existing) && existing != m) q.Report("message: id reused with other content (later wins)", m.Id);
        messages[m.Id] = m;
    }

    private static void LoadReference(ExportState state, Func<string, string> data)
    {
        var q = state.Quality;
        foreach (var r in Csv.Read(data("models.csv")))
            state.Models.Add(new ModelRow(r.Get("model"), NullIfEmpty(r.Get("family")), ParseInt(r.Get("rated_kw")), ParseInt(r.Get("rotor_m"))));

        foreach (var r in Csv.Read(data("systems.csv")))
        {
            var code = Normalise.Section(r.Get("section"));
            if (code is null) { q.Report("systems: unreadable section", r.Get("section")); continue; }
            state.Sections.Add(new SectionRow(code, Normalise.Chapter(code)!, NullIfEmpty(r.Get("section_name")), NullIfEmpty(r.Get("chapter_name"))));
        }

        foreach (var r in Csv.Read(data("sites.csv")))
            state.Sites.Add(new SiteRow(r.Get("site"), NullIfEmpty(r.Get("operator")), NullIfEmpty(r.Get("country"))));

        foreach (var r in Csv.Read(data("turbines.csv")))
        {
            var serial = Normalise.Turbine(r.Get("serial"));
            if (serial is null) { q.Report("turbines: unreadable serial", r.Get("serial")); continue; }
            var site = NullIfEmpty(r.Get("site"));
            var op = NullIfEmpty(r.Get("operator"));
            var siteRow = state.Sites.FirstOrDefault(s => s.Name == site);
            if (siteRow is not null && siteRow.Operator != op) q.Report("turbines: operator differs from the site's operator", $"{serial} {op} vs {siteRow.Operator}");
            state.Turbines.Add(new TurbineRow(serial, NullIfEmpty(r.Get("model")), op, site, Normalise.Date(r.Get("commissioned"))));
        }

        foreach (var r in Csv.Read(data("parts.csv")))
        {
            var pn = Normalise.Part(r.Get("part_number"));
            if (pn is null) { q.Report("parts: unreadable part number", r.Get("part_number")); continue; }
            state.Parts.Add(new PartRow(pn, r.Get("description"), NullIfEmpty(r.Get("manufacturer")), Normalise.Section(r.Get("section")), Normalise.SplitList(r.Get("applicable_models"))));
        }

        foreach (var r in Csv.Read(data("fault_codes.csv")))
        {
            var code = Normalise.FaultCode(r.Get("code"));
            if (code is null) { q.Report("fault_codes: unreadable code", r.Get("code")); continue; }
            state.FaultCodes.Add(new FaultCodeRow(code, Normalise.Section(r.Get("section")), NullIfEmpty(r.Get("description"))));
        }

        foreach (var r in Csv.Read(data("bulletins.csv")))
        {
            var id = Normalise.Bulletin(r.Get("bulletin"));
            if (id is null) { q.Report("bulletins: unreadable id", r.Get("bulletin")); continue; }
            var section = Normalise.Section(r.Get("section"));
            if (r.Get("section").StartsWith("CH", StringComparison.OrdinalIgnoreCase)) q.Report("bulletins: section written as 'CH xx-xx'", $"{id} '{r.Get("section")}'");
            string[] PartList(string col) => Normalise.SplitList(r.Get(col)).Select(p => Normalise.Part(p)).Where(p => p is not null).Select(p => p!).ToArray();
            state.Bulletins.Add(new BulletinRow(id, NullIfEmpty(r.Get("title")), section, Normalise.Date(r.Get("issued")),
                Normalise.SplitList(r.Get("affected_models")), PartList("parts_replaced"), PartList("parts_introduced")));
        }
    }

    [GeneratedRegex(@"\bBW[\s-]*\d{1,6}\b", RegexOptions.IgnoreCase)]
    private static partial Regex TurbineInTextRx();

    /// <summary>Part mentions, bulletin mentions, stub fields, inferred section and the cleaned text for the embedding.</summary>
    private static void DeriveFromText(ExportState state)
    {
        var q = state.Quality;
        var catalogue = new PartCatalogue(state.Parts.Select(p => (p.Number, p.Description)));
        var bulletinIds = state.Bulletins.Select(b => b.Id).ToHashSet();
        var partSection = state.Parts.ToDictionary(p => p.Number, p => p.Section);
        var codeSection = state.FaultCodes.ToDictionary(c => c.Code, c => c.Section);

        foreach (var c in state.Cases.Values)
        {
            var bodies = c.Messages.Select(m => m.Body).ToList();
            c.PartMentions = TextAnalysis.PartMentions(bodies, catalogue, pn => q.Report("message: part number not in catalogue", $"{c.Id} {pn}"));

            foreach (var s in bodies.SelectMany(TextAnalysis.Sentences))
            foreach (var b in TextAnalysis.Bulletins(s))
                if (bulletinIds.Contains(b)) c.Bulletins.Add(b);
                else q.Report("message: bulletin not in catalogue", $"{c.Id} {b}");

            foreach (var code in c.FaultCodes.Where(code => !codeSection.ContainsKey(code)))
                q.Report("case: fault code not in catalogue", $"{c.Id} {code}");

            if (c.IsStub) FillStub(c);

            c.InferredSection = InferSection(c, partSection, codeSection);
            if (c.FiledSection is not null && c.InferredSection is not null && c.FiledSection != c.InferredSection)
                q.Report("case: filed section differs from inferred section", $"{c.Id} {c.FiledSection} -> {c.InferredSection}");
        }

        BuildSimilarityText(state);
    }

    /// <summary>A stub has only its conversation. Title: the first sentence that names a turbine or a fault code,
    /// operator messages first; turbine and codes from the operator's text, "second code" sentences excluded.</summary>
    private static void FillStub(CaseState c)
    {
        c.Opened = c.Messages.Min(m => m.Sent);
        var ordered = c.Messages.OrderBy(m => m.Author == "Operator" ? 0 : 1).ThenBy(m => m.Sent).SelectMany(m => TextAnalysis.Sentences(m.Body)).ToList();
        c.Title = ordered.FirstOrDefault(s => s.Length > 15 && (TurbineInTextRx().IsMatch(s) || TextAnalysis.FaultCodes(s).Any()) && !TextAnalysis.IsSecondaryCodeSentence(s))
                  ?? ordered.FirstOrDefault(s => s.Length > 25 && TextAnalysis.Classify(s) == SentenceKind.Diagnosis)
                  ?? "(conversation without a case row)";
        if (c.Title.Length > 90) c.Title = c.Title[..90];
        var bw = c.Messages.Select(m => TurbineInTextRx().Match(m.Body)).FirstOrDefault(m => m.Success);
        c.Turbine = bw is null ? null : Normalise.Turbine(bw.Value);
        var codeSentences = c.Messages.Any(m => m.Author == "Operator") ? c.Messages.Where(m => m.Author == "Operator") : c.Messages;
        c.FaultCodes = codeSentences.SelectMany(m => TextAnalysis.Sentences(m.Body))
            .Where(s => !TextAnalysis.IsSecondaryCodeSentence(s)).SelectMany(TextAnalysis.FaultCodes).Distinct().ToList();
        c.PrimaryFaultCode = c.FaultCodes.FirstOrDefault();
    }

    /// <summary>
    /// Where the issue belongs: the section of the diagnosed part (majority), else of the listed parts, else of the
    /// primary fault code, else the filed section. The operator's choice is the last resort, not the first.
    /// </summary>
    public static string? InferSection(CaseState c, IReadOnlyDictionary<string, string?> partSection, IReadOnlyDictionary<string, string?> codeSection)
    {
        var codeSec = c.PrimaryFaultCode is not null && codeSection.TryGetValue(c.PrimaryFaultCode, out var cs) ? cs : null;
        foreach (var kind in new[] { PartMentionKind.Diagnosed, PartMentionKind.Listed })
        {
            var votes = c.PartsOfKind(kind).Select(p => partSection.TryGetValue(p, out var s) ? s : null).Where(s => s is not null)
                .GroupBy(s => s!).Select(g => (Section: g.Key, Count: g.Count())).ToList();
            if (votes.Count == 0) continue;
            var max = votes.Max(v => v.Count);
            var top = votes.Where(v => v.Count == max).Select(v => v.Section).ToList();
            // Ties: prefer the code's section, then the filed section, then the lowest code (deterministic).
            return top.Contains(codeSec ?? "") ? codeSec : top.Contains(c.FiledSection ?? "") ? c.FiledSection : top.Min();
        }
        return codeSec ?? c.FiledSection;
    }

    /// <summary>
    /// Text for the embedding: title plus the sentences that carry the problem and the diagnosis.
    /// Boilerplate is found from the data, not from a word list: a sentence fingerprint that occurs in cases of three
    /// or more chapters (greetings, signatures, operator names, "please send the logs") says nothing about the issue.
    /// </summary>
    private static void BuildSimilarityText(ExportState state)
    {
        var chapters = new Dictionary<string, HashSet<string>>();
        foreach (var c in state.Cases.Values)
        {
            var ch = Normalise.Chapter(c.InferredSection) ?? "??";
            foreach (var s in c.Messages.SelectMany(m => TextAnalysis.Sentences(m.Body)))
            {
                var fp = TextAnalysis.Fingerprint(s);
                if (!chapters.TryGetValue(fp, out var set)) chapters[fp] = set = [];
                set.Add(ch);
            }
        }
        foreach (var c in state.Cases.Values)
        {
            var kept = c.Messages.SelectMany(m => TextAnalysis.Sentences(m.Body))
                .Where(s => TextAnalysis.Classify(s) == SentenceKind.Diagnosis && !TextAnalysis.IsSecondaryCodeSentence(s))
                .Where(s => TextAnalysis.Fingerprint(s) is var fp && fp.Split(' ').Length >= 4 && chapters[fp].Count < 3)
                .Where(s => !SameText(s, c.Title))
                .Distinct();
            var text = string.Join(" ", new[] { c.Title }.Concat(kept));
            c.SimilarityText = text.Length > 3000 ? text[..3000] : text;
        }
    }

    private static void Validate(ExportState state)
    {
        var q = state.Quality;
        var turbines = state.Turbines.Select(t => t.Serial).ToHashSet();
        var bulletins = state.Bulletins.ToDictionary(b => b.Id);
        var models = state.Turbines.ToDictionary(t => t.Serial, t => t.Model);
        foreach (var c in state.Cases.Values)
        {
            if (c.Turbine is not null && !turbines.Contains(c.Turbine)) q.Report("case: turbine not in turbines.csv (no turbine edge)", $"{c.Id} {c.Turbine}");
            if (c.Closed is not null && c.Opened is not null && c.Closed < c.Opened) q.Report("case: closed before opened", c.Id);
            if (c.Status is "Resolved" or "Closed" && c.Closed is null) q.Report("case: resolved/closed without closed date", c.Id);
            if (c.Status is "Open" or "Pending customer" && c.Closed is not null) q.Report("case: open with a closed date", c.Id);
            foreach (var b in c.Bulletins)
                if (bulletins.TryGetValue(b, out var row) && c.Turbine is not null && models.TryGetValue(c.Turbine, out var model) && model is not null && !row.Models.Contains(model))
                    q.Report("case: bulletin does not list the turbine's model", $"{c.Id} {b} {model}");
        }
        // Same turbine and same title: a recurrence or an undeclared duplicate. Kept (only the source decides what is
        // withdrawn), reported so a person can check.
        foreach (var g in state.Cases.Values.Where(c => !c.IsStub && c.Turbine is not null)
                     .GroupBy(c => (c.Turbine, Title: c.Title.Trim().ToLowerInvariant())).Where(g => g.Count() > 1))
            q.Report("case: same turbine and title as another case (kept)", string.Join(" = ", g.Select(c => c.Id)));

        var sectionCodes = state.Sections.Select(s => s.Code).ToHashSet();
        foreach (var p in state.Parts.Where(p => p.Section is null || !sectionCodes.Contains(p.Section))) q.Report("parts: unknown section", p.Number);
    }

    /// <summary>Titles are the first sentence cut at about 80 characters, so compare on the shorter one.</summary>
    private static bool SameText(string sentence, string title)
    {
        var a = TextAnalysis.Fingerprint(sentence); var b = TextAnalysis.Fingerprint(title);
        return b.Length > 0 && (a.StartsWith(b) || b.StartsWith(a));
    }

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
    private static int? ParseInt(string s) => int.TryParse(s, out var i) ? i : null;
}
