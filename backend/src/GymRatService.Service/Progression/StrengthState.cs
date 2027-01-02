using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record StrengthState(
    RollingEstimate? Estimate,
    StrengthConfidence Confidence,
    IReadOnlyList<StrengthConfidenceReason> ConfidenceReasons,
    IReadOnlyList<SessionStrengthPoint> PointsOldestFirst,
    int ExposureCount,
    int MaximumEffortSetCount,
    DateTimeOffset? TrendRestartsAt = null,
    IReadOnlyList<SessionStrengthPoint>? TrendWindowOldestFirst = null,
    IReadOnlyList<ServedSession>? ServedOldestFirst = null,
    DateTimeOffset? LastSessionAt = null)
{
    public IReadOnlyList<SessionStrengthPoint> TrendPointsOldestFirst =>
        TrendRestartsAt is { } restartsAt
            ? (TrendWindowOldestFirst ?? PointsOldestFirst).Where(point => point.StartedAt >= restartsAt).ToList()
            : TrendWindowOldestFirst ?? PointsOldestFirst;

    public StrengthState WithPlannedSets(int plannedSets) =>
        this with
        {
            PointsOldestFirst = PointsOldestFirst.Select(point => point with { PlannedSets = plannedSets }).ToList(),
            TrendWindowOldestFirst = TrendWindowOldestFirst?.Select(point => point with { PlannedSets = plannedSets }).ToList(),
            ServedOldestFirst = Served,
        };

    public IReadOnlyList<ServedSession> Served =>
        ServedOldestFirst ?? PointsOldestFirst.Select(point => new ServedSession(point.StartedAt, point.ServedReason)).ToList();
}
