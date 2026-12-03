using GymRatService.Common.Constants;

namespace GymRatService.API.Validators;

public static class ExerciseSettingsRules
{
    public const int MinimumTargetSets = 1;

    public const int MaximumTargetSets = 20;

    public const int MinimumReps = RepRanges.Minimum;

    public const int MaximumReps = RepRanges.Maximum;

    public static bool IsAllowedStep(decimal? weightStepKg) => weightStepKg is null || WeightSteps.Allowed.Contains(weightStepKg.Value);
}
