namespace GymRatService.Common.DTOs.Coach;

public sealed record ProposeWorkoutReplacementRequest(
    Guid WorkoutId,
    IReadOnlyList<ReplacementExerciseRequest> Exercises,
    string Rationale,
    string? RequestQuote = null);
