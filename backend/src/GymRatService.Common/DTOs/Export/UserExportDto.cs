using GymRatService.Common.DTOs.Users;

namespace GymRatService.Common.DTOs.Export;

public sealed record UserExportDto(
    DateTimeOffset ExportedAt,
    UserProfileDto Profile,
    IReadOnlyList<ExportWorkoutDto> Workouts,
    IReadOnlyList<ExportSplitDayDto> Split,
    IReadOnlyList<ExportSessionDto> Sessions,
    IReadOnlyList<ExportCoachSuggestionDto> CoachSuggestions,
    IReadOnlyList<ExportDeloadDto> Deloads,
    IReadOnlyList<ExportCustomExerciseDto>? CustomExercises = null,
    DateTimeOffset? AccountCreatedAt = null,
    DateTimeOffset? LastLoginAt = null);
