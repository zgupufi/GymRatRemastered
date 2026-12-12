using GymRatService.Common.Filtering;
using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface IDeloadsRepository
{
    Task<IReadOnlyList<Deload>> GetByExercisesAsync(Guid userId, IReadOnlyCollection<Guid> exerciseIds, CancellationToken cancellationToken);

    Task<Deload?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<Deload>> GetCurrentAsync(Guid userId, DeloadFilter filter, DateTimeOffset reference, DateTimeOffset pendingSince, CancellationToken cancellationToken);

    Task<bool> TryAddAsync(Deload deload, CancellationToken cancellationToken);

    Task StartPendingAsync(Guid userId, Guid exerciseId, DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset pendingSince, CancellationToken cancellationToken);

    Task ClearStartAsync(Guid userId, Guid exerciseId, DateTimeOffset startsAt, CancellationToken cancellationToken);

    Task MoveStartAsync(Guid id, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken);

    Task ExpireStartedAsync(Guid id, DateTimeOffset resolvedAt, CancellationToken cancellationToken);

    Task ExpirePendingAsync(Guid userId, Guid exerciseId, DateTimeOffset resolvedAt, CancellationToken cancellationToken);

    Task<bool> CancelPendingAsync(Guid id, DateTimeOffset resolvedAt, CancellationToken cancellationToken);

    Task<bool> EndRunningAsync(Guid id, DateTimeOffset endsAt, DateTimeOffset resolvedAt, CancellationToken cancellationToken);
}
