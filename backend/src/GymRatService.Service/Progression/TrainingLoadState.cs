namespace GymRatService.Service.Progression;

public sealed record TrainingLoadState(
    DateTimeOffset AsOf,
    LoadWindow Recent,
    LoadWindow Baseline,
    LoadComparison Comparison,
    IReadOnlyList<SessionLoad> SessionsOldestFirst,
    IReadOnlyList<ExerciseFailureCount> ExerciseFailures);
