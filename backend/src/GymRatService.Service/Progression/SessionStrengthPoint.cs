using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record SessionStrengthPoint(
    DateTimeOffset StartedAt,
    IReadOnlyList<ScoredSet> Sets,
    IReadOnlyList<ScoredSet> TopSets,
    SessionEstimate? RirAdjusted,
    SessionEstimate? RepsAndLoad,
    int MaximumEffortSetCount,
    ProgressionReason? ServedReason = null,
    int? PlannedRepsMin = null)
{
    public bool IsRelief => ReliefReasons.Contains(ServedReason);
}
