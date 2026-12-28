namespace GymRatService.Service.Progression;

public static class RepRangeScope
{
    public static IReadOnlyList<ExerciseSession> Comparable(IReadOnlyList<ExerciseSession> sessions, int repsMin, int tolerance) =>
        sessions
            .Where(session => session.PlannedRepsMin is not { } planned || Math.Abs(planned - repsMin) <= tolerance)
            .ToList();
}
