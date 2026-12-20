namespace GymRatService.Service.Progression;

public sealed record FatigueSettings
{
    public static FatigueSettings Default { get; } = new();

    public decimal RisingLoadRatio { get; init; } = 1.3m;

    public int RepeatedFailureSets { get; init; } = 3;

    public int RepeatedEarlyLimitSessions { get; init; } = 2;
}
