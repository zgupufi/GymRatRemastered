namespace GymRatService.Service.Progression;

public sealed record ExerciseFailureCount(Guid ExerciseId, FailureCount Recent, FailureCount Baseline);
