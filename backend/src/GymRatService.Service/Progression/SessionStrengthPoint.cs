namespace GymRatService.Service.Progression;

public sealed record SessionStrengthPoint(
    DateTimeOffset StartedAt,
    IReadOnlyList<ScoredSet> Sets,
    IReadOnlyList<ScoredSet> TopSets,
    SessionEstimate? RirAdjusted,
    SessionEstimate? RepsAndLoad,
    int MaximumEffortSetCount);
