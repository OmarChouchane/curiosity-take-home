using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;

namespace Boreal.Connector;

/// <summary>CSV files with a header row, read with CsvHelper into dictionaries keyed by column name.</summary>
public static class Csv
{
    /// <summary>A missing file reads as empty, so an export without a delta folder still loads.</summary>
    public static List<Dictionary<string, string>> Read(string path) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : [];

    public static List<Dictionary<string, string>> Parse(string text)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            MissingFieldFound = null,      // short rows: missing columns read as ""
            BadDataFound = null,           // a stray quote inside a field is kept as text
            IgnoreBlankLines = true,
        };
        using var csv = new CsvReader(new StringReader(text), config);
        var rows = new List<Dictionary<string, string>>();
        if (!csv.Read() || !csv.ReadHeader()) return rows;
        var header = csv.HeaderRecord!.Select(h => h.Trim().TrimStart('﻿')).ToArray();
        while (csv.Read())
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++)
                row[header[i]] = csv.TryGetField<string>(i, out var v) ? v ?? "" : "";
            rows.Add(row);
        }
        return rows;
    }

    public static string Get(this Dictionary<string, string> row, string column) =>
        row.TryGetValue(column, out var v) ? v.Trim() : "";
}
