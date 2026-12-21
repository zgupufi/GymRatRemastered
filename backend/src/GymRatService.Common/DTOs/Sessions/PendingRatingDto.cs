namespace GymRatService.Common.DTOs.Sessions;

public sealed record PendingRatingDto(
    Guid? SessionId,
    string? WorkoutName,
    DateTimeOffset? FinishedAt,
    int? RecordedDurationSeconds,
    bool DurationNeedsCheck,
    bool IsDue,
    IReadOnlyList<PendingRatingExerciseDto> Exercises);
