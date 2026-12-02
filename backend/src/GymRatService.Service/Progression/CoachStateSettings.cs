namespace GymRatService.Service.Progression;

public sealed record CoachStateSettings
{
    public static CoachStateSettings Default { get; } = new();

    public int EvidenceExposureCount { get; init; } = 4;

    public int LoadDecimals { get; init; }

    public int RatioDecimals { get; init; } = 2;
}
