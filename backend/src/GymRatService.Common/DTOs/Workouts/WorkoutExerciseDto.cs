using GymRatService.Common.DTOs.Exercises;

namespace GymRatService.Common.DTOs.Workouts;

public sealed record WorkoutExerciseDto(
    int Order,
    int TargetSets,
    int RepsMin,
    int RepsMax,
    int RirMin,
    int RirMax,
    decimal WeightStepKg,
    ExerciseDto Exercise);
