using GymRatService.Common.Constants;
using GymRatService.Common.Enums;

namespace GymRatService.Service.Progression;

public static class CoachProposalPolicy
{
    public static IReadOnlyList<CoachChangeType> AllowedChanges(
        CoachPattern? pattern, CoachExerciseSettings current, CoachProposalSettings settings, WeightUnit unit = WeightUnit.Kilograms) =>
        ChangesFor(pattern).Where(change => IsPossible(change, current, settings, unit)).ToList();

    public static bool Allows(
        CoachPattern? pattern,
        CoachExerciseSettings current,
        CoachExerciseSettings proposed,
        CoachProposalSettings settings,
        IReadOnlySet<CoachChangeType>? refused = null,
        WeightUnit unit = WeightUnit.Kilograms) =>
        AllowedChanges(pattern, current, settings, unit)
            .Any(change => refused?.Contains(change) != true && IsWithinBounds(change, current, proposed, settings, unit));

    private static CoachChangeType[] ChangesFor(CoachPattern? pattern) => pattern switch
    {
        CoachPattern.StalledAtLimit =>
            [CoachChangeType.FewerSets, CoachChangeType.WiderReps, CoachChangeType.RaiseEffortTarget, CoachChangeType.SwapVariant],
        CoachPattern.Stalled => [CoachChangeType.ShiftReps, CoachChangeType.SmallerStep, CoachChangeType.SwapVariant],
        CoachPattern.DecliningAtLimit => [CoachChangeType.FewerSets, CoachChangeType.RaiseEffortTarget],
        CoachPattern.FrequentFailure => [CoachChangeType.RaiseEffortTarget],
        CoachPattern.RepeatedJointAche => [CoachChangeType.SwapVariant],
        _ => [],
    };

    private static bool IsPossible(
        CoachChangeType change, CoachExerciseSettings current, CoachProposalSettings settings, WeightUnit unit) => change switch
    {
        CoachChangeType.FewerSets => current.Sets > settings.SetReduction,
        CoachChangeType.WiderReps => current.RepsMin > RepRanges.Minimum || current.RepsMax < RepRanges.Maximum,
        CoachChangeType.RaiseEffortTarget => current.RirMin < EffortZones.Maximum || current.RirMax < EffortZones.Maximum,
        CoachChangeType.SmallerStep => NextSmallerStep(current.WeightStepKg, unit) is not null,
        _ => true,
    };

    private static bool IsWithinBounds(
        CoachChangeType change, CoachExerciseSettings current, CoachExerciseSettings proposed, CoachProposalSettings settings, WeightUnit unit) =>
        proposed != current && change switch
        {
            CoachChangeType.FewerSets => proposed == current with { Sets = current.Sets - settings.SetReduction },
            CoachChangeType.WiderReps => ChangesOnlyReps(current, proposed, settings)
                && proposed.RepsMin <= current.RepsMin
                && proposed.RepsMax >= current.RepsMax,
            CoachChangeType.ShiftReps => ChangesOnlyReps(current, proposed, settings)
                && proposed.RepsMax - proposed.RepsMin >= current.RepsMax - current.RepsMin,
            CoachChangeType.RaiseEffortTarget => proposed == current with { RirMin = proposed.RirMin, RirMax = proposed.RirMax }
                && IsRaise(current.RirMin, proposed.RirMin, settings)
                && IsRaise(current.RirMax, proposed.RirMax, settings),
            CoachChangeType.SmallerStep => proposed == current with { WeightStepKg = proposed.WeightStepKg }
                && proposed.WeightStepKg == NextSmallerStep(current.WeightStepKg, unit),
            _ => false,
        };

    private static bool ChangesOnlyReps(CoachExerciseSettings current, CoachExerciseSettings proposed, CoachProposalSettings settings) =>
        proposed == current with { RepsMin = proposed.RepsMin, RepsMax = proposed.RepsMax }
        && Math.Abs(proposed.RepsMin - current.RepsMin) <= settings.MaximumRepShift
        && Math.Abs(proposed.RepsMax - current.RepsMax) <= settings.MaximumRepShift;

    private static bool IsRaise(int current, int proposed, CoachProposalSettings settings) =>
        proposed >= current && proposed - current <= settings.MaximumEffortRaise;

    public static decimal? NextSmallerStep(decimal stepKg, WeightUnit unit)
    {
        var current = WeightUnitConversion.FromKilograms(stepKg, unit);
        var smaller = WeightStepSettings.Default.CandidatesFor(unit).Where(candidate => candidate < current).ToList();

        return smaller.Count > 0 ? WeightUnitConversion.ToKilograms(smaller.Max(), unit) : null;
    }
}
