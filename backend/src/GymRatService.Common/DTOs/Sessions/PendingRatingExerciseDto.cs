namespace GymRatService.Common.DTOs.Sessions;

public sealed record PendingRatingExerciseDto(Guid ExerciseId, string Name, bool HasJointAche);
