namespace GymRatService.Repository.Entities;

public class CoachAppUsage
{
    public Guid Id { get; set; }

    public DateOnly Day { get; set; }

    public int CallCount { get; set; }

    public DateTimeOffset MinuteStartedAt { get; set; }

    public int MinuteCalls { get; set; }

    public DateTimeOffset? PausedUntil { get; set; }

    public int Version { get; set; }
}
