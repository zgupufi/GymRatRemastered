namespace GymRatService.Service.Progression;

public sealed record SessionRatingSettings
{
    public static SessionRatingSettings Default { get; } = new();

    public TimeSpan RatingWindow { get; init; } = TimeSpan.FromHours(48);

    public TimeSpan PromptDelay { get; init; } = TimeSpan.FromMinutes(30);

    public TimeSpan MaximumTrustedDuration { get; init; } = TimeSpan.FromHours(4);
}
