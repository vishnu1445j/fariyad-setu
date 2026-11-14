namespace FariyadSetu.Api.Dtos;

// The DDO dashboard (CLAUDE.md section 8, screen 4). Every number is over the complaints
// RECEIVED in the selected period, after the taluka / branch / category filters.

public record DashboardFilterDto(
    DateOnly From,
    DateOnly To,
    string? Taluka,
    string? Branch,
    string? Category,
    // True when a TDO's dashboard was narrowed to their own taluka whatever they asked for.
    bool ScopedToOwnTaluka);

public record KpiDto(
    int Received,
    int Duplicates,
    int Pending,
    int Disposed,
    int OverdueNow,
    int PendingP1,
    // The headline: complaints disposed on time, or still within their deadline, as a share of
    // all complaints with a deadline. Duplicates excluded - they share the original's desk.
    double? WithinSlaPct,
    // Of the disposed only: how many were disposed by their deadline.
    double? DisposedOnTimePct,
    double? AvgDaysToDispose,
    double? ReopenedPct,
    double? SatisfactionPct,
    int FeedbackCount);

public record AgeingBucketDto(string Key, string LabelGu, string LabelEn, int Count);

public record MatrixDto(
    IReadOnlyList<MatrixAxisDto> Talukas,
    IReadOnlyList<MatrixAxisDto> Categories,
    IReadOnlyList<MatrixCellDto> Cells);

public record MatrixAxisDto(string Code, string NameGu, string NameEn);

public record MatrixCellDto(string TalukaCode, string CategoryCode, int Total, int Pending, int Overdue);

public record HeatmapPointDto(
    string VillageCode, string NameGu, string NameEn, string? TalukaNameGu,
    double Lat, double Lng,
    int Total, int Pending, int Overdue, int Duplicates,
    string? TopCategoryCode, bool IsSample);

public record PendencyRowDto(
    string Key,
    string NameGu,
    string NameEn,
    string? BranchNameGu,
    string? JurisdictionNameGu,
    int Pending,
    int Overdue,
    int DueToday,
    int AvgPercentUsed,
    DateTimeOffset? OldestCreatedAt);

public record HotspotDto(
    string VillageCode, string VillageNameGu, string VillageNameEn, string? TalukaNameGu,
    string SubCategoryCode, string SubCategoryNameGu, string SubCategoryNameEn, string? CategoryCode,
    int Complaints, int Pending, int Duplicates, int P1,
    DateTimeOffset FirstAt, DateTimeOffset LastAt);

public record AiHealthDto(
    int Analysed,
    IReadOnlyList<EngineShareDto> Engines,
    // Routed with no human: an AI answer at confidence >= 0.75.
    double? AutoRoutePct,
    double? AvgConfidence,
    int TriageBacklog,
    int SafetyOverrides,
    // What the AI service says right now: live engine or keyword / demo fallback.
    object? Service);

public record EngineShareDto(string Engine, int Count);

/// <summary>Everything on the dashboard in one answer, from one snapshot of the view.</summary>
public record DashboardDto(
    DashboardFilterDto Filter,
    DateTimeOffset? DataAsOf,
    KpiDto Kpis,
    IReadOnlyList<AgeingBucketDto> Ageing,
    MatrixDto Matrix,
    IReadOnlyList<HeatmapPointDto> Heatmap,
    IReadOnlyList<PendencyRowDto> PendencyByOfficer,
    IReadOnlyList<PendencyRowDto> PendencyByBranch,
    IReadOnlyList<HotspotDto> Hotspots,
    AiHealthDto Ai);

public record DashboardOptionsDto(
    IReadOnlyList<MatrixAxisDto> Talukas,
    IReadOnlyList<MatrixAxisDto> Branches,
    IReadOnlyList<MatrixAxisDto> Categories);
