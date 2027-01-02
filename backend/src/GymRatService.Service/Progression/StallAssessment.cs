namespace GymRatService.Service.Progression;

public sealed record StallAssessment(
    StallTrend Trend,
    IReadOnlyList<TrendExposure> ComparableExposuresOldestFirst,
    IReadOnlyList<StallEvidence> Evidence);
