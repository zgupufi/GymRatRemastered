namespace GymRatService.Service.Progression;

public sealed record TrainingLoadSettings
{
    public static TrainingLoadSettings Default { get; } = new();

    public TimeSpan RecentWindow { get; init; } = TimeSpan.FromDays(7);

    public TimeSpan BaselineWindow { get; init; } = TimeSpan.FromDays(28);

    public int MinimumActiveBaselineWeeks { get; init; } = 3;

    public decimal MinimumKnownLoadShare { get; init; } = 0.8m;

    public int FailureRepsInReserve { get; init; }

    public int EarlyLimitLookbackSessions { get; init; } = 3;

    public SessionRatingSettings SessionRating { get; init; } = SessionRatingSettings.Default;
}
