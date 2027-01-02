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
    public int? PlannedSets { get; init; }

    public bool IsRelief => ReliefReasons.Contains(ServedReason);

    public bool WasLighter => IsRelief
        && !(ServedReason == ProgressionReason.ReducedVolume && PlannedSets is { } planned && Sets.Count >= planned);
}
