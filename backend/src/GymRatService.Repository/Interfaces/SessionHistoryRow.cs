namespace GymRatService.Repository.Interfaces;

public sealed record SessionHistoryRow(Guid Id, string? WorkoutName, DateTimeOffset StartedAt, int? DurationSeconds, int? DurationOverrideSeconds);
