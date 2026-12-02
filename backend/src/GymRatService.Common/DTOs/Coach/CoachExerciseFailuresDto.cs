namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachExerciseFailuresDto(CoachFailureCountDto Recent, CoachFailureCountDto Baseline);
