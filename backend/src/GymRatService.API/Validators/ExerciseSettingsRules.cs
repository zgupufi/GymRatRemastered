using GymRatService.Common.Constants;
using GymRatService.Common.Enums;
using GymRatService.Service.Progression;

namespace GymRatService.API.Validators;

public static class ExerciseSettingsRules
{
    public const int MinimumTargetSets = 1;

    public const int MaximumTargetSets = 20;

    public const int MinimumReps = RepRanges.Minimum;

    public const int MaximumReps = RepRanges.Maximum;

    public static bool IsAllowedStep(decimal? weightStepKg) => weightStepKg is null || WeightSteps.Allowed.Contains(weightStepKg.Value);

    public static bool IsAllowedProposedStep(decimal? weightStepKg) =>
        IsAllowedStep(weightStepKg)
        || WeightStepSettings.Default.PoundCandidates.Any(step => WeightUnitConversion.ToKilograms(step, WeightUnit.Pounds) == weightStepKg);
}
