namespace GymRatService.Common.DTOs.Sessions;

public sealed record SessionHistoryDto(
    IReadOnlyList<SessionSummaryDto> Items, int Page, int PageSize, int TotalCount, IReadOnlyList<SessionHistoryDayDto> Days);

public sealed record SessionSummaryDto(Guid Id, string? WorkoutName, DateTimeOffset StartedAt, int? DurationSeconds);

public sealed record SessionHistoryDayDto(DateOnly Date, int Count);

public sealed record SessionDetailDto(
    Guid Id, string? WorkoutName, DateTimeOffset StartedAt, int? DurationSeconds, IReadOnlyList<SessionDetailExerciseDto> Exercises);

public sealed record SessionDetailExerciseDto(Guid ExerciseId, string ExerciseName, IReadOnlyList<SessionSetDto> Sets);
