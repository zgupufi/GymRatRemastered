using GymRatService.Common.DTOs.Targets;

namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachExerciseStateDto(ExerciseTargetDto Target, CoachTrendDto Trend, CoachExerciseFailuresDto Failures);
