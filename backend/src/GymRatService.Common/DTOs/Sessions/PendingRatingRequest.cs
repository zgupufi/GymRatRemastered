namespace GymRatService.Common.DTOs.Sessions;

public sealed class PendingRatingRequest
{
    public List<Guid> SkippedSessionIds { get; set; } = [];
}
