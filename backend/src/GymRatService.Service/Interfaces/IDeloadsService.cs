using GymRatService.Common.DTOs.Deloads;
using GymRatService.Common.Filtering;

namespace GymRatService.Service.Interfaces;

public interface IDeloadsService
{
    Task<PagedResult<DeloadDto>> GetCurrentDeloadsAsync(Guid userId, DeloadFilter filter, CancellationToken cancellationToken);

    Task<CreateDeloadResponse> AcceptDeloadAsync(Guid userId, DeloadOfferRequest request, CancellationToken cancellationToken);

    Task DeclineDeloadAsync(Guid userId, DeloadOfferRequest request, CancellationToken cancellationToken);

    Task EndDeloadAsync(Guid userId, Guid id, CancellationToken cancellationToken);
}
