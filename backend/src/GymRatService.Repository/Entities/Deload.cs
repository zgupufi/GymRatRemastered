using GymRatService.Common.Enums;

namespace GymRatService.Repository.Entities;

public class Deload
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid ExerciseId { get; set; }

    public DeloadStatus Status { get; set; }

    public DeloadTrigger Trigger { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset AvailableFrom { get; set; }

    public DateTimeOffset? StartsAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public ExerciseCard? Exercise { get; set; }
}
