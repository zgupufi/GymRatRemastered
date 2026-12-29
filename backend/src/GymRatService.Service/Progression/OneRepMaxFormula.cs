namespace GymRatService.Service.Progression;

public static class OneRepMaxFormula
{
    internal const decimal RepsDivisor = 30m;

    public static decimal Estimate(decimal weightKg, int repsToFailure)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(repsToFailure, 1);

        return repsToFailure == 1 ? weightKg : weightKg * (RepsDivisor + repsToFailure) / RepsDivisor;
    }

    public static decimal LoadFor(decimal oneRepMaxKg, int reps, int repsInReserve)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(reps, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(repsInReserve);

        var repsToFailure = reps + repsInReserve;

        return repsToFailure == 1 ? oneRepMaxKg : oneRepMaxKg * RepsDivisor / (RepsDivisor + repsToFailure);
    }
}
