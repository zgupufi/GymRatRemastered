namespace GymRatService.Service.Progression;

public sealed record WorkoutInsights(IReadOnlyList<TargetInsight> Exercises, TrainingLoadState TrainingLoad);
