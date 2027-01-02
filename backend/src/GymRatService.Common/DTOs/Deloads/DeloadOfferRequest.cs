namespace GymRatService.Common.DTOs.Deloads;

public sealed record DeloadOfferRequest(Guid WorkoutId, Guid ExerciseId);
