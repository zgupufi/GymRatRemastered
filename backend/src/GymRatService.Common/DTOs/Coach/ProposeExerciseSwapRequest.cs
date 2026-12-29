namespace GymRatService.Common.DTOs.Coach;

public sealed record ProposeExerciseSwapRequest(
    Guid WorkoutId,
    Guid ExerciseId,
    Guid VariantExerciseId,
    string Rationale,
    string? RequestQuote = null);
