namespace FariyadSetu.Api.Data;

/// <summary>
/// A very small CSV reader for the master files in /data.
///
/// Deliberately not a NuGet package: these files are ours, they are UTF-8, and the only
/// thing we need beyond splitting on commas is quoted fields containing commas - which the
/// Gujarati branch names do have. Adding a dependency for 40 lines was not worth it.
/// </summary>
public static class Csv
{
    /// <summary>Reads a file whose first line is the header, returning one dictionary per row.</summary>
    public static List<Dictionary<string, string>> ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Master data file not found: {path}. Run 'python data/generate_sample_data.py' first.", path);
        }
        return Read(File.ReadAllText(path));
    }

    public static List<Dictionary<string, string>> Read(string content)
    {
        var rows = SplitRows(content);
        var result = new List<Dictionary<string, string>>();
        if (rows.Count == 0) return result;

        var header = rows[0];

        foreach (var cells in rows.Skip(1))
        {
            if (cells.Count == 1 && string.IsNullOrWhiteSpace(cells[0])) continue;   // blank line

            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < header.Count; i++)
            {
                row[header[i].Trim()] = i < cells.Count ? cells[i] : "";
            }
            result.Add(row);
        }
        return result;
    }

    private static List<List<string>> SplitRows(string content)
    {
        var rows = new List<List<string>>();
        var cells = new List<string>();
        var cell = new System.Text.StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < content.Length; i++)
        {
            var c = content[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    // "" inside a quoted field is a literal quote.
                    if (i + 1 < content.Length && content[i + 1] == '"') { cell.Append('"'); i++; }
                    else inQuotes = false;
                }
                else cell.Append(c);
                continue;
            }

            switch (c)
            {
                case '"':
                    inQuotes = true;
                    break;
                case ',':
                    cells.Add(cell.ToString());
                    cell.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    cells.Add(cell.ToString());
                    cell.Clear();
                    rows.Add(cells);
                    cells = new List<string>();
                    break;
                default:
                    cell.Append(c);
                    break;
            }
        }

        if (cell.Length > 0 || cells.Count > 0)
        {
            cells.Add(cell.ToString());
            rows.Add(cells);
        }
        return rows;
    }

    public static bool Bool(this Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var v) && v.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

    public static string Str(this Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var v) ? v.Trim() : "";

    public static string? StrOrNull(this Dictionary<string, string> row, string key)
    {
        var v = row.Str(key);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    public static int Int(this Dictionary<string, string> row, string key, int fallback = 0) =>
        int.TryParse(row.Str(key), out var v) ? v : fallback;

    public static double Double(this Dictionary<string, string> row, string key, double fallback = 0) =>
        double.TryParse(row.Str(key), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
