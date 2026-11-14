using System.Text.Json;
using System.Text.RegularExpressions;

namespace FariyadSetu.Api.Services;

/// <summary>
/// The citizen and officer message texts in data/templates.json (CLAUDE.md section 7).
/// Loaded once at startup. Step 7 uses the chat texts; Step 8 adds push and SMS from the same file.
/// </summary>
public interface IMessageTemplates
{
    /// <summary>
    /// The text of one template field (e.g. "chat_gu", "sms_en") with its {placeholders}
    /// filled in; null if the template or the field does not exist. Unknown placeholders
    /// become "-" so a missing value never shows up as raw braces.
    /// </summary>
    string? Render(string templateKey, string field, IReadOnlyDictionary<string, string?> values);

    bool Has(string templateKey, string field);

    string Version { get; }
}

public partial class MessageTemplates : IMessageTemplates
{
    private readonly Dictionary<string, Dictionary<string, string>> _events = new();

    public string Version { get; } = "unknown";

    public MessageTemplates(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.TryGetProperty("version", out var v)) Version = v.GetString() ?? "unknown";

        foreach (var ev in doc.RootElement.GetProperty("events").EnumerateObject())
        {
            var fields = new Dictionary<string, string>();
            foreach (var f in ev.Value.EnumerateObject())
            {
                if (f.Value.ValueKind == JsonValueKind.String) fields[f.Name] = f.Value.GetString()!;
            }
            _events[ev.Name] = fields;
        }
    }

    public static MessageTemplates FromDataDir(string dataDir) => new(Path.Combine(dataDir, "templates.json"));

    public bool Has(string templateKey, string field) =>
        _events.TryGetValue(templateKey, out var f) && f.ContainsKey(field);

    public string? Render(string templateKey, string field, IReadOnlyDictionary<string, string?> values)
    {
        if (!_events.TryGetValue(templateKey, out var fields) || !fields.TryGetValue(field, out var text)) return null;

        return Placeholder().Replace(text, m =>
            values.TryGetValue(m.Groups[1].Value, out var value) && !string.IsNullOrWhiteSpace(value) ? value : "-");
    }

    [GeneratedRegex(@"\{([a-z0-9_]+)\}")]
    private static partial Regex Placeholder();
}
