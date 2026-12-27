namespace GymRatService.Service.Progression;

public sealed record StallDetectionSettings
{
    public static StallDetectionSettings Default { get; } = new();

    public int MaximumComparableRepDifference { get; init; } = 2;

    public int MaximumComparableRepsInReserveDifference { get; init; } = 2;

    public int MinimumComparableExposures { get; init; } = 3;

    public int FlatExposures { get; init; } = 4;

    public int NewBestLookbackExposures { get; init; } = 3;

    public int MinimumExposuresSinceHeavierLoad { get; init; } = 3;

    public int ConsecutiveRisesToClimb { get; init; } = 2;

    public int MinimumFlatExposuresWithEffort { get; init; } = 3;

    public int MaximumInformativeRepsInReserve { get; init; } = SetScoringSettings.Default.MaximumHighQualityRepsInReserve;

    public int DeclineBaselineExposures { get; init; } = 2;

    public int RepeatedDeclineCount { get; init; } = 2;

    public int HighEffortRepsInReserve { get; init; } = 1;

    public decimal MeaningfulStrengthChangeFraction { get; init; } = 0.01m;

    public int MinimumRepChange { get; init; } = 1;

    public decimal MeaningfulDeclineFraction { get; init; } = 0.03m;

    public int MeaningfulDeclineRepsWithoutWeight { get; init; } = 2;

    public decimal MinimumEffortSetShare { get; init; } = 0.5m;

    public int EarlierStalledReadingsForAFlatRun { get; init; }
}
