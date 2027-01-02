namespace GymRatService.Service.Progression;

public static class SetAdjustmentCalculator
{
    public static SetAdjustmentPlan Calculate(
        ProgressionSettings settings,
        int plannedSets,
        bool allowsHeavier = true,
        int? askedReps = null) =>
        Calculate(settings, plannedSets, SetAdjustmentSettings.Default, allowsHeavier, askedReps);

    public static SetAdjustmentPlan Calculate(
        ProgressionSettings settings,
        int plannedSets,
        SetAdjustmentSettings adjustment,
        bool allowsHeavier = true,
        int? askedReps = null)
    {
        var asked = askedReps ?? settings.RepsMin;
        var changeKg = settings.WeightStepKg * adjustment.StepsPerAdjustment;
        var triggers = Enumerable
            .Range(adjustment.MinimumRepsInReserve, adjustment.MaximumRepsInReserve - adjustment.MinimumRepsInReserve + 1)
            .Select(repsInReserve => Trigger(settings, repsInReserve, adjustment, allowsHeavier, asked))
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
            triggers,
            settings.RepsMin);
    }

    private static SetAdjustmentTrigger Trigger(
        ProgressionSettings settings,
        int repsInReserve,
        SetAdjustmentSettings adjustment,
        bool allowsHeavier,
        int askedReps)
    {
        var lighterUpToReps = settings.RepsMin + settings.RirMin - repsInReserve - 1;
        var hasLighter = lighterUpToReps > 0 && repsInReserve < adjustment.MaximumRepsInReserve;

        return new SetAdjustmentTrigger(
            repsInReserve,
            hasLighter ? lighterUpToReps : null,
            allowsHeavier ? HeavierFromReps(settings, repsInReserve, adjustment, askedReps) : null,
            hasLighter && repsInReserve <= adjustment.FailureRepsInReserve);
    }

    private static int HeavierFromReps(
        ProgressionSettings settings,
        int repsInReserve,
        SetAdjustmentSettings adjustment,
        int askedReps)
    {
        if (repsInReserve == adjustment.MaximumRepsInReserve && settings.RirMax >= adjustment.MaximumRepsInReserve)
        {
            return Math.Max(settings.RepsMin, askedReps + settings.TargetRepsInReserve - 2);
        }

        return repsInReserve > settings.RirMax
            ? Math.Max(settings.RepsMin, askedReps + settings.RirMax + 1 - repsInReserve)
            : settings.RepsMax + settings.RirMax - repsInReserve + 1;
    }
}
