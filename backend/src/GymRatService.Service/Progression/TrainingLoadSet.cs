namespace GymRatService.Service.Progression;

public sealed record TrainingLoadSet(Guid ExerciseId, int? RepsInReserve, bool HitLimitEarly = false);
