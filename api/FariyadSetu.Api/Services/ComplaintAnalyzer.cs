using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Services;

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
    string? RawJson = null);

public interface IComplaintAnalyzer
{
    Task<ComplaintAnalysis> AnalyzeAsync(ComplaintAnalysisRequest request, CancellationToken ct = default);
}

public record ComplaintAnalysisRequest(
    string Text,
    string? SubCategoryCodeHint = null,
    string? VillageCodeHint = null);

/// <summary>
/// The Step 2 analyser: it trusts whatever the operator typed, and admits it knows nothing
/// when nothing was typed.
///
/// This exists so the ticket pipeline is complete before the AI service is built. In Step 4
/// an HTTP client for POST /ai/analyze replaces it, and nothing else has to change: the
/// confidence rule, the triage queue and the ai_prediction row already work.
/// </summary>
public class ManualComplaintAnalyzer : IComplaintAnalyzer
{
    /// <summary>CLAUDE.md section 6: at or above this we route automatically, below it a human looks.</summary>
    public const double AutoRouteThreshold = 0.75;

    public const string EngineName = "manual";

    public Task<ComplaintAnalysis> AnalyzeAsync(ComplaintAnalysisRequest request, CancellationToken ct = default)
    {
        // An operator who picked the subject themselves is as certain as it gets.
        if (!string.IsNullOrWhiteSpace(request.SubCategoryCodeHint))
        {
            return Task.FromResult(new ComplaintAnalysis(
                SubCategoryCode: request.SubCategoryCodeHint,
                Priority: null,                       // fall back to the routing rule's priority
                VillageCode: request.VillageCodeHint,
                Confidence: 1.0,
                Engine: EngineName,
                ModelVersion: "manual-entry",
                SummaryGu: null,
                SummaryEn: null));
        }

        // No subject and no AI yet: straight to the triage queue, which is the honest answer.
        return Task.FromResult(new ComplaintAnalysis(
            SubCategoryCode: null,
            Priority: null,
            VillageCode: request.VillageCodeHint,
            Confidence: 0.0,
            Engine: "none",
            ModelVersion: "none",
            SummaryEn: "No classifier configured yet - the AI service arrives in Step 4."));
    }
}
