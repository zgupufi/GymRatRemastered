using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record StrengthStateSettings
{
    public const int MinimumSessionWindow = 6;

    public const int MaximumSessionWindow = 10;

    private readonly int _sessionWindow = 8;

    public static StrengthStateSettings Default { get; } = new();

    public int SessionWindow
    {
        get => _sessionWindow;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, MinimumSessionWindow);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaximumSessionWindow);

            _sessionWindow = value;
        }
    }

    public SetScoringSettings SetScoring { get; init; } = SetScoringSettings.Default;

    public decimal HighQualityWeight { get; init; } = 1m;

    public decimal MediumQualityWeight { get; init; } = 0.6m;

    public decimal LowQualityWeight { get; init; } = 0.25m;

    public decimal MinimumWorkingLoadFraction { get; init; } = 0.70m;

    public int MaximumEffortRepsInReserve { get; init; }

    public decimal ImplausibleLoadRatio { get; init; } = 8m;

    public int MinimumOtherSetsToRejectALoad { get; init; } = 2;

    public int BreakDaysRestartingTheTrend { get; init; } = 28;

    public decimal SetStrengthRatioLimit { get; init; } = 2m;

    public decimal SessionStrengthRatioLimit { get; init; } = 3m;

    public int MinimumEarlierSessionsToDropASession { get; init; } = 3;

    public decimal RecencyDecay { get; init; } = 0.8m;

    public decimal OutlierBandFraction { get; init; } = 0.10m;

    public int MinimumSessionsForOutlierLimit { get; init; } = 3;

    public int LoadedSessions { get; init; } = 32;

    public int RecentSessionsForRirBasis { get; init; } = 3;

    public int MinimumSessionsForMediumConfidence { get; init; } = 3;

    public int MinimumSessionsForHighConfidence { get; init; } = 5;

    public decimal MinimumEffortSessionShare { get; init; } = 0.5m;
}
