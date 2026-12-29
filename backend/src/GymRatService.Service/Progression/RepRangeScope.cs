namespace GymRatService.Service.Progression;

public static class RepRangeScope
{
    public static IReadOnlyList<ExerciseSession> Comparable(IReadOnlyList<ExerciseSession> sessions, int repsMin, int tolerance) =>
        sessions
            .Where(session => session.PlannedRepsMin is not { } planned || Math.Abs(planned - repsMin) <= tolerance)
            .ToList();

    public static (StrengthState State, bool IsFirstInThisRange) Scope(
        StrengthState all, IReadOnlyList<ExerciseSession> history, int repsMin, DateTimeOffset? trendRestartsAt, int tolerance)
    {
        var comparable = Comparable(history, repsMin, tolerance);

        if (comparable.Count == history.Count)
        {
            return (all, false);
        }

        if (!comparable.Any(session => session.SetsInPerformedOrder.Count > 0))
        {
            return (all, all.PointsOldestFirst.Count > 0);
        }

        var scoped = StrengthStateCalculator.Calculate(comparable, StrengthStateSettings.Default, trendRestartsAt);

        return (scoped with { Estimate = all.Estimate, Confidence = all.Confidence, ConfidenceReasons = all.ConfidenceReasons, LastSessionAt = all.LastSessionAt }, false);
    }
}
