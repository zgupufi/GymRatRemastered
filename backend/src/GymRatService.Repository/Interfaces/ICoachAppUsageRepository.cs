using GymRatService.Repository.Entities;

namespace GymRatService.Repository.Interfaces;

public interface ICoachAppUsageRepository
{
    Task<CoachAppUsage?> GetByDayAsync(DateOnly day, CancellationToken cancellationToken);

    Task<bool> TryAddAsync(CoachAppUsage usage, CancellationToken cancellationToken);

    Task<bool> TryUpdateAsync(CoachAppUsage usage, int expectedVersion, CancellationToken cancellationToken);
}
