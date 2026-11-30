namespace GymRatService.Service.Progression;

public sealed record ExerciseSession(DateTimeOffset StartedAt, IReadOnlyList<LoggedSet> SetsInPerformedOrder);
