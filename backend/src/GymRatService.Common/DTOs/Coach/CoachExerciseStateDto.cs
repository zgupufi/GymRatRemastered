using GymRatService.Common.DTOs.Targets;

namespace GymRatService.Common.DTOs.Coach;

public sealed record CoachExerciseStateDto(
    string ExerciseName,
    ExerciseTargetDto Target,
    string? DeloadTrigger,
    CoachTrendDto Trend,
    CoachExerciseFailuresDto Failures,
    CoachProposalOptionsDto? Proposals = null,
    IReadOnlyList<CoachRecentCardDto>? RecentCards = null);
