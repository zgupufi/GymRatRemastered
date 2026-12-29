using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public sealed record ProgressionRules
{
    public static ProgressionRules Default { get; } = new();

    public ProgressionProfileSettings Profiles { get; init; } = ProgressionProfileSettings.Default;

    public StallDetectionSettings StallDetection { get; init; } = StallDetectionSettings.Default;

    public StallResponseSettings StallResponse { get; init; } = StallResponseSettings.Default;

    public DeloadSettings Deload { get; init; } = DeloadSettings.Default;

    public ReadinessSettings Readiness { get; init; } = ReadinessSettings.Default;

    public int BreakDaysWithoutRaise { get; init; } = 28;

    public int BreakDaysLighter { get; init; } = 56;

    public decimal BreakLighterFraction { get; init; } = 0.10m;

    public int BreakDaysMuchLighter { get; init; } = 182;

    public decimal BreakMuchLighterFraction { get; init; } = 0.20m;

    public int RepRangeTolerance { get; init; } = 2;

    public decimal RepsLeftTolerance { get; init; } = 0.01m;

    public decimal MinimumRepsLeftToKeepAStep { get; init; } = 4m;

    public decimal MaximumFirstWeightIncreaseFraction { get; init; } = 0.10m;

    public int MinimumAnchorReps { get; init; } = SetScoringSettings.Default.MinimumBackOffReferenceReps;

    public int FailureRepsInReserve { get; init; }

    public int MinimumRepeatedLimitSets { get; init; } = 2;

    public decimal MaximumUnratedRaiseFraction { get; init; } = 0.05m;

    public decimal MaximumRepeatedEasyRaiseFraction { get; init; } = 0.10m;

    public int RepsAboveRangeToRaiseAnyway { get; init; } = 4;

    public int UnratedRepsBelowRangeToDropAtOnce { get; init; } = 3;

    public int MaximumStepsUp { get; init; } = 1;

    public decimal MaximumMultiStepIncreaseFraction { get; init; }

    public int MaximumStepsDown { get; init; } = 2;

    public decimal MaximumLoadDropFraction { get; init; } = 0.10m;

    public decimal MaximumSingleStepDropFraction { get; init; } = 0.25m;

    public decimal MinimumReplacementLoadFraction { get; init; } = StrengthStateSettings.Default.MinimumWorkingLoadFraction;

    public ProgressionRules PersonalisedFor(TrainingLevel level, ExerciseClassProfile exerciseClass)
    {
        var profile = Profiles.For(level, exerciseClass);

        return this with
        {
            MaximumStepsUp = profile.MaximumStepsUp,
            MaximumMultiStepIncreaseFraction = profile.MaximumMultiStepIncreaseFraction,
            StallDetection = StallDetection with
            {
                EarlierStalledReadingsForAFlatRun = profile.ExtraFlatSessions,
                MeaningfulStrengthChangeFraction = level == TrainingLevel.Beginner
                    ? Profiles.BeginnerMeaningfulStrengthChangeFraction
                    : StallDetection.MeaningfulStrengthChangeFraction,
            },
        };
    }
}
