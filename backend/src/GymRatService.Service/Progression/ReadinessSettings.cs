using GymRatService.Common.Constants;

namespace GymRatService.Service.Progression;

public sealed record ReadinessSettings
{
    public static ReadinessSettings Default { get; } = new();

    public int HighestLowReadiness { get; init; } = 2;

    public int RepsInReserveRaise { get; init; } = 1;

    public int MaximumRepsInReserve { get; init; } = EffortZones.Maximum;

    public int RepeatedSessionsLeftOutOfTrend { get; init; } = 1;

    public bool IsLow(int? readiness) => readiness <= HighestLowReadiness;
}
