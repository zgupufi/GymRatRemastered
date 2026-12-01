using GymRatService.Common.DTOs.Workouts;

namespace GymRatService.Common.DTOs.Coach;

public sealed record ReplacementExerciseRequest(Guid ExerciseId, int TargetSets, int? RepsMin = null, int? RepsMax = null, decimal? WeightStepKg = null)
    : IExerciseSettingsRequest;
