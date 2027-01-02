namespace GymRatService.Repository.Entities;

public class WorkoutSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid? WorkoutId { get; set; }

    public string? WorkoutName { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public int? DurationSeconds { get; set; }

    public int? Readiness { get; set; }

    public int? SessionRpe { get; set; }

    public DateTimeOffset? SessionRpeRecordedAt { get; set; }

    public int? DurationOverrideSeconds { get; set; }

    public List<SessionSet> Sets { get; set; } = [];
}
