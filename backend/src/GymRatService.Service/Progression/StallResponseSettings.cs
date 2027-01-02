namespace GymRatService.Service.Progression;

public sealed record StallResponseSettings
{
    public static StallResponseSettings Default { get; } = new();

    public decimal VolumeReductionFraction { get; init; } = 0.33m;

    public TimeSpan VolumeReliefDuration { get; init; } = TimeSpan.FromDays(6.5);

    public TimeSpan PendingVolumeReliefLifetime { get; init; } = TimeSpan.FromDays(28);

    public int ConsecutiveStalledReadings { get; init; } = 2;

    public int ClimbLookbackExposures { get; init; } = 2;

    public int ConsecutiveStruggleSessions { get; init; } = 2;

    public int SessionsBetweenReliefs { get; init; } = 3;

    public int SessionsForFlatWithoutEffort { get; init; } = 6;

    public TimeSpan MinimumTimeBetweenLighterWeeks { get; init; } = TimeSpan.FromDays(27.5);

    public int LoadStepsDown { get; init; } = 1;

    public decimal MinimumLoadDropStepFraction { get; init; } = 0.5m;
}
