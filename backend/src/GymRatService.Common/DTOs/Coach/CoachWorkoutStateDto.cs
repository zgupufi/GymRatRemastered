namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachWorkoutStateDto(IReadOnlyList<CoachExerciseStateDto> Exercises, CoachTrainingLoadDto TrainingLoad);
