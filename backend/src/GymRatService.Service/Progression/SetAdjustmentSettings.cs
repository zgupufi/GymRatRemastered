namespace GymRatService.Service.Progression;

public sealed record SetAdjustmentSettings
{
    public static SetAdjustmentSettings Default { get; } = new();

    public int MinimumRepsInReserve { get; init; } = SetScoringSettings.Default.MinimumRepsInReserve;

    public int MaximumRepsInReserve { get; init; } = SetScoringSettings.Default.MaximumRepsInReserve;

    public int FailureRepsInReserve { get; init; } = ProgressionRules.Default.FailureRepsInReserve;

    public decimal MaximumSingleStepDropFraction { get; init; } = ProgressionRules.Default.MaximumSingleStepDropFraction;

    public int MaximumFittedRepsToFailure { get; init; } = SetScoringSettings.Default.MaximumMediumQualityReps;

    public decimal MaximumLoadDropFraction { get; init; } = ProgressionRules.Default.MaximumLoadDropFraction;

    public decimal MaximumLoadRaiseFraction { get; init; } = 0.05m;

    public decimal MaximumSessionChangeFraction { get; init; } = 0.15m;

    public int StepsPerAdjustment { get; init; } = 1;
}
