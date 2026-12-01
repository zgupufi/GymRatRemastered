using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record StrengthState(
    RollingEstimate? Estimate,
    StrengthConfidence Confidence,
    IReadOnlyList<StrengthConfidenceReason> ConfidenceReasons,
    IReadOnlyList<SessionStrengthPoint> PointsOldestFirst,
    int ExposureCount,
    int MaximumEffortSetCount);
