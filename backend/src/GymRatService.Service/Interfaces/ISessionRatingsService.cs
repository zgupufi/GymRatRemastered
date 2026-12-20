using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.Service.Interfaces;

public interface ISessionRatingsService
{
    Task<PendingRatingDto> GetPendingRatingAsync(Guid userId, PendingRatingRequest request, CancellationToken cancellationToken);

    Task SaveRatingAsync(Guid userId, Guid sessionId, SaveSessionRatingRequest request, CancellationToken cancellationToken);

    Task SaveJointAchesAsync(Guid userId, Guid sessionId, SaveJointAchesRequest request, CancellationToken cancellationToken);
}
