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
    IReadOnlyList<ServedSession>? ServedOldestFirst = null)
{
    public IReadOnlyList<SessionStrengthPoint> TrendPointsOldestFirst =>
        TrendRestartsAt is { } restartsAt
            ? (TrendWindowOldestFirst ?? PointsOldestFirst).Where(point => point.StartedAt >= restartsAt).ToList()
            : TrendWindowOldestFirst ?? PointsOldestFirst;

    public StrengthState ForRepRange(int repsMin, int tolerance)
    {
        bool Comparable(SessionStrengthPoint point) => point.PlannedRepsMin is not { } planned || Math.Abs(planned - repsMin) <= tolerance;

        return this with
        {
            PointsOldestFirst = PointsOldestFirst.Where(Comparable).ToList(),
            TrendWindowOldestFirst = TrendWindowOldestFirst?.Where(Comparable).ToList(),
        };
    }

    public IReadOnlyList<ServedSession> Served =>
        ServedOldestFirst ?? PointsOldestFirst.Select(point => new ServedSession(point.StartedAt, point.ServedReason)).ToList();
}
