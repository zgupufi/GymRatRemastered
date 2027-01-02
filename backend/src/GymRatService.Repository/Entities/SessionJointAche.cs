namespace GymRatService.Repository.Entities;

public class SessionJointAche
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid SessionId { get; set; }

    public Guid ExerciseId { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
