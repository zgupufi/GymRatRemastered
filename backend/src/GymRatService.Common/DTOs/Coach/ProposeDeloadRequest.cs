namespace GymRatService.Common.DTOs.Coach;

public sealed record ProposeDeloadRequest(Guid WorkoutId, Guid ExerciseId, string Rationale);
