namespace GymRatService.Common.DTOs.Sessions;

public sealed record PendingRatingDto(
    Guid? SessionId,
    string? WorkoutName,
    DateTimeOffset? FinishedAt,
    int? RecordedDurationSeconds,
    bool DurationNeedsCheck,
    bool IsDue,
    IReadOnlyList<PendingRatingExerciseDto> Exercises,
    RecentSessionDto? Recent = null);

public sealed record RecentSessionDto(
    Guid SessionId,
    string? WorkoutName,
    DateTimeOffset FinishedAt,
    int RecordedDurationSeconds,
    bool DurationNeedsCheck,
    int? SessionRpe,
    int? DurationMinutes,
    IReadOnlyList<PendingRatingExerciseDto> Exercises);
