using GymRatService.Repository.Entities;
using GymRatService.Repository.Extensions;
using GymRatService.Repository.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository.Repositories;

public class CoachAppUsageRepository(GymRatDbContext context) : ICoachAppUsageRepository
{
    public async Task<CoachAppUsage?> GetByDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        return await context.CoachAppUsages
            .AsNoTracking()
            .FirstOrDefaultAsync(usage => usage.Day == day, cancellationToken);
    }

    public async Task<bool> TryAddAsync(CoachAppUsage usage, CancellationToken cancellationToken)
    {
        context.CoachAppUsages.Add(usage);

        try
        {
            await context.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateException exception) when (exception.IsUniqueViolation())
        {
            return false;
        }
        finally
        {
            context.Entry(usage).State = EntityState.Detached;
        }
    }

    public async Task<bool> TryUpdateAsync(CoachAppUsage usage, int expectedVersion, CancellationToken cancellationToken)
    {
        var updated = await context.CoachAppUsages
            .Where(stored => stored.Day == usage.Day && stored.Version == expectedVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(stored => stored.CallCount, usage.CallCount)
                    .SetProperty(stored => stored.MinuteStartedAt, usage.MinuteStartedAt)
                    .SetProperty(stored => stored.MinuteCalls, usage.MinuteCalls)
                    .SetProperty(stored => stored.PausedUntil, usage.PausedUntil)
                    .SetProperty(stored => stored.Version, expectedVersion + 1),
                cancellationToken);

        return updated > 0;
    }
}
