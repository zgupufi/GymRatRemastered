using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record StrengthState(
    RollingEstimate? Estimate,
    StrengthConfidence Confidence,
    IReadOnlyList<StrengthConfidenceReason> ConfidenceReasons,
    IReadOnlyList<SessionStrengthPoint> PointsOldestFirst,
    int ExposureCount,
    int MaximumEffortSetCount,
    DateTimeOffset? TrendRestartsAt = null)
{
    public IReadOnlyList<SessionStrengthPoint> TrendPointsOldestFirst =>
        TrendRestartsAt is { } restartsAt
            ? PointsOldestFirst.Where(point => point.StartedAt >= restartsAt).ToList()
            : PointsOldestFirst;
}
