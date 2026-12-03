namespace GymRatService.Service.Progression;

public sealed record ProgressionRules
{
    public static ProgressionRules Default { get; } = new();

    public StallDetectionSettings StallDetection { get; init; } = StallDetectionSettings.Default;

    public StallResponseSettings StallResponse { get; init; } = StallResponseSettings.Default;

    public DeloadSettings Deload { get; init; } = DeloadSettings.Default;

    public ReadinessSettings Readiness { get; init; } = ReadinessSettings.Default;

    public int MinimumAnchorReps { get; init; } = SetScoringSettings.Default.MinimumBackOffReferenceReps;

    public int FailureRepsInReserve { get; init; }

    public int MinimumRepeatedLimitSets { get; init; } = 2;

    public int MaximumStepsDown { get; init; } = 2;

    public decimal MaximumLoadDropFraction { get; init; } = 0.10m;

    public decimal MinimumGridIncreaseFraction { get; init; } = 0.5m;

    public decimal MaximumSingleStepDropFraction { get; init; } = 0.25m;

    public decimal MinimumReplacementLoadFraction { get; init; } = StrengthStateSettings.Default.MinimumWorkingLoadFraction;
}
