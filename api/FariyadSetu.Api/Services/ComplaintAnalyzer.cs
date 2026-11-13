using System.Text.Json;
using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Services;

/// <summary>One of the analyser's top suggestions, shown to the operator in the triage queue.</summary>
public record AnalysisSuggestion(string SubCategoryCode, string NameGu, double Confidence);

/// <summary>What the analyser worked out about a complaint.</summary>
public record ComplaintAnalysis(
    string? SubCategoryCode,
    Priority? Priority,
    string? VillageCode,
    double Confidence,
    string Engine,
    string ModelVersion,
    string? SummaryGu = null,
    string? SummaryEn = null,
    string? SafetyOverrideCode = null,
    string? VillageCandidatesJson = null,
    string? EntitiesJson = null,
    string? RawJson = null,
    // The Gujarati text - differs from what was typed only when it arrived Romanised.
    string? TextGu = null,
    IReadOnlyList<AnalysisSuggestion>? Suggestions = null);

public interface IComplaintAnalyzer
{
    Task<ComplaintAnalysis> AnalyzeAsync(ComplaintAnalysisRequest request, CancellationToken ct = default);
}

public record ComplaintAnalysisRequest(
    string Text,
    string? SubCategoryCodeHint = null,
    string? VillageCodeHint = null);

/// <summary>
/// Trusts whatever the operator chose, and admits it knows nothing when nothing was chosen.
/// Used directly in tests, and by <see cref="AiComplaintAnalyzer"/> as its fallback.
/// </summary>
public class ManualComplaintAnalyzer : IComplaintAnalyzer
{
    /// <summary>CLAUDE.md section 6: at or above this we route automatically, below it a human looks.</summary>
    public const double AutoRouteThreshold = 0.75;

    public const string EngineName = "manual";

    public Task<ComplaintAnalysis> AnalyzeAsync(ComplaintAnalysisRequest request, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(request.SubCategoryCodeHint))
        {
            return Task.FromResult(new ComplaintAnalysis(
                SubCategoryCode: request.SubCategoryCodeHint,
                Priority: null,                       // fall back to the routing rule's priority
                VillageCode: request.VillageCodeHint,
                Confidence: 1.0,
                Engine: EngineName,
                ModelVersion: "manual-entry"));
        }

        return Task.FromResult(new ComplaintAnalysis(
            SubCategoryCode: null,
            Priority: null,
            VillageCode: request.VillageCodeHint,
            Confidence: 0.0,
            Engine: "none",
            ModelVersion: "none",
            SummaryEn: "No classifier available."));
    }
}

/// <summary>
/// The real analyser: asks the AI service (POST /ai/analyze).
///
///  - If the operator picked a sub-category, that choice stands at confidence 1.0 - but the AI
///    is still asked, because its safety rules may raise the priority to P1, and its summary
///    and village suggestion are useful either way.
///  - If the AI service is down, the operator's choice still works, and a complaint with no
///    choice goes to the triage queue. Filing a complaint never fails because port 8000 is
///    not answering.
/// </summary>
public class AiComplaintAnalyzer : IComplaintAnalyzer
{
    private readonly IAiClient _ai;
    private readonly ManualComplaintAnalyzer _manual = new();
    private readonly ILogger<AiComplaintAnalyzer> _log;

    public AiComplaintAnalyzer(IAiClient ai, ILogger<AiComplaintAnalyzer> log)
    {
        _ai = ai;
        _log = log;
    }

    public async Task<ComplaintAnalysis> AnalyzeAsync(ComplaintAnalysisRequest request, CancellationToken ct = default)
    {
        AiAnalyzeResponse ai;
        try
        {
            ai = await _ai.AnalyzeAsync(request.Text, ct);
        }
        catch (AiUnavailableException ex)
        {
            _log.LogWarning("AI analysis unavailable, using {Fallback}: {Error}",
                request.SubCategoryCodeHint is null ? "triage" : "the operator's choice", ex.Message);
            var fallback = await _manual.AnalyzeAsync(request, ct);
            return fallback with
            {
                Engine = request.SubCategoryCodeHint is null ? "ai-unavailable" : fallback.Engine,
                SummaryEn = "AI service unavailable - " + (request.SubCategoryCodeHint is null
                    ? "sent to the triage queue." : "the operator's classification was used.")
            };
        }

        var operatorChose = !string.IsNullOrWhiteSpace(request.SubCategoryCodeHint);

        // A village the AI is sure of, unless the caller already knew.
        var village = request.VillageCodeHint
                      ?? ai.VillageCandidates.FirstOrDefault(v => v.Accepted)?.Code;

        return new ComplaintAnalysis(
            SubCategoryCode: operatorChose ? request.SubCategoryCodeHint : ai.SubCategory,
            Priority: ParsePriority(ai.Priority),
            VillageCode: village,
            // AutoRoute already folds in the 0.75 rule on the AI side; this keeps the number honest.
            Confidence: operatorChose ? 1.0 : ai.Confidence,
            Engine: operatorChose ? $"manual+{ai.Engine}" : ai.Engine,
            ModelVersion: ai.ModelVersion,
            SummaryGu: ai.SummaryGu,
            SummaryEn: ai.SummaryEn,
            SafetyOverrideCode: ai.SafetyOverride?.Code,
            VillageCandidatesJson: JsonSerializer.Serialize(ai.VillageCandidates, AiClient.Json),
            EntitiesJson: JsonSerializer.Serialize(ai.Entities, AiClient.Json),
            RawJson: JsonSerializer.Serialize(ai, AiClient.Json),
            TextGu: ai.TextGu,
            Suggestions: ai.Suggestions
                .Select(s => new AnalysisSuggestion(s.SubCategory, s.NameGu, s.Confidence))
                .ToList());
    }

    private static Priority? ParsePriority(string? p) =>
        Enum.TryParse<Priority>(p, ignoreCase: true, out var v) ? v : null;
}
