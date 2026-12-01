using GymRatService.Common.DTOs.Sessions;

namespace GymRatService.Service.Interfaces;

public interface ISessionRatingsService
{
    Task<PendingRatingDto> GetPendingRatingAsync(Guid userId, CancellationToken cancellationToken);

    Task SaveRatingAsync(Guid userId, Guid sessionId, SaveSessionRatingRequest request, CancellationToken cancellationToken);
}
