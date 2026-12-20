namespace GymRatService.Service.Progression;

public static class EarlyLimitCalculator
{
    public static bool Reached(EarlyLimitSnapshot snapshot, int setNumber, int reps, int? repsInReserve)
    {
        if (repsInReserve is not { } rir)
        {
            return false;
        }

        var settings = new ProgressionSettings(snapshot.RepsMin, snapshot.RepsMin, 1m, snapshot.RirMin, snapshot.RirMin);
        var plan = SetAdjustmentCalculator.Calculate(settings, snapshot.PlannedSets);
        var trigger = plan.Triggers.FirstOrDefault(item => item.RepsInReserve == rir);

        return setNumber <= plan.EarlySetCount
            && trigger is { FlagsEarlyLimit: true, LighterUpToReps: { } lighterUpToReps }
            && reps <= lighterUpToReps;
    }
}
