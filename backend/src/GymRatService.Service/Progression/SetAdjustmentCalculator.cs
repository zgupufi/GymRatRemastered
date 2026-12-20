namespace GymRatService.Service.Progression;

public static class SetAdjustmentCalculator
{
    public static SetAdjustmentPlan Calculate(ProgressionSettings settings, int plannedSets, bool allowsHeavier = true) =>
        Calculate(settings, plannedSets, SetAdjustmentSettings.Default, allowsHeavier);

    public static SetAdjustmentPlan Calculate(
        ProgressionSettings settings,
        int plannedSets,
        SetAdjustmentSettings adjustment,
        bool allowsHeavier = true)
    {
        var changeKg = settings.WeightStepKg * adjustment.StepsPerAdjustment;
        var triggers = Enumerable
            .Range(adjustment.MinimumRepsInReserve, adjustment.MaximumRepsInReserve - adjustment.MinimumRepsInReserve + 1)
            .Select(repsInReserve => Trigger(settings, repsInReserve, adjustment, allowsHeavier))
            .ToList();

        return new SetAdjustmentPlan(
            changeKg,
            changeKg / adjustment.MaximumSingleStepDropFraction,
            Math.Max(plannedSets - 1, 0),
            settings.RepsMin + settings.TargetRepsInReserve,
            adjustment.MaximumFittedRepsToFailure,
            adjustment.MaximumLoadDropFraction,
            adjustment.MaximumLoadRaiseFraction,
            adjustment.MaximumSessionChangeFraction,
            triggers);
    }

    private static SetAdjustmentTrigger Trigger(
        ProgressionSettings settings,
        int repsInReserve,
        SetAdjustmentSettings adjustment,
        bool allowsHeavier)
    {
        var lighterUpToReps = settings.RepsMin + settings.RirMin - repsInReserve - 1;
        var hasLighter = lighterUpToReps > 0;

        return new SetAdjustmentTrigger(
            repsInReserve,
            hasLighter ? lighterUpToReps : null,
            allowsHeavier && repsInReserve >= settings.RirMax ? settings.RepsMin : null,
            hasLighter && repsInReserve <= adjustment.FailureRepsInReserve);
    }
}
