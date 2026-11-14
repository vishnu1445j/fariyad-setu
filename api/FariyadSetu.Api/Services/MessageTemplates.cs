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

    /// <summary>The template's "channels" list (chat, push, sms); empty if unknown.</summary>
    IReadOnlyList<string> Channels(string templateKey);

    /// <summary>The template's "audience": citizen, officer, tdo or ddo; null if unknown.</summary>
    string? Audience(string templateKey);

    string Version { get; }
}

public partial class MessageTemplates : IMessageTemplates
{
    private readonly Dictionary<string, Dictionary<string, string>> _events = new();
    private readonly Dictionary<string, IReadOnlyList<string>> _channels = new();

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
                if (f.Name == "channels" && f.Value.ValueKind == JsonValueKind.Array)
                {
                    _channels[ev.Name] = f.Value.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
                }
            }
            _events[ev.Name] = fields;
        }
    }

    public static MessageTemplates FromDataDir(string dataDir) => new(Path.Combine(dataDir, "templates.json"));

    public IReadOnlyList<string> Channels(string templateKey) =>
        _channels.TryGetValue(templateKey, out var c) ? c : Array.Empty<string>();

    public string? Audience(string templateKey) =>
        _events.TryGetValue(templateKey, out var f) && f.TryGetValue("audience", out var a) ? a : null;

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
