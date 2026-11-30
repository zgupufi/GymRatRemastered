namespace GymRatService.Service.Progression;

public enum StrengthConfidence
{
    Low,
    Medium,
    High,
}

public enum StrengthConfidenceReason
{
    NoLoadEstimate,
    NoRirEvidence,
    LimitedHistory,
    LimitedExactEvidence,
    RepeatedHighQualityEvidence,
}

public sealed record StrengthSession(DateTimeOffset StartedAt, IReadOnlyList<LoggedSet> Sets);

public sealed record StrengthSessionPoint(
    DateTimeOffset StartedAt,
    decimal? EstimateKg,
    bool HasRirEvidence,
    bool HasHighQualityExactEstimate,
    int RirZeroSetCount);

public sealed record RollingStrengthState(
    decimal? EstimateKg,
    StrengthConfidence Confidence,
    StrengthConfidenceReason ConfidenceReason,
    IReadOnlyList<StrengthSessionPoint> Points)
{
    public int ExposureCount => Points.Count;
    public int RirZeroSetCount => Points.Sum(point => point.RirZeroSetCount);
}
