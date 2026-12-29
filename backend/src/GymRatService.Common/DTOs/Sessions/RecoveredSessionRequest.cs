namespace GymRatService.Common.DTOs.Sessions;

public sealed record RecoveredSessionRequest(
    Guid SessionId,
    Guid? WorkoutId,
    string? WorkoutName,
    DateTimeOffset StartedAt,
    IReadOnlyList<RecoveredExerciseRequest> Exercises);

public sealed record RecoveredExerciseRequest(
    Guid ExerciseId,
    IReadOnlyList<SessionSetRequest> Sets,
    ServedTargetRequest? Target = null);
