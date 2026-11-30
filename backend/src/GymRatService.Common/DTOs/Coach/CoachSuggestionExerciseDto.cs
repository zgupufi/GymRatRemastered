using GymRatService.Common.Enums;

namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachSuggestionExerciseDto(
    Guid ExerciseId,
    string ExerciseName,
    int TargetSets,
    int? PreviousTargetSets,
    int RepsMin,
    int? PreviousRepsMin,
    int RepsMax,
    int? PreviousRepsMax,
    decimal WeightStepKg,
    decimal? PreviousWeightStepKg,
    int Position,
    int? PreviousPosition,
    SuggestionExerciseChange Change);
