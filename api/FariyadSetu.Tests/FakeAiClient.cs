using System.Text.Json;
using FariyadSetu.Api.Services;

namespace FariyadSetu.Tests;

/// <summary>
/// The Python AI service, faked. The real thresholds and classifier are tested in ai/tests
/// with pytest; here we only care what the API DOES with an answer.
///
/// Similarity is deliberately crude: identical text (after trimming) scores 0.99, anything
/// else 0.20. That is enough to drive the linking logic without re-implementing embeddings.
/// </summary>
public class FakeAiClient : IAiClient
{
    public Func<string, AiAnalyzeResponse>? Analyze { get; set; }
    public bool Down { get; set; }
    public List<(string Text, int Candidates)> SimilarCalls { get; } = new();

    public static readonly float[] Vector = { 1f, 0f, 0f };
    public const string Model = "fake-embedder";

    public Task<AiAnalyzeResponse> AnalyzeAsync(string text, CancellationToken ct = default)
    {
        if (Down || Analyze is null) throw new AiUnavailableException("fake: down");
        return Task.FromResult(Analyze(text));
    }

    public Task<AiSimilarResponse> SimilarAsync(string text, IReadOnlyList<AiSimilarCandidate> candidates, CancellationToken ct = default)
    {
        if (Down) throw new AiUnavailableException("fake: down");
        SimilarCalls.Add((text, candidates.Count));

        var matches = candidates
            .Select(c =>
            {
                var score = string.Equals(c.Text?.Trim(), text.Trim(), StringComparison.Ordinal) ? 0.99 : 0.20;
                return new AiSimilarMatch(c.TicketId, score, score >= 0.85);
            })
            .OrderByDescending(m => m.Score)
            .ToList();

        return Task.FromResult(new AiSimilarResponse(Vector, Model, Vector.Length, 0.85, candidates.Count, 0, matches));
    }

    public Task<AiTranscript> TranscribeAsync(Stream audio, string fileName, string contentType, string? hint, CancellationToken ct = default)
    {
        if (Down) throw new AiUnavailableException("fake: down");
        return Task.FromResult(new AiTranscript("અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", 0.3, "demo-transcript", true, new()));
    }

    public Task<AiTranscript> OcrAsync(Stream image, string fileName, string contentType, string? hint, CancellationToken ct = default)
    {
        if (Down) throw new AiUnavailableException("fake: down");
        return Task.FromResult(new AiTranscript("ચાર દિવસથી પાણી આવતું નથી", 1.0, "demo-scan-transcript", true, new()));
    }

    public Task<JsonElement> HealthAsync(CancellationToken ct = default) =>
        Down ? throw new AiUnavailableException("fake: down") : Task.FromResult(JsonDocument.Parse("{\"status\":\"ok\"}").RootElement);

    /// <summary>An answer shaped like the real /ai/analyze response.</summary>
    public static AiAnalyzeResponse Answer(
        string? sub, double confidence, string? priority = null, string? village = null,
        string engine = "rules", string? safety = null, string? textGu = null) =>
        new(
            Category: null,
            SubCategory: sub,
            Priority: priority,
            Confidence: confidence,
            AutoRoute: sub is not null && confidence >= 0.75,
            VillageCandidates: village is null ? new() : new() { new AiVillageCandidate(village, "ગામ", "Village", 95, true) },
            Entities: new AiEntities(null, new(), new()),
            SummaryGu: "સારાંશ",
            SummaryEn: "summary",
            TextGu: textGu ?? "",
            Script: "gujarati",
            Engine: engine,
            ModelVersion: $"{engine}:test",
            SafetyOverride: safety is null ? null : new AiSafety(safety, "જોખમ", "danger", "evidence"),
            Suggestions: sub is null ? new() : new() { new AiSuggestion(sub, "x", "ગુજ", "En", confidence) },
            FallbackReason: null,
            ProcessingMs: 1);
}
