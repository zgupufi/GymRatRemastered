namespace GymRatService.Service.Progression;

public sealed record RollingStrengthSettings
{
    public static RollingStrengthSettings Default { get; } = new();

    public const int MinimumWindowSize = 6;
    public const int MaximumWindowSize = 10;

    public int WindowSize { get; init; } = 8;
    public int EffectiveWindowSize => Math.Clamp(WindowSize, MinimumWindowSize, MaximumWindowSize);

    public decimal WorkingLoadFraction { get; init; } = 0.85m;
    public decimal HighQualityWeight { get; init; } = 3m;
    public decimal MediumQualityWeight { get; init; } = 2m;
    public decimal LowQualityWeight { get; init; } = 1m;
    public decimal RecencyDecay { get; init; } = 0.8m;
    public decimal MaximumOutlierDeviation { get; init; } = 0.2m;
    public int MinimumOutlierSampleSize { get; init; } = 3;
    public int MinimumEvidenceSessions { get; init; } = 2;
    public int HighConfidenceSessions { get; init; } = 4;
}
