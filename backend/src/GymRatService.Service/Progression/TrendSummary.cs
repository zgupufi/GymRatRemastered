namespace GymRatService.Service.Progression;

public sealed record TrendSummary(
    StallTrend Trend,
    IReadOnlyList<StallEvidence> Evidence,
    int ComparableExposureCount,
    IReadOnlyList<DatedExposure> EvidenceExposuresOldestFirst,
    DateTimeOffset? RestartedAt = null);
